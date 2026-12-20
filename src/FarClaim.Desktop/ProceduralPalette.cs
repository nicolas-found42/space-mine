using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class Procedural
{
    private int texturePalette = Ink.ColorblindMode;

    // Index order is the catalog order for each family. Brightness differences and the existing glyphs carry
    // identity where two hues converge for an observer. Biome colours are quieter because they sit below play.
    private static readonly Color[][] BannerPalettes =
    [
        [new(245, 190, 91), new(110, 216, 210), new(245, 97, 82), new(189, 152, 243)],
        [new(251, 204, 97), new(97, 212, 244), new(238, 115, 173), new(164, 149, 241)],
        [new(251, 212, 96), new(102, 222, 240), new(235, 136, 178), new(158, 147, 240)],
        [new(250, 195, 108), new(98, 222, 172), new(243, 105, 146), new(160, 172, 247)]
    ];

    private static readonly Color[][] MaterialPalettes =
    [
        [new(245, 176, 95), new(220, 152, 196), new(109, 211, 244), new(202, 219, 226),
            new(128, 232, 165), new(223, 173, 252)],
        [new(248, 189, 102), new(232, 122, 163), new(108, 207, 245), new(225, 231, 234),
            new(141, 190, 127), new(176, 149, 245)],
        [new(248, 196, 92), new(228, 125, 157), new(112, 210, 250), new(225, 231, 234),
            new(128, 195, 150), new(179, 146, 245)],
        [new(245, 180, 103), new(244, 126, 159), new(124, 212, 180), new(230, 230, 240),
            new(152, 168, 248), new(218, 146, 230)]
    ];

    private static readonly Color[][] BiomePalettes =
    [
        [new(153, 77, 66), new(60, 113, 159), new(110, 71, 142), new(67, 126, 117), new(64, 70, 120)],
        [new(153, 99, 61), new(59, 117, 158), new(120, 72, 143), new(58, 119, 127), new(68, 70, 105)],
        [new(153, 104, 65), new(61, 116, 152), new(117, 72, 140), new(57, 123, 130), new(68, 70, 103)],
        [new(158, 88, 69), new(54, 117, 102), new(131, 70, 113), new(78, 113, 150), new(70, 74, 108)]
    ];

    // Like Ink, the UI and the map share the active game's palette.
    private static readonly Color[] activeBanners = [.. BannerPalettes[0]];
    private readonly FactionProfile?[] profiles = new FactionProfile?[BannerSlots];
    public static ReadOnlySpan<Color> Banners => activeBanners;
    public static ReadOnlySpan<Color> Materials => MaterialPalettes[Ink.ColorblindMode];
    public static ReadOnlySpan<Color> Biomes => BiomePalettes[Ink.ColorblindMode];

    // Called between frames. Each generated tile comes back on first use in the new palette.
    public bool RefreshPalette(Campaign campaign)
    {
        var changed = false;
        var palette = BannerPalettes[Ink.ColorblindMode];
        for (var i = 0; i < profiles.Length; i++)
        {
            var profile = campaign.Of((Banner)i).Profile;
            var pigment = palette[profile?.Color ?? i];
            changed |= profiles[i] != profile || activeBanners[i] != pigment;
            profiles[i] = profile;
            activeBanners[i] = pigment;
        }
        if (texturePalette != Ink.ColorblindMode)
        {
            texturePalette = Ink.ColorblindMode;
            ClearTextures();
        }
        else if (changed) ClearModels();
        else return false;
        return true;
    }
}
