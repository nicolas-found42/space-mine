using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Velocity steering turns sideways mouse travel into a virtual stick: moving right deflects it right,
    // the deflection sets the turn rate, and drag returns it to centre once the mouse rests.
    private static readonly int[] MouseSensitivitySteps = [50, 75, 100, 150, 200];
    private const float MouseStickTravel = 160f;  // logical pixels for full deflection at 100%
    private const float MouseStickReturn = 3.2f;  // exponential return to centre, per second
    private float mouseStick;
    private float lastStickX;
    private bool mouseStickEngaged;

    private void CycleMouseSensitivity()
    {
        var next = Array.FindIndex(MouseSensitivitySteps, step => step > settings.MouseSensitivityPercent);
        settings.MouseSensitivityPercent = MouseSensitivitySteps[next < 0 ? 0 : next];
        SaveSettingsQuietly();
    }

    private float MouseStickTurn(bool engaged, float elapsed)
    {
        if (!engaged)
        {
            // Reset so the first sample after re-engaging cannot jump by the distance travelled meanwhile.
            mouseStickEngaged = false;
            return mouseStick = 0;
        }
        if (mouseStickEngaged)
            mouseStick += (cursor.X - lastStickX) * settings.MouseSensitivityPercent / 100f / MouseStickTravel;
        mouseStickEngaged = true;
        lastStickX = cursor.X;
        mouseStick = Math.Clamp(mouseStick * MathF.Exp(-MouseStickReturn * elapsed), -1f, 1f);
        if (MathF.Abs(mouseStick) < .02f) mouseStick = 0;
        return mouseStick;
    }

    // A short bar under the ship shows the stick's deflection, so the pilot can see it settle.
    private void DrawMouseStick()
    {
        if (!mouseStickEngaged || campaign.Flagship.Docked) return;
        var ship = campaign.Flagship;
        var center = Project(ship.Position);
        var y = center.Y - FlightHudOffset + Campaign.ShipRadius(ship) * 2.45f * FlightZoom + 12;
        const float half = 34;
        draw.Rect(center.X - half, y, half * 2, 2, Ink.Alpha(Ink.Dim, 120));
        draw.Rect(center.X - 1, y - 3, 2, 8, Ink.Alpha(Ink.Dim, 160));
        var tip = center.X + mouseStick * half;
        draw.Rect(Math.Min(center.X, tip), y - 1, MathF.Abs(tip - center.X), 4, Cyan);
        draw.Rect(tip - 2, y - 4, 4, 10, Ink.Text);
    }
}
