using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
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
        Control(new(572, 128, 208, 44), "TUTORIAL", () => OpenTraining(), glyph: Mark.Pilot,
            shortcut: controllerActive ? PadLabel(Buttons.Y) : null);
        Control(SettingsActions[0], "DATA MODS", () => modMenu = true, glyph: Mark.Menu);
        Control(SettingsActions[1], "PRACTICE", OpenDrills, glyph: Mark.Pilot);
        Control(SettingsActions[2], "BACK TO DECK [ESC]", CloseSettings,
            style: ControlStyle.Primary, glyph: Mark.Pilot, shortcut: controllerActive ? PadLabel(Buttons.B) : Shortcut(Bind.Back), visible: "BACK TO DECK");

        if (CompactWorkspace)
        {
            DrawCompactSettings();
            return;
        }
        var top = 206;
        var leftBox = new Rectangle(38, top, 660, 300);
        var audioBox = new Rectangle(714, top, 688, 300);
        Surface(leftBox, Cyan);
        Surface(audioBox, Ink.Amber);
        DrawDisplayAndComfort(leftBox);
        DrawAudioMixer(audioBox);
        DrawBindingsTable(new Rectangle(38, top + 314, 1364, 320));
        DrawSaveHistory();
    }

    private void DrawCompactSettings()
    {
        Control(new(38, 210, 444, 49), "SETTINGS DISPLAY PAGE", () => settingsPage = SettingsPage.Comfort,
            selected: settingsPage == SettingsPage.Comfort, glyph: Mark.Menu, visible: "DISPLAY & COMFORT");
        Control(new(498, 210, 444, 49), "SETTINGS AUDIO PAGE", () => settingsPage = SettingsPage.Mixer,
            selected: settingsPage == SettingsPage.Mixer, glyph: Mark.Radio, visible: "AUDIO MIXER");
        Control(new(958, 210, 444, 49), "SETTINGS KEYBOARD PAGE", () => settingsPage = SettingsPage.Keyboard,
            selected: settingsPage == SettingsPage.Keyboard, glyph: Mark.Drive, visible: "INPUT BINDINGS");

        var box = new Rectangle(38, 277, 1364, 555);
        switch (settingsPage)
        {
            case SettingsPage.Comfort:
                Surface(box, Cyan);
                DrawDisplayAndComfort(box, spacious: true);
                break;
            case SettingsPage.Mixer:
                Surface(box, Ink.Amber);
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
        Section("DISPLAY & COMFORT", left, box.Y + 16, Cyan, Mark.Menu);
        var row = box.Y + 52;
        // Seven rows clear the autosave line at the bottom; compact rows keep 60 px hit targets.
        var height = spacious ? 60 : 28;
        var rowStep = spacious ? 69 : 32;
        Control(new(left, row, half, height), "DISPLAY MODE", CycleDisplayMode,
            style: ControlStyle.Secondary,
            visible: $"DISPLAY · {DisplayModeNames[settings.DisplayMode]}");
        Control(new(left + half + 12, row, half, height), "UI SCALE", CycleUiScale,
            visible: $"UI SCALE · {settings.UiScalePercent}%");
        row += rowStep;
        Control(new(left, row, half, height), "COLORBLIND PALETTE", CycleColorblind,
            visible: $"PALETTE · {ColorblindPresetNames[settings.ColorblindMode]}");
        Control(new(left + half + 12, row, half, height), "REDUCED MOTION", ToggleReducedMotion,
            selected: reducedMotion, style: ControlStyle.Toggle,
            visible: reducedMotion ? "REDUCED MOTION ON" : "REDUCED MOTION OFF");
        row += rowStep;
        Control(new(left, row, half, height), "CURSOR STEERING", ToggleCursorSteering,
            selected: mouseSteering, style: ControlStyle.Toggle,
            visible: mouseSteering ? "CURSOR STEERING ON" : "CURSOR STEERING OFF");
        Control(new(left + half + 12, row, half, height), "WAKE CHECK-OUT", ToggleOnboarding,
            selected: settings.OnboardingEnabled, style: ControlStyle.Toggle,
            visible: settings.OnboardingEnabled ? "WAKE CHECK-OUT ON" : "WAKE CHECK-OUT OFF");
        row += rowStep;
        Control(new(left, row, half, height), "AUDIO CAPTIONS", () =>
        {
            settings.AudioCaptions = !settings.AudioCaptions;
            SaveSettingsQuietly();
        }, selected: settings.AudioCaptions, style: ControlStyle.Toggle,
            visible: settings.AudioCaptions ? "CAPTIONS ON" : "CAPTIONS OFF");
        Control(new(left + half + 12, row, half, height), "LOW FLASH", () =>
        {
            settings.LowFlash = !settings.LowFlash;
            SaveSettingsQuietly();
        }, selected: settings.LowFlash, style: ControlStyle.Toggle,
            visible: settings.LowFlash ? "LOW FLASH ON" : "LOW FLASH OFF");
        row += rowStep;
        Control(new(left, row, half, height), "PHOTOSENSITIVITY FILTER", TogglePhotosensitivity,
            selected: settings.PhotosensitivityFilter, style: ControlStyle.Toggle,
            visible: settings.PhotosensitivityFilter ? "PHOTOSENSITIVITY FILTER ON" : "PHOTOSENSITIVITY FILTER OFF");
        Control(new(left + half + 12, row, half, height), "BLOOM", CycleBloom, enabled: ForcedBloom is null,
            disabledReason: "FAR_CLAIM_BLOOM sets the bloom backend for this run.", style: ControlStyle.Secondary,
            visible: BloomCaption, accessibleText: $"{BloomCaption}. Low Flash and reduced motion suppress it.");
        row += rowStep;
        Control(new(left, row, half, height), "DISPLAY FILTER", CycleDisplayFilter, style: ControlStyle.Secondary,
            visible: DisplayFilterCaption, accessibleText: $"{DisplayFilterCaption}. Greyscale removes hue; high contrast deepens panels and lifts dim text.");
        Control(new(left + half + 12, row, half, height), "SAVE HISTORY", OpenSaveHistory, !campaign.IsIronman,
            disabledReason: "Ironman keeps a single campaign.", glyph: Mark.Menu, visible: "SAVE HISTORY",
            accessibleText: $"Save history. The slot keeps the newest {Campaign.SaveGenerationsKept} save generations.");
        row += rowStep;
        Control(new(left, row, half, height), "SAVE CAMPAIGN", () => Save(announce: true),
            style: ControlStyle.Primary, glyph: Mark.Check, shortcut: InputBindings.KeyLabel(bindings.Get(Bind.Save)),
            visible: "SAVE CAMPAIGN");
        Control(new(left + half + 12, row, half, height), "LOAD CAMPAIGN", Restore, !campaign.IsIronman,
            disabledReason: "Manual restore is disabled in Ironman.", glyph: Mark.Relay, shortcut: InputBindings.KeyLabel(bindings.Get(Bind.Restore)),
            visible: "LOAD CAMPAIGN");
        var storage = saveProtection switch
        {
            SaveProtection.Unreadable => "F5 REPLACES THE UNREADABLE SAVE",
            SaveProtection.ModMismatch => "RESTORE THE ORIGINAL DATA MOD",
            SaveProtection.NewerVersion => "CAMPAIGN NEEDS A NEWER BUILD",
            _ => $"AUTO SAVE READY · NEXT IN {Math.Max(0, 90 - autosave):0} s"
        };
        DrawTrimmed(storage, left, box.Bottom - 23, width, 12,
            saveProtection == SaveProtection.None ? Ink.Dim : Ink.Red);
    }

    private void DrawAudioMixer(Rectangle box, bool spacious = false)
    {
        var left = box.X + 22;
        var width = box.Width - 44;
        var half = (width - 15) / 2;
        Section("AUDIO MIXER", left, box.Y + 16, Ink.Amber, Mark.Radio);
        Control(new(left + width - 132, box.Y + 10, 132, 30), "SOUND", () => muted = !muted,
            selected: !muted, style: ControlStyle.Toggle, visible: muted ? "MUTED" : "SOUND ON");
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
        Control(new(left + width - 257, box.Bottom - 58, 257, 34), "FIELD LEGIBILITY", ToggleFieldLegibility,
            selected: settings.FieldLegibility, style: ControlStyle.Toggle,
            visible: settings.FieldLegibility ? "FIELD LEGIBILITY ON" : "FIELD LEGIBILITY OFF");
        if (MacVoiceOver.Supported)
            Control(new(left, box.Bottom - 81, Math.Min(292, half), 30), "VOICEOVER ANNOUNCEMENTS", ToggleVoiceOver,
                selected: settings.VoiceOverAnnouncements, style: ControlStyle.Toggle,
                visible: settings.VoiceOverAnnouncements ? "VOICEOVER ON" : "VOICEOVER OFF");
        DrawTrimmed(controllerActive ? "Left / Right adjusts the focused slider." : "Shift + Left / Right adjusts the focused slider.",
            left, box.Bottom - 47, width - 268, 12, Ink.Dim);
    }

    private void DrawSettingSlider(Rectangle box, string label)
    {
        var levelText = $"{label}, {SettingSliderLevel(label):P0}";
        Control(box, label, () =>
        {
            if (pointerActivation)
                SetSettingSliderLevel(label, (cursor.X - box.X - 12) / (box.Width - 22));
            else
            {
                var level = SettingSliderLevel(label);
                SetSettingSliderLevel(label, level >= 1 ? .55f : level > 0 ? 0 : 1);
            }
        }, visible: "", accessibleText: levelText);
        var spacious = box.Height > 42;
        var size = spacious ? 21 : 13;
        var y = box.Y + (spacious ? 13 : 6);
        draw.Text(label, box.X + 12, y, size, Ink.Dim);
        draw.Right($"{SettingSliderLevel(label):P0}", box.Right - 12, y, size, Cyan);
        Segments(box.X + 12, box.Bottom - (spacious ? 25 : 14), box.Width - 22, spacious ? 11 : 6,
            SettingSliderLevel(label), Cyan, 20);
    }

    private void DrawBindingsTable(Rectangle box, bool spacious = false)
    {
        Surface(box, Ink.Amber);
        var left = box.X + 18;
        var width = box.Width - 36;
        Control(new(box.Right - 422, box.Y + 7, 201, 32), "SWITCH BINDING DEVICE", () =>
        {
            confirmResetKeys = false;
            (showControllerBindings, showInputOptions) = (showControllerBindings, showInputOptions) switch
            {
                (false, false) => (true, false),
                (true, _) => (false, true),
                _ => (false, false)
            };
            pendingPadSwap = null;
            bindingNotice = "";
        }, visible: showInputOptions ? "KEYBOARD" : showControllerBindings ? "INPUT OPTIONS" : "CONTROLLER");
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
        Control(new(box.Right - 625, box.Y + 7, 192, 32), "RESET KEY BINDINGS", () =>
        {
            if (!confirmResetKeys) { confirmResetKeys = true; return; }
            confirmResetKeys = false;
            ApplyKeyboardScheme(ControlScheme.Classic);
            bindingNotice = "KEYBOARD DEFAULTS RESTORED";
            SaveGameSettings();
        }, visible: confirmResetKeys ? "CONFIRM RESET" : "RESET KEYS", selected: confirmResetKeys);
        Section("KEY BINDINGS", left, box.Y + 16, Ink.Amber, Mark.Drive);
        var columns = settings.UiScalePercent == 100 ? 5 : 3;
        var perPage = columns * BindingRows;
        var pages = (InputBindings.Actions.Length + perPage - 1) / perPage;
        if (bindingPage >= pages) bindingPage = 0;
        if (pages > 1)
            Control(new(box.Right - 211, box.Y + 7, 189, 32), "KEY BINDING PAGE",
                () => bindingPage = (bindingPage + 1) % pages, visible: $"PAGE {bindingPage + 1}/{pages} · NEXT");
        DrawTrimmed("Select a row, then press the new key · Esc cancels.",
            left + 200, box.Y + 18, width - 840, 12, Ink.Dim);
        DrawTrimmed(bindingNotice.Length > 0 ? bindingNotice : controllerActive ? ControllerFlightHint :
                "Changes apply at once. Flight and deck keys may share a key; Delete clears an alternate.",
            left, box.Y + 43, width, 12, bindingNotice.StartsWith("CONFLICT", StringComparison.Ordinal) ? Ink.Red : Ink.Amber);
        const int gap = 10;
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
                }, style: ControlStyle.Secondary, selected: rebindingAction == id,
                shortcut: rebindingAction == id ? "..." : InputBindings.KeyLabel(bindings.Get(id)),
                visible: action.Label);
        }
    }

    private void DrawInputOptions(Rectangle box, bool spacious)
    {
        var left = box.X + 18;
        Section("INPUT OPTIONS", left, box.Y + 16, Ink.Amber, Mark.Drive);
        var schemeName = ControlScheme.FromId(settings.KeyboardScheme)?.Name ?? "Custom";
        var schemeRow = box.Y + 44;
        var schemeWidth = (box.Width - 48) / 3;
        Control(new(left, schemeRow, schemeWidth, 32), "KEYBOARD SCHEME", CycleKeyboardScheme,
            style: ControlStyle.Secondary,
            visible: $"KEYS · {schemeName.ToUpperInvariant()}");
        Control(new(left + schemeWidth + 12, schemeRow, schemeWidth, 32), "PAD PRESET", CyclePadPreset,
            style: ControlStyle.Secondary,
            visible: $"PAD · {PadPresetInfo.FromId(settings.PadPreset).Name.ToUpperInvariant()}");
        Control(new(left + 2 * (schemeWidth + 12), schemeRow, schemeWidth, 32), "GLYPH FAMILY", CycleGlyphFamily,
            style: ControlStyle.Secondary,
            visible: $"ICONS · {GlyphCaption}");
        DrawTrimmed("Toggle latches a control on a press; brake or berthing releases it. Stick changes apply at once.",
            left, box.Y + 84, box.Width - 36, 13, Ink.Amber);
        var height = spacious ? 63 : 34;
        var width = (box.Width - 46) / 2;
        Rectangle Cell(int index) =>
            new(left + index / 5 * (width + 10), box.Y + 108 + index % 5 * height, width, height - 4);
        void Toggle(int index, string label, bool value, Action flip, string on, string off) =>
            Control(Cell(index), label, () => { flip(); SaveSettingsQuietly(); }, selected: value,
                style: ControlStyle.Toggle, visible: value ? on : off);
        Toggle(0, "BOOST MODE", settings.ToggleBoost, () => settings.ToggleBoost = !settings.ToggleBoost,
            $"BOOST · TOGGLE ({Shortcut(Bind.Boost)})", $"BOOST · HOLD ({Shortcut(Bind.Boost)})");
        Toggle(1, "TRAVEL MODE", settings.ToggleTravel, () => settings.ToggleTravel = !settings.ToggleTravel,
            $"TRAVEL · TOGGLE ({Shortcut(Bind.Travel)})", $"TRAVEL · HOLD ({Shortcut(Bind.Travel)})");
        Toggle(2, "CURSOR AIM MODE", settings.ToggleCursorAim, () => settings.ToggleCursorAim = !settings.ToggleCursorAim,
            $"CURSOR AIM · TOGGLE ({Shortcut(Bind.CursorAim)})", $"CURSOR AIM · HOLD ({Shortcut(Bind.CursorAim)})");
        Toggle(3, "CONTROLLER RUMBLE", settings.ControllerRumble, () => settings.ControllerRumble = !settings.ControllerRumble,
            "RUMBLE ON", "RUMBLE OFF");
        Control(Cell(4), "STICK DEAD ZONE", CycleStickDeadZone, style: ControlStyle.Secondary,
            visible: $"STICK DEAD ZONE · {settings.StickDeadZonePercent}%");
        Toggle(5, "INVERT THRUST STICK", settings.InvertThrust, () => settings.InvertThrust = !settings.InvertThrust,
            "THRUST STICK INVERTED", "THRUST STICK NORMAL");
        Toggle(6, "INVERT AIM STICK", settings.InvertAim, () => settings.InvertAim = !settings.InvertAim,
            "AIM STICK Y INVERTED", "AIM STICK Y NORMAL");
        Toggle(7, "MOUSE STEERING MODE", settings.MouseVelocitySteering,
            () => settings.MouseVelocitySteering = !settings.MouseVelocitySteering,
            "MOUSE · VELOCITY STICK", "MOUSE · POINT TO AIM");
        Toggle(9, "STICK MOVEMENT", settings.ShipRelativeMovement,
            () => settings.ShipRelativeMovement = !settings.ShipRelativeMovement,
            $"SHIP · {AimStick} TURNS", $"SHIP · {MoveStick} STEERS");
        Control(Cell(8), "MOUSE SENSITIVITY", CycleMouseSensitivity, style: ControlStyle.Secondary,
            visible: $"MOUSE SENSITIVITY · {settings.MouseSensitivityPercent}%",
            accessibleText: $"Mouse sensitivity {settings.MouseSensitivityPercent}%. Sets how far the velocity stick moves per pixel.");
    }
}
