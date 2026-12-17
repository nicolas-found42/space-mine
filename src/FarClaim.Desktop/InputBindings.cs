using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal static class Bind
{
    public const string Thrust = "Thrust";
    public const string Reverse = "Reverse";
    public const string Brake = "Brake";
    public const string StrafeLeft = "StrafeLeft";
    public const string StrafeRight = "StrafeRight";
    public const string TurnLeft = "TurnLeft";
    public const string TurnRight = "TurnRight";
    public const string CursorAim = "CursorAim";
    public const string FlightAssist = "FlightAssist";
    public const string Boost = "Boost";
    public const string Travel = "Travel";
    public const string Retro = "Retro";
    public const string Drift = "Drift";
    public const string Dash = "Dash";
    public const string Vent = "Vent";
    public const string Scan = "Scan";
    public const string Cut = "Cut";
    public const string Fire = "Fire";
    public const string Precision = "Precision";
    public const string Strip = "Strip";
    public const string Pulse = "Pulse";
    public const string Skim = "Skim";
    public const string Dock = "Dock";
    public const string Jump = "Jump";
    public const string Power = "Power";
    public const string Cutter = "Cutter";
    public const string Tender = "Tender";
    public const string Plant = "Plant";
    public const string Gate = "Gate";
    public const string Atlas = "Atlas";
    public const string Fleet = "Fleet";
    public const string Charters = "Charters";
    public const string Station = "Station";
    public const string Pilot = "Pilot";
    public const string Save = "Save";
    public const string Restore = "Restore";
    public const string Handbook = "Handbook";
    public const string Back = "Back";
    public const string Pause = "Pause";
    public const string Operations = "Operations";
    public const string HomeDefence = "HomeDefence";
    public const string HelpGuide = "HelpGuide";
    public const string DisplayToggle = "DisplayToggle";
}

internal sealed record ActionBinding(string Id, string Label, Keys DefaultKey);

internal sealed class InputBindings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static readonly ActionBinding[] Actions =
    [
        new(Bind.Thrust, "Thrust", Keys.W),
        new(Bind.Reverse, "Reverse", Keys.U),
        new(Bind.Brake, "Brake", Keys.Space),
        new(Bind.StrafeLeft, "Strafe left", Keys.OemComma),
        new(Bind.StrafeRight, "Strafe right", Keys.OemPeriod),
        new(Bind.TurnLeft, "Turn left", Keys.A),
        new(Bind.TurnRight, "Turn right", Keys.D),
        new(Bind.CursorAim, "Cursor aim hold", Keys.LeftShift),
        new(Bind.FlightAssist, "Flight assist", Keys.L),
        new(Bind.Boost, "Shield burst", Keys.N),
        new(Bind.Travel, "Travel spool", Keys.I),
        new(Bind.Retro, "Retro burn", Keys.Back),
        new(Bind.Drift, "Drift (engine kill)", Keys.OemTilde),
        new(Bind.Dash, "Dash", Keys.LeftAlt),
        new(Bind.Vent, "Vent heat", Keys.OemQuestion),
        new(Bind.Scan, "Survey scan", Keys.Q),
        new(Bind.Cut, "Quick cut", Keys.R),
        new(Bind.Fire, "Fire gun", Keys.F),
        new(Bind.Precision, "Precision trace", Keys.Z),
        new(Bind.Strip, "Strip cut", Keys.T),
        new(Bind.Pulse, "Core pulse", Keys.X),
        new(Bind.Skim, "Skim cloud", Keys.H),
        new(Bind.Dock, "Berth / dock", Keys.E),
        new(Bind.Jump, "Jump lane", Keys.J),
        new(Bind.Power, "Power tune", Keys.B),
        new(Bind.Cutter, "Launch cutter", Keys.Y),
        new(Bind.Tender, "Launch tender", Keys.G),
        new(Bind.Plant, "Operate plant", Keys.K),
        new(Bind.Gate, "Lock gate", Keys.C),
        new(Bind.Atlas, "Sector atlas", Keys.Tab),
        new(Bind.Fleet, "Fleet deck", Keys.F2),
        new(Bind.Charters, "Charters deck", Keys.F3),
        new(Bind.Station, "Station deck", Keys.F4),
        new(Bind.Pilot, "Pilot cockpit", Keys.F1),
        new(Bind.Save, "Save campaign", Keys.F5),
        new(Bind.Restore, "Restore save", Keys.F8),
        new(Bind.Handbook, "Pilot handbook", Keys.F10),
        new(Bind.Back, "Settings / back", Keys.Escape),
        new(Bind.Pause, "Pause planning", Keys.P),
        new(Bind.Operations, "Mining operations", Keys.V),
        new(Bind.HomeDefence, "Home defence", Keys.F7),
        new(Bind.HelpGuide, "Flight guide", Keys.O),
        new(Bind.DisplayToggle, "Display mode", Keys.F11)
    ];

    public static readonly (Buttons Button, string Label)[] FlightActions =
    [
        (Buttons.A, "Berth"), (Buttons.B, "Jump"), (Buttons.X, "Survey"), (Buttons.Y, "Mining operations"),
        (Buttons.LeftTrigger, "Cut"), (Buttons.RightTrigger, "Fire"), (Buttons.LeftShoulder, "Brake"),
        (Buttons.RightShoulder, "Boost"), (Buttons.LeftStick, "Travel"), (Buttons.RightStick, "Retro burn"),
        (Buttons.DPadUp, "Nearest gate"), (Buttons.DPadDown, "Flight assist"),
        (Buttons.DPadLeft, "Previous cutter mode"), (Buttons.DPadRight, "Next cutter mode")
    ];

    public bool SwapFlightSticks { get; set; }
    public Dictionary<Buttons, Buttons> FlightButtons { get; set; } = DefaultFlightButtons();

    private static Dictionary<Buttons, Buttons> DefaultFlightButtons() =>
        FlightActions.ToDictionary(pair => pair.Button, pair => pair.Button);

    public void ResetFlightButtons() => FlightButtons = DefaultFlightButtons();

    [JsonPropertyName("keys")]
    public Dictionary<string, Keys> Map { get; set; } = new();

    public static InputBindings CreateDefault()
    {
        var bindings = new InputBindings();
        foreach (var action in Actions) bindings.Map[action.Id] = action.DefaultKey;
        return bindings;
    }

    public static InputBindings Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<InputBindings>(File.ReadAllText(path), JsonOptions) is { } loaded)
            {
                loaded.Normalize();
                return loaded;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
        }
        return CreateDefault();
    }

    public void Save(string path)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
    }

    public void Normalize()
    {
        if (FlightButtons is null || FlightButtons.Count != FlightActions.Length ||
            FlightActions.Any(pair => !FlightButtons.ContainsKey(pair.Button) || !FlightButtons.ContainsValue(pair.Button)))
            ResetFlightButtons();
        Map ??= new Dictionary<string, Keys>();
        var used = new HashSet<Keys>();
        var missing = new List<ActionBinding>();
        foreach (var action in Actions)
        {
            if (!Map.TryGetValue(action.Id, out var key) || !IsAssignable(action.Id, key) || !used.Add(key))
                missing.Add(action);
        }
        // Keep a valid custom mapping when another action's default was taken.
        var fallbackActions = new List<ActionBinding>();
        foreach (var action in missing)
        {
            if (used.Add(action.DefaultKey)) Map[action.Id] = action.DefaultKey;
            else fallbackActions.Add(action);
        }
        foreach (var action in fallbackActions)
        {
            var available = Enum.GetValues<Keys>().Where(key => IsAssignable(action.Id, key) && !used.Contains(key));
            var key = available.FirstOrDefault(key => key is >= Keys.A and <= Keys.Z);
            if (key == Keys.None) key = available.First();
            Map[action.Id] = key;
            used.Add(key);
        }
    }

    public Keys Get(string actionId)
    {
        if (Map.TryGetValue(actionId, out var key) && Enum.IsDefined(key)) return key;
        foreach (var action in Actions)
            if (action.Id == actionId) return action.DefaultKey;
        return Microsoft.Xna.Framework.Input.Keys.None;
    }

    public void Set(string actionId, Keys key) => Map[actionId] = key;

    public string? Conflict(string actionId, Keys key)
    {
        foreach (var action in Actions)
        {
            if (action.Id == actionId) continue;
            if (Get(action.Id) == key) return action.Label;
        }
        return null;
    }

    public static bool IsAssignable(string action, Keys key) => Enum.IsDefined(key) && (key switch
    {
        Keys.Escape => action == Bind.Back,
        Keys.S => action == Bind.Brake,
        Keys.M or Keys.F6 => action == Bind.Atlas,
        Keys.None or Keys.Enter or Keys.PageUp or Keys.PageDown or Keys.F12 or
        Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.OemOpenBrackets or Keys.OemCloseBrackets or
        Keys.OemMinus or Keys.OemPlus or >= Keys.D0 and <= Keys.D9 => false,
        _ => true
    });

    public static string KeyLabel(Keys key) => key switch
    {
        Keys.OemComma => ",",
        Keys.OemPeriod => ".",
        Keys.OemPlus => "+",
        Keys.OemMinus => "-",
        Keys.OemOpenBrackets => "[",
        Keys.OemCloseBrackets => "]",
        Keys.OemQuestion => "/",
        Keys.OemSemicolon => ";",
        Keys.OemTilde => "`",
        Keys.OemQuotes => "'",
        Keys.LeftAlt => "ALT",
        Keys.RightAlt => "RALT",
        Keys.Space => "SPACE",
        Keys.Back => "BACK",
        Keys.LeftShift => "SHIFT",
        Keys.RightShift => "RSHIFT",
        Keys.LeftControl => "CTRL",
        Keys.RightControl => "RCTRL",
        Keys.Tab => "TAB",
        Keys.Enter => "ENTER",
        Keys.Escape => "ESC",
        Keys.Up => "UP",
        Keys.Down => "DOWN",
        Keys.Left => "LEFT",
        Keys.Right => "RIGHT",
        >= Keys.D0 and <= Keys.D9 => ((int)(key - Keys.D0)).ToString(),
        _ => key.ToString().ToUpperInvariant()
    };
}

internal sealed class GameSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FarClaim");

    public static string SettingsPath => Path.Combine(Folder, "settings.json");
    public static string BindingsPath => Path.Combine(Folder, "bindings.json");

    public bool OnboardingEnabled { get; set; } = true;
    public bool MouseSteering { get; set; } = true;
    public bool ReducedMotion { get; set; }
    public bool LowFlash { get; set; }
    public bool PhotosensitivityFilter { get; set; }
    public bool AudioCaptions { get; set; }
    public bool VoiceOverAnnouncements { get; set; }
    public bool FieldLegibility { get; set; }
    public int UiScalePercent { get; set; } = 100;
    public int ColorblindMode { get; set; }
    public int DisplayMode { get; set; }
    public float MasterLevel { get; set; } = 1f;
    public float EffectsLevel { get; set; } = 1f;
    public float ThrustersLevel { get; set; } = 1f;
    public float BedLevel { get; set; } = 1f;
    public float MusicLevel { get; set; } = 1f;
    public float UiLevel { get; set; } = 1f;
    public bool ToggleBoost { get; set; }
    public bool ToggleTravel { get; set; }
    public bool ToggleCursorAim { get; set; }
    public int StickDeadZonePercent { get; set; } = 18;
    public bool InvertThrust { get; set; }
    public bool InvertAim { get; set; }
    public bool ControllerRumble { get; set; } = true;
    // Release key of the What's New text last shown; null until a player has seen one.
    public string? LastSeenRelease { get; set; }

    public static GameSettings Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<GameSettings>(File.ReadAllText(path), JsonOptions) is { } loaded)
            {
                loaded.Clamp();
                return loaded;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
        }
        return new GameSettings();
    }

    public void Save(string path)
    {
        try
        {
            Clamp();
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
    }

    public void Clamp()
    {
        UiScalePercent = UiScalePercent is 115 or 130 ? UiScalePercent : 100;
        ColorblindMode = Math.Clamp(ColorblindMode, 0, 3);
        DisplayMode = Math.Clamp(DisplayMode, 0, 2);
        MasterLevel = Math.Clamp(MasterLevel, 0f, 1f);
        EffectsLevel = Math.Clamp(EffectsLevel, 0f, 1f);
        ThrustersLevel = Math.Clamp(ThrustersLevel, 0f, 1f);
        BedLevel = Math.Clamp(BedLevel, 0f, 1f);
        MusicLevel = Math.Clamp(MusicLevel, 0f, 1f);
        UiLevel = Math.Clamp(UiLevel, 0f, 1f);
        StickDeadZonePercent = Math.Clamp(StickDeadZonePercent, 6, 34);
        if (LastSeenRelease is { Length: > 120 }) LastSeenRelease = null;
    }
}
