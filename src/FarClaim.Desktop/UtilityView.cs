using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawUtilityMount(RigKit kit, Vector2 center, Vector2 forward, Vector2 side, float size, bool offline, bool hot)
    {
        if (kit == RigKit.Empty) return;
        var rail = center + forward * .055f + side * .27f;
        var end = rail + side * .09f;
        draw.Line(rail - side * .08f, end, Ink.Border, size * .065f);
        draw.Line(rail - side * .08f, end, Ink.Dim, size * .023f);
        if (offline)
        {
            draw.Line(end - forward * .054f, end + forward * .054f, Ink.Dim, size * .044f);
            draw.Line(rail, end, Ink.Amber, size * .018f);
            return;
        }
        switch (kit)
        {
            case RigKit.Radiator:
            case RigKit.Brake:
                for (var i = -1; i <= 1; i++)
                {
                    var fin = rail + forward * (i * .04f);
                    if (kit == RigKit.Radiator && hot) fin += side * .05f + forward * (i * .03f);
                    draw.Line(fin, fin + side * .105f - forward * (kit == RigKit.Brake ? .075f : 0), Ink.Text, size * .021f);
                }
                break;
            case RigKit.Aperture:
                draw.Line(end - forward * .082f, end + forward * .082f, Ink.Mint, size * .026f);
                break;
            case RigKit.Winch:
                draw.Circle(end, size * .049f, Ink.Amber, size * .018f, 12);
                break;
            case RigKit.Charger:
                draw.Circle(end, size * .05f, Ink.Mint, size * .026f, 4);
                break;
            case RigKit.PointDefence:
                draw.Circle(end, size * .036f, Ink.Text, size * .022f, 8);
                draw.Line(end, end + forward * .07f + side * .03f, Ink.Amber, size * .02f);
                break;
            default:
                draw.Line(end - forward * .054f, end + forward * .054f,
                    Ink.Amber, size * .044f);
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
        // Seven kits share the rows above the online toggles at y 673, so rows step 36 rather than 43.
        var y = 418;
        foreach (var kit in RigPair.Kits)
        {
            if (kit == RigKit.Empty) continue;
            var spec = RigPair.Spec(kit);
            Label(spec.Name, 62, y + 7, Ink.Text);
            Label(spec.Effect, 229, y + 7);
            Label($"{spec.Calibration} CAL  {spec.Draw} PWR  {spec.Price} CR", 537, y + 7, Ink.Amber);
            void Mount(bool left)
            {
                var mounted = (left ? pair.Port : pair.Starboard) == kit;
                var next = mounted ? RigKit.Empty : kit;
                Draft = Draft with { Rigs = pair.Mount(left, next) };
            }
            Button(new(748, y, 96, 31), "PORT", () => Mount(true), true, pair.Port == kit);
            Button(new(852, y, 113, 31), "STARBOARD", () => Mount(false), true, pair.Starboard == kit);
            y += 36;
        }
        Button(new(62, 673, 180, 35), pair.PortOffline ? "PORT OFFLINE" : "PORT ONLINE", () =>
            Draft = Draft with { Rigs = pair with { PortOffline = !pair.PortOffline } }, pair.Port != RigKit.Empty, pair.PortOffline,
            disabledReason: "NO PORT RIG MOUNTED");
        Button(new(253, 673, 200, 35), pair.StarboardOffline ? "STARBOARD OFFLINE" : "STARBOARD ONLINE", () =>
            Draft = Draft with { Rigs = pair with { StarboardOffline = !pair.StarboardOffline } }, pair.Starboard != RigKit.Empty, pair.StarboardOffline,
            disabledReason: "NO STARBOARD RIG MOUNTED");
        Label("Offline saves power. Mass and calibration stay.", 470, 683);
    }
}
