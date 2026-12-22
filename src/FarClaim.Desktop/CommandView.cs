using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal enum CommandTab { Mining, Telemetry }

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle[] MiningActions =
        [new(41, 206, 142, 34), new(196, 206, 225, 34), new(434, 206, 285, 34)];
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
        var telemetry = commandTab == CommandTab.Telemetry;
        if (telemetry) Heading("Field instruments", "Track local contacts, set a navigation fix or activate a recovered relic.");
        else Heading("Mining operations", $"{ScanKey} surveys nearby seams. Mark a face to guide matching crews.");
        TabButton(MiningActions[0], $"MINING [{OperationsKey}]", () => commandTab = CommandTab.Mining, true, !telemetry);
        TabButton(MiningActions[1], "FIELD INSTRUMENTS", () =>
        {
            overviewOrdering.Clear();
            commandTab = CommandTab.Telemetry;
        }, true, telemetry);
        var focused = campaign.State.DirectionalScan;
        Cycler(MiningActions[2], focused ? "SURVEY · FORWARD 60°" : "SURVEY · FULL CIRCLE",
            () => Apply(new SetDirectionalScan(!focused)));
        DrawTrimmed($"Reach {campaign.SurveyReach:0} u cold. {(focused ? "Point the bow at distant seams." : "A forward scan reaches 60% further.")}",
            736, 215, 645, 15, Ink.Dim);
        if (telemetry) DrawTelemetry();
        else DrawMining();
    }
}
