using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly string[] ColorblindPresetNames =
        ["DEFAULT PALETTE", "DEUTERANOPIA", "PROTANOPIA", "TRITANOPIA"];
    private static readonly string[] DisplayModeNames = ["WINDOWED", "BORDERLESS", "FULLSCREEN"];

    private Texture2D BlueprintHangarArt => art.BlueprintHangar;
    private Texture2D BlueprintMiningArt => art.BlueprintMining;
    private Texture2D BlueprintWakeArt => art.BlueprintWake;
    private Texture2D HomeStationArt => art.HomeStation;
    private Texture2D NebulaArt => art.Nebula;

    private void ApplyUiScale(int percent)
    {
        if (draw is not null) draw.UiScale = percent / 100f;
    }

    private void ApplyColorblind(int mode) => Ink.SetColorblindMode(mode);

    private void ApplyAudioLevels()
    {
        if (audio is null) return;
        audio.MasterLevel = Math.Clamp(settings.MasterLevel, 0f, 1f);
        audio.EffectsLevel = Math.Clamp(settings.EffectsLevel, 0f, 1f);
        audio.DriveLevel = Math.Clamp(settings.ThrustersLevel, 0f, 1f);
        audio.MusicLevel = Math.Clamp(settings.MusicLevel, 0f, 1f);
        audio.UiLevel = Math.Clamp(settings.UiLevel, 0f, 1f);
    }

    private void ApplyRuntimeSettings()
    {
        ApplyUiScale(settings.UiScalePercent);
        ApplyColorblind(settings.ColorblindMode);
        ApplyAudioLevels();
    }

    private void SaveSettingsQuietly()
    {
        if (probeDirectory is not null) return;
        settings.Save(GameSettings.SettingsPath);
    }

    private void SaveBindingsQuietly()
    {
        if (probeDirectory is not null) return;
        bindings.Save(GameSettings.BindingsPath);
    }

    private void SaveGameSettings()
    {
        if (probeDirectory is not null) return;
        settings.Save(GameSettings.SettingsPath);
        bindings.Save(GameSettings.BindingsPath);
    }

    private void OpenSettings()
    {
        if (deck is Deck.Settings or Deck.Recovery) return;
        rebindingAction = null;
        bindingNotice = "";
        settingsReturnDeck = deck;
        Navigate(Deck.Settings);
    }

    private void CloseSettings()
    {
        rebindingAction = null;
        bindingNotice = "";
        var back = settingsReturnDeck is Deck.Settings or Deck.Recovery ? Deck.Cockpit : settingsReturnDeck;
        Navigate(back);
    }

    private void CycleDisplayMode()
    {
        settings.DisplayMode = (settings.DisplayMode + 1) % DisplayModeNames.Length;
        ApplyDisplayMode();
        SaveSettingsQuietly();
    }

    private void ApplyDisplayMode()
    {
        if (probeDirectory is not null) return;
        try
        {
            graphics.HardwareModeSwitch = settings.DisplayMode != 1;
            graphics.IsFullScreen = settings.DisplayMode != 0;
            if (settings.DisplayMode == 0)
            {
                graphics.PreferredBackBufferWidth = Width;
                graphics.PreferredBackBufferHeight = Height;
            }
            graphics.ApplyChanges();
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
        }
    }

    private void CycleUiScale()
    {
        settings.UiScalePercent = settings.UiScalePercent switch
        {
            100 => 115,
            115 => 130,
            _ => 100
        };
        ApplyUiScale(settings.UiScalePercent);
        SaveSettingsQuietly();
    }

    private void CycleColorblind()
    {
        settings.ColorblindMode = (settings.ColorblindMode + 1) % ColorblindPresetNames.Length;
        ApplyColorblind(settings.ColorblindMode);
        SaveSettingsQuietly();
    }

    private void ToggleOnboarding()
    {
        settings.OnboardingEnabled = !settings.OnboardingEnabled;
        if (!settings.OnboardingEnabled) charterPulseLeft = 0;
        SaveSettingsQuietly();
    }

    private void ToggleCursorSteering()
    {
        mouseSteering = !mouseSteering;
        settings.MouseSteering = mouseSteering;
        SaveSettingsQuietly();
    }

    private void ToggleReducedMotion()
    {
        reducedMotion = !reducedMotion;
        settings.ReducedMotion = reducedMotion;
        if (reducedMotion)
        {
            helmShake = Vector2.Zero;
            helmShakeVelocity = Vector2.Zero;
            hitStopLeft = 0;
            shockwaveLeft = 0;
        }
        SaveSettingsQuietly();
    }

    private void AdjustSettingSlider(string label, float delta)
    {
        switch (label)
        {
            case "MASTER": settings.MasterLevel = Math.Clamp(settings.MasterLevel + delta, 0, 1); break;
            case "EFFECTS": settings.EffectsLevel = Math.Clamp(settings.EffectsLevel + delta, 0, 1); break;
            case "THRUSTERS": settings.ThrustersLevel = Math.Clamp(settings.ThrustersLevel + delta, 0, 1); break;
            case "MUSIC": settings.MusicLevel = Math.Clamp(settings.MusicLevel + delta, 0, 1); break;
            case "UI / RADIO": settings.UiLevel = Math.Clamp(settings.UiLevel + delta, 0, 1); break;
            default: return;
        }
        ApplyAudioLevels();
        SaveSettingsQuietly();
    }

    private float SettingSliderLevel(string label) => label switch
    {
        "MASTER" => settings.MasterLevel,
        "EFFECTS" => settings.EffectsLevel,
        "THRUSTERS" => settings.ThrustersLevel,
        "MUSIC" => settings.MusicLevel,
        "UI / RADIO" => settings.UiLevel,
        _ => 0
    };

    private void SetSettingSliderLevel(string label, float value)
    {
        value = Math.Clamp(value, 0, 1);
        switch (label)
        {
            case "MASTER": settings.MasterLevel = value; break;
            case "EFFECTS": settings.EffectsLevel = value; break;
            case "THRUSTERS": settings.ThrustersLevel = value; break;
            case "MUSIC": settings.MusicLevel = value; break;
            case "UI / RADIO": settings.UiLevel = value; break;
            default: return;
        }
        ApplyAudioLevels();
        SaveSettingsQuietly();
    }

    private void HandleBindingCapture(KeyboardState keyboard)
    {
        if (rebindingAction is null) return;
        Keys? pressed = null;
        foreach (var pressedKey in keyboard.GetPressedKeys())
        {
            if (!lastKeyboard.IsKeyUp(pressedKey)) continue;
            pressed = pressedKey;
            break;
        }
        if (pressed is not { } key) return;
        if (key == Keys.Escape)
        {
            rebindingAction = null;
            bindingNotice = "REBIND CANCELLED";
            return;
        }
        var action = Array.Find(InputBindings.Actions, item => item.Id == rebindingAction);
        if (action is null)
        {
            rebindingAction = null;
            return;
        }
        var conflict = bindings.Conflict(action.Id, key);
        if (conflict is not null)
        {
            bindingNotice = $"CONFLICT · {InputBindings.KeyLabel(key)} IS ALREADY BOUND TO {conflict.ToUpperInvariant()}";
            return;
        }
        bindings.Set(action.Id, key);
        rebindingAction = null;
        bindingNotice = $"BOUND {action.Label.ToUpperInvariant()} TO {InputBindings.KeyLabel(key)}";
        SaveBindingsQuietly();
    }

    private void DrawSettings()
    {
        Heading("Settings", "Esc returns to the previous deck · F10 opens the Pilot Handbook.");
        Control(new(1180, 128, 224, 44), "BACK TO DECK [ESC]", CloseSettings,
            style: ControlStyle.Primary, glyph: Mark.Pilot);

        var top = 206;
        var leftBox = new Rectangle(38, top, 660, 300);
        var audioBox = new Rectangle(714, top, 688, 300);
        Surface(leftBox, Cyan);
        Surface(audioBox, Ink.Amber);
        DrawDisplayAndComfort(leftBox);
        DrawAudioMixer(audioBox);
        DrawBindingsTable(new Rectangle(38, top + 314, 1364, 354));
    }

    private void DrawDisplayAndComfort(Rectangle box)
    {
        var left = box.X + 22;
        var width = box.Width - 44;
        var half = (width - 12) / 2;
        Section("DISPLAY & COMFORT", left, box.Y + 16, Cyan, Mark.Menu);
        var row = box.Y + 52;
        Control(new(left, row, half, 34), "DISPLAY MODE", CycleDisplayMode,
            style: ControlStyle.Secondary,
            visible: $"DISPLAY · {DisplayModeNames[settings.DisplayMode]}");
        Control(new(left + half + 12, row, half, 34), "UI SCALE", CycleUiScale,
            visible: $"UI SCALE · {settings.UiScalePercent}%");
        row += 42;
        Control(new(left, row, half, 34), "COLORBLIND PALETTE", CycleColorblind,
            visible: $"PALETTE · {ColorblindPresetNames[settings.ColorblindMode]}");
        Control(new(left + half + 12, row, half, 34), "REDUCED MOTION", ToggleReducedMotion,
            selected: reducedMotion, style: ControlStyle.Toggle,
            visible: reducedMotion ? "REDUCED MOTION ON" : "REDUCED MOTION OFF");
        row += 42;
        Control(new(left, row, half, 34), "CURSOR STEERING", ToggleCursorSteering,
            selected: mouseSteering, style: ControlStyle.Toggle,
            visible: mouseSteering ? "CURSOR STEERING ON" : "CURSOR STEERING OFF");
        Control(new(left + half + 12, row, half, 34), "WAKE CHECK-OUT", ToggleOnboarding,
            selected: settings.OnboardingEnabled, style: ControlStyle.Toggle,
            visible: settings.OnboardingEnabled ? "WAKE CHECK-OUT ON" : "WAKE CHECK-OUT OFF");
        row += 44;
        Control(new(left, row, half, 34), "SAVE CAMPAIGN", () => Save(announce: true),
            style: ControlStyle.Primary, glyph: Mark.Check, shortcut: InputBindings.KeyLabel(bindings.Get(Bind.Save)),
            visible: "SAVE CAMPAIGN");
        Control(new(left + half + 12, row, half, 34), "LOAD CAMPAIGN", Restore,
            glyph: Mark.Relay, shortcut: InputBindings.KeyLabel(bindings.Get(Bind.Restore)),
            visible: "LOAD CAMPAIGN");
        var storage = saveProtection switch
        {
            SaveProtection.Unreadable => "F5 REPLACES THE UNREADABLE SAVE",
            SaveProtection.NewerVersion => "CAMPAIGN NEEDS A NEWER BUILD",
            _ => $"AUTO SAVE READY · NEXT IN {Math.Max(0, 90 - autosave):0} s"
        };
        DrawTrimmed(storage, left, box.Bottom - 30, width, 12, saveProtection == SaveProtection.None ? Ink.Dim : Ink.Red);
        DrawTrimmed("Mouse aim is active by default · hold Shift to aim when off.",
            left, box.Bottom - 15, width, 11, Ink.Faint);
    }

    private void DrawAudioMixer(Rectangle box)
    {
        var left = box.X + 22;
        var width = box.Width - 44;
        var half = (width - 15) / 2;
        Section("AUDIO MIXER", left, box.Y + 16, Ink.Amber, Mark.Radio);
        Control(new(left + width - 132, box.Y + 10, 132, 30), "SOUND", () => muted = !muted,
            selected: !muted, style: ControlStyle.Toggle, visible: muted ? "MUTED" : "SOUND ON");
        var row = box.Y + 58;
        DrawSettingSlider(new Rectangle(left, row, half, 42), "MASTER");
        DrawSettingSlider(new Rectangle(left + half + 15, row, half, 42), "EFFECTS");
        row += 54;
        DrawSettingSlider(new Rectangle(left, row, half, 42), "THRUSTERS");
        DrawSettingSlider(new Rectangle(left + half + 15, row, half, 42), "MUSIC");
        row += 54;
        DrawSettingSlider(new Rectangle(left, row, half, 42), "UI / RADIO");
        DrawTrimmed("Shift + Left/Right adjusts the focused slider.", left, box.Bottom - 36, width, 12, Ink.Dim);
        DrawTrimmed("Master · effects · thrusters (drive) · music · UI / radio.", left, box.Bottom - 22, width, 12, Ink.Faint);
    }

    private void DrawSettingSlider(Rectangle box, string label)
    {
        Control(box, label, () =>
        {
            if (pointerActivation)
                SetSettingSliderLevel(label, (cursor.X - box.X - 12) / (box.Width - 22));
            else
            {
                var level = SettingSliderLevel(label);
                SetSettingSliderLevel(label, level >= 1 ? .55f : level > 0 ? 0 : 1);
            }
        }, visible: "");
        draw.Text(label, box.X + 12, box.Y + 6, 13, Ink.Dim);
        draw.Right($"{SettingSliderLevel(label):P0}", box.Right - 12, box.Y + 6, 13, Cyan);
        Segments(box.X + 12, box.Y + 28, box.Width - 22, 6, SettingSliderLevel(label), Cyan, 20);
    }

    private void DrawBindingsTable(Rectangle box)
    {
        Surface(box, Ink.Amber);
        var left = box.X + 18;
        var width = box.Width - 36;
        Section("KEY BINDINGS", left, box.Y + 16, Ink.Amber, Mark.Drive);
        var instructions = "Click a row, then press the new key · Esc cancels · conflicting keys are rejected. Saved to LocalApplicationData/FarClaim/bindings.json.";
        DrawTrimmed(instructions, left + 156, box.Y + 18, width - 156, 12, Ink.Dim);
        DrawTrimmed(bindingNotice.Length > 0 ? bindingNotice : "Gamepad: left stick thrust/strafe · right stick aim · LT cut · RT fire · A berth · B jump · X scan.",
            left, box.Y + 42, width, 12, bindingNotice.StartsWith("CONFLICT", StringComparison.Ordinal) ? Ink.Red : Ink.Amber);
        const int columns = 4;
        const int rows = 10;
        var gap = 10;
        var columnWidth = (width - gap * (columns - 1)) / columns;
        var startY = box.Y + 64;
        const int rowHeight = 27;
        for (var i = 0; i < InputBindings.Actions.Length; i++)
        {
            var action = InputBindings.Actions[i];
            var column = i / rows;
            var row = i % rows;
            if (column >= columns) break;
            var id = action.Id;
            var rect = new Rectangle(left + column * (columnWidth + gap), startY + row * rowHeight, columnWidth, 23);
            Control(rect, $"REBIND {id}", () =>
                {
                    rebindingAction = id;
                    bindingNotice = $"PRESS A KEY FOR {action.Label.ToUpperInvariant()} · ESC CANCELS";
                }, style: ControlStyle.Secondary, selected: rebindingAction == id,
                shortcut: rebindingAction == id ? "..." : InputBindings.KeyLabel(bindings.Get(id)),
                visible: action.Label);
        }
    }
}
