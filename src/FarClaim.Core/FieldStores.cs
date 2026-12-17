using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Research 36 (Starsector-style supplies) and 01 (I2 orbital depot: "replenish
// fleets nearer the contested frontier at the cost of keeping another site
// stocked") call for upkeep paid in supplies by ships working away from home.
// A crewed Freehold ship carries a few units of field stores. Away from any
// Freehold port it draws one unit per FieldStoresSecondsPerUnit; at a Freehold
// port it restocks from depot Cells. Research 36 warns this lever is the loudest
// grind complaint, so running out is a soft penalty only: the ship keeps its
// orders and works at reduced pace until it next calls at a Freehold port.
public sealed partial class Ship
{
    // Units drawn since the ship was last fully stocked. Zero is a full locker, so
    // ships from older saves start stocked.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int StoresUsed { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int StoresSeconds { get; set; }
}

public enum FieldStoresCondition { Exempt, Stocked, Drawing, Restocking, DepotDry, Short }

public readonly record struct FieldStoresReadout(FieldStoresCondition Condition, int Units, int Capacity,
    int SecondsToNextDraw, string Summary);

public sealed partial class Campaign
{
    public const int FieldStoresCapacity = 4;
    public const int FieldStoresSecondsPerUnit = 90;
    public const int FieldStoresRestockSeconds = 5;
    public const int FieldStoresPerCell = 2;
    public const float ShortStoresOutput = 0.8f;
    public const float ShortStoresLaneTime = 1.25f;

    private bool DrawsFieldStores(Ship ship) =>
        ship.Alive && ship.Banner == Banner.Freehold && ship.Id != State.Flagship && ship.Crew > 0;

    // Any intact Freehold port counts as support, so a forward depot extends reach.
    private bool AtStoresSupport(Ship ship) =>
        ship.TransitSeconds == 0 && Valid(ship.Sector) && At(ship.Sector).Port is { Owner: Banner.Freehold, Integrity: > 0 };

    public bool ShortOfStores(Ship ship) => DrawsFieldStores(ship) && ship.StoresUsed >= FieldStoresCapacity;

    // Seconds this ship needs for its next lane hop, including any stores shortfall.
    public int LaneHopSeconds(Ship ship) => LaneTravelSeconds(ship);

    private float StoresOutputFactor(Ship ship) => ShortOfStores(ship) ? ShortStoresOutput : 1f;

    private void AccrueFieldStores()
    {
        foreach (var ship in State.Ships)
        {
            if (!DrawsFieldStores(ship))
            {
                ship.StoresSeconds = 0;
                continue;
            }
            if (AtStoresSupport(ship))
            {
                if (ship.StoresUsed == 0)
                {
                    ship.StoresSeconds = 0;
                    continue;
                }
                if (++ship.StoresSeconds < FieldStoresRestockSeconds) continue;
                ship.StoresSeconds = 0;
                var port = At(ship.Sector).Port!;
                if (DepotSpendable(port, Material.Cells, PortSupplyPriority.Military) <= 0) continue;
                var wasShort = ship.StoresUsed >= FieldStoresCapacity;
                port.Stock = port.Stock.Add(Material.Cells, -1);
                RecordStockFlow(port, Material.Cells, StockPool.Depot, -1);
                RecordEconomy(EconomyEntryKind.FleetStores, ship.Sector, Banner.Freehold, EconomyAccount.Depot,
                    EconomyAccount.Consumed, material: Material.Cells, units: 1, ship: ship.Id);
                ship.StoresUsed = Math.Max(0, ship.StoresUsed - FieldStoresPerCell);
                if (wasShort)
                    Report($"{ship.Name} restocked field stores at {Catalog.Sector(ship.Sector).Name}.", NoticeKind.Trade);
                continue;
            }
            if (ship.StoresUsed >= FieldStoresCapacity)
            {
                ship.StoresSeconds = 0;
                continue;
            }
            if (++ship.StoresSeconds < FieldStoresSecondsPerUnit) continue;
            ship.StoresSeconds = 0;
            ship.StoresUsed++;
            if (ship.StoresUsed == FieldStoresCapacity)
                Report($"{ship.Name} is out of field stores · {(int)MathF.Round(ShortStoresOutput * 100)}% output and slower lanes " +
                    "until it calls at a Freehold port.", NoticeKind.Alert);
        }
    }

    public FieldStoresReadout AssessFieldStores(Ship ship)
    {
        var units = Math.Clamp(FieldStoresCapacity - ship.StoresUsed, 0, FieldStoresCapacity);
        if (!DrawsFieldStores(ship))
            return new(FieldStoresCondition.Exempt, units, FieldStoresCapacity, 0, "STORES · HELM SUPPLIES");
        if (AtStoresSupport(ship))
        {
            if (ship.StoresUsed == 0)
                return new(FieldStoresCondition.Stocked, units, FieldStoresCapacity, 0, $"STORES {units}/{FieldStoresCapacity} · STOCKED");
            var port = At(ship.Sector).Port!;
            return DepotSpendable(port, Material.Cells, PortSupplyPriority.Military) > 0
                ? new(FieldStoresCondition.Restocking, units, FieldStoresCapacity, 0, $"STORES {units}/{FieldStoresCapacity} · RESTOCKING")
                : new(FieldStoresCondition.DepotDry, units, FieldStoresCapacity, 0, $"STORES {units}/{FieldStoresCapacity} · NEED CELLS");
        }
        if (ship.StoresUsed >= FieldStoresCapacity)
            return new(FieldStoresCondition.Short, 0, FieldStoresCapacity, 0,
                $"STORES OUT · {(int)MathF.Round(ShortStoresOutput * 100)}% OUTPUT");
        var next = FieldStoresSecondsPerUnit - ship.StoresSeconds;
        var remaining = next + (units - 1) * FieldStoresSecondsPerUnit;
        return new(FieldStoresCondition.Drawing, units, FieldStoresCapacity, next,
            $"STORES {units}/{FieldStoresCapacity} · {remaining / 60}:{remaining % 60:00} AWAY");
    }

    internal static bool ValidFieldStores(CampaignState state) =>
        state.Ships.All(ship => ship is null || ship.StoresUsed is >= 0 and <= FieldStoresCapacity &&
            ship.StoresSeconds is >= 0 and < FieldStoresSecondsPerUnit);
}
