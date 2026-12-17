using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class EconomyEndgameScenarios
{
    // Research 04: costs pay into named civic accounts that then fund civilian
    // purchases and charter dividends, so total credits are conserved.
    public static void CivicAccounts()
    {
        var game = Campaign.New(41702);
        game.Of(Banner.Freehold).Credits = 5_000;
        // The fixture grant above is outside the ledger; rebaseline the audit after it.
        game.State.EconomyOriginCredits = null;
        game.AuditEconomy();
        var home = game.At(Catalog.Home);
        var port = home.Port!;
        var money = Check.Money(game);
        var consumed = game.State.EconomyCreditsConsumed;
        var fund = home.CivilianSpend;

        // Facility upkeep: the station treasury pays the home civic fund.
        port.Level = 2;
        port.Stock = new(Alloy: 35, Cells: 35, Silica: 20);
        port.Processing.UpkeepSeconds = 119;
        var cost = game.StationUpkeepCost(port);
        home.CivilianSpend = fund;
        Check.That(cost > 0, "The level II home port quoted no upkeep.");
        // Silence civilian demand for this step so the fund change is the upkeep alone.
        var market = port.MarketStock;
        port.MarketStock = default;
        Check.Tick(game, Campaign.TicksPerSecond);
        port.MarketStock = market;
        var view = game.CivicAccountOf(Catalog.Home);
        Check.That(view.Name == $"{Catalog.Sector(Catalog.Home).Name} Civic Fund",
            $"The home civic account is unnamed: {view.Name}.");
        Check.That(home.CivilianSpend == fund + cost &&
            view.Sources.Any(line => line.Kind == EconomyEntryKind.StationUpkeep && line.Credits == cost),
            $"Upkeep did not reach the civic fund: fund {fund} → {home.CivilianSpend}, cost {cost}, sources " +
            string.Join(", ", view.Sources.Select(line => $"{line.Label} {line.Credits}")));
        Check.That(game.State.EconomyCreditsConsumed == consumed && Check.Money(game) == money,
            $"Upkeep left circulation: consumed {consumed} → {game.State.EconomyCreditsConsumed}, money {money} → {Check.Money(game)}.");

        // Officer fees go to the home fund too.
        var before = home.CivilianSpend;
        Check.Give(game, new RecruitOfficer("Civic Test", OfficerRole.Captain, OfficerTrait.Quartermaster));
        Check.That(home.CivilianSpend == before + Campaign.OfficerRecruitCost && Check.Money(game) == money &&
            game.CivicAccountOf(Catalog.Home).Sources.Any(line => line.Kind == EconomyEntryKind.Services),
            "The officer recruitment fee did not reach the home civic fund.");

        // Crew wages raised in a sector with no port go to the home fund.
        var empty = game.State.Sectors.First(sector => sector.Port is null && sector.Id != Catalog.Home);
        var patrol = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Civic patrol",
            Sector = empty.Id, Next = empty.Id, Fit = Catalog.Standard, Fuel = 12, Crew = Catalog.Ship(Hull.Escort).Crew,
            Order = new(Duty.Patrol, empty.Id, empty.Id), Voyage = Voyage.Working, CrewPaySeconds = 59
        };
        patrol.HitPoints = patrol.MaximumHull;
        game.State.Ships.Add(patrol);
        var wage = game.CycleCrewPay(patrol);
        var emptyFund = empty.CivilianSpend;
        before = home.CivilianSpend;
        var credits = game.Credits;
        port.MarketStock = default;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(patrol.WagesPaid == wage && game.Credits == credits - wage && home.CivilianSpend == before + wage &&
            empty.CivilianSpend == emptyFund && Check.Money(game) == money,
            $"Patrol wages missed the home fund: paid {patrol.WagesPaid}/{wage}, credits {credits} → {game.Credits}, " +
            $"home {before} → {home.CivilianSpend}, voyage {patrol.Voyage}.");
        port.MarketStock = market;

        // The fund spends: civilian purchases at the exchange and a charter dividend.
        Check.Tick(game, 30 * Campaign.TicksPerSecond);
        view = game.CivicAccountOf(Catalog.Home);
        Check.That(view.Uses.Any(line => line.Kind == EconomyEntryKind.CivilianDemand && line.Credits > 0),
            "The civic fund recorded no civilian purchases.");
        var audit = game.AuditEconomy();
        Check.That(audit.CreditsConserved && audit.LedgerValid && game.State.EconomyCreditsConsumed == consumed,
            $"Civic accounting failed the audit: {audit.Failure}, consumed {game.State.EconomyCreditsConsumed} vs {consumed}.");
        Check.That(view.TotalReceived == view.Sources.Sum(line => line.Credits) && view.Balance == home.CivilianSpend,
            "The civic account view does not add up.");

        var restored = Campaign.Deserialize(game.Serialize());
        var reread = restored.CivicAccountOf(Catalog.Home);
        Check.That(restored.Digest() == game.Digest() && reread.TotalReceived == view.TotalReceived &&
            reread.TotalPaid == view.TotalPaid, "Civic account totals changed across a save round trip.");
        Check.Tick(game, 10 * Campaign.TicksPerSecond);
        Check.Tick(restored, 10 * Campaign.TicksPerSecond);
        Check.That(restored.Digest() == game.Digest(), "Civic accounting diverged after reload.");
    }

    // Research 36 and 01: ships working away from Freehold ports draw field stores
    // and restock from depot Cells. Running out slows the ship; it never stops it.
    public static void FieldStores()
    {
        var game = Campaign.New(41703);
        var home = game.At(Catalog.Home).Port!;
        var empty = game.State.Sectors.First(sector => sector.Port is null && sector.Id != Catalog.Home);
        var patrol = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Stores patrol",
            Sector = empty.Id, Next = empty.Id, Fit = Catalog.Standard, Fuel = 12, Crew = Catalog.Ship(Hull.Escort).Crew,
            Order = new(Duty.Patrol, empty.Id, empty.Id), Voyage = Voyage.Working
        };
        patrol.HitPoints = patrol.MaximumHull;
        game.State.Ships.Add(patrol);
        var stocked = game.LaneHopSeconds(patrol);
        var first = game.AssessFieldStores(patrol);
        Check.That(first.Condition == FieldStoresCondition.Drawing && first.Units == Campaign.FieldStoresCapacity,
            $"A new ship away from port did not start with a full locker: {first.Summary}.");
        Check.That(game.AssessFieldStores(game.Flagship).Condition == FieldStoresCondition.Exempt,
            "The flagship should not draw field stores.");

        // Mid-draw save round trip keeps the timer and the units.
        Check.Tick(game, (Campaign.FieldStoresSecondsPerUnit + 30) * Campaign.TicksPerSecond);
        Check.That(patrol.StoresUsed == 1 && patrol.StoresSeconds == 30,
            $"Stores drew {patrol.StoresUsed} units with {patrol.StoresSeconds} s on the timer after 120 s.");
        var restored = Campaign.Deserialize(game.Serialize());
        var reread = restored.State.Ships.Single(ship => ship.Id == patrol.Id);
        Check.That(restored.Digest() == game.Digest() && reread.StoresUsed == 1 && reread.StoresSeconds == 30,
            "Field stores changed across a save round trip.");
        Check.Tick(game, 40 * Campaign.TicksPerSecond);
        Check.Tick(restored, 40 * Campaign.TicksPerSecond);
        Check.That(restored.Digest() == game.Digest(), "Field stores diverged after reload.");

        // Running out is a soft penalty: slower lanes and lower output, same orders.
        Check.Tick(game, 3 * Campaign.FieldStoresSecondsPerUnit * Campaign.TicksPerSecond);
        var shortage = game.AssessFieldStores(patrol);
        Check.That(patrol.StoresUsed == Campaign.FieldStoresCapacity && game.ShortOfStores(patrol) &&
            shortage.Condition == FieldStoresCondition.Short && shortage.Summary.Contains("80% OUTPUT"),
            $"The patrol did not run short after {Campaign.FieldStoresCapacity} draws: {shortage.Summary}.");
        Check.That(game.LaneHopSeconds(patrol) > stocked,
            $"Short stores did not slow lanes: {stocked} s → {game.LaneHopSeconds(patrol)} s.");
        Check.That(patrol.Order.Duty == Duty.Patrol && patrol.Alive && patrol.Voyage != Voyage.Waiting,
            $"Short stores stopped the ship: {patrol.Voyage} · {patrol.Status}.");
        Check.That(game.State.Log.Any(line => line.Text.Contains("out of field stores")),
            "No notice reported the stores shortfall.");
        Check.Tick(game, 200 * Campaign.TicksPerSecond);
        Check.That(patrol.StoresUsed == Campaign.FieldStoresCapacity && patrol.StoresSeconds == 0,
            "An empty locker kept counting down.");

        // At a Freehold port with no spare Cells the ship stays short but keeps working.
        Check.Park(game, Catalog.Home);
        patrol.Sector = patrol.Next = Catalog.Home;
        patrol.Order = new(Duty.Standby, Catalog.Home, Catalog.Home);
        patrol.Voyage = Voyage.Idle;
        home.Stock = home.Stock.Add(Material.Cells, -home.Stock.Cells);
        Check.Tick(game, 2 * Campaign.FieldStoresRestockSeconds * Campaign.TicksPerSecond);
        Check.That(patrol.StoresUsed == Campaign.FieldStoresCapacity &&
            game.AssessFieldStores(patrol).Condition == FieldStoresCondition.DepotDry,
            $"A dry depot restocked stores or hid the reason: {game.AssessFieldStores(patrol).Summary}.");

        // With Cells, each restock spends one depot Cell for two units, recorded in the ledger.
        home.Stock = home.Stock.Add(Material.Cells, 40);
        var cells = home.Stock.Cells;
        Check.Tick(game, 2 * Campaign.FieldStoresRestockSeconds * Campaign.TicksPerSecond);
        Check.That(patrol.StoresUsed == 0 && game.AssessFieldStores(patrol).Condition == FieldStoresCondition.Stocked &&
            (game.State.EconomyLedger ?? []).Count(entry => entry.Kind == EconomyEntryKind.FleetStores && entry.Ship == patrol.Id) == 2,
            $"Restock left {patrol.StoresUsed} used units; depot Cells {cells} → {home.Stock.Cells}.");
        Check.That(game.LaneHopSeconds(patrol) == stocked, "Restocked stores kept the lane penalty.");
        var audit = game.AuditEconomy();
        Check.That(audit.CreditsConserved && audit.LedgerValid, $"Field stores failed the economy audit: {audit.Failure}.");
    }
}
