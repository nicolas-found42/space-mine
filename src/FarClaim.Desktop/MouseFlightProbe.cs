using System.Text.Json;
using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Velocity steering must ignore where the cursor rests, turn with sideways travel, scale with
    // sensitivity, settle back to centre, and give the bow back to the cursor while cursor aim is held.
    private void ProbeMouseVelocitySteering()
    {
        var ship = campaign.Flagship;
        var saved = (settings.MouseVelocitySteering, settings.MouseSensitivityPercent, mouseSteering);
        if (saved.MouseVelocitySteering || saved.MouseSensitivityPercent != 100)
            throw new InvalidOperationException("Mouse steering should default to point-to-aim at 100% sensitivity.");
        var wheel = lastMouse.ScrollWheelValue;
        navCooldown = 0;
        void Frame(int x, params Keys[] keys) => ReadInput(Campaign.StepTime, new KeyboardState(keys), ProbePointer(x, 420, wheel), true);
        void Settle()
        {
            ship.Velocity = default;
            ship.TurnSpeed = 0;
            ship.Heading = 0;
        }

        mouseSteering = true;
        settings.MouseVelocitySteering = true;
        Frame(300);
        Settle();
        for (var frame = 0; frame < 30; frame++) Frame(300);
        if (MathF.Abs(ship.Heading) > .01f || mouseStick != 0)
            throw new InvalidOperationException($"A resting cursor turned the ship in velocity mode: heading {ship.Heading}.");

        Frame(340);
        var light = mouseStick;
        Frame(380);
        if (light < .2f || mouseStick <= light || ship.TurnSpeed <= 0)
            throw new InvalidOperationException($"Moving the mouse right did not deflect the stick right: {light}, {mouseStick}, spin {ship.TurnSpeed}.");
        for (var frame = 0; frame < 150; frame++) Frame(380);
        if (mouseStick != 0 || ship.Heading <= .05f)
            throw new InvalidOperationException($"The stick did not turn and return to centre: stick {mouseStick}, heading {ship.Heading}.");
        var settled = ship.Heading;
        for (var frame = 0; frame < 30; frame++) Frame(380);
        if (MathF.Abs(ship.Heading - settled) > .01f) throw new InvalidOperationException("The ship kept turning after the stick centred.");

        settings.MouseSensitivityPercent = 200;
        Frame(420);
        if (MathF.Abs(mouseStick - 2 * light) > .03f)
            throw new InvalidOperationException($"200% sensitivity gave {mouseStick}, expected about {2 * light}.");
        Frame(300);
        if (mouseStick >= 0) throw new InvalidOperationException("Moving the mouse left did not deflect the stick left.");

        Frame(300, bindings.Get(Bind.CursorAim));
        Settle();
        for (var frame = 0; frame < 40; frame++) Frame(300, bindings.Get(Bind.CursorAim));
        if (mouseStickEngaged || MathF.Abs(ship.Heading) < .05f)
            throw new InvalidOperationException("Holding cursor aim did not point the bow at the cursor in velocity mode.");
        Frame(300);
        Frame(300);

        var path = Path.Combine(probeDirectory!, "probe.settings.json");
        new GameSettings { MouseVelocitySteering = true, MouseSensitivityPercent = 150 }.Save(path);
        var loaded = GameSettings.Load(path);
        if (!loaded.MouseVelocitySteering || loaded.MouseSensitivityPercent != 150)
            throw new InvalidOperationException("Mouse steering settings did not round-trip.");
        File.WriteAllText(path, JsonSerializer.Serialize(new { MouseSensitivityPercent = 0 }));
        if (GameSettings.Load(path).MouseSensitivityPercent != 50) throw new InvalidOperationException("Mouse sensitivity was not clamped.");

        (settings.MouseVelocitySteering, settings.MouseSensitivityPercent, mouseSteering) = saved;
        Frame(300);
        Settle();
        Console.WriteLine($"Velocity mouse steering: 40 px gave stick {light:0.00} (x2 at 200%), turned {settled:0.00} rad and re-centred; cursor aim still points the bow.");
    }

    private void ProbeMouseSteeringControls(Action<string> click)
    {
        click("MOUSE STEERING MODE");
        click("MOUSE SENSITIVITY");
        if (!settings.MouseVelocitySteering || settings.MouseSensitivityPercent != 150)
            throw new InvalidOperationException("Input options did not switch mouse steering mode and sensitivity.");
    }
}
