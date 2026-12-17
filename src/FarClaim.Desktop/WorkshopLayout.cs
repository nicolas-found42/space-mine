using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private (Bench Bench, Fitting Fit) footprintProbe;

    private void DrawHullLayout()
    {
        var frame = Draft.Frame;
        var layout = frame.Layout;
        draw.Head("Modular hull", 62, 353, 29, Ink.Text);
        Button(new(737, 352, 228, 39), "BACK TO FRAME", () => layoutPage = false);
        if (!layout.Custom)
        {
            Label("Lay connected panels around the drive, bridge and cutter mounts.", 62, 411);
            Button(new(62, 459, 280, 40), "START MODULAR HULL",
                () => Draft = Draft with { Frame = frame with { Layout = HullLayout.Starter } });
            return;
        }

        Label("STERN", 64, 412, Ink.Amber);
        Label("PROW", 548, 412, Ink.Amber);
        for (var i = 0; i < HullLayout.CellCount; i++)
        {
            var cell = i;
            var occupied = layout.Occupied(cell);
            var locked = cell is HullLayout.Stern or HullLayout.Bridge or HullLayout.Bow or 5 or 9;
            var text = cell switch
            {
                HullLayout.Stern => "DRIVE",
                _ when cell == layout.BridgeCell => "BRIDGE",
                HullLayout.Bow => "CUTTER",
                5 => "EXHAUST",
                9 => "CLEARANCE",
                _ => !occupied ? "+ PANEL" : layout.ServiceCell == cell ? "SERVICE" : "PANEL"
            };
            Button(new(62 + cell % 5 * 110, 443 + cell / 5 * 45, 103, 39), text,
                () => Draft = Draft with { Frame = frame with { Layout = layout.Toggle(cell) } }, !locked, occupied,
                disabledReason: cell is 5 or 9 ? "KEEP CLEAR FOR THE DRIVE AND CUTTER" : "FIXED KEEL MOUNT");
        }

        var supportsGun = mockup.Hull is not (Hull.Rig or Hull.Miner);
        var gunLabel = frame.AuxiliaryGun is { } gun ? Catalog.Part(gun).Name.ToUpperInvariant() : "AUXILIARY EMPTY";
        Button(new(632, 443, 333, 39), gunLabel, () =>
        {
            var guns = Catalog.ModulesForSlot(Slot.Gun);
            var index = 0;
            while (index < guns.Length && guns[index] != frame.AuxiliaryGun) index++;
            var next = index == guns.Length ? guns[0] : index + 1 < guns.Length ? (Module?)guns[index + 1] : null;
            Draft = Draft with { Frame = frame with { AuxiliaryGun = next } };
        }, supportsGun, frame.AuxiliaryGun.HasValue, disabledReason: "THIS HULL CANNOT TAKE THE RECOIL");
        Button(new(632, 489, 333, 39), "MOVE SERVICE TRUNK", () =>
        {
            for (var step = 1; step < HullLayout.CellCount; step++)
            {
                var next = layout with { ServiceCell = (byte)((layout.ServiceCell + step) % HullLayout.CellCount) };
                if (!next.ServiceClear) continue;
                Draft = Draft with { Frame = frame with { Layout = next } };
                return;
            }
        }, supportsGun, disabledReason: "THIS HULL CANNOT TAKE THE RECOIL");
        Button(new(632, 535, 333, 39), "MOVE BRIDGE", () =>
        {
            for (var step = 1; step < HullLayout.CellCount; step++)
            {
                var cell = (layout.BridgeCell + step) % HullLayout.CellCount;
                if (cell is HullLayout.Stern or HullLayout.Bow || !layout.Occupied(cell) ||
                    frame.AuxiliaryGun.HasValue && cell == layout.ServiceCell)
                    continue;
                Draft = Draft with { Frame = frame with { Layout = layout with
                {
                    BridgeOverride = cell == HullLayout.Bridge ? (byte)0 : (byte)(cell + 1)
                } } };
                return;
            }
        });
        Button(new(632, 580, 333, 39), "RESET TO FACTORY OUTLINE",
            () => Draft = Draft with { Frame = frame with { Layout = default, AuxiliaryGun = null } });
        Label($"PANELS {layout.Panels}/{layout.PanelLimit(mockup.Hull)}  ·  EXTRA BUILD INPUTS {frame.ConstructionExtras().Alloy} T ALLOY / {frame.ConstructionExtras().Cells} T CELLS",
            62, 608, Ink.Amber);
        // The same footprint the campaign collides with and judges cut entrances by (HullFootprint).
        var footprintShip = new Ship { Hull = mockup.Hull, Fit = Draft };
        Label($"FOOTPRINT  ·  ENTRANCE CLEARANCE {Campaign.PilotClearance(footprintShip):0} U  ·  REACH {Campaign.PilotReach(footprintShip):0} U",
            62, 628, Ink.Text);
        DrawFootprint(layout, new(850, 668), 15f);
        DrawTrimmed(frame.LayoutBlocker(mockup.Hull, Draft.HasPlant()) ??
            (supportsGun ? "The side hardpoint shares its service trunk with the processing plant." :
                "This hull's frame rating supports panels and its primary weapon."), 62, 652, 640, 15, Ink.Text);
    }

    // Top-down footprint discs, prow to the right, over the dim circle a hull without a layout keeps.
    private void DrawFootprint(HullLayout layout, Vector2 center, float pitch)
    {
        draw.Circle(center, pitch * 1.5f, Ink.Dim, 1f, 32);
        for (var cell = 0; cell < HullLayout.CellCount; cell++)
        {
            if (!layout.Occupied(cell)) continue;
            var at = center + new Vector2(HullFootprint.Offset(cell).X, HullFootprint.Offset(cell).Y) * pitch;
            draw.Circle(at, pitch * .5f, cell == layout.BridgeCell ? Ink.Mint : Ink.Amber, 1.5f, 16);
        }
    }

    private void DrawModularHull(Ship ship, Vector2 center, float size, float heading)
    {
        var frame = ship.Fit.Frame;
        var layout = frame.Layout;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var across = new Vector2(-forward.Y, forward.X);
        var banner = Procedural.Banners[(int)ship.Banner];
        var hull = Procedural.Pigment(ship.Fit.Paintwork.Hull, banner);
        var trim = Procedural.Pigment(ship.Fit.Paintwork.Trim, Ink.Text);
        var step = size * .151f;
        for (var i = 0; i < HullLayout.CellCount; i++)
        {
            if (!layout.Occupied(i)) continue;
            var pos = center + forward * ((i % HullLayout.Width - 2) * step) +
                across * ((i / HullLayout.Width - 1) * step);
            var bow = pos + forward * (step * .52f);
            var stern = pos - forward * (step * .52f);
            draw.Line(stern, bow, Ink.Background, step);
            draw.Line(stern + forward * (step * .045f), bow - forward * (step * .045f), hull, step * .84f);
            var service = i == layout.ServiceCell;
            draw.Line(stern + across * (step * .25f), bow + across * (step * .25f), trim, step * .08f);
            if (i == layout.BridgeCell)
                draw.Line(pos - across * (step * .23f), pos + across * (step * .23f), Ink.Mint, step * .13f);
            if (service && frame.AuxiliaryGun.HasValue)
                draw.Line(pos, bow + forward * (step * .26f), Ink.Amber, step * .29f);
        }
    }
}
