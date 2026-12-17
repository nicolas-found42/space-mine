using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Ore the flagship handed to a foreign refinery for a fee. The port smelts it at 2 Ore -> 1 Alloy and holds the
// alloy until the flagship docks there again with room for it.
public sealed record TollBatch(SectorId Port, int Ore, int Alloy, int Toll, long Ready);

// Hands the flagship's uncommitted ore to the docked foreign refinery and pays its toll.
public sealed record TollRefine(SectorId At) : Command;

public readonly record struct TollQuote(int Ore, int Alloy, int Toll, int Seconds, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TollBatch? TollBatch { get; set; }
}

public sealed partial class Campaign
{
    public const int TollPerAlloy = 3;
    public const int TollMaximumOre = 20;
    public const int TollSecondsPerAlloy = 2;

    public TollQuote QuoteTollRefining(SectorId at)
    {
        var ship = Flagship;
        var ore = Math.Min(UncommittedCargo(ship, Material.Ore), TollMaximumOre) & ~1;
        var alloy = ore / 2;
        var toll = alloy * TollPerAlloy;
        var seconds = alloy * TollSecondsPerAlloy;
        var port = Valid(at) ? At(at).Port : null;
        string? blocker =
            State.TollBatch is not null ? "TOLL BATCH IN PROGRESS" :
            port is null || !port.Has(Facility.Refinery) || port.Integrity <= 0 ? "NO WORKING REFINERY" :
            port.Owner == Banner.Freehold ? "FREEHOLD REFINERIES USE DEPOT ORE" :
            FindFreeholdRelation(port.Owner) is { Status: Relation.War } ? "REFUSED AT WAR" :
            ship is not { Alive: true, Docked: true, TransitSeconds: 0 } || ship.Sector != at ? "DOCK TO HAND OVER ORE" :
            ore < 2 ? "CARRY 2 T ORE" :
            Credits < toll ? $"NEED {toll} CR" : null;
        return new(ore, alloy, toll, seconds, blocker);
    }

    private ActionResult StartTollRefining(TollRefine command)
    {
        var quote = QuoteTollRefining(command.At);
        if (quote.Blocker is { } blocker) return ActionResult.Reject($"Toll refining unavailable: {blocker.ToLowerInvariant()}.");

        var ship = Flagship;
        var port = At(command.At).Port!;
        ship.Cargo = ship.Cargo.Add(Material.Ore, -quote.Ore);
        RecordEconomy(EconomyEntryKind.FeedstockConsumed, command.At, Banner.Freehold, EconomyAccount.Vessel,
            EconomyAccount.Industry, material: Material.Ore, units: quote.Ore, ship: ship.Id);
        Of(Banner.Freehold).Credits -= quote.Toll;
        port.Funds = SafeAdd(port.Funds, quote.Toll);
        RecordEconomy(EconomyEntryKind.Services, command.At, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, quote.Toll, ship: ship.Id);
        State.TollBatch = new(command.At, quote.Ore, quote.Alloy, quote.Toll, State.Tick + (long)quote.Seconds * TicksPerSecond);
        return ActionResult.Accept($"{Catalog.Sector(command.At).Name} refinery took {quote.Ore} t ore for {quote.Toll} cr. " +
            $"{quote.Alloy} t alloy ready in {quote.Seconds}s.");
    }

    public int TollSecondsLeft => State.TollBatch is { } batch
        ? (int)Math.Max(0, (batch.Ready - State.Tick + TicksPerSecond - 1) / TicksPerSecond) : 0;

    private void StepTollRefining()
    {
        if (State.TollBatch is not { } batch || State.Tick < batch.Ready) return;
        var ship = Flagship;
        if (ship is not { Alive: true, Docked: true, TransitSeconds: 0 } || ship.Sector != batch.Port ||
            ship.Capacity - ship.Payload < batch.Alloy) return;
        ship.Cargo = ship.Cargo.Add(Material.Alloy, batch.Alloy);
        RecordEconomy(EconomyEntryKind.ProductMade, batch.Port, Banner.Freehold, EconomyAccount.Industry,
            EconomyAccount.Vessel, material: Material.Alloy, units: batch.Alloy, ship: ship.Id);
        State.TollBatch = null;
        Report($"Toll batch collected: {batch.Alloy} t alloy loaded at {Catalog.Sector(batch.Port).Name}.", NoticeKind.Trade);
    }

    private static bool ValidTollBatch(CampaignState state) => state.TollBatch is not { } batch ||
        Valid(batch.Port) && batch.Ore is >= 2 and <= TollMaximumOre && batch.Ore % 2 == 0 && batch.Alloy == batch.Ore / 2 &&
        batch.Toll == batch.Alloy * TollPerAlloy && batch.Ready >= 0 &&
        batch.Ready <= state.Tick + (long)TollMaximumOre / 2 * TollSecondsPerAlloy * TicksPerSecond;
}
