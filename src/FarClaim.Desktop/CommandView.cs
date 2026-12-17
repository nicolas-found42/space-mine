using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Legacy values remain in the enum so older callers and captures still compile;
// the F6 deck now serves Mining operations only. Squadrons, officers, thermal
// controls, hubs and limit orders live in Fleet and Station.
internal enum CommandTab { Tactics, HubsOfficers, ExploreIntel, DiplomacyMarket, EndgameGalaxy, Mining }

internal sealed partial class FarClaimGame
{
    private CommandTab commandTab = CommandTab.Mining;
    private AtlasLens atlasLens = AtlasLens.Standard;

    private static T NextEnum<T>(T value) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var idx = Array.IndexOf(values, value);
        return values[(idx + 1) % values.Length];
    }

    private void DrawCommandDeck()
    {
        Heading("Mining operations", "Q surveys nearby seams. Mark a face to guide matching crews. F1 returns to the helm.");
        TabButton(new(41, 206, 142, 34), "MINING   V", () => commandTab = CommandTab.Mining, true, true);
        DrawMining();
    }
}
