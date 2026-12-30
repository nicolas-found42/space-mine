using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle TutorialAction = new(572, 128, 208, 44);
    private static readonly Rectangle[] SettingsActions =
        [new(788, 128, 167, 44), new(963, 128, 180, 44), new(1151, 128, 253, 44)];
    private static readonly string[] ColorblindPresetNames =
        ["DEFAULT PALETTE", "DEUTERANOPIA", "PROTANOPIA", "TRITANOPIA"];
    private static readonly string[] DisplayModeNames = ["WINDOWED", "BORDERLESS", "FULLSCREEN"];

    private int bindingPage;
    private bool confirmResetKeys;
    private bool showInputOptions;
    private const int BindingRows = 8;
    private enum SettingsPage { Comfort, Mixer, Keyboard }
    private SettingsPage settingsPage;
    private bool CompactWorkspace => Math.Min(Window.ClientBounds.Width, viewport.Width) <= 1280;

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
        audio.BedLevel = Math.Clamp(settings.BedLevel, 0f, 1f);
        audio.MusicLevel = Math.Clamp(settings.MusicLevel, 0f, 1f);
        audio.UiLevel = Math.Clamp(settings.UiLevel, 0f, 1f);
    }

    private void ApplyRuntimeSettings()
    {
        stickDeadZone = settings.StickDeadZonePercent / 100f;
        ApplyUiScale(settings.UiScalePercent);
        ApplyColorblind(settings.ColorblindMode);
        ApplyAudioLevels();
        if (settings.PhotosensitivityFilter)
        {
            settings.LowFlash = true;
            if (!settings.ReducedMotion)
            {
                settings.ReducedMotion = true;
                reducedMotion = true;
            }
        }
    }

    private void SaveSettingsQuietly()
    {
        if (probeDirectory is not null) return;
        settings.Save(GameSettings.SettingsPath);
    }

    private void SaveGameSettings()
    {
        if (probeDirectory is not null) return;
        settings.Save(GameSettings.SettingsPath);
        bindings.Save(GameSettings.BindingsPath);
    }

    private void OpenSettings()
    {
        if (deck is Deck.Settings or Deck.Recovery or Deck.Ending) return;
        rebindingAction = null;
        bindingNotice = "";
        confirmResetKeys = false;
        showControllerBindings = controllerActive;
        showInputOptions = false;
        pendingPadSwap = null;
        settingsPage = SettingsPage.Comfort;
        settingsReturnDeck = deck;
        Navigate(Deck.Settings);
    }

    private void CloseSettings()
    {
        saveHistory = null;
        rebindingAction = null;
        pendingPadSwap = null;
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
        if (!settings.OnboardingEnabled) { charterPulseLeft = 0; settings.GuidedCampaign = false; }
        SaveSettingsQuietly();
    }

    private void ToggleCursorSteering()
    {
        mouseSteering = !mouseSteering;
        settings.MouseSteering = mouseSteering;
        SaveSettingsQuietly();
    }

    private void CycleKeyboardScheme()
    {
        var scheme = settings.KeyboardScheme == ControlScheme.ClassicId ? ControlScheme.KeyboardMouse : ControlScheme.Classic;
        ApplyKeyboardScheme(scheme);
        bindingNotice = $"SCHEME · {scheme.Name.ToUpperInvariant()}";
        SaveGameSettings();
    }

    private void ApplyKeyboardScheme(ControlScheme scheme)
    {
        settings.KeyboardScheme = bindings.SchemeId = scheme.Id;
        bindings.Map = new(scheme.KeyMap);
        bindings.Normalize();
    }

    private void CyclePadPreset()
    {
        var preset = bindings.SwapFlightSticks ? PadPresetInfo.Standard : PadPresetInfo.Swapped;
        ApplyPadPreset(preset);
        bindingNotice = $"PAD PRESET · {preset.Name.ToUpperInvariant()}";
        SaveGameSettings();
    }

    private void ApplyPadPreset(PadPresetInfo preset)
    {
        settings.PadPreset = bindings.PadPresetId = preset.Id;
        bindings.SwapFlightSticks = preset.SwapSticks;
    }

    private void CycleGlyphFamily()
    {
        settings.GlyphFamily = settings.GlyphFamily switch
        {
            "auto" => "playstation", "playstation" => "xbox", "xbox" => "nintendo", _ => "auto"
        };
        bindingNotice = $"GLYPHS · {settings.GlyphFamily.ToUpperInvariant()}";
        SaveSettingsQuietly();
    }

    private void ForkSchemeToCustom() =>
        settings.KeyboardScheme = bindings.SchemeId = ControlScheme.CustomId;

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

    private void TogglePhotosensitivity()
    {
        settings.PhotosensitivityFilter = !settings.PhotosensitivityFilter;
        if (settings.PhotosensitivityFilter)
        {
            settings.LowFlash = true;
            settings.AudioCaptions = true;
            if (!reducedMotion) ToggleReducedMotion();
        }
        SaveSettingsQuietly();
    }

    private void ToggleFieldLegibility()
    {
        settings.FieldLegibility = !settings.FieldLegibility;
        if (settings.FieldLegibility)
        {
            settings.LowFlash = true;
            settings.AudioCaptions = true;
            if (!reducedMotion) ToggleReducedMotion();
        }
        SaveSettingsQuietly();
    }

    private static bool IsMixerLabel(string? label) =>
        label is "MASTER" or "EFFECTS" or "THRUSTERS" or "MUSIC" or "UI / RADIO" or "AMBIENCE";

    private void AdjustSettingSlider(string label, float delta)
    {
        SetSettingSliderLevel(label, SettingSliderLevel(label) + delta);
    }

    private float SettingSliderLevel(string label) => label switch
    {
        "MASTER" => settings.MasterLevel,
        "EFFECTS" => settings.EffectsLevel,
        "THRUSTERS" => settings.ThrustersLevel,
        "MUSIC" => settings.MusicLevel,
        "AMBIENCE" => settings.BedLevel,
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
            case "AMBIENCE": settings.BedLevel = value; break;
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
        if (key == Keys.Delete && action.Optional)
        {
            bindings.Set(action.Id, Keys.None);
            rebindingAction = null;
            ForkSchemeToCustom();
            bindingNotice = $"CLEARED {action.Label.ToUpperInvariant()}";
            SaveGameSettings();
            return;
        }
        if (!InputBindings.IsAssignable(action.Id, key))
        {
            bindingNotice = $"{InputBindings.KeyLabel(key)} IS RESERVED";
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
        ForkSchemeToCustom();
        bindingNotice = $"BOUND {action.Label.ToUpperInvariant()} TO {InputBindings.KeyLabel(key)}";
        SaveGameSettings();
    }

    private void DrawSettings()
    {
        if (modMenu) { DrawMods(); return; }
        Heading("Settings", controllerActive ? ControllerDeckHint : $"{Shortcut(Bind.Back)} returns to the previous deck · {Shortcut(Bind.Handbook)} opens the Pilot Handbook.");
        Control(TutorialAction, "TUTORIAL", () => OpenTraining(),
            shortcut: controllerActive ? PadLabel(Buttons.Y) : null);
        Control(SettingsActions[0], "DATA MODS", () => modMenu = true);
        Control(SettingsActions[1], "PRACTICE", OpenDrills);
        Control(SettingsActions[2], "BACK TO DECK [ESC]", CloseSettings, shortcut: controllerActive ? PadLabel(Buttons.B) : Shortcut(Bind.Back), visible: "BACK TO DECK");

        if (CompactWorkspace)
        {
            DrawCompactSettings();
            return;
        }
        var top = 206;
        var leftBox = new Rectangle(38, top, 660, 300);
        var audioBox = new Rectangle(714, top, 688, 300);
        Surface(leftBox);
        Surface(audioBox);
        DrawDisplayAndComfort(leftBox);
        DrawAudioMixer(audioBox);
        DrawBindingsTable(new Rectangle(38, top + 314, 1364, 320));
        DrawSaveHistory();
    }

    private void DrawCompactSettings()
    {
        void Page(int x, string label, string caption, SettingsPage page) =>
            Control(new(x, 214, 300, 46), label, () => settingsPage = page, selected: settingsPage == page,
                style: ControlStyle.Tab, visible: caption);
        Page(38, "SETTINGS DISPLAY PAGE", "DISPLAY & COMFORT", SettingsPage.Comfort);
        Page(346, "SETTINGS AUDIO PAGE", "AUDIO MIXER", SettingsPage.Mixer);
        Page(654, "SETTINGS KEYBOARD PAGE", "INPUT BINDINGS", SettingsPage.Keyboard);
        draw.Rect(38, 260, 1364, 1, Ink.Line);

        var box = new Rectangle(38, 277, 1364, 555);
        switch (settingsPage)
        {
            case SettingsPage.Comfort:
                Surface(box);
                DrawDisplayAndComfort(box, spacious: true);
                break;
            case SettingsPage.Mixer:
                Surface(box);
                DrawAudioMixer(box, spacious: true);
                break;
            case SettingsPage.Keyboard:
                DrawBindingsTable(box, spacious: true);
                break;
        }
        DrawSaveHistory();
    }

    private void DrawDisplayAndComfort(Rectangle box, bool spacious = false)
    {
        var left = box.X + 22;
        var width = box.Width - 44;
        var half = (width - 12) / 2;
        Section("DISPLAY & COMFORT", left, box.Y + 16);
        var row = box.Y + 52;
        // Seven rows clear the autosave line at the bottom; compact rows keep 60 px hit targets.
        var height = spacious ? 60 : 28;
        var rowStep = spacious ? 69 : 32;
        Control(new(left, row, half, height), "DISPLAY MODE", CycleDisplayMode,
            style: ControlStyle.Cycle,
            visible: $"DISPLAY · {DisplayModeNames[settings.DisplayMode]}");
        Control(new(left + half + 12, row, half, height), "UI SCALE", CycleUiScale, style: ControlStyle.Cycle,
            visible: $"UI SCALE · {settings.UiScalePercent}%");
        row += rowStep;
        Control(new(left, row, half, height), "COLORBLIND PALETTE", CycleColorblind, style: ControlStyle.Cycle,
            visible: $"PALETTE · {ColorblindPresetNames[settings.ColorblindMode]}");
        Control(new(left + half + 12, row, half, height), "REDUCED MOTION", ToggleReducedMotion,
            selected: reducedMotion, style: ControlStyle.Toggle,
            accessibleText: reducedMotion ? "Reduced motion on" : "Reduced motion off");
        row += rowStep;
        Control(new(left, row, half, height), "CURSOR STEERING", ToggleCursorSteering,
            selected: mouseSteering, style: ControlStyle.Toggle,
            accessibleText: mouseSteering ? "Cursor steering on" : "Cursor steering off");
        Control(new(left + half + 12, row, half, height), "WAKE CHECK-OUT", ToggleOnboarding,
            selected: settings.OnboardingEnabled, style: ControlStyle.Toggle,
            accessibleText: settings.OnboardingEnabled ? "Wake check-out on" : "Wake check-out off");
        row += rowStep;
        Control(new(left, row, half, height), "AUDIO CAPTIONS", () =>
        {
            settings.AudioCaptions = !settings.AudioCaptions;
            SaveSettingsQuietly();
        }, selected: settings.AudioCaptions, style: ControlStyle.Toggle,
            accessibleText: settings.AudioCaptions ? "Audio captions on" : "Audio captions off");
        Control(new(left + half + 12, row, half, height), "LOW FLASH", () =>
        {
            settings.LowFlash = !settings.LowFlash;
            SaveSettingsQuietly();
        }, selected: settings.LowFlash, style: ControlStyle.Toggle,
            accessibleText: settings.LowFlash ? "Low flash on" : "Low flash off");
        row += rowStep;
        Control(new(left, row, half, height), "PHOTOSENSITIVITY FILTER", TogglePhotosensitivity,
            selected: settings.PhotosensitivityFilter, style: ControlStyle.Toggle,
            accessibleText: settings.PhotosensitivityFilter ? "Photosensitivity filter on" : "Photosensitivity filter off");
        Control(new(left + half + 12, row, half, height), "BLOOM", CycleBloom, enabled: ForcedBloom is null,
            disabledReason: "FAR_CLAIM_BLOOM sets the bloom backend for this run.", style: ControlStyle.Cycle,
            visible: BloomCaption, accessibleText: $"{BloomCaption}. Low Flash and reduced motion suppress it.");
        row += rowStep;
        Control(new(left, row, half, height), "DISPLAY FILTER", CycleDisplayFilter, style: ControlStyle.Cycle,
            visible: DisplayFilterCaption, accessibleText: $"{DisplayFilterCaption}. Greyscale removes hue; high contrast deepens panels and lifts dim text.");
        Control(new(left + half + 12, row, half, height), "SAVE HISTORY", OpenSaveHistory, !campaign.IsIronman,
            disabledReason: "Ironman keeps a single campaign.", visible: "SAVE HISTORY",
            accessibleText: $"Save history. The slot keeps the newest {Campaign.SaveGenerationsKept} save generations.");
        row += rowStep;
        Control(new(left, row, half, height), "SAVE CAMPAIGN", () => Save(announce: true),
            style: ControlStyle.Primary, shortcut: InputBindings.KeyLabel(bindings.Get(Bind.Save)),
            visible: "SAVE CAMPAIGN");
        Control(new(left + half + 12, row, half, height), "LOAD CAMPAIGN", Restore, !campaign.IsIronman,
            disabledReason: "Manual restore is disabled in Ironman.", shortcut: InputBindings.KeyLabel(bindings.Get(Bind.Restore)),
            visible: "LOAD CAMPAIGN");
        var storage = saveProtection switch
        {
            SaveProtection.Unreadable => "F5 replaces the unreadable save.",
            SaveProtection.ModMismatch => "Restore the original data mod to save.",
            SaveProtection.NewerVersion => "This campaign needs a newer build.",
            _ => $"Autosaves in {Math.Max(0, 90 - autosave):0} s."
        };
        DrawTrimmed(storage, left, box.Bottom - 24, width, 13,
            saveProtection == SaveProtection.None ? Ink.Dim : Ink.Red);
    }

    private void DrawAudioMixer(Rectangle box, bool spacious = false)
    {
        var left = box.X + 22;
        var width = box.Width - 44;
        var half = (width - 15) / 2;
        Section("AUDIO MIXER", left, box.Y + 16);
        Control(new(left + width - 132, box.Y + 10, 132, 30), "SOUND", () => muted = !muted,
            selected: !muted, style: ControlStyle.Toggle, accessibleText: muted ? "Sound off" : "Sound on");
        var row = box.Y + 58;
        var rowStep = spacious ? 114 : 54;
        var height = spacious ? 83 : 42;
        DrawSettingSlider(new Rectangle(left, row, half, height), "MASTER");
        DrawSettingSlider(new Rectangle(left + half + 15, row, half, height), "EFFECTS");
        row += rowStep;
        DrawSettingSlider(new Rectangle(left, row, half, height), "THRUSTERS");
        DrawSettingSlider(new Rectangle(left + half + 15, row, half, height), "MUSIC");
        row += rowStep;
        DrawSettingSlider(new Rectangle(left, row, half, height), "UI / RADIO");
        DrawSettingSlider(new Rectangle(left + half + 15, row, half, height), "AMBIENCE");
        var toggleWidth = Math.Min(292, half);
        Control(new(MacVoiceOver.Supported ? left + half + 15 : left, box.Bottom - 86, toggleWidth, 34), "FIELD LEGIBILITY", ToggleFieldLegibility,
            selected: settings.FieldLegibility, style: ControlStyle.Toggle,
            accessibleText: settings.FieldLegibility ? "Field legibility on" : "Field legibility off");
        if (MacVoiceOver.Supported)
            Control(new(left, box.Bottom - 86, toggleWidth, 34), "VOICEOVER ANNOUNCEMENTS", ToggleVoiceOver,
                selected: settings.VoiceOverAnnouncements, style: ControlStyle.Toggle,
                visible: "VOICEOVER", accessibleText: settings.VoiceOverAnnouncements ? "VoiceOver announcements on" : "VoiceOver announcements off");
        DrawTrimmed(controllerActive ? "Left or Right adjusts the focused slider." : "Shift + Left or Right adjusts the focused slider.",
            left, box.Bottom - 42, width, 13, Ink.Dim);
    }

    private void DrawSettingSlider(Rectangle box, string label)
    {
        var levelText = $"{label}, {SettingSliderLevel(label):P0}";
        Control(box, label, () =>
        {
            if (pointerActivation)
                SetSettingSliderLevel(label, (cursor.X - box.X - 12) / (box.Width - 24));
            else
            {
                var level = SettingSliderLevel(label);
                SetSettingSliderLevel(label, level >= 1 ? .55f : level > 0 ? 0 : 1);
            }
        }, style: ControlStyle.Item, visible: "", accessibleText: levelText);
        var spacious = box.Height > 42;
        var size = spacious ? 20 : 15;
        var y = box.Y + (spacious ? 13 : 3);
        var level = SettingSliderLevel(label);
        draw.Text(label == "UI / RADIO" ? "INTERFACE AND RADIO" : label, box.X + 12, y, size, Ink.Text);
        draw.Right($"{level:P0}", box.Right - 12, y, size, Ink.Text);
        var track = new Rectangle(box.X + 12, box.Bottom - (spacious ? 22 : 11), box.Width - 24, 4);
        Meter(track.X, track.Y, track.Width, track.Height, level, Ink.Dim);
        var knob = spacious ? 8 : 6;
        Dot(new(track.X + track.Width * level, track.Y + 2), knob, Ink.Text);
    }

    private void DrawBindingsTable(Rectangle box, bool spacious = false)
    {
        Surface(box);
        var left = box.X + 18;
        var width = box.Width - 36;
        void Device(int x, int size, string label, string caption, bool pad, bool options) =>
            Control(new(x, box.Y + 6, size, 34), label, () =>
            {
                (showControllerBindings, showInputOptions) = (pad, options);
                confirmResetKeys = false;
                pendingPadSwap = null;
                bindingNotice = "";
            }, selected: showControllerBindings == pad && showInputOptions == options, style: ControlStyle.Tab, visible: caption);
        Device(left - 8, 110, "KEYBOARD BINDINGS", "KEYBOARD", false, false);
        Device(left + 106, 120, "CONTROLLER BINDINGS", "CONTROLLER", true, false);
        Device(left + 230, 140, "INPUT OPTIONS", "INPUT OPTIONS", false, true);
        draw.Rect(left, box.Y + 40, width, 1, Ink.Line);
        if (showInputOptions)
        {
            DrawInputOptions(box, spacious);
            return;
        }
        if (showControllerBindings)
        {
            DrawControllerBindings(box, spacious);
            return;
        }
        Control(new(box.Right - 412, box.Y + 5, 192, 32), "RESET KEY BINDINGS", () =>
        {
            if (!confirmResetKeys) { confirmResetKeys = true; return; }
            confirmResetKeys = false;
            ApplyKeyboardScheme(ControlScheme.Classic);
            bindingNotice = "KEYBOARD DEFAULTS RESTORED";
            SaveGameSettings();
        }, visible: confirmResetKeys ? "CONFIRM RESET" : "RESET KEYS", selected: confirmResetKeys);
        var columns = settings.UiScalePercent == 100 ? 5 : 3;
        var perPage = columns * BindingRows;
        var pages = (InputBindings.Actions.Length + perPage - 1) / perPage;
        if (bindingPage >= pages) bindingPage = 0;
        if (pages > 1)
            Control(new(box.Right - 211, box.Y + 5, 193, 32), "KEY BINDING PAGE", () => bindingPage = (bindingPage + 1) % pages,
                style: ControlStyle.Cycle, visible: $"PAGE · {bindingPage + 1} of {pages}");
        DrawTrimmed(bindingNotice.Length > 0 ? bindingNotice : controllerActive ? ControllerFlightHint :
                "Select a row, then press the new key. Esc cancels and Delete clears an alternate. Flight and deck keys may share a key.",
            left, box.Y + 47, width, 13, bindingNotice.StartsWith("CONFLICT", StringComparison.Ordinal) ? Ink.Red :
                bindingNotice.Length > 0 ? Ink.Amber : Ink.Dim);
        const int gap = 18;
        var columnWidth = (width - gap * (columns - 1)) / columns;
        var startY = box.Y + 68;
        var rowHeight = spacious ? 53 : 30;
        for (var index = 0; index < perPage; index++)
        {
            var i = bindingPage * perPage + index;
            if (i >= InputBindings.Actions.Length) break;
            var action = InputBindings.Actions[i];
            var column = index / BindingRows;
            var row = index % BindingRows;
            var id = action.Id;
            var rect = new Rectangle(left + column * (columnWidth + gap), startY + row * rowHeight, columnWidth, rowHeight - 4);
            Control(rect, $"REBIND {id}", () =>
                {
                    confirmResetKeys = false;
                    rebindingAction = id;
                    bindingNotice = $"PRESS A KEY FOR {action.Label.ToUpperInvariant()} · ESC CANCELS" +
                        (action.Optional ? " · DEL CLEARS" : "");
                }, style: ControlStyle.Item, selected: rebindingAction == id,
                shortcut: rebindingAction == id ? "..." : InputBindings.KeyLabel(bindings.Get(id)),
                visible: action.Label);
            if (rebindingAction == id) Frame(rect, Ink.Amber);
            else draw.Rect(rect.X, rect.Bottom + 1, rect.Width, 1, Ink.Line);
        }
    }

    private void DrawInputOptions(Rectangle box, bool spacious)
    {
        var left = box.X + 18;
        var schemeName = ControlScheme.FromId(settings.KeyboardScheme)?.Name ?? "Custom";
        var schemeRow = box.Y + 50;
        var schemeWidth = (box.Width - 60) / 3;
        Control(new(left, schemeRow, schemeWidth, 32), "KEYBOARD SCHEME", CycleKeyboardScheme,
            style: ControlStyle.Cycle,
            visible: $"KEYS · {schemeName.ToUpperInvariant()}");
        Control(new(left + schemeWidth + 12, schemeRow, schemeWidth, 32), "PAD PRESET", CyclePadPreset,
            style: ControlStyle.Cycle,
            visible: $"PAD · {PadPresetInfo.FromId(settings.PadPreset).Name.ToUpperInvariant()}");
        Control(new(left + 2 * (schemeWidth + 12), schemeRow, schemeWidth, 32), "GLYPH FAMILY", CycleGlyphFamily,
            style: ControlStyle.Cycle,
            visible: $"ICONS · {GlyphCaption}");
        DrawTrimmed("Toggle latches a control on a press. Braking or berthing releases it.",
            left, box.Y + 88, box.Width - 36, 13, Ink.Dim);
        const int columns = 3, gap = 10;
        var height = spacious ? 63 : 39;
        var width = (box.Width - 36 - gap * (columns - 1)) / columns;
        Rectangle Cell(int index) =>
            new(left + index % columns * (width + gap), box.Y + 112 + index / columns * height, width, height - 5);
        string PadOrKey(Buttons button, string action) => controllerActive ? FlightKey(button) : Shortcut(action);
        void Toggle(int index, string label, bool value, Action flip, string on, string off) =>
            Control(Cell(index), label, () => { flip(); SaveSettingsQuietly(); },
                style: ControlStyle.Cycle, visible: value ? on : off);
        Toggle(0, "BOOST MODE", settings.ToggleBoost, () => settings.ToggleBoost = !settings.ToggleBoost,
            $"BOOST · TOGGLE ({PadOrKey(Buttons.RightShoulder, Bind.Boost)})",
            $"BOOST · HOLD ({PadOrKey(Buttons.RightShoulder, Bind.Boost)})");
        Toggle(1, "TRAVEL MODE", settings.ToggleTravel, () => settings.ToggleTravel = !settings.ToggleTravel,
            $"TRAVEL · TOGGLE ({PadOrKey(Buttons.LeftStick, Bind.Travel)})",
            $"TRAVEL · HOLD ({PadOrKey(Buttons.LeftStick, Bind.Travel)})");
        Toggle(2, "CUT TRIGGER", settings.ToggleCut, () => settings.ToggleCut = !settings.ToggleCut,
            $"CUT · TOGGLE ({PadOrKey(Buttons.LeftTrigger, Bind.Cut)})",
            $"CUT · HOLD ({PadOrKey(Buttons.LeftTrigger, Bind.Cut)})");
        Toggle(3, "FIRE TRIGGER", settings.ToggleFire, () => settings.ToggleFire = !settings.ToggleFire,
            $"FIRE · TOGGLE ({PadOrKey(Buttons.RightTrigger, Bind.Fire)})",
            $"FIRE · HOLD ({PadOrKey(Buttons.RightTrigger, Bind.Fire)})");
        Toggle(4, "CURSOR AIM MODE", settings.ToggleCursorAim, () => settings.ToggleCursorAim = !settings.ToggleCursorAim,
            $"CURSOR AIM · TOGGLE ({Shortcut(Bind.CursorAim)})", $"CURSOR AIM · HOLD ({Shortcut(Bind.CursorAim)})");
        Toggle(5, "CONTROLLER RUMBLE", settings.ControllerRumble, () => settings.ControllerRumble = !settings.ControllerRumble,
            "RUMBLE · On", "RUMBLE · Off");
        Control(Cell(6), "STICK DEAD ZONE", CycleStickDeadZone, style: ControlStyle.Cycle,
            visible: $"STICK DEAD ZONE · {settings.StickDeadZonePercent}%");
        Control(Cell(7), "STICK RESPONSE", CycleStickResponse, style: ControlStyle.Cycle,
            visible: $"STICK RESPONSE · {settings.StickResponsePercent}%",
            accessibleText: $"Stick response {settings.StickResponsePercent}%. Lower is finer; full deflection is unchanged.");
        Toggle(8, "INVERT THRUST STICK", settings.InvertThrust, () => settings.InvertThrust = !settings.InvertThrust,
            "THRUST STICK · INVERTED", "THRUST STICK · NORMAL");
        Toggle(9, "INVERT AIM STICK", settings.InvertAim, () => settings.InvertAim = !settings.InvertAim,
            "AIM STICK Y · INVERTED", "AIM STICK Y · NORMAL");
        Toggle(10, "STICK MOVEMENT", settings.ShipRelativeMovement,
            () => settings.ShipRelativeMovement = !settings.ShipRelativeMovement,
            $"SHIP · {AimStick} TURNS", $"SHIP · {MoveStick} STEERS");
        Toggle(11, "MOUSE STEERING MODE", settings.MouseVelocitySteering,
            () => settings.MouseVelocitySteering = !settings.MouseVelocitySteering,
            "MOUSE · VELOCITY STICK", "MOUSE · POINT TO AIM");
        Control(Cell(12), "MOUSE SENSITIVITY", CycleMouseSensitivity, style: ControlStyle.Cycle,
            visible: $"MOUSE SENSITIVITY · {settings.MouseSensitivityPercent}%",
            accessibleText: $"Mouse sensitivity {settings.MouseSensitivityPercent}%. Sets how far the velocity stick moves per pixel.");
    }
}
