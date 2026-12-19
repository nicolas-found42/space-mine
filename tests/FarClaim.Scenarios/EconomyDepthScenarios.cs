using FarClaim.Scenarios;
using FarClaim.Core;

internal static class EconomyDepthScenarios
{
    public static void Run()
    {
        SpotTradesPostBothSides();
        StandingLimitsUseMarginalPrices();
        PendingHullReservesStagedPurchases();
        NeutralFreightBondsConserveEscrow();
        AdvancedStationPaysUpkeep();
        SelectedPriorityChangesPhysicalConsumption();
        StagedBuyingWaitsForLowerPrices();
        BreachRunRestartsRefineryWithoutReplacingRoute();
        HullRecoveryUsesPaidBill();
        StrategicBoundaryScenarios.Run();
    }

    private static void SelectedPriorityChangesPhysicalConsumption()
    {
        var fixture = Campaign.New(41702);
        Check.Park(fixture, Catalog.Home);
        fixture.State.Tick = 20 * Campaign.TicksPerSecond;
        var original = fixture.Local.Port!;
        original.Facilities |= Facilities.Relay | Facilities.Battery | Facilities.Exchange;
        original.Stock = new(Cells: 2);
        original.MarketStock = default;
        original.SupplySeconds = 0;
        original.Processing.ExchangeWork = 0.95f;
        var market = Campaign.Deserialize(fixture.Serialize());

        Check.Give(fixture, new SetPortSupplyPriority(Catalog.Home, PortSupplyPriority.Survival));
        Check.That(!fixture.Execute(new Store(Material.Cells, 1)).Ok,
            "A manual withdrawal bypassed the selected survival floor.");
        Check.Give(market, new SetPortSupplyPriority(Catalog.Home, PortSupplyPriority.Market));
        Check.Tick(fixture, Campaign.TicksPerSecond);
        Check.Tick(market, Campaign.TicksPerSecond);
        var sold = market.Local.Port!;
        Check.That(original.SupplySeconds > 0 && original.Stock.Cells == 1 && original.MarketStock.Cells == 0 &&
            sold.SupplySeconds == 0 && sold.Stock.Cells == 0 && sold.MarketStock.Cells == 2,
            $"Priority did not change real trade versus relay consumption (survival {original.SupplySeconds}s/" +
            $"{original.Stock.Cells}t/{original.MarketStock.Cells}t, market {sold.SupplySeconds}s/{sold.Stock.Cells}t/{sold.MarketStock.Cells}t).");

        Check.Give(fixture, new SetPortSupplyPriority(Catalog.Home, PortSupplyPriority.Military));
        Check.That(Campaign.DepotSpendable(original, Material.Cells, PortSupplyPriority.Military) == 1 &&
            Campaign.DepotSpendable(original, Material.Cells, PortSupplyPriority.Survival) == 0,
            "Survival consumption could draw batteries' selected stock.");
        Check.Give(fixture, new SetPortSupplyPriority(Catalog.Home, PortSupplyPriority.Industry));
        var restored = Campaign.Deserialize(fixture.Serialize());
        Check.That(restored.Local.Port?.Processing.SupplyPriority == PortSupplyPriority.Industry &&
            Campaign.DepotSpendable(restored.Local.Port!, Material.Cells, PortSupplyPriority.Survival) == 0,
            "Industry policy or its material floor did not survive reload.");
    }

    private static void StagedBuyingWaitsForLowerPrices()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var port = game.Local.Port!;
        port.Stock = default;
        port.MarketStock = new(Ore: 2);
        game.Of(Banner.Freehold).Credits = 4000;
        var immediate = game.TradeQuote(Catalog.Home, Material.Ore, 2);
        port.MarketStock = new(Ore: 36);
        var cap = Math.Max(game.TradeQuote(Catalog.Home, Material.Ore, 1),
            game.TradeQuote(Catalog.Home, Material.Ore, 2) - game.TradeQuote(Catalog.Home, Material.Ore, 1));
        port.MarketStock = new(Ore: 2);
        Check.Give(game, new PlaceLimitOrder(Catalog.Home, Material.Ore, true, cap, 2));
        Check.Tick(game, Campaign.TicksPerSecond);
        var order = game.Strategic.LimitOrders.Single();
        Check.That(order.UnitsRemaining == 2 && game.PreviewLimitFill(order) == 0,
            "Staged buy ignored its ceiling while the first supply window was expensive.");
        port.MarketStock = new(Ore: 36); // Simulated supplier restock at the next price window.
        Check.That(game.PreviewLimitFill(order) == 2, "The price-window preview did not recognize available cheap stock.");
        var credits = game.Credits;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.Strategic.LimitOrders.Count == 0 && game.Credits < credits && credits - game.Credits < immediate,
            "Waiting for a stocked exchange did not beat the initial executable price.");

        // One remaining depot slot creates real contention. Registration order
        // decides which staged lot lands, and the later order remains visible.
        port.Stock = new(Silica: port.WarehouseCapacity - 1);
        port.MarketStock = new(Ore: 36);
        port.Processing.ExchangeWork = 0;
        Check.Give(game, new PlaceLimitOrder(Catalog.Home, Material.Ore, true, 1000, 1));
        Check.Give(game, new PlaceLimitOrder(Catalog.Home, Material.Ore, true, 1000, 1));
        var later = game.Strategic.LimitOrders[^1].Id;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(port.Stock.Total == port.WarehouseCapacity && port.Stock.Ore == 1 &&
            game.Strategic.LimitOrders.Single().Id == later && game.PreviewLimitFill(game.Strategic.LimitOrders[0]) == 0,
            "A competing staged lot overbooked the same warehouse space or bypassed the older order.");
    }

    private static void BreachRunRestartsRefineryWithoutReplacingRoute()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var failedSupplier = new SectorId(1);
        var destination = new SectorId(4);
        game.At(failedSupplier).Port = new() { Owner = Banner.Freehold, Funds = 1000, Integrity = 165,
            Facilities = Facilities.Depot, Stock = default };
        var refinery = new Port { Owner = Banner.Freehold, Funds = 1300, Facilities = Facilities.Refinery };
        refinery.Integrity = refinery.MaximumIntegrity;
        game.At(destination).Port = refinery;
        game.Local.Port!.MarketStock = new(Ore: 2);
        game.State.Progress.VisitedMask |= 1 << destination.Value;
        game.Of(Banner.Freehold).Credits = 4000;
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var blocked = game.State.Ships[^1];
        Check.Give(game, new Recruit(blocked.Id, blocked.RequiredCrew));
        var order = new Order(Duty.Haul, failedSupplier, destination, Material.Ore);
        Check.Give(game, new Assign(blocked.Id, order));
        var relief = game.ListBreachFreight(destination).Single();
        Check.That(relief.Units == 2 && relief.RelievesShip == blocked.Id, "A stopped refinery did not post its funded alternate recipe lot.");
        var money = Check.Money(game);
        Check.Give(game, new SignFreight(game.Flagship.Id, relief));
        var id = game.Flagship.Freight!.Id;
        Check.Give(game, new LoadFreight(id));
        Check.That(refinery.Stock.Ore == 0, "Accepting the breach run remotely fed the refinery.");
        Check.Park(game, destination);
        Check.Give(game, new DeliverFreight(id));
        Check.That(Check.Money(game) == money && blocked.Order == order && refinery.Stock.Ore == 2,
            "Physical relief changed the standing order or lost funds or cargo.");
        Check.Tick(game, 12 * Campaign.TicksPerSecond);
        Check.That(refinery.Stock.Alloy == 1 && refinery.Stock.Ore == 0 && blocked.Order == order,
            "The two-tonne recipe did not restart the refinery while the standing route survived.");
    }

    private static void HullRecoveryUsesPaidBill()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var port = game.Local.Port!;
        port.Stock = new(Alloy: 40, Cells: 30);
        game.Of(Banner.Freehold).Credits = 4000;
        var initial = port.Stock;
        Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
        var commissioned = game.State.Ships[^1];
        var bill = initial - port.Stock;
        var loaded = Campaign.Deserialize(game.Serialize()).Find(commissioned.Id)!;
        var recoverable = Campaign.WreckRecovery(loaded);
        Check.That(loaded.ConstructionBill == bill && recoverable == bill.Scale(1, 2) &&
            recoverable.Total < bill.Total && recoverable.Cells > 0,
            "Saved recovery salvage did not derive from the exact paid bill at a material loss.");
    }

    private static void SpotTradesPostBothSides()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var port = game.Local.Port!;
        port.MarketStock = new(Relics: 1);
        game.Of(Banner.Freehold).Credits = 4000;
        var money = Check.Money(game);
        var purchase = game.TradeQuote(Catalog.Home, Material.Relics, 1);
        Check.That(game.OpenAssayIntake(Catalog.Home) == 3, "The home assay office did not post real remaining intake.");
        Check.Give(game, new Exchange(Material.Relics, 1));
        var resale = game.TradeQuote(Catalog.Home, Material.Relics, -1);
        Check.Give(game, new Exchange(Material.Relics, -1));
        Check.That(resale < purchase && Check.Money(game) == money, "Assay premium inverted the spread or created credits.");
        var reloaded = Campaign.Deserialize(game.Serialize());
        var entries = reloaded.RecentEconomyEntries(Catalog.Home).Where(entry => entry.Kind == EconomyEntryKind.SpotTrade).ToArray();
        Check.That(entries.Length == 4 && entries.Count(entry => entry.Units == 1 && entry.Material == Material.Relics) == 2 &&
            entries.Any(entry => entry.From == EconomyAccount.Faction && entry.Credits == purchase) &&
            entries.Any(entry => entry.To == EconomyAccount.Faction && entry.Credits == resale),
            "The saved transaction ledger lost a commodity or payment leg.");
    }

    private static void StandingLimitsUseMarginalPrices()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var port = game.Local.Port!;
        port.MarketStock = new(Ore: 5);
        game.Of(Banner.Freehold).Credits = 4000;
        var price = game.TradeQuote(Catalog.Home, Material.Ore, 1);
        var stash = port.Stock.Ore;
        Check.Give(game, new PlaceLimitOrder(Catalog.Home, Material.Ore, true, price, 5));
        Check.Tick(game, Campaign.TicksPerSecond);
        var bought = port.Stock.Ore - stash;
        Check.That(bought > 0 && bought < 5, "A standing limit did not stop at the marginal price cap.");
        var order = game.Strategic.LimitOrders.Single();
        Check.That(order.UnitsRemaining == 5 - bought, "A partial fill did not preserve the unfilled remainder.");
        Check.Give(game, new CancelLimitOrder(order.Id));
        Check.Tick(game, 5 * Campaign.TicksPerSecond);
        Check.That(game.Strategic.LimitOrders.Count == 0 && game.GetPriceHistory(Catalog.Home, Material.Cells).Count > 0,
            "Cancelling a staged order failed or price history depended on open orders.");
    }

    private static void PendingHullReservesStagedPurchases()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var port = game.Local.Port!;
        port.Stock = default;
        port.MarketStock = new(Alloy: 2);
        game.Of(Banner.Freehold).Credits = 400;
        Check.Give(game, new QueueHull(Hull.Hauler, Catalog.Home));
        Check.Give(game, new PlaceLimitOrder(Catalog.Home, Material.Alloy, true, 1000, 2));
        Check.Tick(game, Campaign.TicksPerSecond);
        var project = port.Build!;
        Check.That(project.StagedInputs.Alloy == 2 && port.Stock.Alloy == 0 &&
            game.ReservedCapacity(Catalog.Home, market: false) >= 2 &&
            !game.Execute(new Store(Material.Alloy, 1)).Ok, "A staged purchase escaped its yard reservation.");
        var restored = Campaign.Deserialize(game.Serialize());
        Check.Give(restored, new CancelHull(Catalog.Home, project.Id));
        Check.That(restored.Local.Port!.Build is null && restored.Local.Port.Stock.Alloy == 2,
            "Cancelling the restored project did not return paid inputs to the depot.");
    }

    private static void NeutralFreightBondsConserveEscrow()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var target = new SectorId(4);
        var receiver = new Port { Owner = Banner.Vesper, Funds = 1200, Facilities = Facilities.Relay,
            Integrity = 160, Stock = new(Cells: 10) };
        game.At(target).Port = receiver;
        game.Local.Port!.MarketStock = new(Cells: 15);
        game.State.Progress.VisitedMask |= 1 << target.Value;
        game.Of(Banner.Freehold).Credits = 4000;
        game.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == Banner.Vesper).Status = Relation.Neutral;
        var terms = game.QuoteFreight(Banner.Freehold, Catalog.Home, target, Material.Cells) ??
            throw new InvalidOperationException("No funded neutral freight fixture.");
        Check.That(terms.Collateral == terms.Units * 4, "Neutral receiver did not quote a refundable bond.");
        var money = Check.Money(game);
        var startingCredits = game.Credits;
        var receiverFunds = receiver.Funds;
        Check.Give(game, new SignFreight(game.Flagship.Id, terms));
        var id = game.Flagship.Freight!.Id;
        Check.That(game.Credits == startingCredits - terms.Purchase - terms.Collateral && Check.Money(game) == money,
            "Freight signing failed to hold the carrier bond exactly once.");
        Check.Give(game, new LoadFreight(id));
        Check.Give(game, new CancelFreight(game.Flagship.Id, id));
        Check.That(receiver.Funds == receiverFunds + terms.Collateral && Check.Money(game) == money &&
            game.Flagship.Cargo.Cells == terms.Units, "Loaded default did not settle the bond while preserving physical cargo.");
    }

    private static void AdvancedStationPaysUpkeep()
    {
        var game = Campaign.New(41702);
        var port = game.At(Catalog.Home).Port!;
        port.Level = 2;
        port.Stock = new(Alloy: 35, Cells: 35, Silica: 20);
        port.Processing.UpkeepSeconds = 119;
        var cost = game.StationUpkeepCost(port);
        Check.That(cost > 0, "Advanced industrial port did not quote upkeep.");
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.RecentEconomyEntries(Catalog.Home).Any(entry => entry.Kind == EconomyEntryKind.StationUpkeep &&
            entry.Credits == cost && entry.To == EconomyAccount.Civilian) &&
            !port.Processing.UpkeepThrottled, "A funded upkeep cycle was not charged and recorded.");
        port.Funds = 0;
        port.Processing.UpkeepSeconds = 119;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(port.Processing.UpkeepUnfunded && port.Processing.UpkeepThrottled, "Unfunded upkeep did not throttle station output.");
    }
}
