using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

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

        var supportsGun = Catalog.Mounts(mockup.Hull).SupportsAuxiliary;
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
        var scheme = ship.Fit.Paintwork;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var across = new Vector2(-forward.Y, forward.X);
        var pitch = size * .151f;
        var paint = Procedural.Pigment(scheme.Hull, Procedural.Banners[(int)ship.Banner]);
        var trim = Procedural.Pigment(scheme.Trim, new Color(185, 155, 109));
        var coating = Color.Lerp(new Color(222, 229, 233), paint, scheme.Hull == Paint.Factory ? .28f : .58f);
        if (scheme.Finish == Finish.Matte) coating = Color.Lerp(coating, new Color(168, 175, 180), .34f);
        var atlas = art.ModularDeck;
        var detailed = pitch >= 8f;
        Vector2 At(int cell)
        {
            var offset = HullFootprint.Offset(cell);
            return center + (forward * offset.X + across * offset.Y) * pitch;
        }

        // Only orthogonally connected cells share a coupler. Put the couplers under the armor so the
        // exposed centers read as joints and diagonal openings stay clear.
        for (var cell = 0; cell < HullLayout.CellCount; cell++)
        {
            if (!layout.Occupied(cell)) continue;
            var at = At(cell);
            if (cell % HullLayout.Width < HullLayout.Width - 1 && layout.Occupied(cell + 1))
                draw.Sprite(atlas, at + forward * (pitch * .5f), pitch, pitch, heading, Color.White,
                    Procedural.DeckRegion(DeckPart.Coupler));
            if (layout.Occupied(cell + HullLayout.Width))
                draw.Sprite(atlas, at + across * (pitch * .5f), pitch, pitch, heading + MathF.PI / 2f, Color.White,
                    Procedural.DeckRegion(DeckPart.Coupler));
        }

        var scuffed = detailed && ship.HitPoints > 0 && ship.HitPoints < ship.MaximumHull * .64f;
        for (var cell = 0; cell < HullLayout.CellCount; cell++)
        {
            if (!layout.Occupied(cell)) continue;
            var offset = HullFootprint.Offset(cell);
            var at = At(cell);
            var material = offset.X < 0 ? frame.Stern : offset.X > 0 ? frame.Bow : frame.Spine;
            var part = cell == layout.BridgeCell ? DeckPart.Bridge :
                cell == layout.ServiceCell && layout.ServiceClear ? DeckPart.Service :
                cell == HullLayout.Bow ? DeckPart.Bow :
                cell == HullLayout.Stern ? DeckPart.Stern :
                ship.Hull switch
                {
                    Hull.Hauler or Hull.Lighter => DeckPart.Cargo,
                    Hull.Escort or Hull.Frigate or Hull.Capital => DeckPart.Armor,
                    _ => DeckPart.Deck
                };
            var tint = material == Framing.Alloy ? coating : Color.Lerp(coating, FramePlateTint(material), .56f);
            if (part == DeckPart.Bridge)
                tint = Color.Lerp(tint, Color.White, .38f);
            draw.Sprite(atlas, at, pitch, pitch, heading, tint, Procedural.DeckRegion(part));

            if (offset.Y != 0 && part is not (DeckPart.Bridge or DeckPart.Service))
            {
                var lip = at + across * (pitch * .32f * MathF.Sign(offset.Y));
                draw.Line(lip - forward * (pitch * .28f), lip + forward * (pitch * .22f), trim, pitch * .075f);
            }
            if (scuffed && cell % 3 == 0 && part != DeckPart.Bridge)
            {
                var a = at - forward * (pitch * .28f) + across * (pitch * .16f);
                var b = at + forward * (pitch * .17f) - across * (pitch * .21f);
                draw.Line(a, b, new Color(38, 26, 23), pitch * .053f);
                draw.Line(a + across * (pitch * .052f), b + across * (pitch * .052f),
                    new Color(187, 147, 107), pitch * .024f);
            }
        }
    }
}

internal enum DeckPart { Deck, Bridge, Bow, Stern, Service, Cargo, Armor, Coupler, FramePlate }

internal sealed partial class Procedural
{
    private const int DeckTileSide = 112;
    private const int DeckColumns = 4;
    private Texture2D? modularDeck;
    internal Texture2D ModularDeck => modularDeck ??= BakeModularDeck();

    internal static Rectangle DeckRegion(DeckPart part) =>
        new((int)part % DeckColumns * DeckTileSide, (int)part / DeckColumns * DeckTileSide, DeckTileSide, DeckTileSide);

    private Texture2D BakeModularDeck()
    {
        var tile = new Tile(DeckTileSide * DeckColumns, 114, surfaceSheen: .22f, weathering: .27f);
        var well = new Color(13, 19, 26);
        var footing = new Color(40, 48, 58);
        var wall = new Color(79, 91, 100);
        var steel = new Color(154, 165, 170);
        var plate = new Color(198, 201, 198);
        var edge = new Color(213, 198, 172);
        foreach (var part in Enum.GetValues<DeckPart>())
        {
            var x = -.75f + (int)part % DeckColumns * .5f;
            var y = -.75f + (int)part / DeckColumns * .5f;
            void Shape(Color color, params (float X, float Y)[] path)
            {
                for (var i = 0; i < path.Length; i++)
                    path[i] = (x + path[i].X * .25f, y + path[i].Y * .25f);
                tile.Polygon(color, path);
            }
            void Bar(float left, float top, float width, float height, Color color) =>
                tile.Plate(x + left * .25f, y + top * .25f, width * .25f, height * .25f, color);

            if (part == DeckPart.Coupler)
            {
                Bar(-.39f, -.54f, .78f, 1.08f, well);
                Bar(-.32f, -.54f, .64f, .19f, wall);
                Bar(-.32f, .35f, .64f, .19f, wall);
                Bar(-.27f, -.11f, .54f, .22f, edge);
                continue;
            }
            if (part == DeckPart.FramePlate)
            {
                Shape(well, (-.92f,-.49f),(-.70f,-.89f),(.68f,-.89f),(.92f,-.45f),(.79f,.70f),
                    (.56f,.90f),(-.81f,.83f));
                Shape(steel, (-.75f,-.45f),(-.55f,-.76f),(.59f,-.75f),(.76f,-.42f),(.64f,.52f),
                    (.48f,.72f),(-.64f,.63f));
                Bar(-.48f, -.58f, .92f, .17f, plate);
                Bar(-.45f, .24f, .14f, .30f, wall);
                Bar(.35f, .24f, .14f, .30f, wall);
                continue;
            }

            var taper = part == DeckPart.Bow ? .43f : .73f;
            Shape(footing, (-.91f,-.60f),(-.65f,-.90f),(.48f,-.90f),(.88f,-taper),(.88f,taper),
                (.50f,.90f),(-.66f,.90f),(-.91f,.64f));
            Shape(wall, (-.82f,-.56f),(-.60f,-.83f),(.45f,-.83f),(.80f,-taper * .89f),(.80f,taper * .89f),
                (.44f,.82f),(-.58f,.82f),(-.82f,.57f));
            Shape(steel, (-.77f,-.52f),(-.60f,-.75f),(.42f,-.75f),(.74f,-taper * .89f),(.68f,taper * .72f),
                (.32f,.68f),(-.54f,.68f),(-.76f,.50f));
            if (part != DeckPart.Stern)
            {
                Bar(-.48f, -.64f, .80f, .13f, edge);
                Bar(-.50f, .49f, .67f, .08f, wall);
            }
            switch (part)
            {
                case DeckPart.Bridge:
                    Shape(well, (-.57f,-.40f),(.31f,-.49f),(.66f,-.26f),(.66f,.23f),(.29f,.49f),(-.57f,.38f));
                    Shape(new Color(47, 100, 117), (-.37f,-.31f),(.28f,-.36f),(.53f,-.18f),(.53f,.16f),
                        (.28f,.35f),(-.37f,.26f));
                    Bar(.27f, -.20f, .16f, .39f, new Color(151, 219, 222));
                    Bar(-.33f, -.24f, .10f, .49f, footing);
                    break;
                case DeckPart.Service:
                    Shape(well, (-.56f,-.37f),(-.24f,-.57f),(.28f,-.57f),(.59f,-.28f),(.59f,.28f),
                        (.27f,.57f),(-.32f,.57f),(-.56f,.31f));
                    Shape(edge, (-.46f,-.29f),(-.19f,-.45f),(.24f,-.45f),(.48f,-.22f),(.48f,.21f),
                        (.21f,.44f),(-.23f,.44f),(-.46f,.24f));
                    Bar(-.37f, -.24f, .68f, .47f, well);
                    Bar(-.22f, -.13f, .42f, .25f, wall);
                    break;
                case DeckPart.Bow:
                    Shape(plate, (-.62f,-.41f),(.23f,-.39f),(.66f,-.18f),(.66f,.18f),(.23f,.39f),(-.62f,.41f));
                    Bar(-.34f, -.075f, .87f, .15f, well);
                    break;
                case DeckPart.Stern:
                    for (var rail = -1; rail <= 1; rail += 2)
                    {
                        Bar(-.78f, rail * .34f - .21f, 1.14f, .42f, well);
                        Bar(-.50f, rail * .34f - .13f, .79f, .26f, wall);
                        Bar(-.37f, rail * .34f - .11f, .12f, .22f, edge);
                    }
                    Bar(-.40f, -.105f, 1.03f, .21f, steel);
                    break;
                case DeckPart.Cargo:
                    Bar(-.57f, -.46f, 1.20f, .92f, well);
                    for (var rib = 0; rib < 3; rib++)
                        Bar(-.49f + rib * .36f, -.37f, .28f, .74f, plate);
                    break;
                case DeckPart.Armor:
                    Shape(well, (-.64f,-.42f),(.32f,-.46f),(.68f,-.20f),(.44f,.32f),(-.49f,.49f),(-.66f,.27f));
                    Shape(plate, (-.58f,-.34f),(.28f,-.37f),(.59f,-.17f),(.33f,.21f),(-.48f,.38f),(-.56f,.21f));
                    Bar(-.38f, -.20f, .18f, .45f, wall);
                    break;
                default:
                    Bar(-.62f, -.34f, 1.25f, .66f, wall);
                    Bar(-.47f, -.26f, 1.06f, .38f, plate);
                    for (var slot = 0; slot < 3; slot++)
                        Bar(-.42f + slot * .16f, -.16f, .065f, .30f, footing);
                    break;
            }
            Bar(.54f, .42f, .11f, .12f, edge);
            Bar(-.66f, .42f, .11f, .12f, edge);
        }

        return tile.Upload(device);
    }
}
