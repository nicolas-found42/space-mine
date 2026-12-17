namespace FarClaim.Core;

public readonly record struct OpeningSaleLead(SectorId Buyer, SectorId NextHop, int Hops, Material Material, int Units, int Value);

public sealed partial class Campaign
{
    public OpeningSaleLead? FindOpeningSaleLead()
    {
        var ship = Flagship;
        if (ship.Payload == 0 || State.Progress.Sold >= FirstSaleTons) return null;

        OpeningSaleLead? nearest = null;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } port || !port.Has(Facility.Exchange) || !Accessible(ship.Banner, sector.Id) ||
                !FindLane(ship.Sector, sector.Id, ship.Banner, false, out var hop, out var hops)) continue;
            if (nearest is { } current && hops > current.Hops) continue;

            foreach (var material in Catalog.Materials)
            {
                // Packed cargo may be carried to the buyer but must be unpacked at the berth.
                var units = UncommittedCargo(ship, material) + ship.Packed[material];
                if (units <= 0) continue;
                var quote = QuoteBuyer(sector.Id, material, units);
                if (quote.ExecutableUnits <= 0 || (long)Credits + quote.ExecutableValue > int.MaxValue) continue;
                if (nearest is { } held && hops == held.Hops &&
                    (held.Units > quote.ExecutableUnits ||
                    held.Units == quote.ExecutableUnits && held.Value >= quote.ExecutableValue)) continue;
                nearest = new(sector.Id, hop, hops, material, quote.ExecutableUnits, quote.ExecutableValue);
            }
        }
        return nearest;
    }
}
