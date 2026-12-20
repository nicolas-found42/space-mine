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
        if (!layout.Custom) return ShipAssembly.Resolve(ship.Hull, ship.Fit.Frame.Sections).Hardpoints();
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
        // Unfitted hulls have no equipment to index into the hardware sheet.
        if (fit == default) return;
        var (tool, gun) = WeaponSockets(ship);
        var layout = ship.Fit.Frame.Layout;
        var armor = Ink.Mix(new Color(185, 194, 198), Procedural.Pigment(fit.Paintwork.Hull,
            Procedural.Banners[(int)ship.Banner]), fit.Paintwork.Hull == Paint.Factory ? .13f : .40f);
        var accent = Ink.Mix(Procedural.Pigment(fit.Paintwork.Trim, Procedural.Banners[(int)ship.Banner]), MountCopper, .60f);
        Vector2 At(Vector2 point) => center + forward * point.X + across * point.Y;
        var gunOffline = live && (Campaign.OverheatOutputMultiplier(ship, Slot.Gun) <= 0 ||
            Campaign.SubsystemOutput(ship, Subsystem.Gun) <= 0);
        var bank = Catalog.Mounts(ship);
        var worldScale = live ? size : FlagshipHullScale(ship);
        // A stock or sectioned hull has its gun barbettes and cutter cowlings cast into the keel, so only the
        // moving receiver and emitter are drawn. A panel grid has no castings and keeps the bolted fittings.
        var seated = !layout.Custom;
        var keel = ShipAssembly.Resolve(ship.Hull, ship.Fit.Frame.Sections);
        for (var i = 0; i < bank.Guns; i++)
        {
            var offset = seated ? keel.GunSlot(i) : bank.GunOffset(i) * Campaign.ShipRadius(ship) / worldScale;
            var foot = At(gun) + across * offset;
            if (offset != 0 && !seated) draw.Line(At(gun), foot, MountSteel, size * .048f);
            DrawGunMount(ship, fit.Gun, foot, forward, size, armor, detail, live, false, gunOffline, seated);
        }

        var toolOffline = live && Campaign.OverheatOutputMultiplier(ship, Slot.Beam) <= 0;
        var pulse = live ? effects.ToolCue(ship.Id) : 0f;
        var span = bank.Cutters == 1 ? 1f : .67f;
        for (var i = 0; i < bank.Cutters; i++)
        {
            var foot = At(tool) + across * (seated ? keel.ToolSlot(i) : bank.CutterOffset(i) / worldScale);
            if (bank.Cutters > 1 && !seated)
                draw.Line(At(tool) - forward * .06f, foot - forward * .06f, MountSteel, size * .05f);
            var cutter = new MountPainter(draw, art.FittingPlate(MountPart.Strut), foot, forward, across * span, size * span, detail);
            if (!seated) cutter.Strut(-.098f, 0, .016f, 0, .075f, MountShadow);
            var forkSpan = bank.Cutters == 1 ? 10f / worldScale : .055f;
            var idle = toolOffline && pulse <= 0;
            if (fit.Beam is Module.ForkCutter or Module.HaulBeam or Module.VeinSieve)
                DrawCutterHead(cutter, fit.Beam, forkSpan, accent, pulse, idle, seated ? armor : MountSteel);
            else
            {
                // The outer edge of each emitter sits 42% of a cell ahead of its bearing.
                var reach = CutterHeadReach(fit.Beam);
                draw.Sprite(art.Hardpoint(fit.Beam, ship.Banner, fit.Paintwork), foot, size * reach / .42f, size * .35f * span,
                    MathF.Atan2(forward.Y, forward.X), idle ? MountSteel : Color.White);
                if (pulse > 0)
                    cutter.Stroke(reach - .022f, 0, reach, 0, .029f, MountLamp(fit.Beam, Ink.Amber, pulse, false));
            }
            if (!seated)
                draw.Sprite(art.FittingPlate(MountPart.Cowling), foot - forward * .033f,
                    size * .155f, size * span * .128f, MathF.Atan2(forward.Y, forward.X), armor);
        }

        if (fit.Frame.AuxiliaryGun is not { } auxiliary) return;
        var service = HullFootprint.Offset(layout.ServiceCell);
        var root = new Vector2(service.X, service.Y) * .151f;
        var simulationOffset = .65f * Campaign.ShipRadius(ship) / worldScale;
        var socket = new Vector2(root.X, MathF.CopySign(simulationOffset, root.Y));
        var sleeve = new MountPainter(draw, art.FittingPlate(MountPart.Strut), At(root), forward, across, size, detail);
        sleeve.Strut(-.028f, 0, 0, socket.Y - root.Y, .072f, accent);
        DrawGunMount(ship, auxiliary, At(socket), forward, size, armor, detail, live, true, gunOffline, false);
    }

    private void DrawCutterHead(MountPainter head, Module module, float forkHalfSpan, Color accent, float pulse, bool offline,
        Color steel)
    {
        var lamp = MountLamp(module, Ink.Amber, pulse, offline);
        var reach = CutterHeadReach(module);
        head.Plate(-.065f, .040f, 0, .083f, steel);
        head.Stroke(-.048f, 0, .011f, 0, .035f, MountShadow);
        head.Stroke(-.040f, 0, .016f, 0, .012f, lamp);
        if (module == Module.ForkCutter)
        {
            // End the common saddle before the fork opens, preserving the gap at contact scale.
            head.Strut(.012f, -.025f, .077f, -forkHalfSpan, .045f, accent);
            head.Strut(.012f, .025f, .077f, forkHalfSpan, .045f, accent);
            // The centered assay ray uses the small aperture inside the fork's saddle.
            head.Plate(.016f, .058f, 0, .042f, steel);
            head.Stroke(.036f, 0, .061f, 0, .016f, offline ? MountShadow : MountCopper);
            for (var side = -1; side <= 1; side += 2)
            {
                var y = side * forkHalfSpan;
                head.Plate(.065f, reach - .005f, y, .042f, steel);
                head.Stroke(.112f, y, .172f, y, .017f, MountShadow);
                head.Stroke(.153f, y, reach, y, .018f, lamp);
            }
        }
        else if (module == Module.VeinSieve)
        {
            head.Plate(.024f, reach, 0, .123f, steel);
            head.Stroke(.082f, -.044f, .082f, .044f, .062f, MountShadow);
            for (var i = -1; i <= 1; i++)
            {
                var y = i * .035f;
                head.Stroke(.084f, y, reach, y, .020f, lamp);
            }
        }
        else if (module == Module.HaulBeam)
        {
            head.Strut(.013f, -.025f, .083f, -.066f, .042f, steel);
            head.Strut(.013f, .025f, .083f, .066f, .042f, steel);
            for (var side = -1; side <= 1; side += 2)
            {
                head.Strut(.071f, side * .065f, reach, side * .044f, .036f, steel);
                head.Stroke(.083f, side * .049f, .148f, side * .029f, .015f, lamp);
            }
        }
        if (offline)
            head.Stroke(-.02f, -.041f, -.02f, .041f, .015f, MountCopper);
    }

    private Color MountLamp(Module module, Color fallback, float pulse, bool offline) =>
        offline ? MountShadow : Ink.Mix(MountSteel, FlightEffects.ToolColor(module, fallback),
            .37f + pulse * (settings.LowFlash ? .22f : .60f));

    private void DrawGunMount(Ship ship, Module module, Vector2 pivot, Vector2 forward, float size,
        Color armor, bool detail, bool live, bool auxiliary, bool offline, bool seated)
    {
        var heading = MathF.Atan2(forward.Y, forward.X);
        var scale = auxiliary ? .63f : Catalog.Mounts(ship).Guns > 1 ? .57f : ship.Fit.Frame.Layout.Custom ? .66f : ship.Hull == Hull.Rig ? .71f : .78f;
        var diameter = size * scale * .190f;
        // A seated receiver turns inside the keel's barbette ring; a bolted one needs its own turntable.
        if (!seated) draw.Sprite(art.FittingPlate(MountPart.Turntable), pivot, diameter, diameter, heading, armor);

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
        draw.Sprite(art.Hardpoint(module, ship.Banner, ship.Fit.Paintwork), pivot - aim * recoil, size * scale * .42f, size * scale * .42f,
            MathF.Atan2(aim.Y, aim.X), offline && kick <= 0 ? MountSteel : Color.White);
        var muzzle = module switch
        {
            Module.ArcLance => .185f, Module.Scattergun => .153f, Module.Coilgun => .176f, _ => .164f
        };
        var boreSpacing = module switch
        {
            Module.ArcLance => .025f, Module.Scattergun => .038f, Module.ShieldLeech => .017f, _ => 0f
        };
        var centerBore = module is not (Module.ArcLance or Module.ShieldLeech);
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
