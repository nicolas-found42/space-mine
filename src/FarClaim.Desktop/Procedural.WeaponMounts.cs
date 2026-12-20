using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal enum MountPart { Strut, Turntable, Cowling, Nozzle }

internal sealed partial class Procedural
{
    private readonly Texture2D?[] fittings = new Texture2D[Enum.GetValues<MountPart>().Length];

    // These parts share the hull's bevel, light direction and contact-shadow model.
    // Leave the center of the armor overlays transparent for the moving parts.
    internal Texture2D FittingPlate(MountPart part) => fittings[(int)part] ??= BakeFitting(part);

    private Texture2D BakeFitting(MountPart part)
    {
        var tile = new Tile(96, 753 + (int)part, surfaceSheen: .15f, weathering: .27f);
        var dark = new Color(26, 33, 38);
        var wall = new Color(65, 75, 80);
        var metal = new Color(146, 156, 158);
        var edge = new Color(184, 188, 177);
        switch (part)
        {
            case MountPart.Turntable:
                tile.Polygon(dark, (-.92f,-.54f), (-.53f,-.89f), (.78f,-.43f),
                    (.78f,.43f), (-.53f,.89f), (-.92f,.54f));
                tile.Polygon(wall, (-.82f,-.51f), (-.49f,-.74f), (.69f,-.36f),
                    (.69f,.36f), (-.49f,.74f), (-.82f,.51f));
                tile.Plate(-.78f, -.43f, .11f, .86f, metal);
                break;
            case MountPart.Cowling:
                foreach (var s in new[] { -1, 1 })
                {
                    const float tip = .93f;
                    const float aft = -.83f;
                    tile.Polygon(dark, (aft, s * .44f), (tip, s * .31f), (tip, s * .55f),
                        (-.23f, s * .96f), (aft, s * .87f));
                    tile.Polygon(wall, (aft, s * .52f), (tip, s * .38f), (tip, s * .57f),
                        (-.2f, s * .97f), (aft, s * .84f));
                    tile.Polygon(metal, (aft, s * .54f), (tip - .03f, s * .41f), (tip - .1f, s * .55f),
                        (-.25f, s * .86f), (aft, s * .76f));
                    tile.Polygon(edge, (aft, s * .55f), (tip - .04f, s * .41f),
                        (tip - .12f, s * .46f), (aft, s * .61f));
                }
                break;
            case MountPart.Nozzle:
                tile.Polygon(wall, (-.98f,-.34f), (-.60f,-.68f), (.70f,-.84f), (.70f,.84f),
                    (-.60f,.68f), (-.98f,.34f));
                tile.Plate(-.55f, -.56f, .68f, 1.12f, metal);
                tile.Plate(.08f, -.88f, .58f, 1.76f, edge);
                tile.Plate(.27f, -.59f, .47f, 1.18f, dark);
                break;
            default:
                tile.Polygon(new Color(186, 192, 194), (-.98f,-.54f), (-.83f,-.94f), (.82f,-.94f),
                    (.98f,-.55f), (.98f,.55f), (.82f,.94f), (-.83f,.94f), (-.98f,.54f));
                tile.Plate(-.80f, -.81f, 1.60f, .13f, new Color(246, 248, 239));
                tile.Plate(-.80f, .54f, 1.60f, .28f, metal);
                break;
        }
        return tile.Upload(device);
    }
}
