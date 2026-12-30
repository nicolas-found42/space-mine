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
    // Alternates and context keys that used to be hard-coded in ReadInput and ReadHelm.
    public const string ThrustAlt = "ThrustAlt";
    public const string BrakeAlt = "BrakeAlt";
    public const string BrakeArrow = "BrakeArrow";
    public const string TurnLeftAlt = "TurnLeftAlt";
    public const string TurnRightAlt = "TurnRightAlt";
    public const string CursorAimAlt = "CursorAimAlt";
    public const string TrackBerth = "TrackBerth";
    public const string TrackGate = "TrackGate";
    public const string TrackSeam = "TrackSeam";
    public const string TrackIce = "TrackIce";
    public const string TrackWing = "TrackWing";
    public const string TrackCargo = "TrackCargo";
    public const string MatchVelocity = "MatchVelocity";
    public const string Approach = "Approach";
    public const string HoldStation = "HoldStation";
    public const string Orbit = "Orbit";
    public const string RangeIn = "RangeIn";
    public const string RangeOut = "RangeOut";
    public const string Formation = "Formation";
    public const string Spacing = "Spacing";
    public const string CutMode1 = "CutMode1";
    public const string CutMode2 = "CutMode2";
    public const string CutMode3 = "CutMode3";
    public const string CutMode4 = "CutMode4";
    public const string CutMode5 = "CutMode5";
    public const string AtlasAlt = "AtlasAlt";
    public const string AtlasOpen = "AtlasOpen";
    public const string AtlasWaypoint = "AtlasWaypoint";
    public const string AtlasPlot = "AtlasPlot";
    public const string LayerClaims = "LayerClaims";
    public const string LayerRoutes = "LayerRoutes";
    public const string LayerMarkets = "LayerMarkets";
    public const string LayerProduction = "LayerProduction";
    public const string FocusUp = "FocusUp";
    public const string FocusDown = "FocusDown";
    public const string FocusLeft = "FocusLeft";
    public const string FocusRight = "FocusRight";
    public const string Activate = "Activate";
    public const string PrimaryFocus = "PrimaryFocus";
    public const string WorkspaceFocus = "WorkspaceFocus";

    public static readonly string[] CutModes = [CutMode1, CutMode2, CutMode3, CutMode4, CutMode5];
    public static readonly string[] HelmReferences = [TrackBerth, TrackGate, TrackSeam, TrackIce, TrackWing, TrackCargo];
}

// Where a key is read. Two actions may share a key only when their contexts never run together:
// the cockpit (Flight, split into Helm with the quick-cut wheel closed and Radial with it open)
// and the other decks (Deck, with Atlas inside it) never read input in the same frame.
internal enum BindContext { Global, Flight, Helm, Radial, Deck, Atlas }

// Optional actions are alternates: when their default key is taken they stay unbound instead of
// stealing a random letter, and Delete clears them in the bindings table.
internal sealed record ActionBinding(string Id, string Label, Keys DefaultKey,
    BindContext Context = BindContext.Global, bool Optional = false);

internal sealed class InputBindings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static readonly ActionBinding[] Actions =
    [
        new(Bind.Thrust, "Thrust", Keys.W, F),
        new(Bind.Reverse, "Reverse", Keys.U, F),
        new(Bind.Brake, "Brake", Keys.Space, F),
        new(Bind.StrafeLeft, "Strafe left", Keys.OemComma, F),
        new(Bind.StrafeRight, "Strafe right", Keys.OemPeriod, F),
        new(Bind.TurnLeft, "Turn left", Keys.A, F),
        new(Bind.TurnRight, "Turn right", Keys.D, F),
        new(Bind.CursorAim, "Cursor aim hold", Keys.LeftShift, F),
        new(Bind.FlightAssist, "Flight assist", Keys.L, F),
        new(Bind.Boost, "Shield burst", Keys.N, F),
        new(Bind.Travel, "Travel spool", Keys.I, F),
        new(Bind.Retro, "Retro burn", Keys.Back, F),
        new(Bind.Drift, "Drift (engine kill)", Keys.OemTilde, F),
        new(Bind.Dash, "Dash", Keys.LeftAlt, F),
        new(Bind.Vent, "Vent heat", Keys.OemQuestion, F),
        new(Bind.Scan, "Survey scan", Keys.Q, F),
        new(Bind.Cut, "Quick cut", Keys.R, F),
        new(Bind.Fire, "Fire gun", Keys.F, F),
        new(Bind.Precision, "Precision trace", Keys.Z, F),
        new(Bind.Strip, "Strip cut", Keys.T, F),
        new(Bind.Pulse, "Core pulse", Keys.X, F),
        new(Bind.Skim, "Force vapor skim", Keys.H, F),
        new(Bind.Dock, "Berth / dock", Keys.E),
        new(Bind.Jump, "Jump lane", Keys.J, F),
        new(Bind.Power, "Power tune", Keys.B, F),
        new(Bind.Cutter, "Launch cutter", Keys.Y, F),
        new(Bind.Tender, "Launch tender", Keys.G, F),
        new(Bind.Plant, "Operate plant", Keys.K, F),
        new(Bind.Gate, "Lock gate", Keys.C, F),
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
        new(Bind.DisplayToggle, "Display mode", Keys.F11),
        new(Bind.ThrustAlt, "Thrust (alt)", Keys.Up, F, true),
        new(Bind.BrakeAlt, "Brake (alt)", Keys.S, F, true),
        new(Bind.BrakeArrow, "Brake (arrow)", Keys.Down, F, true),
        new(Bind.TurnLeftAlt, "Turn left (alt)", Keys.Left, F, true),
        new(Bind.TurnRightAlt, "Turn right (alt)", Keys.Right, F, true),
        new(Bind.CursorAimAlt, "Cursor aim (alt)", Keys.RightShift, F, true),
        new(Bind.TrackBerth, "Track berth", Keys.D1, H, true),
        new(Bind.TrackGate, "Track gate", Keys.D2, H, true),
        new(Bind.TrackSeam, "Track seam", Keys.D3, H, true),
        new(Bind.TrackIce, "Track fuel ice cloud", Keys.D4, H, true),
        new(Bind.TrackWing, "Track wing", Keys.D5, H, true),
        new(Bind.TrackCargo, "Track cargo", Keys.D6, H, true),
        new(Bind.MatchVelocity, "Match velocity", Keys.D7, H, true),
        new(Bind.Approach, "Approach", Keys.D8, H, true),
        new(Bind.HoldStation, "Hold station", Keys.D9, H, true),
        new(Bind.Orbit, "Orbit / reverse", Keys.D0, H, true),
        new(Bind.RangeIn, "Tighten range", Keys.OemMinus, H, true),
        new(Bind.RangeOut, "Widen range", Keys.OemPlus, H, true),
        new(Bind.Formation, "Wing formation", Keys.OemOpenBrackets, H, true),
        new(Bind.Spacing, "Wing spacing", Keys.OemCloseBrackets, H, true),
        new(Bind.CutMode1, "Wheel: bulk cut", Keys.D1, R, true),
        new(Bind.CutMode2, "Wheel: trace", Keys.D2, R, true),
        new(Bind.CutMode3, "Wheel: strip", Keys.D3, R, true),
        new(Bind.CutMode4, "Wheel: core pulse", Keys.D4, R, true),
        new(Bind.CutMode5, "Wheel: skim", Keys.D5, R, true),
        new(Bind.AtlasAlt, "Sector atlas (alt)", Keys.M, G, true),
        new(Bind.AtlasOpen, "Open atlas", Keys.F6, G, true),
        new(Bind.AtlasWaypoint, "Atlas: add stop", Keys.R, A, true),
        new(Bind.AtlasPlot, "Atlas: plot course", Keys.G, A, true),
        new(Bind.LayerClaims, "Atlas: claims layer", Keys.D1, A, true),
        new(Bind.LayerRoutes, "Atlas: routes layer", Keys.D2, A, true),
        new(Bind.LayerMarkets, "Atlas: markets layer", Keys.D3, A, true),
        new(Bind.LayerProduction, "Atlas: output layer", Keys.D4, A, true),
        new(Bind.FocusUp, "Focus up", Keys.Up, D),
        new(Bind.FocusDown, "Focus down", Keys.Down, D),
        new(Bind.FocusLeft, "Focus left", Keys.Left, D),
        new(Bind.FocusRight, "Focus right", Keys.Right, D),
        new(Bind.Activate, "Activate focused", Keys.Enter, D),
        new(Bind.PrimaryFocus, "Focus primary action", Keys.PageDown, D),
        new(Bind.WorkspaceFocus, "Focus workspace", Keys.PageUp, D)
    ];

    private const BindContext F = BindContext.Flight, H = BindContext.Helm, R = BindContext.Radial,
        G = BindContext.Global, A = BindContext.Atlas, D = BindContext.Deck;

    public static BindContext ContextOf(string actionId) =>
        Array.Find(Actions, action => action.Id == actionId)?.Context ?? BindContext.Global;

    // Flight contains Helm and Radial; Deck contains Atlas; Global overlaps everything.
    public static bool Overlaps(BindContext a, BindContext b) =>
        a == b || a == BindContext.Global || b == BindContext.Global ||
        a == BindContext.Flight && b is BindContext.Helm or BindContext.Radial ||
        b == BindContext.Flight && a is BindContext.Helm or BindContext.Radial ||
        a == BindContext.Deck && b == BindContext.Atlas || b == BindContext.Deck && a == BindContext.Atlas;

    public static readonly (Buttons Button, string Label)[] FlightActions =
    [
        (Buttons.A, "Berth"), (Buttons.B, "Jump"), (Buttons.X, "Survey"), (Buttons.Y, "Mining operations"),
        (Buttons.LeftTrigger, "Cut"), (Buttons.RightTrigger, "Fire"), (Buttons.LeftShoulder, "Brake"),
        (Buttons.RightShoulder, "Boost"), (Buttons.LeftStick, "Travel"), (Buttons.RightStick, "Retro burn"),
        (Buttons.DPadUp, "Nearest gate"), (Buttons.DPadDown, "Flight assist"),
        (Buttons.DPadLeft, "Previous cutter mode"), (Buttons.DPadRight, "Next cutter mode")
    ];

    public int Version { get; set; } = 2;
    public string SchemeId { get; set; } = ControlScheme.ClassicId;
    public string PadPresetId { get; set; } = PadPresetInfo.Standard.Id;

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
                if (loaded.Version < 2) loaded.Version = 2;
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
        var assigned = new List<(ActionBinding Action, Keys Key)>();
        bool Free(ActionBinding action, Keys key) =>
            !assigned.Exists(pair => pair.Key == key && Overlaps(pair.Action.Context, action.Context));
        var missing = new List<ActionBinding>();
        foreach (var action in Actions)
        {
            if (Map.TryGetValue(action.Id, out var key) && Enum.IsDefined(key) &&
                (key == Keys.None ? action.Optional : IsAssignable(action.Id, key) && Free(action, key)))
                assigned.Add((action, key));
            else missing.Add(action);
        }
        // Keep a valid custom mapping when another action's default was taken; alternates go unbound.
        var fallbackActions = new List<ActionBinding>();
        foreach (var action in missing)
        {
            if (Free(action, action.DefaultKey)) assigned.Add((action, action.DefaultKey));
            else if (action.Optional) assigned.Add((action, Keys.None));
            else fallbackActions.Add(action);
        }
        foreach (var action in fallbackActions)
        {
            var available = Enum.GetValues<Keys>().Where(candidate => IsAssignable(action.Id, candidate) && Free(action, candidate));
            var key = available.FirstOrDefault(candidate => candidate is >= Keys.A and <= Keys.Z);
            assigned.Add((action, key == Keys.None ? available.First() : key));
        }
        foreach (var (action, key) in assigned) Map[action.Id] = key;
    }

    // The first pair of actions that share a key in overlapping contexts, or null.
    public string? FirstConflict()
    {
        for (var i = 0; i < Actions.Length; i++)
        for (var j = i + 1; j < Actions.Length; j++)
        {
            var key = Get(Actions[i].Id);
            if (key != Keys.None && key == Get(Actions[j].Id) && Overlaps(Actions[i].Context, Actions[j].Context))
                return $"{Actions[i].Label} / {Actions[j].Label}";
        }
        return null;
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
        if (key == Keys.None) return null;
        var context = ContextOf(actionId);
        foreach (var action in Actions)
        {
            if (action.Id == actionId || !Overlaps(context, action.Context)) continue;
            if (Get(action.Id) == key) return action.Label;
        }
        return null;
    }

    // Escape always reaches Back; F12 stays free for the OS; Delete clears an alternate while rebinding.
    public static bool IsAssignable(string action, Keys key) => Enum.IsDefined(key) && (key switch
    {
        Keys.Escape => action == Bind.Back,
        Keys.Delete => Array.Find(Actions, item => item.Id == action) is { Optional: false },
        Keys.None or Keys.F12 => false,
        _ => true
    });

    public static string KeyLabel(Keys key) => key switch
    {
        Keys.None => "NONE",
        Keys.PageUp => "PGUP",
        Keys.PageDown => "PGDN",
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

#if FAR_CLAIM_PLAYTEST
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Playtest Progress");
#else
    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FarClaim");
#endif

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
    public bool ToggleCut { get; set; }
    public bool ToggleFire { get; set; }
    public bool ToggleCursorAim { get; set; }
    public int StickDeadZonePercent { get; set; } = 18;
    public int StickResponsePercent { get; set; } = 100;
    public bool ShipRelativeMovement { get; set; }
    public bool InvertThrust { get; set; }
    public bool InvertAim { get; set; }
    public bool ControllerRumble { get; set; } = true;
    // Release key of the What's New text last shown; null until a player has seen one.
    public string? LastSeenRelease { get; set; }
    public int BloomMode { get; set; }
    public int DisplayFilter { get; set; }
    public bool MouseVelocitySteering { get; set; }
    public int MouseSensitivityPercent { get; set; } = 100;
    public string KeyboardScheme { get; set; } = ControlScheme.ClassicId;
    public string PadPreset { get; set; } = PadPresetInfo.Standard.Id;
    public bool OfferTraining { get; set; }
    public bool GuidedCampaign { get; set; }
    public int TrackedLesson { get; set; } = -1;
    public string GlyphFamily { get; set; } = "auto";
    public bool FirstRunCompleted { get; set; }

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
        StickResponsePercent = Math.Clamp(StickResponsePercent, 50, 150);
        if (LastSeenRelease is { Length: > 120 }) LastSeenRelease = null;
        BloomMode = Math.Clamp(BloomMode, 0, 2);
        DisplayFilter = Math.Clamp(DisplayFilter, 0, 3);
        MouseSensitivityPercent = Math.Clamp(MouseSensitivityPercent, 50, 200);
        if (ControlScheme.FromId(KeyboardScheme) is null && KeyboardScheme != ControlScheme.CustomId)
            KeyboardScheme = ControlScheme.ClassicId;
        PadPreset = PadPresetInfo.FromId(PadPreset).Id;
        if (GlyphFamily is not ("auto" or "xbox" or "playstation" or "nintendo")) GlyphFamily = "auto";
    }
}
