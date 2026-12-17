using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private string ProbeCost() => campaign.SensorKitsStocked switch
    {
        0 => $"{campaign.ScanProbePrice} CR",
        1 => "1 SENSOR KIT",
        var kits => $"{kits} SENSOR KITS"
    };

    private static string SensorKitStatus(Port port) =>
        port.Processing.SensorKits >= Catalog.SensorKitCap ? $"KITS {Catalog.SensorKitCap}/{Catalog.SensorKitCap} FULL" :
        port.Stock.Silica < Catalog.SensorKitSilica || port.Stock.Cells < Catalog.SensorKitCells ? "KITS NEED SILICA" :
        $"KITS {port.Processing.SensorKits}/{Catalog.SensorKitCap}";
}
