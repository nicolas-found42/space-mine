using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

// Wires the passive deep probe (DeepProbe.cs) into the game. Every hook is a no-op unless the launcher set
// FAR_CLAIM_DEEP_PROBE to a session folder. Hooks observe values the game already computed; none of them changes
// input, simulation, rendering to the window or what the player sees. Records are written on change, so an idle
// pad or an unchanged screen costs nothing but a comparison.
internal sealed partial class FarClaimGame
{
    private DeepProbe? deepProbe;
    private long deepFrame;
    private long probeHookTicks;

    // Controller: last logged state per slot (four SDL slots and the scripted playtest pad).
    private readonly GamePadState[] probePads = new GamePadState[VirtualSlot + 1];
    private readonly bool[] probePadSeen = new bool[VirtualSlot + 1];
    private int probePadSlot = -2;
    private bool probeControllerActive;
    private (float Low, float High) probeRumble;
    private bool probeWindowActive = true;
    private FlightInput probeHelm;
    private (float Lx, float Ly, float Rx, float Ry) probeMappedSticks;

    // Keyboard and mouse.
    private Keys[] probeKeys = [];
    private MouseState probeMouse;
    // Far enough in the past that the first movement is recorded, and safe to subtract from.
    private long probeMouseMovedAt = -1_000_000;

    // UI transitions polled once per update or per draw.
    private Deck? probeDeck;
    private ServicePage? probeService;
    private string? probeFocusLabel;
    private bool? probeTraining, probeGuided, probeWhatsNew, probeControllerPanel, probeOnboarding;
    private int? probeLesson;
    private string? probeDrill;
    private string? probeStrip, probeStripNow;
    private string probeWaypoints = "", probeControls = "";
    private readonly List<(string Label, float X, float Y, bool Marked)> probeWaypointsNow = [];
    private long probeControlsAt;
    private string? probeGuidedTarget;
    private (bool Docked, int Sector, string Tool)? probeFlight;
    private bool probeToastShown;

    // Timing aggregates, written once a second.
    private long probeTimingAt;
    private readonly List<double> probeFrameMs = new(256);
    private double probeUpdateMsSum, probeUpdateMsMax, probeDrawMsSum, probeDrawMsMax;
    private int probeDraws, probeSimSteps;
    private double probeDiscarded;
    private int[] probeGc = new int[3];
    private long probeAllocated;
    private long probeStateAt;
    private long probeAnchorAt;

    // Screen capture: a full-size copy of the presented canvas, a mipmapped downscale and a one-frame-late readback.
    private RenderTarget2D? probeFull, probeSmall;
    private SpriteBatch? probeBatch;
    private (long T, long Frame, long ProbeTick, string Deck, int SourceWidth, int SourceHeight)? probePendingFrame;

    private static readonly PropertyInfo[] ProgressCounters = typeof(Ledger).GetProperties()
        .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 &&
            (p.PropertyType == typeof(int) || p.PropertyType == typeof(long) || p.PropertyType == typeof(bool) || p.PropertyType == typeof(SectorMask)))
        .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();

    private static readonly Buttons[] ProbeButtons = Enum.GetValues<Buttons>();

    private long ProbeTick => campaign?.State.Tick ?? 0;

    private void StartDeepProbe()
    {
        if (probeDirectory is not null) return;
        var folder = Environment.GetEnvironmentVariable("FAR_CLAIM_DEEP_PROBE");
        if (string.IsNullOrWhiteSpace(folder)) return;
        var saveHash = DeepProbe.HashFile(saveFile);
        deepProbe = DeepProbe.TryStart(folder, manifest =>
        {
            manifest["session"] = new JsonObject
            {
                ["launcher"] = Environment.GetEnvironmentVariable("FAR_CLAIM_PLAYTEST_LAUNCHER"),
                ["pid"] = Environment.ProcessId,
                ["virtual_pad"] = virtualPad is not null,
                ["virtual_pad_note"] = virtualPad is null ? null :
                    "Scripted playtest pad active: controller records with source \"virtual\" are synthetic, not a human."
            };
            manifest["save"] = DescribeSave("start", saveHash);
            var baseline = Environment.GetEnvironmentVariable("FAR_CLAIM_PLAYTEST_BASELINE");
            if (!string.IsNullOrWhiteSpace(baseline))
            {
                var baselineHash = DeepProbe.HashFile(baseline);
                manifest["baseline"] = new JsonObject
                {
                    ["path"] = baseline,
                    ["sha256"] = baselineHash,
                    ["start_save_matches_baseline"] = baselineHash is not null && baselineHash == saveHash
                };
            }
            manifest["settings_at_start"] = JsonSerializer.SerializeToNode(settings);
            manifest["display"] = DescribeDisplay();
            manifest["controllers_at_start"] = new JsonArray(Enumerable.Range(0, VirtualSlot).Select(slot => (JsonNode)DescribePad(slot)).ToArray());
        });
        if (deepProbe is null) return;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var error = e.ExceptionObject?.ToString() ?? "unknown";
            // Tick -1: the crashing thread may be any thread, so the campaign is not read here.
            deepProbe?.Write(DeepProbe.Stream.Events, "error", Volatile.Read(ref deepFrame), -1, w =>
            {
                w.WriteString("level", "fatal");
                w.WriteString("message", error);
            });
            SealDeepProbe("crash", null, error);
        };
        // A normal quit seals from OnExiting. These cover the terminal window closing (SIGHUP), Ctrl-C and kill.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => SealDeepProbe("process_exit", Environment.ExitCode);
        foreach (var signal in new[] { PosixSignal.SIGHUP, PosixSignal.SIGINT, PosixSignal.SIGTERM })
            probeSignals.Add(PosixSignalRegistration.Create(signal, context => SealDeepProbe($"signal_{context.Signal}", 128 + SignalNumber(context.Signal))));
        probeBatch = new SpriteBatch(GraphicsDevice);
        probeTimingAt = probeStateAt = probeAnchorAt = deepProbe.Now();
        probeGc = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
        probeAllocated = GC.GetAllocatedBytesForCurrentThread();
        deepProbe.Write(DeepProbe.Stream.Events, "session_start", 0, ProbeTick, w =>
        {
            w.WriteString("deck", deck.ToString());
            w.WriteString("save_digest", campaign.Digest());
        });
        WriteStateSnapshot("start");
    }

    private readonly List<PosixSignalRegistration> probeSignals = [];

    private static int SignalNumber(PosixSignal signal) => signal switch
    {
        PosixSignal.SIGHUP => 1,
        PosixSignal.SIGINT => 2,
        PosixSignal.SIGTERM => 15,
        _ => 0
    };

    private JsonObject DescribeSave(string when, string? hash)
    {
        var info = new FileInfo(saveFile);
        return new JsonObject
        {
            ["when"] = when,
            ["path"] = saveFile,
            ["bytes"] = info.Exists ? info.Length : null,
            ["sha256"] = hash,
            ["campaign_digest"] = campaign?.Digest(),
            ["tick"] = campaign?.State.Tick,
            ["seed"] = campaign?.State.Config?.Seed
        };
    }

    private JsonObject DescribeDisplay()
    {
        var p = GraphicsDevice.PresentationParameters;
        var mode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        return new JsonObject
        {
            ["backbuffer_w"] = p.BackBufferWidth,
            ["backbuffer_h"] = p.BackBufferHeight,
            ["window_w"] = Window.ClientBounds.Width,
            ["window_h"] = Window.ClientBounds.Height,
            ["backing_scale"] = backingScale,
            ["display_w"] = mode.Width,
            ["display_h"] = mode.Height,
            ["fullscreen"] = graphics.IsFullScreen,
            ["vsync"] = graphics.SynchronizeWithVerticalRetrace,
            ["canvas_w"] = Width,
            ["canvas_h"] = canvasHeight
        };
    }

    private JsonObject DescribePad(int slot)
    {
        if (slot == VirtualSlot)
            return new JsonObject { ["slot"] = slot, ["source"] = "virtual", ["name"] = virtualPad?.Name, ["identifier"] = virtualPad?.Identifier };
        var capabilities = GamePad.GetCapabilities((PlayerIndex)slot);
        return new JsonObject
        {
            ["slot"] = slot,
            ["source"] = "sdl",
            ["connected"] = capabilities.IsConnected,
            ["name"] = capabilities.DisplayName,
            ["identifier"] = capabilities.Identifier,
            ["type"] = capabilities.GamePadType.ToString(),
            ["has_left_vibration"] = capabilities.HasLeftVibrationMotor,
            ["has_right_vibration"] = capabilities.HasRightVibrationMotor
        };
    }

    // Seal once from whichever path ends the session first. Safe from any thread: only a clean quit runs on the
    // game thread, so every other path (signal, process exit, crash) records the save file as it is on disk and
    // never reads the campaign or settings, which the game thread may be changing.
    private void SealDeepProbe(string status, int? exitCode, string? error = null)
    {
        var probe = deepProbe;
        if (probe is null) return;
        var onGameThread = status == "clean";
        if (onGameThread)
        {
            ProbeBeamEnded();
            WriteStateSnapshot("end");
        }
        probe.Seal(status, exitCode, manifest =>
        {
            if (onGameThread)
            {
                manifest["save_at_end"] = DescribeSave("end", DeepProbe.HashFile(saveFile));
                manifest["settings_at_end"] = JsonSerializer.SerializeToNode(settings);
            }
            else if (File.Exists(saveFile)) manifest["save_at_end"] = DeepProbe.DescribeSaveFile(saveFile);
            manifest["frames_updated"] = Volatile.Read(ref deepFrame);
        }, error);
    }

    private static Vector2 RadialStick(Vector2 stick)
    {
        var strength = ControllerAxis(stick.Length());
        return strength == 0 ? Vector2.Zero : Vector2.Normalize(stick) * strength;
    }

    private static void WritePad(Utf8JsonWriter w, GamePadState pad)
    {
        w.WriteBoolean("connected", pad.IsConnected);
        w.WriteNumber("packet", pad.PacketNumber);
        w.WriteStartArray("buttons");
        foreach (var button in ProbeButtons)
            if (pad.IsButtonDown(button)) w.WriteStringValue(button.ToString());
        w.WriteEndArray();
        w.WriteNumber("lx", Math.Round(pad.ThumbSticks.Left.X, 4));
        w.WriteNumber("ly", Math.Round(pad.ThumbSticks.Left.Y, 4));
        w.WriteNumber("rx", Math.Round(pad.ThumbSticks.Right.X, 4));
        w.WriteNumber("ry", Math.Round(pad.ThumbSticks.Right.Y, 4));
        w.WriteNumber("lt", Math.Round(pad.Triggers.Left, 4));
        w.WriteNumber("rt", Math.Round(pad.Triggers.Right, 4));
    }

    private static bool SamePad(GamePadState a, GamePadState b) =>
        a.IsConnected == b.IsConnected && a.Buttons == b.Buttons && a.DPad == b.DPad && a.ThumbSticks == b.ThumbSticks && a.Triggers == b.Triggers;

    // Called after every controller poll with the raw state of every slot (dead zone None, as SDL reports it).
    private void ProbePads(GamePadState[] reads)
    {
        if (deepProbe is not { } probe) return;
        var began = Stopwatch.GetTimestamp();
        for (var slot = 0; slot < reads.Length; slot++)
        {
            var now = reads[slot];
            var before = probePads[slot];
            if (probePadSeen[slot] && SamePad(now, before)) continue;
            var source = slot == VirtualSlot ? "virtual" : "sdl";
            if (!probePadSeen[slot] && now.IsConnected || probePadSeen[slot] && now.IsConnected != before.IsConnected)
            {
                var described = DescribePad(slot);
                probe.Write(DeepProbe.Stream.Controller, now.IsConnected ? "connect" : "disconnect", deepFrame, ProbeTick, w =>
                {
                    w.WriteNumber("slot", slot);
                    w.WriteString("source", source);
                    w.WritePropertyName("device");
                    described.WriteTo(w);
                });
            }
            if (now.IsConnected || before.IsConnected)
                probe.Write(DeepProbe.Stream.Controller, "raw", deepFrame, ProbeTick, w =>
                {
                    w.WriteNumber("slot", slot);
                    w.WriteString("source", source);
                    WritePad(w, now);
                });
            probePads[slot] = now;
            probePadSeen[slot] = true;
        }
        if (padSlot != probePadSlot)
        {
            probePadSlot = padSlot;
            probe.Write(DeepProbe.Stream.Controller, "active_pad", deepFrame, ProbeTick, w =>
            {
                w.WriteNumber("slot", padSlot);
                w.WriteString("source", padSlot == VirtualSlot ? "virtual" : padSlot < 0 ? "none" : "sdl");
                w.WriteString("name", controllerName);
                w.WriteString("family", detectedFamily);
            });
        }
        // The active pad's physical sticks after the radial dead zone (each stick's length rescaled from the dead
        // zone to 1, direction kept), before stick swap and inversion. The helm record holds what flight used.
        var active = padSlot >= 0 ? reads[padSlot] : default;
        var left = RadialStick(active.ThumbSticks.Left);
        var right = RadialStick(active.ThumbSticks.Right);
        var mapped = (left.X, left.Y, right.X, right.Y);
        if (mapped != probeMappedSticks)
        {
            probeMappedSticks = mapped;
            probe.Write(DeepProbe.Stream.Controller, "mapped_sticks", deepFrame, ProbeTick, w =>
            {
                w.WriteNumber("slot", padSlot);
                w.WriteNumber("dead_zone", stickDeadZone);
                w.WriteNumber("lx", Math.Round(mapped.Item1, 4));
                w.WriteNumber("ly", Math.Round(mapped.Item2, 4));
                w.WriteNumber("rx", Math.Round(mapped.Item3, 4));
                w.WriteNumber("ry", Math.Round(mapped.Item4, 4));
            });
        }
        probeHookTicks += Stopwatch.GetTimestamp() - began;
    }

    private void ProbeKeyboardMouse(KeyboardState keyboard, MouseState mouse, bool active)
    {
        if (deepProbe is not { } probe) return;
        var began = Stopwatch.GetTimestamp();
        if (active != probeWindowActive)
        {
            probeWindowActive = active;
            foreach (var stream in new[] { DeepProbe.Stream.Controller, DeepProbe.Stream.KeyboardMouse, DeepProbe.Stream.Ui })
                probe.Write(stream, active ? "focus_gained" : "focus_lost", deepFrame, ProbeTick);
        }
        var keys = keyboard.GetPressedKeys();
        if (!keys.AsSpan().SequenceEqual(probeKeys))
        {
            var pressed = keys.Except(probeKeys).ToArray();
            var released = probeKeys.Except(keys).ToArray();
            probeKeys = keys;
            probe.Write(DeepProbe.Stream.KeyboardMouse, "keys", deepFrame, ProbeTick, w =>
            {
                w.WriteStartArray("down");
                foreach (var key in keys) w.WriteStringValue(key.ToString());
                w.WriteEndArray();
                w.WriteStartArray("pressed");
                foreach (var key in pressed) w.WriteStringValue(key.ToString());
                w.WriteEndArray();
                w.WriteStartArray("released");
                foreach (var key in released) w.WriteStringValue(key.ToString());
                w.WriteEndArray();
            });
        }
        var buttonsChanged = mouse.LeftButton != probeMouse.LeftButton || mouse.RightButton != probeMouse.RightButton ||
            mouse.MiddleButton != probeMouse.MiddleButton || mouse.ScrollWheelValue != probeMouse.ScrollWheelValue;
        var moved = mouse.Position != probeMouse.Position;
        // Mouse motion is sampled at most 30 times a second; buttons and wheel are exact.
        var now = probe.Now();
        if (buttonsChanged || moved && now - probeMouseMovedAt >= 33_333)
        {
            if (moved) probeMouseMovedAt = now;
            probeMouse = mouse;
            probe.Write(DeepProbe.Stream.KeyboardMouse, buttonsChanged ? "mouse_button" : "mouse_move", deepFrame, ProbeTick, w =>
            {
                w.WriteNumber("x", mouse.X);
                w.WriteNumber("y", mouse.Y);
                w.WriteBoolean("left", mouse.LeftButton == ButtonState.Pressed);
                w.WriteBoolean("right", mouse.RightButton == ButtonState.Pressed);
                w.WriteBoolean("middle", mouse.MiddleButton == ButtonState.Pressed);
                w.WriteNumber("wheel", mouse.ScrollWheelValue);
            });
        }
        probeHookTicks += Stopwatch.GetTimestamp() - began;
    }

    // The mapped helm input the simulation receives, written when it changes.
    private void ProbeHelm(FlightInput input, int steps)
    {
        probeSimSteps += steps;
        if (deepProbe is not { } probe || input == probeHelm) return;
        probeHelm = input;
        probe.Write(DeepProbe.Stream.Controller, "helm", deepFrame, ProbeTick, w =>
        {
            w.WriteString("device", controllerActive ? "controller" : "keyboard_mouse");
            w.WriteNumber("turn", Math.Round(input.Turn, 4));
            w.WriteNumber("thrust", Math.Round(input.Thrust, 4));
            w.WriteNumber("strafe", Math.Round(input.Strafe, 4));
            if (input.Aim is { } aim)
            {
                w.WriteNumber("aim_x", Math.Round(aim.X, 2));
                w.WriteNumber("aim_y", Math.Round(aim.Y, 2));
            }
            w.WriteString("assist", input.Assist.ToString());
            w.WriteStartArray("held");
            if (input.Brake) w.WriteStringValue("brake");
            if (input.Scan) w.WriteStringValue("scan");
            if (input.Mine) w.WriteStringValue("mine");
            if (input.Fire) w.WriteStringValue("fire");
            if (input.Assay) w.WriteStringValue("assay");
            if (input.Pulse) w.WriteStringValue("pulse");
            if (input.Strip) w.WriteStringValue("strip");
            if (input.Skim) w.WriteStringValue("skim");
            if (input.Boost) w.WriteStringValue("boost");
            if (input.Travel) w.WriteStringValue("travel");
            if (input.Retro) w.WriteStringValue("retro");
            if (input.Drift) w.WriteStringValue("drift");
            if (input.Dash) w.WriteStringValue("dash");
            if (input.Vent) w.WriteStringValue("vent");
            w.WriteEndArray();
        });
    }

    private void ProbeRumble(float low, float high)
    {
        if (deepProbe is not { } probe || (low, high) == probeRumble) return;
        probeRumble = (low, high);
        probe.Write(DeepProbe.Stream.Controller, "rumble", deepFrame, ProbeTick, w =>
        {
            w.WriteNumber("low", Math.Round(low, 3));
            w.WriteNumber("high", Math.Round(high, 3));
            w.WriteBoolean("enabled", settings.ControllerRumble);
            w.WriteBoolean("to_device", padSlot is >= 0 and < VirtualSlot && IsActive);
            w.WriteNumber("slot", padSlot);
        });
    }

    private void ProbeCommand(Command command, ActionResult result, int creditsBefore, int lessonBefore)
    {
        if (deepProbe is not { } probe) return;
        probe.Write(DeepProbe.Stream.Events, "command", deepFrame, ProbeTick, w =>
        {
            w.WriteString("command", command.GetType().Name);
            w.WriteString("category", ProbeCommandCategories.Of(command));
            w.WriteString("detail", command.ToString());
            w.WriteBoolean("ok", result.Ok);
            w.WriteString("message", result.Message);
            w.WriteString("deck", deck.ToString());
            w.WriteNumber("lesson", lessonBefore);
            w.WriteNumber("credits_before", creditsBefore);
            w.WriteNumber("credits_after", campaign.Credits);
            w.WriteBoolean("docked", campaign.Flagship.Docked);
            w.WriteNumber("sector", campaign.Flagship.Sector.Value);
        });
    }

    private int ProbeLessonNow() => deepProbe is null || !settings.GuidedCampaign ? -1 : CurrentLesson();

    private void ProbeToast(string message, bool good, bool trade)
    {
        deepProbe?.Write(DeepProbe.Stream.Events, "toast", deepFrame, ProbeTick, w =>
        {
            w.WriteString("message", message);
            w.WriteBoolean("good", good);
            w.WriteBoolean("trade", trade);
            w.WriteString("level", good ? "info" : "warning");
            w.WriteString("deck", deck.ToString());
        });
    }

    private (string Beam, string Material)? probeBeam;
    private long probeBeamLastFrame, probeBeamTicks, probeBeamStartedAt;
    private Load probeBeamCargo;
    private Load? probeCargo;
    private int? probeCredits;

    private static string ToolName(int tool) => tool switch { 0 => "Bulk", 1 => "Assay", 2 => "Strip", 3 => "Pulse", 4 => "Skim", _ => "?" };

    private void ProbeBeamEnded()
    {
        if (deepProbe is not { } probe || probeBeam is not { } beam) return;
        probeBeam = null;
        var gained = campaign.Flagship.Cargo;
        probe.Write(DeepProbe.Stream.Events, "beam_end", deepFrame, ProbeTick, w =>
        {
            w.WriteString("beam", beam.Beam);
            w.WriteString("material", beam.Material);
            w.WriteNumber("duration_ms", Math.Round((probe.Now() - probeBeamStartedAt) / 1000.0, 1));
            w.WriteNumber("beam_ticks", probeBeamTicks);
            w.WriteStartObject("cargo_delta");
            foreach (var material in Enum.GetValues<Material>())
                if (gained[material] - probeBeamCargo[material] is var delta and not 0) w.WriteNumber(material.ToString(), delta);
            w.WriteEndObject();
        });
    }

    // Cargo and credits change through mining, collection, trade and services; each change is one event.
    private void ProbeHoldAndCredits(long frame, long tick)
    {
        if (deepProbe is not { } probe) return;
        var ship = campaign.Flagship;
        if (probeBeam is not null && deepFrame - probeBeamLastFrame > 6) ProbeBeamEnded();
        if (probeCargo != ship.Cargo)
        {
            var before = probeCargo;
            probeCargo = ship.Cargo;
            if (before is { } was)
                probe.Write(DeepProbe.Stream.Events, "cargo", frame, tick, w =>
                {
                    w.WriteBoolean("docked", ship.Docked);
                    w.WriteStartObject("hold");
                    foreach (var material in Enum.GetValues<Material>())
                        if (ship.Cargo[material] is var tons and not 0) w.WriteNumber(material.ToString(), tons);
                    w.WriteEndObject();
                    w.WriteStartObject("delta");
                    foreach (var material in Enum.GetValues<Material>())
                        if (ship.Cargo[material] - was[material] is var delta and not 0) w.WriteNumber(material.ToString(), delta);
                    w.WriteEndObject();
                });
        }
        if (probeCredits != campaign.Credits)
        {
            var before = probeCredits;
            probeCredits = campaign.Credits;
            if (before is { } was)
                probe.Write(DeepProbe.Stream.Events, "credits", frame, tick, w =>
                {
                    w.WriteNumber("credits", campaign.Credits);
                    w.WriteNumber("delta", campaign.Credits - was);
                    w.WriteBoolean("docked", ship.Docked);
                });
        }
    }

    private void ProbeSignal(Signal signal, bool playerHit)
    {
        if (deepProbe is not { } probe) return;
        var flagship = campaign.Flagship.Id;
        var mine = signal.Source == flagship || signal.Subject == flagship;
        // Shots and hits on other ships are frequent and not about the player; keep only the player's.
        if (!mine && signal.Kind is NoticeKind.Shot or NoticeKind.Hit or NoticeKind.Beam) return;
        // A held cutter emits a Beam signal every tick. Record when it starts and stops instead (see ProbeBeamEnded).
        if (signal.Kind == NoticeKind.Beam)
        {
            var key = (signal.Beam.ToString(), signal.Material.ToString());
            probeBeamLastFrame = deepFrame;
            probeBeamTicks++;
            if (probeBeam == key) return;
            ProbeBeamEnded();
            probeBeam = key;
            probeBeamTicks = 1;
            probeBeamStartedAt = probe.Now();
            probeBeamCargo = campaign.Flagship.Cargo;
            probe.Write(DeepProbe.Stream.Events, "beam_start", deepFrame, ProbeTick, w =>
            {
                w.WriteString("beam", key.Item1);
                w.WriteString("material", key.Item2);
                w.WriteNumber("tool", ActiveTool);
                w.WriteString("tool_name", ToolName(ActiveTool));
                w.WriteNumber("x", Math.Round(signal.To.X, 1));
                w.WriteNumber("y", Math.Round(signal.To.Y, 1));
            });
            return;
        }
        probe.Write(DeepProbe.Stream.Events, "signal", deepFrame, ProbeTick, w =>
        {
            w.WriteString("kind", signal.Kind.ToString());
            w.WriteBoolean("player", mine);
            w.WriteBoolean("player_hit", playerHit);
            w.WriteString("banner", signal.Banner.ToString());
            w.WriteString("material", signal.Material.ToString());
            if (signal.Beam is { } beam) w.WriteString("beam", beam.ToString());
            if (signal.Kind is NoticeKind.Hit or NoticeKind.Break) w.WriteString("impact", signal.Impact.ToString());
            if (signal.Source is { } source) w.WriteNumber("source", source.Value);
            if (signal.Subject is { } subject) w.WriteNumber("subject", subject.Value);
            w.WriteNumber("x", Math.Round(signal.To.X, 1));
            w.WriteNumber("y", Math.Round(signal.To.Y, 1));
        });
    }

    private void ProbeActivation(Hotspot hotspot, string via)
    {
        if (deepProbe is not { } probe) return;
        var guided = GuidedFocus() is { } index && index >= 0 && index < hotspots.Count ? hotspots[index].Label : null;
        probe.Write(DeepProbe.Stream.Ui, "activate", deepFrame, ProbeTick, w =>
        {
            w.WriteString("label", hotspot.Label);
            w.WriteBoolean("enabled", hotspot.Enabled);
            w.WriteString("via", via);
            w.WriteString("device", controllerActive ? "controller" : "keyboard_mouse");
            w.WriteString("deck", deck.ToString());
            w.WriteString("guided_target", guided);
            w.WriteBoolean("followed_guide", guided is not null && guided == hotspot.Label);
            w.WriteNumber("lesson", ProbeLessonNow());
        });
    }

    private void ProbeStrip(string title, string step, string hint) =>
        probeStripNow = deepProbe is null ? null : $"{title}\u001f{step}\u001f{hint}";

    private void ProbeWaypoint(string label, System.Numerics.Vector2 target, bool marked)
    {
        if (deepProbe is not null) probeWaypointsNow.Add((label, target.X, target.Y, marked));
    }

    // Polled once per update: screen, lesson and flight-state transitions, state snapshots and timing.
    private void ProbeUpdate(long updateBegan, double elapsed)
    {
        if (deepProbe is not { } probe) return;
        var began = Stopwatch.GetTimestamp();
        deepFrame++;
        var frame = deepFrame;
        var tick = ProbeTick;
        void Change<T>(ref T? last, T now, string kind, Action<Utf8JsonWriter> fill)
        {
            if (EqualityComparer<T?>.Default.Equals(last, now)) return;
            last = now;
            probe.Write(DeepProbe.Stream.Ui, kind, frame, tick, fill);
        }
        Change(ref probeDeck, deck, "deck", w => w.WriteString("deck", deck.ToString()));
        Change(ref probeService, service, "service_page", w => w.WriteString("page", service.ToString()));
        var focused = focus >= 0 && focus < hotspots.Count ? hotspots[focus].Label : null;
        if (focused != probeFocusLabel)
        {
            probeFocusLabel = focused;
            probe.Write(DeepProbe.Stream.Ui, "focus", frame, tick, w =>
            {
                w.WriteString("label", focused);
                w.WriteString("device", controllerActive ? "controller" : "keyboard_mouse");
            });
        }
        Change(ref probeTraining, trainingOpen, "tutorial_book", w =>
        {
            w.WriteBoolean("open", trainingOpen);
            w.WriteBoolean("before_launch", trainingBeforeLaunch);
            w.WriteNumber("page", lessonIndex);
        });
        Change(ref probeGuided, settings.GuidedCampaign, "guided_campaign", w => w.WriteBoolean("enabled", settings.GuidedCampaign));
        Change(ref probeOnboarding, settings.OnboardingEnabled, "onboarding", w => w.WriteBoolean("enabled", settings.OnboardingEnabled));
        Change(ref probeWhatsNew, whatsNewOpen, "whats_new", w => w.WriteBoolean("open", whatsNewOpen));
        Change(ref probeControllerPanel, ControllerPanelOpen, "controller_panel", w => w.WriteBoolean("open", ControllerPanelOpen));
        Change(ref probeDrill, practice?.Drill.Id.ToString(), "practice_drill", w => w.WriteString("drill", practice?.Drill.Id.ToString()));
        if (controllerActive != probeControllerActive)
        {
            probeControllerActive = controllerActive;
            probe.Write(DeepProbe.Stream.Ui, "input_device", frame, tick, w => w.WriteString("device", controllerActive ? "controller" : "keyboard_mouse"));
        }
        // Lesson changes are the tutorial's progress: a lesson replaced by a later one was met (or overtaken).
        var lesson = settings.GuidedCampaign ? CurrentLesson() : -1;
        if (lesson != probeLesson)
        {
            var previous = probeLesson;
            probeLesson = lesson;
            probe.Write(DeepProbe.Stream.Events, "lesson", frame, tick, w =>
            {
                w.WriteNumber("lesson", lesson);
                w.WriteString("title", lesson >= 0 && lesson < Lessons.Length ? Lessons[lesson] : null);
                if (previous is { } was) w.WriteNumber("previous", was);
                w.WriteBoolean("previous_met", previous is >= 0 && LessonMet(previous.Value));
                w.WriteBoolean("guided", settings.GuidedCampaign);
            });
        }
        var guidedTarget = settings.GuidedCampaign && GuidedFocus() is { } g && g >= 0 && g < hotspots.Count ? hotspots[g].Label : null;
        if (guidedTarget != probeGuidedTarget)
        {
            probeGuidedTarget = guidedTarget;
            probe.Write(DeepProbe.Stream.Ui, "guided_target", frame, tick, w => w.WriteString("label", guidedTarget));
        }
        var ship = campaign.Flagship;
        var flight = (ship.Docked, ship.Sector.Value, ActiveTool.ToString());
        if (flight != probeFlight)
        {
            var before = probeFlight;
            probeFlight = flight;
            probe.Write(DeepProbe.Stream.Events, "flight_state", frame, tick, w =>
            {
                w.WriteBoolean("docked", ship.Docked);
                w.WriteNumber("sector", ship.Sector.Value);
                w.WriteString("sector_name", campaign.Spec(ship.Sector).Name);
                w.WriteNumber("tool", ActiveTool);
                w.WriteString("tool_name", ToolName(ActiveTool));
                if (before is { } b)
                {
                    w.WriteBoolean("docked_changed", b.Docked != ship.Docked);
                    w.WriteBoolean("sector_changed", b.Sector != ship.Sector.Value);
                    w.WriteBoolean("tool_changed", b.Tool != flight.Item3);
                }
            });
        }
        ProbeHoldAndCredits(frame, tick);
        var toastShown = toastSeconds > 0;
        if (toastShown != probeToastShown)
        {
            probeToastShown = toastShown;
            probe.Write(DeepProbe.Stream.Ui, toastShown ? "toast_shown" : "toast_hidden", frame, tick, w => w.WriteString("message", toast));
        }
        var now = probe.Now();
        if (now - probeStateAt >= 1_000_000)
        {
            probeStateAt = now;
            WriteStateSnapshot("periodic");
        }
        // A UTC anchor every 10 s maps the monotonic clock to wall time and shows when the Mac slept (gap in t vs utc).
        if (now - probeAnchorAt >= 10_000_000)
        {
            probeAnchorAt = now;
            probe.Anchor(frame, tick, "periodic");
        }
        var updateMs = Stopwatch.GetElapsedTime(updateBegan).TotalMilliseconds;
        probeUpdateMsSum += updateMs;
        probeUpdateMsMax = Math.Max(probeUpdateMsMax, updateMs);
        probeFrameMs.Add(elapsed * 1000);
        probeHookTicks += Stopwatch.GetTimestamp() - began;
        if (now - probeTimingAt >= 1_000_000) WriteTiming(now);
    }

    private void WriteTiming(long now)
    {
        if (deepProbe is not { } probe) return;
        var span = (now - probeTimingAt) / 1e6;
        probeTimingAt = now;
        probeFrameMs.Sort();
        var count = probeFrameMs.Count;
        double Percentile(double q) => count == 0 ? 0 : probeFrameMs[Math.Min(count - 1, (int)Math.Ceiling(q * count) - 1)];
        var gc = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var discarded = flightClock.DiscardedSeconds;
        var discardedDelta = discarded >= probeDiscarded ? discarded - probeDiscarded : discarded;
        probeDiscarded = discarded;
        var probeMs = probeHookTicks * 1000.0 / Stopwatch.Frequency;
        probe.Write(DeepProbe.Stream.Timing, "timing", deepFrame, ProbeTick, w =>
        {
            w.WriteNumber("window_s", Math.Round(span, 3));
            w.WriteNumber("updates", count);
            w.WriteNumber("draws", probeDraws);
            w.WriteNumber("fps", Math.Round(count / Math.Max(span, 1e-6), 2));
            w.WriteNumber("frame_ms_mean", Math.Round(count == 0 ? 0 : probeFrameMs.Average(), 3));
            w.WriteNumber("frame_ms_p50", Math.Round(Percentile(.5), 3));
            w.WriteNumber("frame_ms_p95", Math.Round(Percentile(.95), 3));
            w.WriteNumber("frame_ms_p99", Math.Round(Percentile(.99), 3));
            w.WriteNumber("frame_ms_max", Math.Round(count == 0 ? 0 : probeFrameMs[^1], 3));
            w.WriteNumber("update_ms_mean", Math.Round(count == 0 ? 0 : probeUpdateMsSum / count, 3));
            w.WriteNumber("update_ms_max", Math.Round(probeUpdateMsMax, 3));
            w.WriteNumber("draw_ms_mean", Math.Round(probeDraws == 0 ? 0 : probeDrawMsSum / probeDraws, 3));
            w.WriteNumber("draw_ms_max", Math.Round(probeDrawMsMax, 3));
            w.WriteNumber("sim_steps", probeSimSteps);
            w.WriteNumber("sim_discarded_ms", Math.Round(discardedDelta * 1000, 3));
            w.WriteNumber("gc_gen0", gc[0] - probeGc[0]);
            w.WriteNumber("gc_gen1", gc[1] - probeGc[1]);
            w.WriteNumber("gc_gen2", gc[2] - probeGc[2]);
            w.WriteNumber("alloc_kb_game_thread", (allocated - probeAllocated) / 1024);
            w.WriteNumber("probe_hooks_ms", Math.Round(probeMs, 3));
            w.WriteNumber("screen_frames_dropped_total", probe.FramesDropped);
        });
        probeGc = gc;
        probeAllocated = allocated;
        probeFrameMs.Clear();
        probeUpdateMsSum = probeUpdateMsMax = probeDrawMsSum = probeDrawMsMax = 0;
        probeDraws = probeSimSteps = 0;
        probeHookTicks = 0;
    }

    private void WriteStateSnapshot(string reason)
    {
        if (deepProbe is not { } probe) return;
        var ship = campaign.Flagship;
        var progress = campaign.State.Progress;
        var lesson = settings.GuidedCampaign ? CurrentLesson() : -1;
        probe.Write(DeepProbe.Stream.State, "state", deepFrame, ProbeTick, w =>
        {
            w.WriteString("reason", reason);
            w.WriteString("deck", deck.ToString());
            w.WriteNumber("credits", campaign.Credits);
            w.WriteStartObject("flagship");
            w.WriteNumber("id", ship.Id.Value);
            w.WriteString("name", ship.Name);
            w.WriteString("hull", ship.Hull.ToString());
            w.WriteNumber("sector", ship.Sector.Value);
            w.WriteString("sector_name", campaign.Spec(ship.Sector).Name);
            w.WriteNumber("x", Math.Round(ship.Position.X, 1));
            w.WriteNumber("y", Math.Round(ship.Position.Y, 1));
            w.WriteNumber("vx", Math.Round(ship.Velocity.X, 2));
            w.WriteNumber("vy", Math.Round(ship.Velocity.Y, 2));
            w.WriteNumber("heading", Math.Round(ship.Heading, 3));
            w.WriteBoolean("docked", ship.Docked);
            w.WriteNumber("hit_points", Math.Round(ship.HitPoints, 1));
            w.WriteNumber("shield", Math.Round(ship.Shield, 1));
            w.WriteNumber("heat", Math.Round(ship.Heat, 2));
            w.WriteNumber("fuel", ship.Fuel);
            w.WriteNumber("crew", ship.Crew);
            w.WriteNumber("required_crew", ship.RequiredCrew);
            w.WriteNumber("tool", ActiveTool);
            w.WriteBoolean("tools_stowed", ship.ToolsStowed);
            w.WriteStartObject("cargo");
            foreach (var material in Enum.GetValues<Material>())
                if (ship.Cargo[material] is var tons and not 0) w.WriteNumber(material.ToString(), tons);
            w.WriteEndObject();
            w.WriteEndObject();
            var fleet = campaign.State.Ships.Where(s => s.Alive && s.Banner == Banner.Freehold).ToArray();
            w.WriteNumber("fleet_ships", fleet.Length);
            w.WriteNumber("fleet_crewed", fleet.Count(s => s.Crew >= s.RequiredCrew));
            w.WriteStartArray("nearby_ships");
            foreach (var other in campaign.State.Ships
                .Where(s => s.Alive && s.Id != ship.Id && s.Sector == ship.Sector)
                .OrderBy(s => System.Numerics.Vector2.DistanceSquared(s.Position, ship.Position)).Take(6))
            {
                w.WriteStartObject();
                w.WriteNumber("id", other.Id.Value);
                w.WriteString("banner", other.Banner.ToString());
                w.WriteString("hull", other.Hull.ToString());
                w.WriteString("duty", other.Order.Duty.ToString());
                w.WriteString("relation", campaign.Between(Banner.Freehold, other.Banner).ToString());
                w.WriteNumber("distance", Math.Round(System.Numerics.Vector2.Distance(other.Position, ship.Position), 1));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartObject("relations");
            foreach (var banner in Enum.GetValues<Banner>())
                if (banner != Banner.Freehold) w.WriteString(banner.ToString(), campaign.Between(Banner.Freehold, banner).ToString());
            w.WriteEndObject();
            w.WriteNumber("lesson", lesson);
            w.WriteString("lesson_title", lesson >= 0 && lesson < Lessons.Length ? Lessons[lesson] : null);
            w.WriteString("mission_step", lesson >= 0 ? MissionStep(lesson) : null);
            w.WriteNumber("claims_linked", ribbonClaims);
            w.WriteStartObject("progress");
            foreach (var counter in ProgressCounters)
            {
                switch (counter.GetValue(progress))
                {
                    case int value: w.WriteNumber(counter.Name, value); break;
                    case long value: w.WriteNumber(counter.Name, value); break;
                    case bool value: w.WriteBoolean(counter.Name, value); break;
                    case SectorMask mask: w.WriteNumber(counter.Name + "Count", mask.Count); break;
                }
            }
            w.WriteEndObject();
        });
    }

    // Start of Draw: read back last frame's downscaled copy (the GPU has finished it by now) and reset the
    // per-frame collectors that drawing code fills.
    private void ProbeBeginDraw()
    {
        if (deepProbe is not { } probe) return;
        probeWaypointsNow.Clear();
        probeStripNow = null;
        if (probePendingFrame is not { } pending || probeSmall is null) return;
        probePendingFrame = null;
        var began = Stopwatch.GetTimestamp();
        var pixels = probe.RentFrameBuffer(probeSmall.Width * probeSmall.Height * 4);
        probeSmall.GetData(pixels, 0, probeSmall.Width * probeSmall.Height * 4);
        var readback = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        probe.SubmitFrame(pending.T, pending.Frame, pending.ProbeTick, probeSmall.Width, probeSmall.Height, pending.SourceWidth,
            pending.SourceHeight, pending.Deck, readback, pixels);
        probeHookTicks += Stopwatch.GetTimestamp() - began;
    }

    // After the scene is composed and before it is presented to the window: copy what the player sees.
    private void ProbeCaptureFrame()
    {
        if (deepProbe is not { } probe || probeBatch is null) return;
        var now = probe.Now();
        if (probePendingFrame is not null || !probe.FrameDue(now)) return;
        var began = Stopwatch.GetTimestamp();
        var size = GraphicsDevice.PresentationParameters;
        if (probeFull is null || probeFull.Width != size.BackBufferWidth || probeFull.Height != size.BackBufferHeight)
        {
            probeFull?.Dispose();
            probeSmall?.Dispose();
            probeFull = new RenderTarget2D(GraphicsDevice, size.BackBufferWidth, size.BackBufferHeight, true, SurfaceFormat.Color, DepthFormat.None);
            var width = Math.Min(DeepProbe.ScreenWidth, size.BackBufferWidth);
            var height = Math.Max(1, (int)Math.Round(width * (double)size.BackBufferHeight / size.BackBufferWidth));
            probeSmall = new RenderTarget2D(GraphicsDevice, width, height, false, SurfaceFormat.Color, DepthFormat.None);
        }
        RenderPresentationTo(probeFull);
        GraphicsDevice.SetRenderTarget(probeSmall);
        probeBatch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp);
        probeBatch.Draw(probeFull, new Rectangle(0, 0, probeSmall!.Width, probeSmall.Height), Color.White);
        probeBatch.End();
        GraphicsDevice.SetRenderTarget(null);
        probePendingFrame = (now, deepFrame, ProbeTick, deck.ToString(), size.BackBufferWidth, size.BackBufferHeight);
        probeHookTicks += Stopwatch.GetTimestamp() - began;
    }

    private void ProbeEndDraw(long drawBegan)
    {
        if (deepProbe is not { } probe) return;
        var began = Stopwatch.GetTimestamp();
        probeDraws++;
        var drawMs = Stopwatch.GetElapsedTime(drawBegan).TotalMilliseconds;
        probeDrawMsSum += drawMs;
        probeDrawMsMax = Math.Max(probeDrawMsMax, drawMs);
        if (probeStripNow != probeStrip)
        {
            var parts = probeStripNow?.Split('\u001f');
            probeStrip = probeStripNow;
            probe.Write(DeepProbe.Stream.Ui, parts is null ? "mission_strip_hidden" : "mission_strip", deepFrame, ProbeTick, w =>
            {
                if (parts is null) return;
                w.WriteString("title", parts[0]);
                w.WriteString("step", parts[1]);
                w.WriteString("hint", parts[2]);
            });
        }
        var waypoints = string.Join("\n", probeWaypointsNow.Where(p => p.Marked).Select(p => p.Label).Distinct().Order(StringComparer.Ordinal));
        if (waypoints != probeWaypoints)
        {
            probeWaypoints = waypoints;
            var ship = campaign.Flagship.Position;
            probe.Write(DeepProbe.Stream.Ui, "waypoints", deepFrame, ProbeTick, w =>
            {
                w.WriteStartArray("markers");
                foreach (var point in probeWaypointsNow.Where(p => p.Marked))
                {
                    w.WriteStartObject();
                    w.WriteString("label", point.Label);
                    w.WriteNumber("x", Math.Round(point.X, 1));
                    w.WriteNumber("y", Math.Round(point.Y, 1));
                    w.WriteNumber("distance", Math.Round(System.Numerics.Vector2.Distance(new(point.X, point.Y), ship), 1));
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            });
        }
        // The set of visible controls (buttons and prompts), at most four times a second.
        var now = probe.Now();
        if (now - probeControlsAt >= 250_000)
        {
            probeControlsAt = now;
            var controls = string.Join("\n", hotspots.Select(h => h.Enabled ? h.Label : "~" + h.Label));
            if (controls != probeControls)
            {
                probeControls = controls;
                probe.Write(DeepProbe.Stream.Ui, "controls", deepFrame, ProbeTick, w =>
                {
                    w.WriteString("deck", deck.ToString());
                    w.WriteStartArray("enabled");
                    foreach (var h in hotspots.Where(h => h.Enabled)) w.WriteStringValue(h.Label);
                    w.WriteEndArray();
                    w.WriteStartArray("disabled");
                    foreach (var h in hotspots.Where(h => !h.Enabled)) w.WriteStringValue(h.Label);
                    w.WriteEndArray();
                });
            }
        }
        probeHookTicks += Stopwatch.GetTimestamp() - began;
    }

    private void DisposeDeepProbeTargets()
    {
        probeFull?.Dispose();
        probeSmall?.Dispose();
        probeBatch?.Dispose();
        foreach (var registration in probeSignals) registration.Dispose();
        probeSignals.Clear();
    }
}

// Groups commands for later inspection. A command missing here is still logged with its full detail as "other".
// Categories are a filter for the analyst; the exact command type is always logged as "command".
// Names added after the first hand-written map came from a jev_classify pass over every Command type
// (typesafe/jev-1.16); only answers Jev returned as auto were added. Unlisted commands log as "other".
internal static class ProbeCommandCategories
{
    public static string Of(Command command) => Categories.GetValueOrDefault(command.GetType().Name, "other");

    private static readonly Dictionary<string, string> Categories = Build(new()
    {
        ["navigation"] = ["SetFlagshipTow", "Jump", "DropBookmark", "RemoveBookmark", "SetFocusTarget", "ChooseSite"],
        ["docking"] = ["Dock"],
        ["mining"] = ["AbandonSite", "EstablishIceOutpost", "MarkSeam", "LaunchScanProbe", "LaunchCutter", "WorkDeposit", "WorkSite", "CollectDrillStock", "InstallMoonDrill",
            "SetDrillSurfaceMode", "PressOre", "ReclaimIce", "ToggleStowedTools", "ToggleTowAnchor", "SetDirectionalScan", "SetSensorFocus",
            "ToggleOverheat", "VerifySite", "SurveyBeaconSite"],
        ["trade"] = ["RecoverInsuredProperty", "Exchange", "TradeHold", "PlaceLimitOrder", "CancelLimitOrder", "SignFreight", "DeliverFreight", "LoadFreight",
            "CancelFreight", "Store", "Withdraw", "SellReport", "SellRecoveredSample", "TollRefine", "DeliverFuel", "BindInsurance",
            "AcceptOpportunity", "CancelOpportunity", "ClaimContract", "CharterBondedPassage"],
        ["services"] = ["CancelTechnology", "CatalogDesign", "DeleteDesign", "DevelopBlueprint", "RecruitSettlementWorkers", "RefitSiteLab", "RelocateLabWork", "ResearchBlueprint", "SetPowerPriority", "StartTechnology", "StartTechnologyWithEvidence", "TrainSettlementWorker", "Repair", "Equip", "Upgrade", "SwapParts", "UndoRefit", "BuyRepairPaste", "ApplyRepairPaste", "Recruit", "RecruitOfficer",
            "Commission", "OrderCommission", "CancelCommission", "QueueHull", "CancelHull", "Construct", "RenameShip", "PaintYard", "SupplyYard",
            "InstallDesign", "BuildDesign", "ServicePlant", "RoutePower", "ApplyFitDoctrine", "SaveFitDoctrine"],
        ["diplomacy"] = ["CounterCrisisSector", "IssueDirective", "RespondToCrisis", "SetCrisisApproach", "SignTreaty", "SetRelation", "Ceasefire", "PayRestitution", "OfferVassalage", "SendGoodwillMission", "ConfigureDelegation",
            "EnforceStatusQuo", "PledgeCorridor", "SetBorderAim", "SettleBorderAim", "WithdrawBorderAim", "RespondRivalSiteClaim",
            "WithdrawRivalSiteClaim", "FileClaimWarrant", "WithdrawClaimWarrant", "CancelAgreement"],
        ["fleet"] = ["CloneSquadron", "HuntRaiderFleet", "OrderWing", "ReassignLegacyOfficer", "RespecDoctrines", "Assign", "FleetOrderCommand", "FormWing", "CreateSquadron", "AssignToSquadron", "AssignSquadronLead", "ReinforceSquadron",
            "SwitchFlagship", "LaunchTender", "EstablishTenderGroup", "RecallTenderGroup", "OrderTenderDelivery", "SetShipDoctrine",
            "AssignOfficer", "TakePosting", "EndPosting", "ResumeDuty", "DispatchScout", "BoardShip"],
        ["charter"] = ["ActivateRelicTriumph", "AdvanceMegastructure", "CancelRelicLab", "RelocateArtifact", "ResolveAnomaly", "ResolveDistressSite", "SetCrest", "StartRelicLab", "ChooseCharterReward", "FileCharter", "FileRatification", "SelectRatificationPath", "ChooseCouncilLicense",
            "AcknowledgeRecovery", "AcknowledgeEnding", "SelectAmbition", "ClaimBranchPrivilege", "DeclineBranchPrivilege"]
    });

    private static Dictionary<string, string> Build(Dictionary<string, string[]> groups) =>
        groups.SelectMany(group => group.Value.Select(name => (name, group.Key))).ToDictionary(p => p.name, p => p.Key);
}
