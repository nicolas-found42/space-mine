using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawUtilityMount(RigKit kit, Vector2 center, Vector2 forward, Vector2 side, float size)
    {
        if (kit == RigKit.Empty) return;
        var rail = center + forward * .055f + side * .27f;
        var end = rail + side * .09f;
        draw.Line(rail - side * .08f, end, Ink.Border, size * .065f);
        draw.Line(rail - side * .08f, end, Ink.Dim, size * .023f);
        switch (kit)
        {
            case RigKit.Radiator:
            case RigKit.Brake:
                for (var i = -1; i <= 1; i++)
                {
                    var fin = rail + forward * (i * .04f);
                    draw.Line(fin, fin + side * .105f - forward * (kit == RigKit.Brake ? .075f : 0), Ink.Text, size * .021f);
                }
                break;
            case RigKit.Aperture:
            case RigKit.Winch:
                draw.Circle(end, size * .049f, kit == RigKit.Aperture ? Ink.Mint : Ink.Amber, size * .018f, 12);
                break;
            default:
                draw.Line(end - forward * .054f, end + forward * .054f,
                    kit == RigKit.Charger ? Ink.Mint : Ink.Amber, size * .044f);
                break;
        }
    }

    private void DrawRigs()
    {
        var pair = Draft.Rigs;
        var limit = RigPair.Limit(mockup.Hull);
        Label($"CALIBRATION {pair.Calibration()}/{limit}   ·   {pair.Mass()} T   ·   {pair.Draw()} POWER   ·   {pair.Price()} CR",
            62, 355, pair.Calibration() > limit ? Ink.Red : Ink.Amber);
        Label("Select a mount again to release it. One of each kit per ship.", 62, 387);
        var y = 418;
        foreach (var kit in RigPair.Kits)
        {
            if (kit == RigKit.Empty) continue;
            var spec = RigPair.Spec(kit);
            Label(spec.Name, 62, y + 10, Ink.Text);
            Label(spec.Effect, 229, y + 10);
            Label($"{spec.Calibration} CAL  {spec.Draw} PWR  {spec.Price} CR", 537, y + 10, Ink.Amber);
            void Mount(bool left)
            {
                var mounted = (left ? pair.Port : pair.Starboard) == kit;
                var next = mounted ? RigKit.Empty : kit;
                var other = left ? pair.Starboard : pair.Port;
                if (other == kit) other = RigKit.Empty;
                Draft = Draft with { Rigs = left ? new(next, other) : new(other, next) };
            }
            Button(new(748, y, 96, 35), "PORT", () => Mount(true), true, pair.Port == kit);
            Button(new(852, y, 113, 35), "STARBOARD", () => Mount(false), true, pair.Starboard == kit);
            y += 43;
        }
        Label($"PORT   {RigPair.Spec(pair.Port).Name}   /   STARBOARD   {RigPair.Spec(pair.Starboard).Name}", 62, 686, Ink.Text);
    }
}
