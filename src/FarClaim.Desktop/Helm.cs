using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum Reference { None, Berth, Gate, Seam, Cloud, Wing, Cargo, Bookmark }
    private Reference reference;
    private Maneuver maneuver;
    private Rock? helmRock;
    private Ship? leader;
    private Flotsam? pickup;
    private Numerics inboundDrift;
    private int recoverTicks;
    private readonly int[] holdRanges = [150, 150, 220, 180, 180, 240, 180, 150, 220];
    private bool showHelm;
    private int HoldRange => holdRanges[(int)campaign.Flagship.Hull];
    private Rectangle HelmBounds => new(391, CommandAlertBottom + 6, 658, reference == Reference.None ? 111 : 93);

    private void ReleaseHelm()
    {
        reference = Reference.None;
        maneuver = Maneuver.Manual;
        helmRock = null;
        leader = null;
        pickup = null;
        recoverTicks = 0;
        showHelm = false;
    }

    private FlightFix? ResolveFix()
    {
        var sector = campaign.Local;
        var ship = campaign.Flagship;
        return reference switch
        {
            Reference.Bookmark when chartFix is { } mark && mark.Sector == ship.Sector &&
                campaign.State.Bookmarks?.Contains(mark) == true => new(mark.Position, default, 20),
            Reference.Berth when campaign.Accessible(ship.Banner, ship.Sector) => new(default, default, 95),
            Reference.Gate when LockedGate(ship) is { } gate => new(gate, default, 70),
            Reference.Seam when helmRock != null && sector.Rocks.Contains(helmRock) =>
                new(helmRock.Shape.AimPoint(helmRock.Position, ship.Position), helmRock.Body?.Velocity ?? default, helmRock.Bounds + 64),
            Reference.Cloud when helmRock != null && sector.Rocks.Contains(helmRock) => campaign.CloudFix(helmRock),
            Reference.Wing when leader is { Alive: true, TransitSeconds: 0 } && leader.Sector == ship.Sector =>
                new(leader.Position, leader.Velocity, 110),
            Reference.Cargo when pickup != null && sector.Flotsam.Contains(pickup) => new(pickup.Position, pickup.Velocity),
            _ => null
        };
    }

    private void ToggleFlightComputer()
    {
        if (showHelm) ReleaseHelm();
        else showHelm = true;
    }

    private void SelectHelmReference(Reference next)
    {
        var ship = campaign.Flagship;
        if (ship.Docked) { ReleaseHelm(); return; }
        recoverTicks = 0;
        var cycle = reference == next;
        maneuver = Maneuver.Manual;
        reference = next;
        showHelm = true;
        var local = campaign.Local;
        switch (next)
        {
            case Reference.Gate:
                if (LockedGate(ship) == null) ChooseNearestGate();
                break;
            case Reference.Seam:
            case Reference.Cloud:
                var candidates = local.Rocks.Where(r => next == Reference.Seam || r.Scanned && r.Material == Material.Ice)
                    .OrderBy(r => Numerics.DistanceSquared(ship.Position, r.Position));
                helmRock = !cycle && next == Reference.Seam && campaign.AimedRock() is { } aimed
                    ? aimed : CycleFix(candidates, cycle ? helmRock : null);
                break;
            case Reference.Wing:
                leader = CycleFix(campaign.State.Ships.Where(s => s != ship && s.Alive && s.Banner == ship.Banner &&
                    s.Sector == ship.Sector && s.TransitSeconds == 0), cycle ? leader : null);
                break;
            case Reference.Cargo:
                pickup = CycleFix(local.Flotsam.OrderBy(f => Numerics.DistanceSquared(ship.Position, f.Position)),
                    cycle ? pickup : null);
                break;
        }
        if (ResolveFix() == null)
        {
            Toast(next == Reference.Cloud ? $"Survey ice with {(controllerActive ? FlightKey(Buttons.X) : Shortcut(Bind.Scan))} to track a cloud." : $"No local {next.ToString().ToLowerInvariant()} to track.", false);
            reference = Reference.None;
        }
    }

    private void SelectHelmManeuver(Maneuver next)
    {
        maneuver = next;
        if (next == Maneuver.Approach) inboundDrift = campaign.Flagship.Velocity;
    }

    private void ToggleHelmOrbit() =>
        maneuver = maneuver == Maneuver.Clockwise ? Maneuver.Counterclockwise : Maneuver.Clockwise;

    private void AdjustHelmRange(int step) =>
        holdRanges[(int)campaign.Flagship.Hull] = Math.Clamp(HoldRange + step * 25, 100, 450);

    private void ReadHelm(KeyboardState keys, FlightInput input)
    {
        bool Press(string action) => bindings.Get(action) is var key && key != Keys.None &&
            keys.IsKeyDown(key) && lastKeyboard.IsKeyUp(key);
        var ship = campaign.Flagship;
        if (ship.Docked) { ReleaseHelm(); return; }
        if (Press(Bind.Formation) || Press(Bind.Spacing))
        {
            var wing = campaign.State.Wing;
            var formation = Press(Bind.Formation) ? NextEnum(wing.Shape) : wing.Shape;
            if (Apply(new FormWing(formation, wing.Wide ^ Press(Bind.Spacing))).Ok) showHelm = true;
        }
        if (Press(Bind.HelpGuide)) ToggleFlightComputer();
        for (var i = 1; i <= Bind.HelmReferences.Length; i++)
        {
            if (!Press(Bind.HelmReferences[i - 1]) || CtrlHeld(keys)) continue;
            SelectHelmReference((Reference)i);
        }
        if (reference == Reference.None) return;
        var step = (Press(Bind.RangeOut) ? 1 : 0) - (Press(Bind.RangeIn) ? 1 : 0);
        if (step != 0) AdjustHelmRange(step);
        if (Press(Bind.MatchVelocity)) SelectHelmManeuver(Maneuver.Match);
        if (Press(Bind.Approach)) SelectHelmManeuver(Maneuver.Approach);
        if (Press(Bind.HoldStation)) SelectHelmManeuver(Maneuver.Hold);
        if (Press(Bind.Orbit)) ToggleHelmOrbit();
        if (input.ManualOverride) maneuver = Maneuver.Manual;
    }

    private static T? CycleFix<T>(IEnumerable<T> source, T? current) where T : class
    {
        T? first = null;
        var take = current == null;
        foreach (var item in source)
        {
            if (take) return item;
            first ??= item;
            take = item == current;
        }
        return first;
    }

    private FlightInput HelmInput(FlightInput input)
    {
        var ship = campaign.Flagship;
        if (reference == Reference.Cargo && maneuver == Maneuver.Approach && pickup is { Units: 0 })
        {
            ReleaseHelm();
            showHelm = true;
            recoverTicks = 4 * Campaign.TicksPerSecond;
        }
        if (recoverTicks > 0)
        {
            var restored = Numerics.DistanceSquared(ship.Velocity, inboundDrift) < 1;
            if (input.ManualOverride || restored || --recoverTicks == 0 || campaign.PredictDrift().Contact != null)
            {
                ReleaseHelm();
                if (!input.ManualOverride) Toast(restored ? "Cargo aboard · drift restored" : "Cargo aboard · manual helm", restored);
                return input;
            }
            return campaign.Guide(input, new(ship.Position, inboundDrift), Maneuver.Match, 0);
        }
        if (reference == Reference.None) return input;
        if (ResolveFix() is { } fix) return campaign.Guide(input, fix, maneuver, HoldRange);
        ReleaseHelm();
        Toast("Reference lost · manual helm", false);
        return input;
    }

    private void DrawStream(Slipstream stream)
    {
        var scanned = campaign.Flagship.ScanCooldown > 0;
        for (var x = -Slipstream.End; x < Slipstream.End; x += 50)
        {
            var a = new Vector2(x, stream.Center(x));
            var b = new Vector2(x + 50, stream.Center(x + 50));
            var tint = stream.Turbulence(x) > 0 ? Ink.Red : Cyan;
            var spread = Vector2.UnitY * Slipstream.HalfWidth;
            draw.Line(a, b, Ink.Alpha(tint, 24), 36);
            draw.Line(a - spread, b - spread, Ink.Alpha(tint, scanned ? 157 : 65), 1.7f);
            draw.Line(a + spread, b + spread, Ink.Alpha(tint, scanned ? 157 : 65), 1.7f);
            if (x % 150 != 0) continue;
            var axis = X(stream.Flow(x));
            var side = new Vector2(-axis.Y, axis.X);
            var tip = a + axis * 10;
            draw.Line(a - axis * 10 + side * 10, tip, tint, 2);
            draw.Line(a - axis * 10 - side * 10, tip, tint, 2);
            if (stream.Turbulence(x) <= 0) continue;
            draw.Dash(a - spread, a + spread, Ink.Alpha(tint, 123), 19, 2);
        }
    }

    private Rectangle WingStrip => new(452, FlightSafe.Bottom - 42, 593, 31);

    private void DrawStreamReport(Ship ship)
    {
        if (campaign.Current is not { } stream || ship.Docked) return;
        var fresh = ship.ScanCooldown > 0;
        var strength = stream.Strength(ship.Position);
        if (!fresh && strength == 0 && !showHelm) return;
        var tint = stream.Surge ? Ink.Red : Cyan;
        var direction = stream.North ? "EAST" : "WEST";
        var phase = stream.Surge ? "HOT" : "OPEN";
        var scan = controllerActive ? FlightKey(Buttons.X) : Shortcut(Bind.Scan);
        var detail = fresh ? $"CENTER {phase} · {stream.Seconds:0.0} S" : $"{scan} CHECK CENTER";
        var box = new Rectangle(48, FlightSafe.Bottom - 42, 384, 31);
        if (!Reserve(box, 4)) return;
        Fill(box, Instrument);
        DrawTrimmed($"STREAM {direction} {strength,4:0%} · {detail}", box.Left + 12, box.Top + 7, box.Width - 22, 14, stream.Surge ? tint : Ink.Text);
    }

    private void DrawDriftWarning(Ship ship)
    {
        if (ship.Docked || ship.Velocity.LengthSquared() < 8 * 8) return;
        var track = campaign.PredictDrift();
        var danger = track.Contact != null;
        if (!danger && !showHelm && ship.TravelTicks == 0 && !ship.DriveOutput.Boosting && !settings.FieldLegibility) return;
        var brake = controllerActive ? FlightKey(Buttons.LeftShoulder) : Shortcut(Bind.Brake);
        var text = danger
            ? $"ROCK {track.Distance:0} U   {track.ImpactIn:0.0} S   " + (track.Distance <= track.BrakeDistance ? "DIVERT" : brake + " BRAKE")
            : $"{brake} STOP {track.BrakeDistance:0} U    REVERSE ~{track.ReverseDistance:0} U";
        var tint = danger ? track.ImpactIn <= 1 ? Ink.Red : Ink.Amber : Cyan;
        var y = (showHelm ? HelmBounds.Bottom : CommandAlertBottom) + 12;
        var width = Math.Clamp((int)MathF.Ceiling(draw.Body.Measure(text, 14)) + 24, 362, 550);
        var box = new Rectangle((Width - width) / 2, y, width, 31);
        if (FlightSafe.Contains(box))
        {
            Protect(box, 6);
            Fill(box, Instrument);
            Frame(box, Ink.Alpha(tint, settings.FieldLegibility ? 244 : 123), settings.FieldLegibility ? 2 : 1);
            draw.Center(text, new(box.Center.X, y + 7), 14, tint);
        }
        var axis = Vector2.Normalize(X(ship.Velocity));
        var side = new Vector2(-axis.Y, axis.X);
        var stop = Project(ship.Position) + axis * (track.BrakeDistance * FlightZoom);
        if (track.BrakeDistance * FlightZoom > 35 && FlightSafe.Contains(Around(stop, 10)))
            draw.Line(stop - side * 8, stop + side * 8, tint, 2);
        if (!danger) return;
        var hit = Project(ship.Position) + axis * (track.Distance * FlightZoom);
        if (FlightSafe.Contains(Around(hit, 10))) draw.Circle(hit, 8, tint, 2, 16);
    }

    private void DrawHelm()
    {
        if (!showHelm) return;
        var box = HelmBounds;
        Fill(box, Instrument);
        var left = box.Left + 18;
        var y = box.Top + 12;
        var status = campaign.WingReadiness();
        if (status.Total > 0)
        {
            var wing = campaign.State.Wing;
            var strip = WingStrip;
            Fill(strip, Instrument);
            var jumpKey = Shortcut(Bind.Jump);
            var detail = controllerActive
                ? $"[ {wing.Shape}   ] {wing.Spacing} u   {status.Ready}/{status.Total} ready   {WingOrderLabel()} {WingOrderHint}   {FlightKey(Buttons.B)} jump"
                : $"[ {wing.Shape}   ] {wing.Spacing} u   {status.Ready}/{status.Total} ready   {WingOrderLabel()} {WingOrderHint}   SHIFT {jumpKey} all   CTRL {jumpKey} ready";
            DrawTrimmed(detail.ToUpperInvariant(), strip.Left + 12, strip.Top + 7, strip.Width - 24, 13, Ink.Amber);
        }
        if (recoverTicks > 0)
        {
            draw.Head("Recovering drift", left, y, 30, Cyan);
            draw.Text($"Cargo aboard · returning to {inboundDrift.Length():0} u/s", left, y + 40, 15, Ink.Text);
            var release = controllerActive ? $"Hold {FlightKey(Buttons.Y)}: Flight tools release" : $"{Shortcut(Bind.HelpGuide)} release";
            draw.Text($"Steer to cancel    {release}", left, y + 68, 15, Ink.Amber);
            return;
        }
        if (ResolveFix() is not { } fix)
        {
            if (controllerActive)
            {
                draw.Text($"FLIGHT COMPUTER     HOLD {FlightKey(Buttons.Y)}: FLIGHT TOOLS", left, y, 14, Cyan);
                DrawTrimmed("Track berth, gate, seam, ice, ship or cargo; match, approach, hold, orbit and range.",
                    left, y + 23, box.Width - 32, 14, Ink.Text);
                DrawTrimmed("Drift, dash, vent, power, launches and escorts use the same panel.",
                    left, y + 46, box.Width - 32, 14, Ink.Text);
                draw.Text($"{WingOrderHint} wing orders · {FlightKey(Buttons.B)} jump · {FlightKey(Buttons.DPadDown)} assist", left, y + 69, 14, Ink.Amber);
                return;
            }
            draw.Text($"FLIGHT COMPUTER     {Shortcut(Bind.TrackBerth)} BERTH   {Shortcut(Bind.TrackGate)} GATE   " +
                $"{Shortcut(Bind.TrackSeam)} SEAM   {Shortcut(Bind.TrackIce)} ICE   {Shortcut(Bind.TrackWing)} SHIP   {Shortcut(Bind.TrackCargo)} CARGO", left, y, 14, Cyan);
            DrawTrimmed($"{Shortcut(Bind.Reverse)} reverse · {Shortcut(Bind.StrafeLeft)} / {Shortcut(Bind.StrafeRight)} slide · {Shortcut(Bind.FlightAssist)} assist · {Shortcut(Bind.Retro)} stop",
                left, y + 23, box.Width - 32, 14, Ink.Text);
            DrawTrimmed($"{Shortcut(Bind.Boost)} shield boost · {Shortcut(Bind.Travel)} travel · {Shortcut(Bind.Brake)} brake · {Shortcut(Bind.Drift)} drift · {Shortcut(Bind.Dash)} dash · {Shortcut(Bind.Vent)} vent",
                left, y + 46, box.Width - 32, 14, Ink.Text);
            draw.Text($"Select a reference · repeat to cycle · {Shortcut(Bind.HelpGuide)} closes", left, y + 69, 14, Ink.Amber);
            return;
        }
        var motion = campaign.MotionAt(fix, HoldRange);
        var name = reference switch
        {
            Reference.Bookmark => chartFix!.Label,
            Reference.Wing => leader!.Name,
            Reference.Gate => campaign.Spec(selectedJump).Name,
            Reference.Seam or Reference.Cloud => $"{reference} {helmRock!.Id.Value}",
            Reference.Cargo => $"{pickup!.Units} t {pickup.Material}",
            _ => "Berth"
        };
        var mode = maneuver switch
        {
            Maneuver.Clockwise => "Orbit CW",
            Maneuver.Counterclockwise => "Orbit CCW",
            _ => maneuver.ToString()
        };
        draw.Text(Trim(name.ToUpperInvariant(), 178, 15), left, y, 15, Cyan);
        draw.Text($"{mode.ToUpperInvariant()}    {motion.Distance:0} U    CLOSE {motion.Closing:+0;-0;0}    SLIP {motion.Slip:+0;-0;0}", left + 190, y, 15, Ink.Text);
        var helmControls = controllerActive
            ? $"Hold {FlightKey(Buttons.Y)}: Flight tools · match, approach, hold, orbit, range {HoldRange} u, release"
            : $"{Shortcut(Bind.MatchVelocity)} Match   {Shortcut(Bind.Approach)} Approach   {Shortcut(Bind.HoldStation)} Hold   " +
                $"{Shortcut(Bind.Orbit)} Orbit / reverse   {Shortcut(Bind.RangeIn)} / {Shortcut(Bind.RangeOut)} range {HoldRange} u";
        DrawTrimmed(helmControls, left, y + 24, box.Width - 32, 14, Ink.Text);
        var range = Math.Max(HoldRange, fix.Clearance);
        var hint = reference == Reference.Cargo && maneuver == Maneuver.Approach
            ? "Recover drift after pickup" : $"Turn limit {motion.TurnSpeed:0} u/s at {range:0} u";
        var releaseHint = controllerActive ? $"Hold {FlightKey(Buttons.Y)}: Flight tools release" : $"{Shortcut(Bind.HelpGuide)} release";
        DrawTrimmed($"{hint} · steer to cancel · {releaseHint}", left, y + 48, box.Width - 32, 14, Ink.Amber);
        var at = Project(fix.Position);
        var pin = Vector2.Clamp(at, new(FlightSafe.Left + 12, FlightSafe.Top + 12), new(FlightSafe.Right - 12, FlightSafe.Bottom - 12));
        if (!box.Contains(pin.ToPoint()) && !pilotHit.Contains(pin.ToPoint()))
            draw.Circle(pin, 10, Cyan, 2, 16);
        if (maneuver is Maneuver.Hold or Maneuver.Clockwise or Maneuver.Counterclockwise)
        {
            var radius = Math.Max(HoldRange, fix.Clearance) * FlightZoom;
            if (FlightSafe.Contains(Around(at, radius)) && at.Y - radius > box.Bottom)
                for (var i = 0; i < 24; i++)
                    draw.Arc(at, radius, i * MathF.Tau / 24, .13f, Ink.Alpha(Cyan, 158), 1.5f, 4);
        }
    }
}
