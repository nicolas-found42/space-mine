using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // The keys that used to be hard-coded (arrows, S, M, F6, digits, Enter, PageUp/PageDown, right Shift)
    // are bindings now. Defaults must match the old keys, contexts may share keys, and capture must
    // reject real conflicts, clear alternates and persist through bindings.json.
    private void ProbeReboundContextKeys()
    {
        var defaults = InputBindings.CreateDefault();
        if (defaults.FirstConflict() is { } clash)
            throw new InvalidOperationException($"Default bindings conflict: {clash}.");
        (string Action, Keys Key)[] legacy =
        [
            (Bind.ThrustAlt, Keys.Up), (Bind.BrakeAlt, Keys.S), (Bind.BrakeArrow, Keys.Down), (Bind.TurnLeftAlt, Keys.Left),
            (Bind.TurnRightAlt, Keys.Right), (Bind.CursorAimAlt, Keys.RightShift), (Bind.AtlasAlt, Keys.M), (Bind.AtlasOpen, Keys.F6),
            (Bind.AtlasWaypoint, Keys.R), (Bind.AtlasPlot, Keys.G), (Bind.LayerClaims, Keys.D1), (Bind.LayerProduction, Keys.D4),
            (Bind.CutMode1, Keys.D1), (Bind.CutMode5, Keys.D5), (Bind.TrackBerth, Keys.D1), (Bind.TrackCargo, Keys.D6),
            (Bind.Orbit, Keys.D0), (Bind.RangeIn, Keys.OemMinus), (Bind.Formation, Keys.OemOpenBrackets),
            (Bind.FocusUp, Keys.Up), (Bind.Activate, Keys.Enter), (Bind.PrimaryFocus, Keys.PageDown), (Bind.WorkspaceFocus, Keys.PageUp)
        ];
        foreach (var (action, key) in legacy)
            if (defaults.Get(action) != key)
                throw new InvalidOperationException($"{action} default changed from {key} to {defaults.Get(action)}.");

        var ship = campaign.Flagship;
        var saved = (mouseSteering, deck);
        mouseSteering = false;
        Navigate(Deck.Cockpit);
        navCooldown = 0;
        void Frame(params Keys[] keys) => ReadInput(Campaign.StepTime, new KeyboardState(keys), default, true);
        void Capture(string action, Keys key)
        {
            rebindingAction = action;
            lastKeyboard = default;
            HandleBindingCapture(new KeyboardState(key));
            lastKeyboard = default;
        }

        // Plant (K) is a flight key, so the flight alternate brake cannot take it.
        Capture(Bind.BrakeAlt, Keys.K);
        if (bindings.Get(Bind.BrakeAlt) != Keys.S || !bindingNotice.StartsWith("CONFLICT", StringComparison.Ordinal))
            throw new InvalidOperationException("A conflicting flight key was accepted for the alternate brake.");
        Capture(Bind.BrakeAlt, Keys.Delete);
        if (bindings.Get(Bind.BrakeAlt) != Keys.None || rebindingAction is not null)
            throw new InvalidOperationException("Delete did not clear the alternate brake.");
        ship.Velocity = new(80, 0);
        ship.Heading = 0;
        Frame(Keys.S);
        if (ship.DriveOutput.Brake > 0) throw new InvalidOperationException("A cleared S still braked.");
        Frame(Keys.Down);
        if (ship.DriveOutput.Brake <= 0) throw new InvalidOperationException("Down no longer braked.");
        Frame();

        // Deck focus keys live in another context, so W can move deck focus without stealing thrust.
        Capture(Bind.FocusDown, Keys.W);
        if (bindings.Get(Bind.FocusDown) != Keys.W)
            throw new InvalidOperationException($"A deck key could not share W with flight thrust: {bindingNotice}");
        Capture(Bind.AtlasAlt, Keys.W);
        if (bindings.Get(Bind.AtlasAlt) != Keys.M)
            throw new InvalidOperationException("A global key was allowed to share W with thrust.");

        // The thrust alternate moves to Home; Up stops thrusting.
        Capture(Bind.ThrustAlt, Keys.Home);
        ship.Velocity = default;
        Frame(Keys.Home);
        if (ship.DriveOutput.Thrust <= 0) throw new InvalidOperationException("The rebound thrust alternate did not thrust.");
        Frame();
        Frame(Keys.Up);
        if (ship.DriveOutput.Thrust > 0) throw new InvalidOperationException("Up still thrust after its binding moved.");
        Frame();

        // The quick-cut wheel keys work while the wheel is open.
        Capture(Bind.CutMode3, Keys.F9);
        radialPinned = true;
        Frame(Keys.F9);
        if (cutMode != 2) throw new InvalidOperationException("The rebound quick-cut wheel key did not pick Strip.");
        radialPinned = false;
        Frame();

        // Atlas layers and the alternate atlas key go through bindings too.
        Capture(Bind.AtlasOpen, Keys.F9);
        if (bindings.Get(Bind.AtlasOpen) != Keys.F6)
            throw new InvalidOperationException("A global key was allowed to share F9 with the quick-cut wheel.");
        Capture(Bind.AtlasOpen, Keys.Insert);
        Frame(Keys.Insert);
        if (deck != Deck.Atlas) throw new InvalidOperationException("The rebound atlas key did not open the Atlas.");
        Capture(Bind.LayerMarkets, Keys.D9);
        Frame(Keys.D9);
        if (layer != ChartLayer.Markets) throw new InvalidOperationException("The rebound layer key did not pick Markets.");
        Frame();
        Frame(Keys.W);
        Navigate(Deck.Cockpit);

        var path = Path.Combine(probeDirectory!, "probe.context.bindings.json");
        bindings.Save(path);
        var loaded = InputBindings.Load(path);
        if (loaded.Get(Bind.BrakeAlt) != Keys.None || loaded.Get(Bind.ThrustAlt) != Keys.Home ||
            loaded.Get(Bind.FocusDown) != Keys.W || loaded.FirstConflict() is not null)
            throw new InvalidOperationException("Rebound context keys did not round-trip through bindings.json.");

        // A bindings.json written before these actions existed: right Shift was free to bind, so the
        // new right-Shift aim alternate stays unbound instead of stealing it.
        File.WriteAllText(path, "{\"keys\":{\"Fleet\":\"RightShift\",\"Thrust\":\"W\"}}");
        var legacyFile = InputBindings.Load(path);
        if (legacyFile.Get(Bind.Fleet) != Keys.RightShift || legacyFile.Get(Bind.CursorAimAlt) != Keys.None ||
            legacyFile.Get(Bind.AtlasAlt) != Keys.M || legacyFile.FirstConflict() is not null)
            throw new InvalidOperationException("An older bindings.json did not migrate the new alternates safely.");

        bindings = InputBindings.CreateDefault();
        (mouseSteering, _) = saved;
        rebindingAction = null;
        bindingNotice = "";
        lastKeyboard = default;
        navCooldown = 0;
        Console.WriteLine($"{InputBindings.Actions.Length} key actions: arrows, S, M, F6, digits, Enter and Page keys rebind, " +
            "share keys across flight and deck contexts, reject conflicts, clear with Delete and round-trip.");
    }
}
