using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawUtilityMount(RigKit kit, Vector2 center, Vector2 forward, Vector2 side, float size,
        bool offline, bool hot, Ship ship, bool dorsal = false)
    {
        if (kit == RigKit.Empty) return;
        var layout = ship.Fit.Frame.Layout;
        // Kits are cast in the hull's own enamel and trim so they read as part of the frame.
        var paint = ship.Fit.Paintwork;
        var banner = Procedural.Banners[(int)ship.Banner];
        var hull = Procedural.Pigment(paint.Hull, banner);
        var factory = paint.Hull == Paint.Factory;
        var well = new Color(13, 19, 25);
        var body = Ink.Mix(new Color(57, 70, 79), new Color(hull.R / 3, hull.G / 3, hull.B / 3), factory ? .25f : .55f);
        var edge = Ink.Mix(new Color(156, 161, 155), hull, factory ? .13f : .40f);
        var copper = Ink.Mix(new Color(161, 108, 65), Procedural.Pigment(paint.Trim, banner), .40f);
        var signal = offline ? new Color(90, 91, 83) : Ink.Mint;
        var across = new Vector2(-forward.Y, forward.X);
        var sign = Vector2.Dot(side, across) < 0 ? -1 : 1;
        Vector2 root;
        if (dorsal) root = center - forward * .17f - side * .098f;
        else if (layout.Custom)
        {
            var cell = UtilityFoot(layout, sign);
            var offset = HullFootprint.Offset(cell);
            root = center + (forward * offset.X + across * offset.Y + side * .22f) * .151f;
        }
        else
        {
            var socket = art.FrameSocket(ship, sign, -.19f);
            root = center + forward * socket.X + across * socket.Y;
        }

        // The two hinges meet inside the armor. The kit sits on the outer bearing just past the rail.
        var rail = root + side * .072f;
        var head = rail + side * .026f;
        void Stroke(Vector2 a, Vector2 b, float width, Color tint) => draw.Line(a, b, tint, size * width);
        Stroke(root - forward * .048f, root + forward * .048f, .089f, well);
        Stroke(root - forward * .041f, root + forward * .041f, .061f, body);
        Stroke(root, rail, .083f, well);
        Stroke(root, rail, .052f, body);
        Stroke(root - forward * .013f, rail - forward * .013f, .014f, edge);
        Stroke(rail - forward * .052f, rail + forward * .052f, .057f, well);
        Stroke(rail - forward * .044f, rail + forward * .044f, .034f, copper);

        switch (kit)
        {
            case RigKit.Radiator:
                // The three fins stay distinct when retracted. Only a powered, hot bank unfurls.
                for (var i = -1; i <= 1; i++)
                {
                    var foot = head + forward * (i * .039f);
                    var tip = foot + side * (!offline && hot ? .119f : .063f)
                        + forward * (!offline && hot ? i * .028f : 0);
                    Stroke(foot, tip, .030f, well);
                    Stroke(foot + side * .009f, tip, .018f, offline ? body : edge);
                    if (!offline && hot) Stroke(foot, foot + (tip - foot) * .56f, .012f, copper);
                }
                break;
            case RigKit.Brake:
                var heel = head - forward * .087f + side * .054f;
                var toe = head + forward * .047f + side * .031f;
                Stroke(heel, toe, .083f, well);
                Stroke(heel, toe, .057f, body);
                Stroke(heel + side * .023f, toe + side * .023f, .025f, offline ? body : edge);
                Stroke(heel, toe, .013f, copper);
                break;
            case RigKit.Aperture:
                Stroke(head - forward * .085f, head + forward * .085f, .080f, well);
                Stroke(head - forward * .075f, head + forward * .075f, .057f, body);
                Stroke(head - forward * .056f, head + forward * .056f, .028f, signal);
                Stroke(head - side * .023f, head + side * .023f, .017f, well);
                break;
            case RigKit.Winch:
                Stroke(head - forward * .057f, head + forward * .054f, .093f, well);
                Stroke(head - forward * .047f, head + forward * .045f, .067f, body);
                for (var rib = -1; rib <= 1; rib++)
                {
                    var wrap = head + forward * (rib * .022f);
                    Stroke(wrap - side * .035f, wrap + side * .035f, .014f, offline ? edge : copper);
                }
                break;
            case RigKit.Charger:
                Stroke(head - forward * .058f, head + forward * .061f, .086f, well);
                Stroke(head - forward * .049f, head + forward * .047f, .062f, body);
                Stroke(head - forward * .031f - side * .017f, head + forward * .027f - side * .017f, .018f, signal);
                Stroke(head - forward * .031f + side * .017f, head + forward * .027f + side * .017f, .018f, signal);
                break;
            case RigKit.PointDefence:
                var barrel = head + forward * .083f + side * .025f;
                Stroke(head - forward * .045f, head + forward * .035f, .081f, well);
                Stroke(head - forward * .035f, head + forward * .022f, .056f, body);
                Stroke(head, barrel, .038f, well);
                Stroke(head, barrel, .021f, offline ? body : edge);
                Stroke(barrel - forward * .018f, barrel, .026f, copper);
                break;
            case RigKit.Resonator:
                Stroke(head - forward * .063f, head + forward * .063f, .095f, well);
                Stroke(head - forward * .050f, head + forward * .050f, .062f, body);
                Stroke(head - forward * .051f + side * .042f, head - forward * .017f, .028f, edge);
                Stroke(head + forward * .051f + side * .042f, head + forward * .017f, .028f, edge);
                Stroke(head - forward * .029f - side * .021f, head + forward * .029f - side * .021f,
                    .013f, offline ? body : signal);
                break;
        }
    }

    private static int UtilityFoot(HullLayout layout, int side)
    {
        // Prefer an unused outboard panel near the aft half of the hull, then the outer edge of the
        // keel. The auxiliary collar and bridge keep their deck space even on a crowded fit.
        var best = HullLayout.Stern;
        var bestScore = int.MinValue;
        for (var cell = 0; cell < HullLayout.CellCount; cell++)
        {
            if (!layout.Occupied(cell) || cell == layout.BridgeCell) continue;
            var row = cell / HullLayout.Width - 1;
            if (row * side < 0 || row == 0 && layout.Occupied(cell + side * HullLayout.Width)) continue;
            var score = (row == side ? 6 : 0) - Math.Abs(cell % HullLayout.Width - 1) * 2;
            if (cell == layout.ServiceCell && layout.ServiceClear) score -= 10;
            if (score <= bestScore) continue;
            best = cell;
            bestScore = score;
        }
        return best;
    }

    private void DrawRigs()
    {
        var pair = Draft.Rigs;
        var limit = RigPair.Limit(mockup.Hull);
        var dorsal = Catalog.Mounts(mockup.Hull).Utilities == 3;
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
            Button(new(748, y, dorsal ? 62 : 96, 31), "PORT", () => Mount(true), true, pair.Port == kit);
            Button(new(dorsal ? 816 : 852, y, dorsal ? 67 : 113, 31), dorsal ? "STBD" : "STARBOARD", () => Mount(false), true, pair.Starboard == kit);
            if (dorsal)
                Button(new(889, y, 76, 31), "DORSAL", () =>
                    Draft = Draft with { Rigs = pair.MountDorsal(pair.Dorsal == kit ? RigKit.Empty : kit) },
                    true, pair.Dorsal == kit);
            y += 36;
        }
        Button(new(62, 673, 180, 35), pair.PortOffline ? "PORT OFFLINE" : "PORT ONLINE", () =>
            Draft = Draft with { Rigs = pair with { PortOffline = !pair.PortOffline } }, pair.Port != RigKit.Empty, pair.PortOffline,
            disabledReason: "NO PORT RIG MOUNTED");
        Button(new(253, 673, 200, 35), pair.StarboardOffline ? "STARBOARD OFFLINE" : "STARBOARD ONLINE", () =>
            Draft = Draft with { Rigs = pair with { StarboardOffline = !pair.StarboardOffline } }, pair.Starboard != RigKit.Empty, pair.StarboardOffline,
            disabledReason: "NO STARBOARD RIG MOUNTED");
        if (dorsal)
            Button(new(464, 673, 180, 35), pair.DorsalOffline ? "DORSAL OFFLINE" : "DORSAL ONLINE", () =>
                Draft = Draft with { Rigs = pair with { DorsalOffline = !pair.DorsalOffline } },
                pair.Dorsal != RigKit.Empty, pair.DorsalOffline, disabledReason: "NO DORSAL RIG MOUNTED");
        Label(dorsal ? "Offline saves power." : "Offline saves power. Mass and calibration stay.", dorsal ? 660 : 470, 683);
    }
}
