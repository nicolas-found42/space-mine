using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Load? ConstructionBill { get; set; }
}

public sealed partial class Campaign
{
    public static Load WreckRecovery(Ship ship)
    {
        // Legacy and seeded hulls use their catalog bill. Blueprint hulls use
        // their paid bill and loaners have no recoverable construction inputs.
        var bill = ship.ConstructionBill ?? Catalog.Ship(ship.Hull).Materials;
        return bill.Scale(1, 2);
    }

    private void DropHullSalvage(Ship ship, Sector sector)
    {
        // Sections torn off earlier already carried their share away.
        var recovered = RemainingWreckRecovery(ship);
        foreach (var material in Catalog.Materials)
        {
            var units = recovered[material];
            if (units <= 0) continue;
            AddDebris(sector, ship.Position, ship.Velocity * 0.25f, material, units);
            RecordEconomy(EconomyEntryKind.WreckRecovery, sector.Id, ship.Banner, EconomyAccount.Industry,
                EconomyAccount.Debris, material: material, units: units, ship: ship.Id);
        }
    }
}
