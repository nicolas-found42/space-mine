using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum PortSupplyPriority { Survival, Industry, Market, Military }

public sealed record SetPortSupplyPriority(SectorId At, PortSupplyPriority? Priority) : Command;

public sealed partial class PortProcessing
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PortSupplyPriority? SupplyPriority { get; set; }
}

public sealed partial class Campaign
{
    private ActionResult SetSupplyPriority(SetPortSupplyPriority command)
    {
        if (!Valid(command.At) || At(command.At).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Select a Freehold port to allocate depot supply.");
        if (command.Priority is { } priority && !Enum.IsDefined(priority))
            return ActionResult.Reject("Select one of the four depot priorities.");
        port.Processing.SupplyPriority = command.Priority;
        return ActionResult.Accept(command.Priority is { } active
            ? $"{Catalog.Sector(command.At).Name} reserves depot stock for {active.ToString().ToLowerInvariant()} first."
            : $"{Catalog.Sector(command.At).Name} restored its standard depot allocation.");
    }

    public static int DepotSpendable(Port port, Material material, PortSupplyPriority consumer) =>
        Math.Max(0, port.Stock[material] - PolicyReserve(port, material, consumer));

    private static int PolicyReserve(Port port, Material material, PortSupplyPriority consumer)
    {
        if (port.Processing.SupplyPriority is not { } selected || selected == consumer) return 0;
        return selected switch
        {
            PortSupplyPriority.Survival => material switch
            {
                Material.Cells when port.Has(Facility.Relay) => port.SupplySeconds <= 4 ? 4 : 3,
                Material.Alloy when port.Integrity < port.MaximumIntegrity => 2,
                Material.Silica when port.Has(Facility.Shipyard) => 2,
                _ => 0
            },
            PortSupplyPriority.Industry => Math.Max(
                port.Build is { Phase: YardPhase.AwaitingFunding } project
                    ? project.Materials[material] - project.StagedInputs[material] : 0,
                material switch
                {
                    Material.Ore or Material.Ice when port.Has(Facility.Refinery) => 4,
                    Material.Alloy or Material.Cells or Material.Silica
                        when port.Has(Facility.Shipyard) || port.Has(Facility.Refinery) => 2,
                    _ => 0
                }),
            PortSupplyPriority.Market when port.Has(Facility.Exchange) => Math.Max(0, 4 - port.MarketStock[material]),
            PortSupplyPriority.Military when port.Has(Facility.Battery) && material == Material.Cells =>
                BatteryCellsPerShot * 3,
            _ => 0
        };
    }
}
