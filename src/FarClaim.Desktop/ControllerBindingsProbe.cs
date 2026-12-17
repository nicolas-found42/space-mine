using FarClaim.Core;
using Microsoft.Xna.Framework.Input;
using Btn = Microsoft.Xna.Framework.Input.Buttons;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Runs on the controller page after the Survey/Cut swap: binds by pressing a stick click and an
    // analog trigger, refuses View, cancels with Start, and checks that the D-pad binds instead of moving focus.
    private void ProbeControllerCapture(Action<string> click)
    {
        void Pad(GamePadState state) => ReadInput(Campaign.StepTime, default, default, true, state);
        GamePadState Held(Btn buttons) => new(default, default, 0, 0, buttons);
        void Press(GamePadState state)
        {
            Pad(Held(0));
            Pad(state);
            Pad(Held(0));
        }

        click("FLIGHT BUTTON Fire");
        Press(Held(Btn.RightStick));
        if (FlightKey(Btn.RightTrigger) != "R3" ||
            FlightKey(Btn.RightStick) != "RT" ||
            !FlightDown(Held(Btn.RightStick), Btn.RightTrigger))
            throw new InvalidOperationException($"Fire did not take R3 from Retro burn: {padBindingNotice}.");

        click("FLIGHT BUTTON Berth");
        Press(new GamePadState(default, default, .5f, 0, 0));
        if (FlightKey(Btn.A) != "LT" || FlightKey(Btn.X) != "A" ||
            !FlightDown(new GamePadState(default, default, .5f, 0, 0), Btn.A) ||
            !padBindingNotice.Contains("SURVEY MOVED TO A", StringComparison.Ordinal))
            throw new InvalidOperationException($"Berth did not take the analog left trigger from Survey: {padBindingNotice}.");

        click("FLIGHT BUTTON Jump");
        Press(Held(Btn.Back));
        if (pendingPadSwap != Btn.B || !padBindingNotice.StartsWith("VIEW IS RESERVED", StringComparison.Ordinal))
            throw new InvalidOperationException("View was not refused as a flight button.");
        Press(Held(Btn.Start));
        if (pendingPadSwap is not null || deck != Deck.Settings || FlightKey(Btn.B) != "B")
            throw new InvalidOperationException("Start did not cancel the armed row while staying in Settings.");

        click("FLIGHT BUTTON Brake");
        var focused = focus;
        Press(Held(Btn.DPadDown));
        if (focus != focused || FlightKey(Btn.LeftShoulder) != "DOWN" ||
            FlightKey(Btn.DPadDown) != "LB")
            throw new InvalidOperationException("The D-pad moved focus instead of binding Brake.");

        if (bindings.FlightButtons.Values.Distinct().Count() != InputBindings.FlightActions.Length)
            throw new InvalidOperationException("Controller rebinding left a button on two actions.");
        var profile = Path.Combine(probeDirectory!, "probe.pad.bindings.json");
        bindings.Save(profile);
        var loaded = InputBindings.Load(profile);
        if (loaded.FlightButtons[Btn.A] != Btn.LeftTrigger ||
            loaded.FlightButtons[Btn.RightTrigger] != Btn.RightStick)
            throw new InvalidOperationException("Captured controller buttons did not round-trip.");
        Console.WriteLine($"Controller capture: Fire→R3, Berth→LT (analog), Brake→DOWN with focus held; View refused, Start cancelled. {padBindingNotice}");
    }
}
