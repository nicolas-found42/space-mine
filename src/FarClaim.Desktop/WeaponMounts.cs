using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Color MountShadow = new(18, 22, 25);
    private static readonly Color MountSteel = new(140, 150, 148);
    private static readonly Color MountEdge = new(186, 181, 164);
    private static readonly Color MountCopper = new(156, 116, 76);

    private static (Vector2 Tool, Vector2 Gun) WeaponSockets(Ship ship)
    {
        var layout = ship.Fit.Frame.Layout;
        if (!layout.Custom)
        {
            // Keep the short mining keel inside the swept shoulders. Long armored
            // prows carry the cutter farther forward, clear of the dorsal gun.
            var station = ship.Hull switch
            {
                Hull.Miner => .238f, Hull.Rig => .262f, Hull.Escort => .285f,
                Hull.Hauler => .344f, _ => .329f
            };
            return (new(station, 0), new(ship.Hull == Hull.Miner ? -.006f : .031f, 0));
        }
        // The bow keel cell is always occupied. The bridge may have moved off the center trunk.
        var bow = HullFootprint.Offset(HullLayout.Bow).X * .151f;
        var gun = layout.BridgeCell == HullLayout.Bridge ? -.058f : .015f;
        return (new(bow + .064f, 0), new(gun, 0));
    }

    private static float CutterHeadReach(Module module) => module switch
    {
        Module.DeepBeam => .184f,
        Module.ForkCutter => .175f,
        Module.VeinSieve => .139f,
        Module.HaulBeam => .155f,
        Module.StarterBeam => .104f,
        _ => .142f
    };

    // Core starts mining rays thirteen world units along the heading. Trim only along that
    // original ray so the additive effect starts beyond the physical work head.
    private static float CutterTipDistance(Ship ship) =>
        MathF.Max(0, (WeaponSockets(ship).Tool.X + CutterHeadReach(ship.Fit.Beam)) * FlagshipHullScale(ship) - 13f);

    private static float FlagshipHullScale(Ship ship) => Campaign.ShipRadius(ship) * 3.55f;

    private void DrawShipWeapons(Ship ship, Fitting fit, Vector2 center, Vector2 forward, Vector2 across, float size,
        bool detail, bool live)
    {
        var (tool, gun) = WeaponSockets(ship);
        var layout = ship.Fit.Frame.Layout;
        var armor = Ink.Mix(new Color(185, 194, 198), Procedural.Pigment(fit.Paintwork.Hull,
            Procedural.Banners[(int)ship.Banner]), fit.Paintwork.Hull == Paint.Factory ? .13f : .40f);
        var accent = Ink.Mix(Procedural.Pigment(fit.Paintwork.Trim, Procedural.Banners[(int)ship.Banner]), MountCopper, .60f);
        Vector2 At(Vector2 point) => center + forward * point.X + across * point.Y;
        var gunOffline = live && (Campaign.OverheatOutputMultiplier(ship, Slot.Gun) <= 0 ||
            Campaign.SubsystemOutput(ship, Subsystem.Gun) <= 0);
        DrawGunMount(ship, fit.Gun, At(gun), forward, across, size, accent, armor, detail, live, false, gunOffline);

        var toolOffline = live && Campaign.OverheatOutputMultiplier(ship, Slot.Beam) <= 0;
        var pulse = live ? effects.ToolCue(ship.Id) : 0f;
        var cutter = new MountPainter(draw, art.FittingPlate(MountPart.Strut), At(tool), forward, across, size, detail);
        if (!layout.Custom && (ship.Banner == Banner.Vesper || ship.Hull is Hull.Miner or Hull.Rig))
        {
            // An interrupted or absent center trunk needs a crossmember anchored in the real loft.
            DrawRailYoke(ship, cutter, ship.Hull == Hull.Miner ? .30f : .50f, tool.X, -.024f);
        }
        else cutter.Strut(-.098f, 0, .016f, 0, .075f, MountShadow);

        // The actual fork rays are ten world units either side of the keel.
        // Workshop previews keep the flagship's normalized mount spacing.
        var worldScale = live ? size : FlagshipHullScale(ship);
        var forkHalfSpan = 10f / worldScale;
        DrawCutterHead(cutter, fit.Beam, forkHalfSpan, accent, pulse, toolOffline && pulse <= 0);

        // Hull lips cover the shank only. The open fork and inward-facing
        // haul jaws end beyond the lip, including on a bare three-cell keel.
        var shroud = ship.Hull == Hull.Miner ? .187f : .155f;
        draw.Sprite(art.FittingPlate(MountPart.Cowling), At(tool) - forward * .033f,
            size * shroud, size * (layout.Custom ? .128f : .151f), MathF.Atan2(forward.Y, forward.X), armor);

        if (fit.Frame.AuxiliaryGun is not { } auxiliary) return;
        var service = HullFootprint.Offset(layout.ServiceCell);
        var root = new Vector2(service.X, service.Y) * .151f;
        var simulationOffset = .65f * Campaign.ShipRadius(ship) / worldScale;
        var socket = new Vector2(root.X, MathF.CopySign(simulationOffset, root.Y));
        var sleeve = new MountPainter(draw, art.FittingPlate(MountPart.Strut), At(root), forward, across, size, detail);
        sleeve.Strut(-.028f, 0, 0, socket.Y - root.Y, .072f, accent);
        DrawGunMount(ship, auxiliary, At(socket), forward, across, size, accent, armor, detail, live, true, gunOffline);
    }

    private static void DrawRailYoke(Ship ship, MountPainter mount, float station, float pivot, float grip)
    {
        for (var side = -1; side <= 1; side += 2)
        {
            var rail = Procedural.StockFrameSocket(ship.Banner, ship.Hull, side, station);
            mount.Strut(rail.X - pivot, rail.Y, grip, side * .023f, .063f, MountShadow);
            mount.Strut(rail.X - pivot, rail.Y, grip, side * .023f, .049f, MountSteel);
            mount.Strut(rail.X - pivot - .010f, rail.Y, grip - .012f, side * .023f, .009f, MountCopper);
            mount.Plate(rail.X - pivot - .032f, rail.X - pivot + .030f, rail.Y, .056f, MountSteel);
            mount.Stroke(rail.X - pivot - .010f, rail.Y, rail.X - pivot + .008f, rail.Y, .012f, MountShadow);
        }
    }

    private void DrawCutterHead(MountPainter head, Module module, float forkHalfSpan, Color accent, float pulse, bool offline)
    {
        var lamp = MountLamp(module, Ink.Amber, pulse, offline);
        var reach = CutterHeadReach(module);
        head.Plate(-.065f, .040f, 0, .083f, MountSteel);
        head.Stroke(-.048f, 0, .011f, 0, .035f, MountShadow);
        head.Stroke(-.040f, 0, .016f, 0, .012f, lamp);
        if (module == Module.ForkCutter)
        {
            // End the common saddle before the fork opens, preserving the gap at contact scale.
            head.Strut(.012f, -.025f, .077f, -forkHalfSpan, .045f, accent);
            head.Strut(.012f, .025f, .077f, forkHalfSpan, .045f, accent);
            // The centered assay ray uses the small aperture inside the fork's saddle.
            head.Plate(.016f, .058f, 0, .042f, MountSteel);
            head.Stroke(.036f, 0, .061f, 0, .016f, offline ? MountShadow : MountCopper);
            for (var side = -1; side <= 1; side += 2)
            {
                var y = side * forkHalfSpan;
                head.Plate(.065f, reach - .005f, y, .042f, MountSteel);
                head.Stroke(.112f, y, .172f, y, .017f, MountShadow);
                head.Stroke(.153f, y, reach, y, .018f, lamp);
            }
        }
        else if (module == Module.VeinSieve)
        {
            head.Plate(.024f, reach, 0, .123f, MountSteel);
            head.Stroke(.082f, -.044f, .082f, .044f, .062f, MountShadow);
            for (var i = -1; i <= 1; i++)
            {
                var y = i * .035f;
                head.Stroke(.084f, y, reach, y, .020f, lamp);
            }
        }
        else if (module == Module.HaulBeam)
        {
            head.Strut(.013f, -.025f, .083f, -.066f, .042f, MountSteel);
            head.Strut(.013f, .025f, .083f, .066f, .042f, MountSteel);
            for (var side = -1; side <= 1; side += 2)
            {
                head.Strut(.071f, side * .065f, reach, side * .044f, .036f, MountSteel);
                head.Stroke(.083f, side * .049f, .148f, side * .029f, .015f, lamp);
            }
        }
        else
        {
            // Starter has a short single collar. Split has a broad divided throat and Deep a long focus sleeve.
            var width = module == Module.SplitBeam ? .092f : .065f;
            head.Plate(.016f, reach - .025f, 0, width, MountSteel);
            head.Plate(reach - .036f, reach, 0, width + .008f, accent);
            head.Stroke(.038f, 0, reach - .032f, 0, .018f, MountShadow);
            head.Stroke(reach - .030f, 0, reach, 0, width * .67f, MountShadow);
            if (module == Module.SplitBeam)
            {
                head.Stroke(reach - .024f, -.020f, reach, -.020f, .016f, lamp);
                head.Stroke(reach - .024f, .020f, reach, .020f, .016f, lamp);
            }
            else head.Stroke(reach - .023f, 0, reach, 0, .024f, lamp);
        }
        if (offline)
            head.Stroke(-.02f, -.041f, -.02f, .041f, .015f, MountCopper);
    }

    private Color MountLamp(Module module, Color fallback, float pulse, bool offline) =>
        offline ? MountShadow : Ink.Mix(MountSteel, FlightEffects.ToolColor(module, fallback),
            .37f + pulse * (settings.LowFlash ? .22f : .60f));

    private void DrawGunMount(Ship ship, Module module, Vector2 pivot, Vector2 forward, Vector2 across, float size,
        Color accent, Color armor, bool detail, bool live, bool auxiliary, bool offline)
    {
        var bed = new MountPainter(draw, art.FittingPlate(MountPart.Strut), pivot, forward, across, size, detail);
        if (!auxiliary && ship.Banner == Banner.Vesper && !ship.Fit.Frame.Layout.Custom &&
            ship.Hull is Hull.Rig or Hull.Miner)
            DrawRailYoke(ship, bed, -.09f, WeaponSockets(ship).Gun.X, -.022f);
        var heading = MathF.Atan2(forward.Y, forward.X);
        var scale = auxiliary ? .63f : ship.Fit.Frame.Layout.Custom ? .66f : ship.Hull == Hull.Rig ? .71f : .78f;
        var diameter = size * scale * .190f;
        draw.Sprite(art.FittingPlate(MountPart.Turntable), pivot, diameter, diameter, heading, armor);

        var kick = 0f;
        var aim = forward;
        if (live && effects.TryWeaponCue(ship.Id, auxiliary, out var direction, out var strength))
        {
            aim = direction * size;
            kick = strength;
        }
        var recoil = reducedMotion ? 0f : kick * .026f;
        aim *= scale;
        var head = new MountPainter(draw, art.FittingPlate(MountPart.Strut), pivot - aim * recoil, aim, new(-aim.Y, aim.X), size * scale, detail);
        var lamp = MountLamp(module, Ink.Amber, kick, offline && kick <= 0);
        head.Plate(-.047f, .060f, 0, .081f, MountSteel);
        if (detail)
        {
            // Ventilation slit and two striped capacitors recessed into the moving breech.
            head.Stroke(-.029f, 0, .035f, 0, .013f, MountShadow);
            for (var side = -1; side <= 1; side += 2)
            {
                head.Plate(-.029f, .026f, side * .024f, .018f, accent);
                head.Stroke(-.018f, side * .024f, -.009f, side * .024f, .011f, MountEdge);
            }
        }
        var muzzle = .148f;
        var boreSpacing = 0f;
        var centerBore = true;
        switch (module)
        {
            case Module.ArcLance:
                muzzle = .171f;
                boreSpacing = .024f;
                centerBore = false;
                for (var side = -1; side <= 1; side += 2)
                {
                    var y = side * .024f;
                    head.Plate(.024f, .171f, y, .027f, MountEdge);
                    head.Stroke(.109f, y, .155f, y, .011f, MountShadow);
                }
                head.Stroke(-.009f, -.027f, -.009f, .027f, .018f,
                    MountLamp(module, Ink.Cyan, kick, offline && kick <= 0));
                break;
            case Module.Scattergun:
                muzzle = .125f;
                boreSpacing = .034f;
                head.Plate(.023f, .123f, 0, .122f, MountSteel);
                for (var bore = -1; bore <= 1; bore++)
                    head.Stroke(.077f, bore * .034f, .125f, bore * .034f, .021f, MountShadow);
                head.Stroke(.041f, -.053f, .041f, .053f, .018f, accent);
                break;
            case Module.PrismDriver:
                muzzle = .137f;
                head.Strut(.042f, -.034f, .120f, -.053f, .030f, MountSteel);
                head.Strut(.042f, .034f, .120f, .053f, .030f, MountSteel);
                head.Stroke(.047f, 0, .136f, 0, .042f, MountShadow);
                head.Stroke(.081f, -.020f, .137f, 0, .018f, lamp);
                head.Stroke(.081f, .020f, .137f, 0, .018f, lamp);
                break;
            case Module.StasisOrb:
                muzzle = .126f;
                head.Plate(.047f, .134f, 0, .105f, MountSteel);
                head.Stroke(.058f, 0, .126f, 0, .074f, MountShadow);
                if (detail)
                    draw.Circle(head.At(.092f, 0), size * scale * .032f, lamp, size * scale * .014f, 8);
                else
                    head.Stroke(.068f, 0, .120f, 0, .026f, lamp);
                break;
            case Module.ShieldLeech:
                muzzle = .138f;
                for (var side = -1; side <= 1; side += 2)
                {
                    head.Strut(.028f, side * .025f, .092f, side * .057f, .030f, MountSteel);
                    head.Strut(.091f, side * .057f, .138f, side * .021f, .029f, lamp);
                }
                break;
            default:
                head.Plate(.025f, .142f, 0, .036f, MountEdge);
                head.Plate(.114f, .146f, 0, .054f, MountSteel);
                head.Stroke(.116f, 0, .148f, 0, .029f, MountShadow);
                break;
        }

        // The rooted armored cheeks sit above the moving breech. Keep the
        // muzzle and flash clear of the fixed half of the joint at any aim.
        draw.Sprite(art.FittingPlate(MountPart.Cheeks), pivot, diameter, diameter * .91f, heading, armor);
        if (kick > 0)
        {
            var soft = settings.LowFlash || settings.FieldLegibility;
            var flash = Ink.Alpha(Ink.Mix(lamp, MountEdge, .35f), (int)(kick * (soft ? 115 : 208)));
            var end = muzzle + (soft ? 0 : .027f * kick);
            if (centerBore)
                head.Stroke(muzzle - .015f, 0, end, 0, .023f, flash);
            if (boreSpacing > 0)
            {
                head.Stroke(muzzle - .015f, -boreSpacing, end, -boreSpacing, .016f, flash);
                head.Stroke(muzzle - .015f, boreSpacing, end, boreSpacing, .016f, flash);
            }
        }
        else if (offline)
            head.Stroke(.016f, -.034f, .016f, .034f, .019f, MountShadow);
    }

    // A mount is described in the same local axes for the deck, work head and articulated gun.
    private readonly struct MountPainter(Drawing draw, Texture2D bevel, Vector2 origin, Vector2 forward,
        Vector2 across, float size,
        bool detail)
    {
        public Vector2 At(float x, float y) => origin + forward * x + across * y;

        public void Stroke(float x1, float y1, float x2, float y2, float width, Color color) =>
            draw.Line(At(x1, y1), At(x2, y2), color, size * width);

        public void Plate(float aft, float nose, float y, float width, Color color)
        {
            Strut(aft, y, nose, y, width, color);
            var length = nose - aft;
            if (detail && length > width * 1.18f)
                Stroke(aft + length * .22f, y + width * .23f, nose - length * .22f, y + width * .23f,
                    MathF.Min(.010f, width * .16f), Ink.Mix(color, MountShadow, .48f));
        }

        public void Strut(float x1, float y1, float x2, float y2, float width, Color face)
        {
            var start = At(x1, y1);
            var end = At(x2, y2);
            var direction = end - start;
            draw.Sprite(bevel, (start + end) * .5f, direction.Length(), width * size,
                MathF.Atan2(direction.Y, direction.X), face);
        }
    }
}
