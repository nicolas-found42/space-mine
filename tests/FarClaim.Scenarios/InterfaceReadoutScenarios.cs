using FarClaim.Core;

namespace FarClaim.Scenarios;

// Read-only helpers behind Atlas and dossier readouts. They must agree with the rules they summarize
// and must not change campaign state.
internal static class InterfaceReadoutScenarios
{
    public static void FreightOutlook()
    {
        var game = Campaign.New(41702);
        game.Of(Banner.Freehold).Credits = 4000;
        game.Local.Port!.MarketStock = new(Ore: 30, Ice: 30, Alloy: 30, Cells: 30);
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var hauler = game.State.Ships[^1];
        Check.Give(game, new Recruit(hauler.Id, hauler.RequiredCrew));
        Check.That(game.AssessFreight(hauler) is null, "A ship without a contract reported a freight outlook.");
        // The nearest visited port that runs a refinery out of ore posts an ore lot from Home.
        FreightTerms? offer = null;
        foreach (var sector in game.State.Sectors)
        {
            if (sector.Id == Catalog.Home || sector.Port is not { } port) continue;
            port.Facilities |= Catalog.Flag(Facility.Refinery);
            port.Stock = default;
            port.Funds = 5000;
            game.State.Progress.VisitedMask |= 1 << sector.Id.Value;
            if ((offer = game.QuoteFreight(Banner.Freehold, Catalog.Home, sector.Id, Material.Ore)) is not null) break;
        }
        var terms = offer ?? throw new InvalidOperationException("No port within reach accepted an ore lot.");
        Check.Give(game, new SignFreight(hauler.Id, terms));

        var before = game.Serialize();
        var open = game.AssessFreight(hauler);
        Check.That(open is { Blocker: null, ArrivalSeconds: > 0, RemainingSeconds: > 0 } &&
            open.Value.ArrivalSeconds < open.Value.RemainingSeconds,
            $"A routable contract did not report an arrival inside its deadline: {open}.");
        Check.That(game.Serialize().AsSpan().SequenceEqual(before), "Assessing freight changed campaign state.");

        var fuel = hauler.Fuel;
        hauler.Fuel = 0;
        Check.That(game.AssessFreight(hauler)?.Blocker == "FUEL SHORT", "An empty tank did not block the contract.");
        hauler.Fuel = fuel;
        hauler.Cargo = new(Ore: hauler.Capacity);
        Check.That(game.AssessFreight(hauler)?.Blocker == "HOLD FULL", "A full hold did not block the pickup.");
        hauler.Cargo = default;

        var reopened = Campaign.Deserialize(game.Serialize());
        var copy = reopened.Find(hauler.Id)!;
        Check.That(reopened.AssessFreight(copy) == game.AssessFreight(hauler), "A saved contract assessed differently after loading.");
    }
}
