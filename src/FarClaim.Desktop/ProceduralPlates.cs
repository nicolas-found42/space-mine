using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class Procedural
{
    // The deck stretches an 800 × 450 plate across 1440 × 816 logical pixels (1.8×, and 3.6× on a 2× window),
    // which blurred its 1 px schematic lines. Baking at twice the layout size puts the plate near the pixel
    // pitch it is shown at. Three plates hold 22 MB of texture with mips, against about 6 MB at 1×.
    internal const int BlueprintDensity = 2;

    internal static (int Width, int Height) BlueprintLayout => (BlueprintWidth, BlueprintHeight);

    // Probe hook: bakes a throwaway hangar plate at the given density so its cost can be measured.
    internal static Texture2D BakeBlueprintForMeasure(GraphicsDevice device, int density) =>
        BlueprintHangarPlate(device, density);

    internal static long TextureBytes(Texture2D texture)
    {
        long bytes = 0;
        int w = texture.Width, h = texture.Height;
        for (var level = 0; level < texture.LevelCount; level++)
        {
            bytes += (long)w * h * 4;
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
        }
        return bytes;
    }
}
