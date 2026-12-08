using FarClaim.Core;
using FarClaim.Scenarios;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var scenarios = new (string Name, Action Run)[]
{
    ("first ore through automated delivery", Opening),
    ("opening award funds distinct legal sorties and settles once", WakeAwardRoutes),
    ("earned charters use uncommitted Home funds after civilian exhaustion", CharterFundingRecovery),
    ("precision assay and mass balance", Assay),
    ("handling trade-offs and denial preserve state", Handling),
    ("braking and thermal thrust match the helm profile", FlightProfile),
    ("market spread and warehouse separation", ExchangeRules),
    ("depot forecasts and buyer capacity follow physical bookings", SupplyAndBuyer),
    ("reservation cancellation and deterministic recovery", Reservation),
    ("freight contracts settle physical cargo and both escrows once", FreightCommitments),
    ("patrol endpoints and manual fuel rescue", WatchAndFuel),
    ("named wards share a bounded hit with exactly one ready escort", NamedWard),
    ("plotted standing orders share lane rules and preserve committed transit", PlottedRoute),
    ("diplomatic reviews price the envoy fee and show real lane and freight effects", DiplomacyReview),
    ("prospecting from a depleted belt", Prospecting),
    ("regional postings sample surveyed ore and prioritize a real packet load", RegionalPostings),
    ("stock target shares a depot with other routes", HaulTarget),
    ("shipyard work funds once and launches after supply and siege recover", FundedYard),
    ("a hosted yard can rebuild a fleet after the last owned yard falls", HostedYardRecovery),
    ("displaced rival founder delivers its construction kit back home", RivalFounding),
    ("rival expansion, industry, trade, and combat", RivalSoak),
    ("relay warnings follow actual depot fuel", RelayWarnings),
    ("supported claims, combat capture, and victory", Strategy),
    ("physical corridor proofs reject diverted cargo and witness actual recharge", CorridorProofs),
    ("committed assaults and battery cells resolve in the same strategic tick", CommittedAssault),
    ("damaged crew withdrawal spends fuel once and resumes after physical repair", WithdrawalRecovery),
    ("tactical bolts resolve the first hull intersection", ProjectileImpact),
    ("malformed and interrupted save recovery", Persistence),
    ("process interruption preserves complete save generations at publication boundaries", SaveProcessInterruption),
    ("legacy save migration and active feedback histories", HistorySave),
    ("replay proof identifies a divergent tick across frame cadences", ReplayCadence),
    ("250-ship tactical workload", Stress),
    ("shared native load moves freight while tactical and remote combat run", CombinedLoad),
    ("squadron templates reinforce from nearest yard and player withdrawals auto-resume", SquadronsAndOutliner),
    ("ghost fitting simulator, saved doctrines, 100% swap refund, and refit undo", FitDoctrinesAndUndo),
    ("per-module overheating, burnout, repair paste, and damage-type counters", OverheatAndDamageMatrix),
    ("combined-arms EWAR, repair tenders, utility drones, focus-fire, and tactical pause", CombinedArmsAndTactics),
    ("specialized sector hubs, supply-line bonuses, auto-feeders, and siege reinforcement timers", HubsFeedersAndReinforcement),
    ("named officers, loyalty, doctrine tree with XP-debt respec, policies, and directives", OfficersDoctrinesAndDirectives),
    ("probe scanning, multi-stage excavations, blueprint ME/TE research, relics, and graded intel", ExplorationRelicsAndIntel),
    ("war exhaustion truces, vassals, commercial flipping, raider heat, limit orders, and couriers", StrategicDiplomacyAndMarkets),
    ("escalating frontier crisis, situations, multi-stage megastructures, and 4 victory charters", CrisisMegastructuresAndVictories),
    ("campaign setup sliders, security tiers, deadspace, side objectives, bookmarks, overview, and atlas lenses", GalaxyConfigAndTelemetry)
};
try
{
    if (args is ["--inspect-playtest-save", var playtestSave])
    {
        InspectPlaytestSave(playtestSave);
        return 0;
    }
    var seed = 41702;
    if (args is ["--record", _, .., "--seed", var requestedSeed])
    {
        if (!int.TryParse(requestedSeed, out seed)) throw new ArgumentException("Use a signed integer campaign seed.");
        args = args[..^2];
    }
    if (args is ["--interrupt-save", var savePath, var boundary] && Enum.TryParse<SaveBoundary>(boundary, out var stopAt))
    {
        var campaign = Campaign.Open(savePath).Campaign;
        Check.Tick(campaign, 77);
        campaign.Save(savePath, observed =>
        {
            if (observed != stopAt) return;
            Console.WriteLine(observed);
            Console.Out.Flush();
            using var gate = new ManualResetEventSlim(false);
            gate.Wait(TimeSpan.FromSeconds(10));
        });
        return 0;
    }
    if (args is ["--record", _] || args is ["--record", _, "--trade-led" or "--opening" or "--opening-award" or "--frontier-recovery"])
    {
        var tradeLed = args is ["--record", _, "--trade-led"];
        var award = args is ["--record", _, "--opening-award"];
        var opening = award || args is ["--record", _, "--opening"];
        var recovery = args is ["--record", _, "--frontier-recovery"];
        var pilot = PlayOpening(award, recordProof: true, seed);
        if (!opening) PlayFurther(pilot, tradeLed, recovery);
        pilot.Write(args[1]);
        var route = opening ? "First sortie" : recovery ? "Frontier recovery" : tradeLed ? "Trade-led" : "Production-led";
        Console.WriteLine($"{route} replay: seed {seed}, {pilot.Segments.Count:N0} segments, {pilot.Game.State.Tick:N0} ticks, {pilot.Game.Digest()}");
        return 0;
    }
    if (args.Length != 0) throw new ArgumentException("Use --inspect-playtest-save file, --record directory [--trade-led | --opening | --opening-award | --frontier-recovery] [--seed n], or omit arguments to run the scenarios.");
    foreach (var scenario in scenarios)
    {
        var time = Stopwatch.StartNew();
        scenario.Run();
        Console.WriteLine($"PASS {scenario.Name} [{time.Elapsed.TotalMilliseconds:F0} ms]");
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}

static void InspectPlaytestSave(string filename)
{
    var loaded = Campaign.Open(Path.GetFullPath(filename));
    var campaign = loaded.Campaign;
    var state = campaign.State;
    var progress = state.Progress;
    var corridor = campaign.AssessCorridor();
    var result = new
    {
        generation = loaded.Recovered ? "backup" : "primary",
        seed = state.Seed,
        tick = state.Tick,
        stateSha256 = campaign.Digest(),
        collectedTonnes = progress.Collected,
        exchangeSoldTonnes = progress.Sold,
        refits = progress.Refit,
        shipsCommissioned = progress.Commissioned,
        crewDeliveredTonnes = progress.Delivered,
        captures = progress.Captures,
        hostilesDefeated = progress.Defeated,
        treaties = progress.Treaties,
        currentConnectedClaims = corridor.Connected,
        currentCrewedFleet = corridor.Crewed,
        ratified = progress.Won
    };
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
}

static Pilot PlayToFirstSale(bool recordProof = false, int seed = 41702)
{
    var pilot = new Pilot(seed, recordProof);
    pilot.Mark("01-cockpit");
    pilot.Tick(90, new(0, 0, false, true, false, false));
    pilot.Mark("01a-survey-return");
    var rock = pilot.Game.Local.Rocks[0];
    pilot.Mine(rock, 16);
    pilot.Mark("02-first-cargo");
    pilot.Dock();
    pilot.Command(new TradeHold());
    return pilot;
}

static Pilot PlayOpening(bool useAward = false, bool recordProof = false, int seed = 41702)
{
    var pilot = PlayToFirstSale(recordProof, seed);
    if (useAward)
    {
        pilot.Mark("02a-wake-award");
        var quote = pilot.Game.QuoteWakeAward(AwardUse.SurveyArray);
        pilot.Command(new FileCharter(Campaign.WakeAward, AwardUse.SurveyArray, quote.Terms));
    }
    pilot.FileAll();
    pilot.Mark("03-exchange");
    if (!useAward) pilot.Command(new Equip(pilot.Ship.Id, Module.Torch));
    pilot.FileAll();
    pilot.Mark(useAward ? "04-survey-refit" : "04-refit");
    pilot.Command(new Commission(Hull.Miner, Catalog.Home));
    var miner = pilot.Game.State.Ships[^1];
    pilot.Command(new Recruit(miner.Id, miner.RequiredCrew));
    pilot.Command(new Assign(miner.Id, new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ore)));
    pilot.FileAll();
    pilot.Tick(26 * Campaign.TicksPerSecond);
    Check.That(miner.Deliveries > 0, $"Crew failed to deliver: {miner.Status}");
    pilot.FileAll();
    pilot.Mark("05-first-fleet");
    return pilot;
}

static void WakeAwardRoutes()
{
    foreach (var use in Enum.GetValues<AwardUse>())
    {
        var pilot = PlayToFirstSale();
        var game = pilot.Game;
        var beforeCredits = game.Credits;
        var beforeMoney = Check.Money(game);
        var quote = game.QuoteWakeAward(use);
        Check.That(quote.Blocker is null, $"{use} was unavailable after the legal first sale: {quote.Blocker}");
        var filing = new FileCharter(Campaign.WakeAward, use, quote.Terms);
        var restored = Campaign.Deserialize(game.Serialize());
        Check.Give(restored, filing);
        pilot.Command(filing);
        Check.That(game.Digest() == restored.Digest() && Check.Money(game) == beforeMoney &&
            game.Credits == beforeCredits + quote.Payout - quote.Cost, $"{use} changed the award accounting.");
        var currentCredits = game.Credits;
        Check.That(!game.Execute(filing).Ok && game.Credits == currentCredits, "The award was settled twice.");

        switch (use)
        {
            case AwardUse.Cash:
                pilot.FileAll();
                var crew = CreateCrew(pilot, Hull.Miner);
                Check.That(game.Find(crew) is { Crew: > 0 }, "Cash failed to finance the next commission.");
                break;
            case AwardUse.SurveyArray:
                Check.That(pilot.Ship.Fit.Scanner == Module.SurveyArray, "The award did not install the quoted scanner.");
                pilot.Travel(new(1));
                pilot.Tick(30, new(0, 0, true, true, false, false));
                Check.That((game.State.Progress.SurveyMask & 2) != 0, "The outfitted rig did not survey the next sector.");
                break;
            case AwardUse.SpotFreight:
                var material = quote.Material!.Value;
                Check.That(pilot.Ship.Cargo[material] == quote.Quantity, "The award did not load physical freight.");
                var resale = Campaign.Deserialize(game.Serialize());
                if (resale.Execute(new Exchange(material, -quote.Quantity)).Ok)
                    Check.That(resale.Credits <= beforeCredits + quote.Payout, "Immediate local resale created an award arbitrage.");
                pilot.Travel(quote.Buyer!.Value);
                pilot.Dock();
                pilot.Command(new Exchange(material, -quote.Quantity));
                Check.That(pilot.Ship.Cargo[material] == 0, "The lot was not sold to the published buyer.");
                break;
        }
    }

    var changed = PlayToFirstSale().Game;
    var freight = changed.QuoteWakeAward(AwardUse.SpotFreight);
    var prior = changed.Credits;
    changed.Local.Port!.MarketStock = default;
    Check.That(!changed.Execute(new FileCharter(Campaign.WakeAward, AwardUse.SpotFreight, freight.Terms)).Ok &&
        changed.Credits == prior && changed.QuoteWakeAward(AwardUse.Cash).Blocker is null,
        "A stale freight offer prevented a later cash filing.");
}

static void Opening()
{
    var pilot = PlayOpening();
    var game = pilot.Game;
    Check.That(game.State.Progress is { Surveyed: > 0, Collected: >= 12, Sold: >= 12, Refit: 1, Commissioned: 1, Delivered: >= 18 },
        "Opening skipped a required milestone.");
    Check.That(game.Flagship.Fit.Drive == Module.Torch && game.Flagship.Docked, "Fitting or docking did not persist.");
    var crew = game.State.Ships.Single(ship => ship.Banner == Banner.Freehold && ship.Id != game.Flagship.Id);
    Check.That(crew.Status.Contains("depot limit") && crew.Status.Contains("add a depot or reroute"),
        $"The first constrained delivery should identify its material limit and a recovery action. Got: {crew.Status}");
    Console.WriteLine($"  first crew waits at {crew.Status}");
    Check.World(game);

    var buyer = Campaign.New();
    buyer.Of(Banner.Freehold).Credits = 3000;
    Check.Park(buyer, Catalog.Home);
    Check.Give(buyer, new Commission(Hull.Miner, Catalog.Home));
    var seller = buyer.State.Ships[^1];
    Check.Give(buyer, new Recruit(seller.Id, seller.RequiredCrew));
    Check.Give(buyer, new Assign(seller.Id, new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ore, true)));
    seller.Cargo = new(Ore: seller.Capacity);
    buyer.Local.CivilianSpend = 0;
    buyer.Local.Port!.Funds = 0;
    Check.Tick(buyer, 60);
    Check.That(seller.Status.StartsWith("Exchange cannot fund this load") && seller.Cargo.Total == seller.Capacity,
        "Unfunded market and full depot paths must remain distinct and keep stranded cargo aboard.");
    buyer.Local.Port.Funds = 2000;
    Check.Tick(buyer, 60);
    Check.That(seller.Deliveries == 1 && seller.Cargo.Total < seller.Capacity,
        "A restored exchange treasury did not unblock a booked delivery.");
    Console.WriteLine("  unfunded exchange preserved cargo and resumed after treasury funding.");
}

static void PlayFurther(Pilot pilot, bool tradeLed, bool recovery)
{
    var game = pilot.Game;
    if (!tradeLed)
    {
        pilot.Command(new Construct(Catalog.Home, Facility.Refinery));
        pilot.Tick(34 * Campaign.TicksPerSecond);
        pilot.FileAll();
        pilot.Mark("06-industry");
    }
    pilot.Travel(new(1));
    pilot.Tick(90, new(0, 0, true, true, false, false));
    pilot.Mark("07-second-sector");
    Fill(pilot, Material.Relics, 16);
    pilot.Travel(Catalog.Home);
    pilot.Dock();
    pilot.Command(new TradeHold());
    pilot.FileAll();
    pilot.Mark("08-relic-market");
    pilot.Command(new Equip(pilot.Ship.Id, Module.ShieldedRack));
    var relics = CreateCrew(pilot, Hull.Miner);
    pilot.Command(new Assign(relics, new(Duty.Mine, new(1), Catalog.Home, Material.Relics, true)));
    pilot.Tick(75 * 60);
    pilot.FileAll();
    if (tradeLed) StartTradeIndustry(pilot);
    var ice = CreateCrew(pilot, Hull.Miner);
    pilot.Command(new Assign(ice, new(Duty.Mine, new(2), Catalog.Home, Material.Ice, ProspectNearby: true)));
    pilot.FileAll();
    pilot.Tick(36 * 60);
    pilot.Mark("09-production-chain");
    var iceFront = new SectorId(2);
    var firstFront = tradeLed && game.At(iceFront).Port is null ? iceFront : BestFront(game);
    if (game.At(firstFront).Port is null && EstablishClaim(pilot, firstFront))
    {
        pilot.Tick(18 * 60);
        pilot.FileAll();
        pilot.Mark("10-frontier-claim");
    }

    ReturnToWake(pilot);
    var house = game.At(Catalog.Home).Port!;
    Await(pilot, () => game.Credits >= 510 && house.Stock.Covers(Campaign.UpgradeCost(house.Level)),
        220, "Wake yard expansion");
    pilot.Command(new Upgrade(Catalog.Home));

    var wing = new List<ShipId>();
    for (var i = 0; i < 3; i++)
    {
        var quote = Catalog.Ship(Hull.Frigate);
        Await(pilot, () => game.Credits >= quote.Price + quote.Crew * 58 && house.Stock.Covers(quote.Materials),
            310, $"frigate {i + 1} cost and materials");
        wing.Add(CreateCrew(pilot, Hull.Frigate));
        pilot.FileAll();
    }
    Await(pilot, () => game.Credits >= 430 && house.Stock.Covers(Catalog.Station(Facility.Battery).Cost),
        250, "home defenses");
    pilot.Command(new Construct(Catalog.Home, Facility.Battery));
    var homeGuard = wing[0];
    wing.RemoveAt(0);
    pilot.Command(new Assign(homeGuard, new(Duty.Patrol, Catalog.Home, Catalog.Home)));
    pilot.Mark("11-frigate-fleet");

    var expeditions = new int[Catalog.SectorCount];
    var garrisons = new Dictionary<SectorId, ShipId>();
    for (var attempts = 0; attempts < 14 && OwnedCorridor(game).Count < 7; attempts++)
    {
        var target = BestFront(game, preferCapture: game.State.Progress.Captures == 0, expeditions);
        expeditions[target.Value]++;
        Console.WriteLine($"    frontier={string.Join(',', OwnedCorridor(game).Select(id => id.Value))} target={target.Value}");
        if (game.At(target).Port is null)
        {
            if (EstablishClaim(pilot, target)) pilot.Mark($"12-claim-{target.Value}");
        }
        else
        {
            ReturnToWake(pilot);
            wing.RemoveAll(id => game.Find(id) is not { Alive: true });
            while (wing.Count < 2)
            {
                var replacement = Catalog.Ship(Hull.Frigate);
                Await(pilot, () => game.Credits >= replacement.Price + replacement.Crew * 58 + 325 &&
                    house.Stock.Covers(replacement.Materials), 310, "replacement line frigate");
                wing.Add(CreateCrew(pilot, Hull.Frigate));
            }
            TakeClaim(pilot, target, wing);
            var threats = game.State.Diplomacy.Where(pair => pair.A == Banner.Freehold && pair.Status == Relation.War)
                .Select(pair => pair.B).ToArray();
            foreach (var enemy in threats)
            {
                Await(pilot, () => game.QuotePosture(enemy, Relation.Neutral).Blocker is null, 100, "ceasefire envoy",
                    game.QuotePosture(enemy, Relation.Neutral).Fee);
                pilot.Command(new SetRelation(enemy, Relation.Neutral));
            }
            var secured = game.At(target).Port;
            var battery = Catalog.Station(Facility.Battery);
            if (secured is { Owner: Banner.Freehold } && !secured.Has(Facility.Battery) &&
                secured.Stock.Covers(battery.Cost) && game.Credits >= battery.Price + 325)
                pilot.Command(new Construct(target, Facility.Battery));
            if (secured is { Owner: Banner.Freehold, Stock.Cells: > 0 } && secured.Has(Facility.Battery))
                pilot.Command(new SetBatteryPolicy(target, BatteryPolicy.HoldForAssaults));
            var patrol = Catalog.Ship(Hull.Escort);
            var anchor = OwnedCorridor(game).Where(id => id != Catalog.Home &&
                (!garrisons.TryGetValue(id, out var guard) || game.Find(guard) is not { Alive: true }))
                .OrderByDescending(id => Catalog.Lanes.Count(lane => lane.A == id || lane.B == id))
                .ThenBy(id => id.Value).FirstOrDefault();
            if (anchor != Catalog.Home && garrisons.Count < 3 && house.Stock.Covers(patrol.Materials) &&
                game.Credits >= patrol.Price + patrol.Crew * 58 + 325)
            {
                var guard = CreateCrew(pilot, Hull.Escort);
                pilot.Command(new Assign(guard, new(Duty.Patrol, anchor, anchor)));
                garrisons[anchor] = guard;
            }
        }
        pilot.FileAll();
    }

    var owned = OwnedCorridor(game).ToArray();
    Check.That(owned.Length >= 7, "Frontier plan did not establish seven connected ports.");
    var proofMode = tradeLed ? CorridorEvidence.ReserveEndurance : CorridorEvidence.FrontierDelivery;
    var testimony = game.QuoteCorridorProof(proofMode) ?? throw new InvalidOperationException("No corridor proof fit the controlled territory.");
    pilot.Command(new PledgeCorridor(proofMode, testimony.First, testimony.Second));
    foreach (var relation in game.State.Diplomacy.Where(pair => pair.A == Banner.Freehold && pair.Status == Relation.War))
    {
        Await(pilot, () => game.Credits >= 325 && game.State.Tick >= relation.ChangedAt + 30 * 60, 150, "neutral-armistice");
        pilot.Command(new SetRelation(relation.B, Relation.Neutral));
    }
    ReturnToWake(pilot);
    var haulerSpec = Catalog.Ship(Hull.Hauler);
    Await(pilot, () => game.Credits >= haulerSpec.Price + haulerSpec.Crew * 58 && house.Stock.Covers(haulerSpec.Materials),
        250, "frontier relief hauler", haulerSpec.Price + haulerSpec.Crew * 58);
    var relief = CreateCrew(pilot, Hull.Hauler);
    pilot.Command(new SwitchFlagship(relief));
    pilot.Mark("15-relief-fleet");
    var nearRelays = owned.Where(id => id != Catalog.Home).OrderBy(id =>
    {
        game.FindLane(Catalog.Home, id, Banner.Freehold, false, out _, out var hops);
        return hops;
    }).Take(3).ToArray();
    foreach (var endpoint in nearRelays)
    {
        var reserve = game.State.Ships.FirstOrDefault(ship => ship is { Banner: Banner.Freehold, Alive: true, Hull: Hull.Hauler,
            Order.Duty: Duty.Standby, Freight: null, Withdrawal: null, Shipment: null } && ship.Id != game.Flagship.Id &&
            ship.Crew >= ship.RequiredCrew && ship.Cargo.Total == 0);
        if (reserve is null)
            Await(pilot, () => game.Credits >= haulerSpec.Price + haulerSpec.Crew * 58 && house.Stock.Covers(haulerSpec.Materials),
                245, $"supply freighter for {Catalog.Sector(endpoint).Name}", haulerSpec.Price + haulerSpec.Crew * 58);
        var freighter = reserve?.Id ?? CreateCrew(pilot, Hull.Hauler);
        pilot.Command(new Assign(freighter, new(Duty.Haul, Catalog.Home, endpoint, Material.Cells, StockTarget: 15)));
    }
    pilot.Mark("16-relay-supply-fleet");
    for (var wave = 0; wave < 4 && !game.State.Progress.Won; wave++)
    {
        if (proofMode == CorridorEvidence.FrontierDelivery && game.State.Progress.CorridorProof is { SecondRecharged: false, InDepot: < 2 })
        {
            ReturnToWake(pilot);
            if (pilot.Ship.Sector != testimony.First) { pilot.Travel(testimony.First); pilot.Dock(); }
            Await(pilot, () => game.At(testimony.First).Port?.Stock.Cells >= 2, 180, "the two witnessed flux cells");
            pilot.Command(new Store(Material.Cells, 2));
            pilot.Mark("16a-proof-cells-loaded");
            pilot.Travel(testimony.Second);
            pilot.Dock();
            pilot.Command(new Store(Material.Cells, -2));
            Check.That(game.State.Progress.CorridorProof is { InDepot: 2 }, "The witnessed lot did not reach the named depot.");
            pilot.Mark("16b-proof-cells-delivered");
        }
        var needingFuel = owned.Where(id => id != Catalog.Home && !nearRelays.Contains(id)).ToList();
        while (needingFuel.Count > 0)
        {
            ReturnToWake(pilot);
            var quantity = Math.Min(needingFuel.Count, pilot.Ship.Capacity / 13) * 13;
            Await(pilot, () => house.Stock.Cells >= quantity + 3, 280, "replacement supply cells");
            pilot.Command(new Store(Material.Cells, quantity));
            while (pilot.Ship.Cargo.Cells >= 13 && needingFuel.Count > 0)
            {
                var at = needingFuel.OrderBy(id =>
                {
                    game.FindLane(pilot.Ship.Sector, id, Banner.Freehold, true, out _, out var hops);
                    return hops;
                }).First();
                pilot.Travel(at);
                pilot.Dock();
                pilot.Command(new Store(Material.Cells, -13));
                needingFuel.Remove(at);
            }
        }
        pilot.Tick(64 * 60, new(0, 0, true, false, false, false));
        pilot.FileAll();
        Console.WriteLine($"    hold={game.State.Progress.CampaignHolds} connected={game.ConnectedClaims()} captured={game.State.Progress.Captures} " +
            $"support={string.Join(" ", owned.Select(id => $"{id.Value}:{game.At(id).Port?.Stock.Cells}/{game.At(id).Port?.SupplySeconds}/{game.At(id).ControlSeconds}"))} " +
            $"proof={game.State.Progress.CorridorProof}");
    }
    Check.That(game.State.Progress.Won && game.State.Progress.Captures > 0,
        $"Legal progression stalled. Connected={game.ConnectedClaims()} captures={game.State.Progress.Captures}, " +
        $"support={string.Join(" ", owned.Select(id => $"{id.Value}:{game.At(id).Port?.Stock.Cells}/{game.At(id).HostileSeconds}"))}.");
    pilot.Mark("18-campaign-victory");
    if (recovery)
    {
        ExerciseFrontierRecovery(pilot, owned, nearRelays);
        return;
    }
    ReturnToWake(pilot);
    Await(pilot, () => game.Credits >= Campaign.UpgradePrice(house.Level) &&
        house.Stock.Covers(Campaign.UpgradeCost(house.Level)), 310, "level III shipyard");
    pilot.Command(new Upgrade(Catalog.Home));
    var capital = Catalog.Ship(Hull.Capital);
    if (house.Stock.Alloy < capital.Materials.Alloy)
    {
        var producer = game.State.Ships.FirstOrDefault(ship => ship is { Alive: true, Banner: Banner.Freehold } &&
            ship.Order is { Duty: Duty.Mine, Material: Material.Ore, ProspectNearby: false });
        if (producer is not null)
            pilot.Command(new Assign(producer.Id, producer.Order with { ProspectNearby = true }));
        if (tradeLed)
        {
            var tender = game.State.Ships.FirstOrDefault(ship => ship is { Alive: true, Banner: Banner.Freehold, Hull: Hull.Hauler } &&
                ship.Id != game.Flagship.Id && ship.Freight is null && ship.Withdrawal is null && ship.Shipment is null && ship.Cargo.Total == 0);
            var supplier = game.State.Sectors.Where(sector => sector.Port is { Owner: not Banner.Freehold } foreign &&
                foreign.Has(Facility.Exchange) && foreign.MarketStock.Alloy > 0 && game.Accessible(Banner.Freehold, sector.Id) &&
                game.FindLane(Catalog.Home, sector.Id, Banner.Freehold, false, out _, out _))
                .OrderByDescending(sector => sector.Port!.MarketStock.Alloy).FirstOrDefault();
            if (tender is not null && supplier is not null)
                pilot.Command(new Assign(tender.Id, new(Duty.Haul, supplier.Id, Catalog.Home, Material.Alloy,
                    StockTarget: capital.Materials.Alloy + 5)));
        }
    }
    Await(pilot, () => game.Credits >= capital.Price + capital.Crew * 58 && house.Stock.Covers(capital.Materials),
        310, "capital hull and crew", capital.Price + capital.Crew * 58);
    var flagship = CreateCrew(pilot, Hull.Capital);
    pilot.Command(new SwitchFlagship(flagship));
    var rival = game.State.Sectors.First(sector => sector.Port is { Owner: not Banner.Freehold } port &&
        port.Has(Facility.Shipyard)).Port!.Owner;
    if (game.Between(Banner.Freehold, rival) != Relation.War)
    {
        var channel = game.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == rival);
        Await(pilot, () => channel.ChangedAt == 0 || game.State.Tick >= channel.ChangedAt + 30 * 60, 40, "war posture cooldown");
        pilot.Command(new SetRelation(rival, Relation.War));
    }
    EngageFromHelm(pilot, rival);
}

static void ExerciseFrontierRecovery(Pilot pilot, IReadOnlyList<SectorId> owned, IReadOnlyList<SectorId> endpoints)
{
    var game = pilot.Game;
    ReturnToWake(pilot);
    var home = game.Local.Port!;
    var quote = Catalog.Ship(Hull.Hauler);
    foreach (var endpoint in owned.Where(id => id != Catalog.Home && !endpoints.Contains(id)))
    {
        Await(pilot, () => game.Credits >= quote.Price + quote.Crew * 58 && home.Stock.Covers(quote.Materials),
            240, $"standing supply for {Catalog.Sector(endpoint).Name}");
        var relief = CreateCrew(pilot, Hull.Hauler);
        pilot.Command(new Assign(relief, new(Duty.Haul, Catalog.Home, endpoint, Material.Cells, StockTarget: 15)));
    }
    Await(pilot, () => game.ConnectedClaims() >= owned.Count, 180, "all frontier routes to sustain the seven-sector corridor");
    var at = endpoints.First(id => game.At(id).Port is { Owner: Banner.Freehold } candidate &&
        candidate.Has(Facility.Relay) && !candidate.Has(Facility.Refinery));
    var sector = game.At(at);
    var port = sector.Port!;
    var hauler = game.State.Ships.Single(ship => ship.Banner == Banner.Freehold &&
        ship.Order is { Duty: Duty.Haul, Material: Material.Cells } order && order.Destination == at);
    var originalOrder = hauler.Order;
    pilot.Travel(at);
    pilot.Dock();
    Await(pilot, () => game.ConnectedClaims() >= owned.Count && game.HasUncontestedSupply(at) && port.Stock.Cells > 0,
        180, "the charged corridor to settle before interrupting one relay");
    var initialConnected = game.ConnectedClaims();
    Check.That(sector.Controller == Banner.Freehold && game.Supplied(at) && port.Stock.Cells > 0,
        "Recovery exercise did not start with an operating claim.");
    pilot.Command(new Assign(hauler.Id, new(Duty.Standby, hauler.Sector, hauler.Sector)));
    var removed = port.Stock.Cells;
    pilot.Command(new Store(Material.Cells, removed));
    pilot.ConfirmResume(5 * Campaign.TicksPerSecond, context: "interrupted relay");
    Await(pilot, () => !game.Supplied(at), 35, "relay capacitor to discharge");
    Check.That(sector.Controller == Banner.Freehold && game.ConnectedClaims() < initialConnected,
        $"Offline relay still expected to hold ownership but drop out of the corridor. " +
        $"Controller={sector.Controller}, control={sector.ControlSeconds}, before={initialConnected}, after={game.ConnectedClaims()}.");
    pilot.Mark($"20-claim-unpowered-{at.Value}");
    Await(pilot, () => sector.Controller is null, 45, "unsupported claim to lapse");
    Check.That(port.Owner == Banner.Freehold && port.Stock.Cells == 0 && pilot.Ship.Cargo.Cells == removed,
        "A relay outage must preserve the port and the physical withdrawn cargo.");
    pilot.Mark($"20-claim-lost-{at.Value}");

    var deliveredBefore = hauler.Deliveries;
    pilot.Command(new Assign(hauler.Id, originalOrder));
    Await(pilot, () => hauler.Sector != at || hauler.TransitSeconds > 0, 90, "cell carrier to take the reopened route");
    pilot.Mark($"20-claim-routes-{at.Value}");
    Await(pilot, () => sector.Controller == Banner.Freehold, 220, "freighter delivery to restore the claim");
    Check.That(hauler.Deliveries > deliveredBefore && game.Supplied(at) &&
        game.ConnectedClaims() >= initialConnected && pilot.Ship.Cargo.Cells == removed,
        $"Recovery evidence: freight {deliveredBefore}→{hauler.Deliveries}, supplied={game.Supplied(at)}, " +
        $"corridor {initialConnected}→{game.ConnectedClaims()}, cargo {removed}→{pilot.Ship.Cargo.Cells}.");
    pilot.Mark($"20-claim-restored-{at.Value}");
    pilot.ConfirmResume(40 * Campaign.TicksPerSecond, context: "restored corridor");
    Check.That(game.ConnectedClaims() >= initialConnected && game.Supplied(at),
        "The restored supply network lost the corridor during the follow-up hold.");
    pilot.Mark($"20-claim-stable-{at.Value}");
    Console.WriteLine($"    resumed cell route restored {Catalog.Sector(at).Name}: {initialConnected} linked sectors, " +
        $"{removed} t still aboard the flagship, {hauler.Deliveries - deliveredBefore} new hauler deliveries.");
}

static void StartTradeIndustry(Pilot pilot)
{
    var game = pilot.Game;
    var home = game.At(Catalog.Home).Port!;
    var tender = Catalog.Ship(Hull.Hauler);
    Await(pilot, () => game.Credits > tender.Price + tender.Crew * 58 + 200 && home.Stock.Covers(tender.Materials),
        185, "trade charter and procurement tender");
    var ship = game.Find(CreateCrew(pilot, Hull.Hauler))!;
    foreach (var material in new[] { Material.Alloy, Material.Cells })
    {
        var supplier = game.State.Sectors.Where(sector => sector.Port is { Owner: not Banner.Freehold } port &&
            port.Has(Facility.Exchange) && game.Accessible(Banner.Freehold, sector.Id) &&
            game.FindLane(Catalog.Home, sector.Id, Banner.Freehold, false, out _, out _))
            .OrderByDescending(sector => sector.Port!.MarketStock[material]).ThenBy(sector =>
                game.Market(sector.Id, material).Ask).FirstOrDefault();
        Check.That(supplier is not null, $"No accessible {material} supplier for trade-led opening.");
        var source = supplier!.Id;
        var previousDeliveries = ship.Deliveries;
        var previousMargin = ship.LifetimeMargin;
        var target = material == Material.Alloy ? 32 : 16;
        pilot.Command(new Assign(ship.Id, new(Duty.Haul, source, Catalog.Home, material, StockTarget: target)));
        Await(pilot, () => ship.Deliveries > previousDeliveries && ship.LifetimeMargin < previousMargin,
            310, $"first paid {material} shipment");
    }
    Check.That(!home.Has(Facility.Refinery), "Trade-led opening relied on a local refinery before paid procurement.");
    pilot.Mark("06-import-fleet");
    Await(pilot, () => home.Stock.Covers(Catalog.Station(Facility.Refinery).Cost) &&
        game.Credits >= Catalog.Station(Facility.Refinery).Price + 690, 185, "commercial capital for refinery and ice crew");
    pilot.Command(new Construct(Catalog.Home, Facility.Refinery));
    pilot.Command(new Assign(ship.Id, new(Duty.Standby, ship.Sector, ship.Sector)));
    pilot.FileAll();
}

static void Await(Pilot pilot, Func<bool> ready, int seconds, string milestone, int reserveCredits = 0)
{
    for (var i = 0; i < seconds && !ready(); i++)
    {
        pilot.Tick(60, new(0, 0, true, false, false, false));
        if (i % 30 == 0)
        {
            pilot.FileAll();
            if (pilot.Game.Credits < reserveCredits) RaiseWakeFunds(pilot);
        }
    }
    Check.That(ready(), $"Timed out waiting for {milestone} at {pilot.Game.State.Tick / 60}s / {pilot.Game.Credits} cr. " +
        $"Wake stock {pilot.Game.At(Catalog.Home).Port?.Stock}. " +
        string.Join(" | ", pilot.Game.State.Ships.Where(ship => ship.Banner == Banner.Freehold).Select(ship => ship.Status)));
}

static void RaiseWakeFunds(Pilot pilot)
{
    if (pilot.Ship is not { Docked: true } ship || ship.Sector != Catalog.Home ||
        pilot.Game.Local.Port is not { Owner: Banner.Freehold } port) return;
    var game = pilot.Game;
    var stalledMiners = game.State.Ships.Where(worker => worker is { Alive: true, Banner: Banner.Freehold, Order.Duty: Duty.Mine,
        Voyage: Voyage.Waiting } && !worker.Order.ProspectNearby && worker.Id != game.Flagship.Id && worker.Withdrawal is null &&
        worker.Posting is null && worker.Freight is null).ToArray();
    foreach (var worker in stalledMiners)
        pilot.Command(new Assign(worker.Id, worker.Order with { ProspectNearby = true }));
    foreach (var material in new[] { Material.Relics, Material.Silica, Material.Ice, Material.Cells, Material.Alloy })
    {
        var reserve = material switch { Material.Cells => 48, Material.Alloy => 48, Material.Ice => 18, _ => 6 };
        var quantity = Math.Min(ship.Capacity - ship.Cargo.Total, port.Stock[material] - reserve);
        if (quantity <= 0) continue;
        var quote = game.QuoteBuyer(Catalog.Home, material, quantity);
        if (quote.ExecutableUnits < 1) continue;
        pilot.Command(new Store(material, quote.ExecutableUnits));
        pilot.Command(new Exchange(material, -quote.ExecutableUnits));
    }
}

static void ReturnToWake(Pilot pilot)
{
    if (pilot.Ship.Sector != Catalog.Home) pilot.Travel(Catalog.Home);
    pilot.Dock();
    if (pilot.Ship.Cargo.Total != 0)
    {
        var game = pilot.Game;
        var port = game.Local.Port!;
        var depot = Catalog.Station(Facility.Depot);
        if (game.AvailableCapacity(Catalog.Home, false) < pilot.Ship.Cargo.Total && !port.Has(Facility.Depot) &&
            (port.Stock + pilot.Ship.Cargo).Covers(depot.Cost) && game.Credits >= depot.Price)
            pilot.Command(new Construct(Catalog.Home, Facility.Depot));
        var overflow = Math.Max(0, pilot.Ship.Cargo.Total - game.AvailableCapacity(Catalog.Home, false));
        foreach (var material in Catalog.Materials)
        {
            if (overflow == 0) break;
            var forSale = Math.Min(overflow, pilot.Ship.Cargo[material]);
            if (forSale == 0) continue;
            var quote = game.QuoteBuyer(Catalog.Home, material, forSale);
            if (quote.ExecutableUnits == 0) continue;
            pilot.Command(new Exchange(material, -quote.ExecutableUnits));
            overflow -= quote.ExecutableUnits;
        }
        Await(pilot, () => game.AvailableCapacity(Catalog.Home, false) >= pilot.Ship.Cargo.Total,
            90, "room to return unused construction cargo");
        foreach (var material in Catalog.Materials)
        {
            var amount = pilot.Ship.Cargo[material];
            if (amount > 0) pilot.Command(new Store(material, -amount));
        }
    }
}

static bool EstablishClaim(Pilot pilot, SectorId at)
{
    var game = pilot.Game;
    ReturnToWake(pilot);
    var home = game.At(Catalog.Home).Port!;
    var relay = Catalog.Station(Facility.Relay);
    var freeForCells = pilot.Ship.Capacity - pilot.Ship.Cargo.Total - relay.Cost.Alloy;
    Await(pilot, () => game.Credits >= relay.Price && home.Stock.Alloy >= relay.Cost.Alloy &&
        home.Stock.Cells >= relay.Cost.Cells + 6,
        240, $"frontier kit for {Catalog.Sector(at).Name}");
    pilot.Command(new Store(Material.Alloy, relay.Cost.Alloy));
    pilot.Command(new Store(Material.Cells, Math.Min(freeForCells, Math.Min(19, home.Stock.Cells))));
    pilot.Travel(at);
    if (game.Local.Port is not null) return false;
    pilot.FlyTo(new(0, 177), 45, 75);
    if (game.Local.Port is not null) return false;
    pilot.Command(new Construct(at, Facility.Relay));
    pilot.Dock();
    pilot.Command(new Store(Material.Cells, -pilot.Ship.Cargo.Cells));
    return true;
}

static List<SectorId> OwnedCorridor(Campaign game)
{
    var owned = new List<SectorId>();
    if (game.At(Catalog.Home).Port?.Owner != Banner.Freehold) return owned;
    owned.Add(Catalog.Home);
    for (var i = 0; i < owned.Count; i++)
        foreach (var sector in game.State.Sectors)
            if (sector.Port?.Owner == Banner.Freehold && Campaign.Connected(owned[i], sector.Id) && !owned.Contains(sector.Id))
                owned.Add(sector.Id);
    return owned;
}

static SectorId BestFront(Campaign game, bool preferCapture = false, int[]? expeditions = null)
{
    var connected = OwnedCorridor(game);
    var islands = game.State.Sectors.Where(sector => sector.Port?.Owner == Banner.Freehold && !connected.Contains(sector.Id))
        .Select(sector => sector.Id).ToArray();
    var candidates = game.State.Sectors
        .Where(candidate => candidate.Port?.Owner != Banner.Freehold &&
            connected.Any(owned => Campaign.Connected(candidate.Id, owned)))
        .OrderBy(candidate => preferCapture && candidate.Port is null)
        .ThenBy(candidate => candidate.Port is { } port && port.Has(Facility.Shipyard))
        .ThenBy(candidate => expeditions?[candidate.Id.Value] ?? 0)
        .ThenByDescending(candidate => islands.Count(island => Campaign.Connected(candidate.Id, island)))
        .ThenBy(candidate => candidate.Port is null ? 0 :
            game.Between(Banner.Freehold, candidate.Port.Owner) == Relation.War ? 1 :
            candidate.Port.Owner == Banner.Meridian ? 3 : 2)
        .ThenBy(candidate => candidate.Port?.Integrity ?? 0)
        .ThenBy(candidate => candidate.Id.Value).ToArray();
    Check.That(candidates.Length > 0, "No candidate connected to the Freehold corridor.");
    return candidates[0].Id;
}

static void TakeClaim(Pilot pilot, SectorId at, IReadOnlyList<ShipId> wing)
{
    var game = pilot.Game;
    if (game.At(at).Port is not { Owner: not Banner.Freehold } port) return;
    var enemy = port.Owner;
    var order = new Order(Duty.Assault, at, Catalog.Home);
    foreach (var id in wing)
    {
        if (game.Find(id) is { Alive: true } ship && ship.Order != order)
            pilot.Command(new Assign(id, order));
    }
    Await(pilot, () => wing.Any(id => game.Find(id) is { Alive: true, TransitSeconds: 0 } ship && ship.Sector == at),
        70, $"staging at {Catalog.Sector(at).Name}");
    if (game.At(at).Port?.Owner != enemy) return;
    if (game.Between(Banner.Freehold, enemy) != Relation.War)
    {
        var channel = game.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == enemy);
        Await(pilot, () => channel.ChangedAt == 0 || game.State.Tick >= channel.ChangedAt + 30 * 60, 40, "war posture cooldown");
        pilot.Command(new SetRelation(enemy, Relation.War));
        if (game.At(at).Port?.Owner != enemy) return;
    }
    pilot.ConfirmResume(7 * 60);
    pilot.Mark($"13-war-{at.Value}");
    Await(pilot, () => game.At(at).Port?.Owner == Banner.Freehold, 170, $"fleet capture of {Catalog.Sector(at).Name}");
    pilot.Mark($"14-war-capture-{at.Value}");
}
static void EngageFromHelm(Pilot pilot, Banner opponent)
{
    var game = pilot.Game;
    bool CanFight(Ship contact) => contact.Alive && !contact.Docked && contact.TransitSeconds == 0 &&
        contact.Banner == opponent;
    var yard = game.State.Sectors.FirstOrDefault(sector => sector.Port is { } port &&
        port.Owner == opponent && port.Has(Facility.Shipyard));
    Check.That(yard is not null, "No hostile yard to engage after declaring war.");
    var at = yard!.Id;
    pilot.Travel(at);

    var hit = false;
    var shots = 0;
    var closest = float.PositiveInfinity;
    Ship? target = null;
    void Observe(Signal notice)
    {
        if (notice.Source != pilot.Ship.Id) return;
        if (notice.Kind == NoticeKind.Shot) shots++;
        if (notice.Kind == NoticeKind.Hit) hit = true;
    }
    for (var attempt = 0; attempt < 490; attempt++)
    {
        var ship = pilot.Ship;
        if (target is null || !CanFight(target) || target.Sector != at)
            target = game.State.Ships.Where(contact => CanFight(contact) && contact.Sector == at)
                .MinBy(contact => Vector2.DistanceSquared(ship.Position, contact.Position));
        if (target is null)
        {
            pilot.Tick(5, new(0, .6f, false, false, false, false, Vector2.Zero), Observe);
            continue;
        }
        var distance = Vector2.Distance(ship.Position, target.Position);
        closest = Math.Min(closest, distance);
        var relativeVelocity = target.Velocity - ship.Velocity * .4f;
        var lead = target.Position + relativeVelocity * (distance / 860);
        lead = target.Position + relativeVelocity * (Vector2.Distance(ship.Position, lead) / 860);
        var bearing = Campaign.Wrap(Campaign.Angle(lead - ship.Position) - ship.Heading);
        var fire = distance < 650 && Math.Abs(bearing) < .065f;
        pilot.Tick(5, new(0, distance > 395 && Math.Abs(bearing) < .55f ? 1 : 0,
            distance < 395, false, false, fire, lead), Observe);
        Check.That(ship.Sector == at && ship.Name != "Rescue Wren", "Flagship was lost during the tactical pass.");
        if (!hit) continue;
        pilot.Mark($"19-helm-hit-{at.Value}");
        return;
    }
    throw new InvalidOperationException($"No flagship projectile struck a hostile ship in {Catalog.Sector(at).Name} after " +
        $"{shots} shots with a closest range of {closest:0} u.");
}

static void Fill(Pilot pilot, Material material, int target)
{
    for (var attempt = 0; attempt < 8 && pilot.Ship.Cargo[material] < target; attempt++)
    {
        var rock = pilot.Game.Local.Rocks.Where(candidate => candidate.Material == material)
            .OrderBy(candidate => Vector2.DistanceSquared(pilot.Ship.Position, candidate.Position)).FirstOrDefault();
        Check.That(rock is not null, $"No more {material} in {pilot.Game.Local.Id}.");
        pilot.Mine(rock!, target - pilot.Ship.Cargo[material]);
    }
    Check.That(pilot.Ship.Cargo[material] >= target, $"Could not collect {target}t {material}.");
}

static ShipId CreateCrew(Pilot pilot, Hull hull)
{
    var game = pilot.Game;
    var port = game.At(Catalog.Home).Port!;
    var previous = port.LastLaunchedHull;
    pilot.Command(new QueueHull(hull, Catalog.Home));
    for (var seconds = 0; seconds < 90 && port.LastLaunchedHull == previous; seconds++)
        pilot.Tick(Campaign.TicksPerSecond);
    Check.That(port.LastLaunchedHull != previous && port.LastLaunchedHull is not null,
        $"The {hull} failed to launch at Miner's Wake. Yard status: {game.AssessYard(Catalog.Home).Condition}.");
    var ship = game.Find(port.LastLaunchedHull!.Value)!;
    pilot.Command(new Recruit(ship.Id, ship.RequiredCrew));
    return ship.Id;
}

static void Assay()
{
    var game = Campaign.New();
    var ship = game.Flagship;
    var rock = game.Local.Rocks[0];
    rock.TraceRemaining = 2;
    var before = rock.Units;
    ship.Position = rock.Position - new Vector2(88, 0);
    Check.Tick(game, 60, new(0, 0, true, true, false, false, rock.Position, true));
    var after = rock.Units;
    var ejected = game.Local.Flotsam.Sum(item => item.Units);
    Check.That(game.State.Progress.Assayed == 1 && rock.TraceRemaining == 1, "Scanned trace extraction did not produce one assay.");
    Check.That(before - after == ejected + ship.Cargo.Total, "Precision cut created or destroyed chargeable mass.");
    Check.That(game.Local.Flotsam.Any(item => item.Material == Material.Ice) || ship.Cargo.Ice == 1,
        "Precision cut failed to expose the sector trace.");
}

static void Handling()
{
    var stock = Campaign.New();
    var upgraded = Campaign.New();
    upgraded.Of(Banner.Freehold).Credits = 2200;
    Check.Park(upgraded, Catalog.Home);
    Check.Give(upgraded, new Equip(upgraded.Flagship.Id, Module.Torch));
    Check.Give(upgraded, new Equip(upgraded.Flagship.Id, Module.DeepBeam));
    var account = upgraded.Credits;
    var fitting = upgraded.Flagship.Fit;
    Check.That(!upgraded.Execute(new Equip(upgraded.Flagship.Id, Module.Bulwark)).Ok &&
        upgraded.Credits == account && upgraded.Flagship.Fit == fitting, "A power-budget rejection mutated fitting or balance.");
    var powerOffer = upgraded.QuoteRefit(upgraded.Flagship, Module.Bulwark);
    Check.That(powerOffer.Blocker == "Fit a higher-output core first." && upgraded.Credits == account,
        "The fitting panel could advertise a purchase that exceeds the live reactor budget.");
    var tierThree = Campaign.New();
    Check.Park(tierThree, Catalog.Home);
    tierThree.Local.Port!.Level = 3;
    var quoted = tierThree.QuoteRefit(tierThree.Flagship, Module.Torch);
    var beforeQuote = tierThree.Credits;
    Check.Give(tierThree, new Equip(tierThree.Flagship.Id, Module.Torch));
    Check.That(quoted.Blocker is null && quoted.NetCost == 212 &&
        beforeQuote - tierThree.Credits == quoted.NetCost && tierThree.Flagship.Fit == quoted.Plan,
        "The level III trade-in quote diverged from the charged refit.");


    foreach (var game in new[] { stock, upgraded })
    {
        var ship = game.Flagship;
        ship.Docked = false;
        ship.Velocity = new(116, 0);
        ship.Position = new(0, 105);
        Check.That(!game.Execute(new Dock()).Ok && !ship.Docked, "An unsafe-speed docking request succeeded.");
        ship.Position = new(-540, -80);
        ship.Heading = 0;
        ship.Velocity = default;
        Check.Tick(game, 80, new(0, 1, false, false, false, false));
        Check.Tick(game, 24, new(0, 0, true, false, false, false));
    }
    var delta = upgraded.Flagship.Position.X - stock.Flagship.Position.X;
    Check.That(delta > 18, $"Propulsion trade-off too small to measure ({delta:0.0}).");
    Console.WriteLine($"  identical throttle/brake input produced a {delta:0.0} u travel difference");
}

static void FlightProfile()
{
    const float initialSpeed = 150;
    const int brakeTicks = 30;
    Campaign Rig(int cargo, float heat, float speed)
    {
        var game = Campaign.New(41702);
        game.Local.Rocks.Clear();
        game.Flagship.Position = new(-800, 20);
        game.Flagship.Cargo = new(Ore: cargo);
        game.Flagship.Heat = heat;
        game.Flagship.Velocity = new(speed, 0);
        return game;
    }

    var empty = Rig(0, 0, initialSpeed);
    var loaded = Rig(20, 0, initialSpeed);
    var feedback = Rig(0, 100, initialSpeed);
    Check.Tick(feedback, 1, new(0, 1, false, false, false, false));
    var thrust = feedback.Flagship.DriveOutput;
    Check.That(thrust.Thrust is > .61f and < .66f && thrust.Brake == 0, "Drive feedback showed throttle instead of delivered hot thrust.");
    var reopened = Campaign.Deserialize(feedback.Serialize());
    Check.That(reopened.Flagship.DriveOutput == default && reopened.Digest() == feedback.Digest(),
        "Presentation-only drive output entered deterministic saved state.");
    Check.Tick(feedback, 1);
    Check.That(feedback.Flagship.DriveOutput == default && feedback.Flagship.Velocity.Length() > 140,
        "An unpowered drift was presented as thrust.");
    Check.Tick(feedback, 1, new(0, 0, true, false, false, false));
    Check.That(feedback.Flagship.DriveOutput is { Thrust: 0, Brake: > .9f }, "Accepted braking emitted no distinct drive sample.");
    var measured = new float[2];
    var index = 0;
    foreach (var game in new[] { empty, loaded })
    {
        var ship = game.Flagship;
        var profile = Campaign.DescribeFlight(ship.Hull, ship.Fit, ship.Cargo.Total);
        var retention = MathF.Pow(profile.BrakeRetention, brakeTicks);
        var expectedSpeed = initialSpeed * retention;
        var expectedTravel = Campaign.StepTime * initialSpeed * profile.BrakeRetention *
            (1 - retention) / (1 - profile.BrakeRetention);
        var start = ship.Position.X;
        Check.Tick(game, brakeTicks, new(0, 0, true, false, false, false));
        var travel = ship.Position.X - start;
        measured[index++] = travel;
        Check.That(Math.Abs(ship.Velocity.X - expectedSpeed) < .01f && Math.Abs(travel - expectedTravel) < .01f,
            "The outfitter brake model did not match the actual fixed-step velocity and traveled distance.");
    }
    Check.That(Math.Abs(measured[1] - measured[0]) < .01f, "Cargo changed the fixed braking rate.");
    var emptyFit = Campaign.DescribeFlight(empty.Flagship.Hull, empty.Flagship.Fit, 0);
    var loadedFit = Campaign.DescribeFlight(loaded.Flagship.Hull, loaded.Flagship.Fit, 20);
    Check.That(loadedFit.LoadedMass > emptyFit.LoadedMass && loadedFit.ColdAcceleration < emptyFit.ColdAcceleration,
        "The loaded fit did not reflect additional mass and slower acceleration.");

    var aroundOldCutoff = new float[2];
    index = 0;
    var punch = new FlightInput(0, 1, false, false, false, false);
    foreach (var heat in new[] { 94.24f, 94.26f })
    {
        var game = Rig(0, heat, 0);
        var hotFit = Campaign.DescribeFlight(game.Flagship.Hull, game.Flagship.Fit, 0);
        var coasting = Rig(0, heat, 0);
        Check.Tick(coasting, 1);
        var expectedAccel = hotFit.ColdAcceleration * FlightPerformance.ThrustOutput(coasting.Flagship.Heat) * .9985f;
        Check.Tick(game, 1, punch);
        var measuredAccel = game.Flagship.Velocity.Length() / Campaign.StepTime;
        aroundOldCutoff[index++] = measuredAccel;
        Check.That(Math.Abs(measuredAccel - expectedAccel) < .01f, "The HUD thermal curve did not match applied thrust.");
    }
    var difference = aroundOldCutoff[0] - aroundOldCutoff[1];
    Check.That(difference is > 0 and < .5f && FlightPerformance.ThrustOutput(100) is >= .619f and <= .621f,
        "The old thermal cliff remained or the hot output floor changed.");

    var cool = Rig(20, 1, 0);
    var upgradedFit = Catalog.Standard with { Drive = Module.Torch, Core = Module.HotCore };
    cool.Flagship.Fit = upgradedFit;
    var profileAfterRefit = Campaign.DescribeFlight(cool.Flagship.Hull, upgradedFit, 20);
    Check.Tick(cool, 1, punch);
    Check.That(Math.Abs(cool.Flagship.Heat - (1 + profileAfterRefit.ThrustHeatPerSecond * Campaign.StepTime)) < .01f,
        "The cool-thrust quote did not match the measured temperature change.");
    var hot = Rig(20, 94.24f, 0);
    hot.Flagship.Fit = upgradedFit;
    var restored = Campaign.Deserialize(hot.Serialize());
    Check.Tick(hot, 150, punch);
    Check.Tick(restored, 150, punch);
    Check.That(hot.Digest() == restored.Digest(), "A hot loaded flight did not continue identically after reopening.");
    Console.WriteLine($"  half-second brake {measured[0]:F2} u empty / {measured[1]:F2} u loaded; " +
        $"old cutoff now {aroundOldCutoff[0]:F2} / {aroundOldCutoff[1]:F2} u/s².");
}

static void ExchangeRules()
{
    var game = Campaign.New();
    var total = Check.Money(game);
    Check.Park(game, Catalog.Home);
    var ore = game.Local.Port!.Stock.Ore;
    var before = game.Credits;
    Check.Give(game, new Exchange(Material.Ore, 5));
    var reopened = Campaign.Deserialize(game.Serialize());
    Check.That(game.Market(Catalog.Home, Material.Ore) == reopened.Market(Catalog.Home, Material.Ore) &&
        game.Digest() == reopened.Digest(), "Save lost exchange order-flow pressure.");
    Check.Give(game, new Exchange(Material.Ore, -5));
    Check.That(game.Credits < before && game.Local.Port.Stock.Ore == ore, "Round trip makes money or debits private stock.");
    Check.Give(game, new Store(Material.Ore, 5));
    Check.Give(game, new TradeHold());
    Check.That(game.Local.Port.Stock.Ore == ore - 5 && game.Local.Port.MarketStock.Ore == 13,
        "Private depot and quoted inventory were conflated.");
    Check.That(!game.Execute(new Exchange((Material)89, 1)).Ok && !game.Execute(new Exchange(Material.Ore, int.MinValue)).Ok,
        "Malformed transaction accepted.");
    Check.That(total == Check.Money(game), "Market did not conserve credits.");
    var draw = game.Flagship.Fit;
    Check.That(!game.Execute(new Equip(game.Flagship.Id, Module.Smelter)).Ok && game.Flagship.Fit == draw, "Rig accepted eighth slot.");
    var depot = game.Local.Port;
    depot.Stock = new(Ore: depot.WarehouseCapacity);
    game.Flagship.Cargo = new(Relics: 9);
    Check.Give(game, new TradeHold());
    Check.That(depot.Stock.Ore == depot.WarehouseCapacity && depot.MarketStock.Relics == 13 &&
        game.Flagship.Cargo.Relics == 0, "An ore-saturated depot blocked public relic sales.");
}

static void Reservation()
{
    var game = Campaign.New();
    var home = game.Local.Port!;
    var sector = game.At(new(1));
    sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.None, Stock = new(Silica: 289), Funds = 1000 };
    sector.Port.Stock = new(Silica: sector.Port.WarehouseCapacity - 7);
    home.Stock = new(Ore: 80, Alloy: 24, Cells: 70);
    game.Of(Banner.Freehold).Credits = 5000;
    for (var i = 0; i < 2; i++)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, new(Duty.Haul, Catalog.Home, new(1), Material.Ore)));
    }
    Check.Tick(game, 60);
    var freight = game.State.Ships.Last(ship => ship.Shipment is not null);
    var quota = freight.Shipment!.Units;
    Check.That(quota == 7, $"Reservation should consume the last 7 tons, got {quota}.");
    Check.That(game.Inventory(new(1), Material.Ore).Inbound == 7, "Double booked inbound.");
    var clone = Campaign.Deserialize(game.Serialize());
    Check.That(game.Digest() == clone.Digest(), "Round trip altered state.");
    Check.Tick(clone, 550);
    Check.Tick(game, 550);
    Check.That(game.Digest() == clone.Digest(), "Mid-transit replay diverged after reopening.");
    Check.That(game.Find(freight.Id)!.Deliveries == 1 && sector.Port.Stock.Ore == 7 && sector.Port.Stock.Total == sector.Port.WarehouseCapacity, "Shipment did not settle once.");

    sector.Port.Stock = new(Silica: sector.Port.WarehouseCapacity - 12);
    Ship? active = null;
    for (var i = 0; i < 20 && active is null; i++)
    {
        Check.Tick(game, 60);
        active = game.State.Ships.FirstOrDefault(ship => ship.Banner == Banner.Freehold && ship.Shipment is not null);
    }
    Check.That(active is not null, "Expected a second in-flight commitment.");
    var preserved = active!.Cargo;
    Check.Give(game, new Assign(active.Id, new(Duty.Standby, active.Sector, active.Sector)));
    Check.That(active.Shipment is null && active.Cargo == preserved, "Cancellation destroyed cargo or retained capacity.");
    Check.World(game);
}

static void FreightCommitments()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    var secondOrigin = new SectorId(1);
    var receiver = new SectorId(4);
    var target = game.At(receiver);
    target.Port = new() { Owner = Banner.Freehold, Funds = 2400, Facilities = Facilities.Relay, Stock = new(Cells: 10) };
    game.At(secondOrigin).Port = new() { Owner = Banner.Freehold, Funds = 1100, Facilities = Facilities.Exchange,
        MarketStock = new(Cells: 15) };
    game.Local.Port!.MarketStock = new(Cells: 15);
    game.State.Progress.VisitedMask |= (1 << receiver.Value) | (1 << secondOrigin.Value);
    game.Of(Banner.Freehold).Credits = 4200;
    Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
    var second = game.State.Ships[^1];
    Check.Give(game, new Recruit(second.Id, second.RequiredCrew));

    var firstOffer = game.QuoteFreight(Banner.Freehold, Catalog.Home, receiver, Material.Cells);
    var contender = game.QuoteFreight(Banner.Freehold, secondOrigin, receiver, Material.Cells);
    Check.That(firstOffer is { Units: 7 } && contender is { Units: 7 }, "The equal-volume supplier offers were unavailable.");
    var offer = firstOffer!.Value;
    var before = Check.Money(game);
    var held = game.Local.Port.MarketStock.Cells;
    var funds = target.Port.Funds;
    Check.Give(game, new SignFreight(game.Flagship.Id, offer));
    var id = game.Flagship.Freight!.Id;
    Check.That(!game.Execute(new SignFreight(second.Id, contender!.Value)).Ok && Check.Money(game) == before &&
        game.Local.Port.MarketStock.Cells == held - 7 && target.Port.Funds == funds - offer.Payout &&
        game.ReservedCapacity(receiver, false) == 7 && game.ForecastSupply(receiver, Material.Cells, StockPool.Depot).Inbound == 7,
        "A second ship booked the buyer, or stock, funds or capacity changed at acceptance.");

    var cancelled = Campaign.Deserialize(game.Serialize());
    Check.Give(cancelled, new CancelFreight(cancelled.State.Flagship, id));
    Check.That(cancelled.Local.Port!.MarketStock.Cells == held && cancelled.At(receiver).Port?.Funds == funds &&
        cancelled.ReservedCapacity(receiver, false) == 0 && Check.Money(cancelled) == before,
        "Releasing an unloaded job did not restore both escrows and the same source stock.");
    var expired = Campaign.Deserialize(game.Serialize());
    expired.State.Tick = expired.Flagship.Freight!.Deadline;
    Check.That(!expired.Execute(new LoadFreight(id)).Ok && expired.Flagship.LastFreight?.Outcome == FreightOutcome.Expired &&
        expired.Local.Port!.MarketStock.Cells == held && Check.Money(expired) == before,
        "A pickup at the exact deadline consumed already expired freight.");

    Check.Give(game, new LoadFreight(id));
    Check.That(!game.Execute(new DeliverFreight(id)).Ok && !game.Execute(new Exchange(Material.Cells, -1)).Ok &&
        !game.Execute(new Store(Material.Cells, -1)).Ok && game.Flagship.Cargo.Cells == 7 &&
        game.Local.Port.MarketStock.Cells == held - 7 && Check.Money(game) == before,
        "A wrong port, ordinary exchange, or warehouse moved a contracted lot.");
    var reopened = Campaign.Deserialize(game.Serialize());
    var lostAccess = Campaign.Deserialize(game.Serialize());
    lostAccess.At(receiver).Port!.Owner = Banner.Vesper;
    lostAccess.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == Banner.Vesper).Status = Relation.Neutral;
    Check.Give(lostAccess, new SetRelation(Banner.Vesper, Relation.War));
    Check.That(lostAccess.Flagship.LastFreight?.Outcome == FreightOutcome.AccessLost && lostAccess.Flagship.Cargo.Cells == 7 &&
        lostAccess.At(receiver).Port?.Funds == funds && lostAccess.ReservedCapacity(receiver, false) == 0 && Check.Money(lostAccess) == before,
        "Losing access discarded the loaded cargo or retained a pledge.");
    Check.Park(game, receiver);
    Check.Park(reopened, receiver);
    Check.Give(game, new DeliverFreight(id));
    Check.Give(reopened, new DeliverFreight(id));
    Check.That(!game.Execute(new DeliverFreight(id)).Ok && !reopened.Execute(new DeliverFreight(id)).Ok &&
        target.Port.Stock.Cells == 17 && game.Flagship.Cargo.Cells == 0 && game.Flagship.LastFreight?.Outcome == FreightOutcome.Delivered &&
        game.ReservedCapacity(receiver, false) == 0 && Check.Money(game) == before && game.Digest() == reopened.Digest(),
        "The loaded save did not settle once, or paid without depositing the full lot.");
}

static void WatchAndFuel()
{
    var game = Campaign.New();
    Check.That(game.Supplied(Catalog.Home), "Starting registered claim has no relay buffer.");
    game.Of(Banner.Freehold).Credits = 1500;
    Check.Park(game, Catalog.Home);
    Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
    var ship = game.State.Ships[^1];
    Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
    Check.Give(game, new Assign(ship.Id, new(Duty.Escort, Catalog.Home, new(1))));
    var dock = game.Local.Port!;
    Check.Give(game, new Store(Material.Cells, 2));
    ship.Fuel = 0;
    var cargo = game.Flagship.Cargo;
    ship.Position = new(1400, 900);
    Check.That(!game.Execute(new DeliverFuel(ship.Id)).Ok && game.Flagship.Cargo == cargo && ship.Fuel == 0,
        "A distant rescue moved a cell.");
    ship.Position = new(100, 100);
    Check.Give(game, new DeliverFuel(ship.Id));
    Check.That(ship.Fuel == 12 && game.Flagship.Cargo.Cells == 1, "Rescue failed to account for one cell.");
    Check.Give(game, new Store(Material.Cells, -1));
    Check.That(!game.Execute(new DeliverFuel(ship.Id)).Ok && ship.Fuel == 12,
        "A rescue with an empty hold created fuel.");
    Check.Tick(game, 22 * 60);
    Check.That(ship.Sector == new SectorId(1) && ship.TransitSeconds == 0, "Escort ignored its second endpoint.");
    Check.Tick(game, 22 * 60);
    Check.That(ship.Sector == Catalog.Home, "Escort did not return.");
    Check.That(dock.Stock.Cells < 30, "Fuel transfer did not debit the origin cargo.");
}

static void NamedWard()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 6500;
    game.Local.Port!.Stock = new(Alloy: 54, Cells: 50);
    Check.Give(game, new SetRelation(Banner.Meridian, Relation.War));
    var escort = new Ship[2];
    for (var i = 0; i < escort.Length; i++)
    {
        Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
        escort[i] = game.State.Ships[^1];
        Check.Give(game, new Recruit(escort[i].Id, escort[i].RequiredCrew));
        Check.Give(game, new Assign(escort[i].Id, new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: game.Flagship.Id)));
        escort[i].Position = new(-640 + i * 30, 210 + i * 30);
    }
    var player = game.Flagship;
    player.Docked = false;
    player.Position = new(-660, 0);
    player.Velocity = default;
    var attacker = game.State.Ships.First(ship => ship.Banner == Banner.Meridian);
    game.State.Shots.Add(new() { Owner = attacker.Id, Banner = attacker.Banner, Position = new(-710, 0),
        Damage = 26, TicksLeft = 30, Velocity = new(3700, 0) });
    var baseline = Campaign.Deserialize(game.Serialize());
    foreach (var source in escort) baseline.Find(source.Id)!.Order = Order.StandbyAt(Catalog.Home);
    var reopened = Campaign.Deserialize(game.Serialize());
    reopened.State.Ships.Reverse();
    var shieldBefore = player.Shield;
    var escortBefore = escort[0].Shield;
    var otherBefore = escort[1].Shield;
    Check.Tick(game, 1);
    Check.Tick(reopened, 1);
    Check.Tick(baseline, 1);
    var unguarded = shieldBefore - baseline.Flagship.Shield;
    var saved = shieldBefore - player.Shield;
    var transfer = escortBefore - escort[0].Shield;
    Check.That(unguarded > saved && transfer > 0 && transfer <= 12 && saved + transfer == unguarded &&
        escort[1].Shield == otherBefore && game.AssessWard(escort[0]).Condition == WardCondition.Recovering &&
        reopened.Find(escort[0].Id)!.Shield == escort[0].Shield && reopened.Flagship.Shield == player.Shield,
        $"Ward intercept was duplicated, changed by registry ordering, or created damage ({unguarded}/{saved}/{transfer}).");
    var durable = Campaign.Deserialize(game.Serialize());
    Check.That(durable.AssessWard(durable.Find(escort[0].Id)!).Condition == WardCondition.Recovering,
        "Escort cooldown reset on reopening the campaign.");
    escort[1].Shield = 0;
    Check.That(game.AssessWard(escort[1]).Condition == WardCondition.ShieldEmpty, "Depleted guard advertised a ready shield link.");
}

static void DiplomacyReview()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 4000;
    var broker = Banner.Meridian;
    var market = new SectorId(1);
    var endpoint = new SectorId(4);
    foreach (var sector in game.State.Sectors)
    {
        sector.Controller = null;
        sector.HostileSeconds = 0;
        if (sector.Id != Catalog.Home) sector.Port = null;
    }
    game.At(market).Port = new() { Owner = broker, Facilities = Facilities.Exchange, Funds = 2400 };
    game.At(endpoint).Port = new() { Owner = Banner.Freehold };
    var pair = game.State.Diplomacy.Single(relation => relation.A == Banner.Freehold && relation.B == broker);
    pair.Status = Relation.Neutral;
    pair.TradeVolume = 20_000;

    Ship AddCrew(Order order)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, order));
        return ship;
    }

    var cargo = AddCrew(new(Duty.Haul, Catalog.Home, market, Material.Alloy));
    var through = AddCrew(new(Duty.Haul, Catalog.Home, endpoint, Material.Cells));
    cargo.Cargo = new(Alloy: 5);
    cargo.Shipment = new(Catalog.Home, market, broker, Material.Alloy, 5, 0, 50, 0, true);
    cargo.TransitSeconds = 3;
    cargo.Next = market;
    var before = game.Digest();
    var war = game.ReviewPosture(broker, Relation.War, market, Material.Alloy);
    var trade = game.ReviewPosture(broker, Relation.Trade, market, Material.Alloy);
    var impact = war.Routes.Single(item => item.Ship == cargo.Id);
    var reroute = war.Routes.Single(item => item.Ship == through.Id);
    Check.That(impact.LosesPort && impact.ReleasesBooking && impact.After.CommittedHop == market &&
        reroute.Before.Transfer.Length == 2 && reroute.After.Transfer.Length > 2 && game.Digest() == before,
        "A hypothetical posture changed state, lost a committed hop, or failed to show the physical detour.");
    Check.That(trade.Terms is { Fee: 158, Rebate: 52, Blocker: null } && trade.ContinuingRoutes == 1 &&
        trade.ProposedMarket != trade.CurrentMarket, "Trade review misquoted its fee, rebate, price or retained access.");

    var branch = Campaign.Deserialize(game.Serialize());
    var balance = branch.Credits;
    Check.That(!branch.Execute(new SetRelation(broker, Relation.Trade, trade.Terms.Fee + 1)).Ok && branch.Credits == balance,
        "A stale fee moved credits.");
    Check.Give(branch, new SetRelation(broker, Relation.Trade, trade.Terms.Fee));
    Check.That(branch.Credits == balance - trade.Terms.Fee && branch.Market(market, Material.Alloy) == trade.ProposedMarket,
        "Enacted trade changed the quoted market spread or envoy fee.");
    Check.Give(game, new SetRelation(broker, Relation.War, war.Terms.Fee));
    Check.That(game.PreviewOrder(through.Id, through.Order).Transfer.SequenceEqual(reroute.After.Transfer),
        "Actual war route did not match the planner's what-if detour.");
    Check.Tick(game, 5 * Campaign.TicksPerSecond);
    Check.That(cargo.Shipment is null && cargo.Cargo.Alloy == 5 && cargo.Sector == market,
        "War did not release the buyer booking after the committed hop, with the cargo still aboard.");
}

static void Prospecting()
{
    var game = Campaign.New();
    var basePort = game.Local.Port!;
    game.Of(Banner.Freehold).Credits = 1300;
    foreach (var sector in game.State.Sectors.Where(sector => sector.Id != new SectorId(2)))
        sector.Rocks.RemoveAll(rock => rock.Material == Material.Ice);
    Check.Give(game, new Commission(Hull.Miner, Catalog.Home));
    var miner = game.State.Ships[^1];
    Check.Give(game, new Recruit(miner.Id, miner.RequiredCrew));
    basePort.Stock = basePort.Stock with { Cells = 0 };

    miner.Fuel = 1;
    var order = new Order(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ice, ProspectNearby: true);
    Check.Give(game, new Assign(miner.Id, order));
    Check.Tick(game, 60);
    Check.That(miner.TransitSeconds == 0 && miner.ProspectingSector is null, "Crew left without return fuel.");
    Check.That(miner.Status.Contains("No reachable", StringComparison.Ordinal), "Unreachable fallback was not explained.");

    miner.Fuel = 10;
    Check.Tick(game, 60);
    Check.That(miner.ProspectingSector == new SectorId(2) && miner.Order == order && miner.Fuel == 9,
        "Prospecting failed to choose a physically reachable belt while preserving the standing order.");
    var restored = Campaign.Deserialize(game.Serialize());
    var start = miner.Deliveries;
    Check.Tick(game, 23 * 60);
    Check.Tick(restored, 23 * 60);
    Check.That(miner.Deliveries > start && basePort.Stock.Ice > 0, "Alternative belt did not deliver physical cargo.");
    Check.That(game.Digest() == restored.Digest(), "Prospecting destination or cargo diverged after reopening.");
}

static void RegionalPostings()
{
    var game = PlayOpening().Game;
    var home = game.At(Catalog.Home).Port!;
    var endpoint = new SectorId(1);
    foreach (var sector in game.State.Sectors.Where(sector => sector.Id != Catalog.Home))
    {
        sector.Port = null;
        sector.Controller = null;
        sector.HostileSeconds = 0;
    }
    game.At(endpoint).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Funds = 1500,
        SupplySeconds = 18 };
    game.Of(Banner.Freehold).Credits = 5500;
    home.Stock = new(Alloy: 42, Cells: 42);
    var miners = game.State.Ships.Where(ship => ship.Banner == Banner.Freehold && ship.Id != game.Flagship.Id).ToArray();
    var tender = miners.Single();
    tender.Cargo = default;
    Check.Give(game, new Equip(tender.Id, Module.FluxCore));
    Check.Give(game, new Equip(tender.Id, Module.SurveyArray));
    for (var i = 0; i < 2; i++)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, new(Duty.Haul, Catalog.Home, endpoint, Material.Cells, StockTarget: 20)));
    }
    var ordinary = game.State.Ships[^2];
    var priority = game.State.Ships[^1];
    home.Stock = new(Cells: 11);
    home.SupplySeconds = 18;
    var without = Campaign.Deserialize(game.Serialize());
    var offer = game.QuotePosting(priority.Id, PostingDuty.PacketCarrier) ?? throw new InvalidOperationException("No packet opening.");
    Check.Give(game, new TakePosting(priority.Id, offer));
    Check.That(!game.Execute(new EndPosting(priority.Id)).Ok, "Packet carrier left before its minimum assignment.");
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.Tick(without, Campaign.TicksPerSecond);
    Check.That(priority.Cargo.Cells == 1 && ordinary.Cargo.Cells == 0 && without.Find(ordinary.Id)!.Cargo.Cells == 1 &&
        home.Stock.Cells == without.At(Catalog.Home).Port?.Stock.Cells && Check.Money(game) == Check.Money(without),
        "Packet priority did not change only the winner of a real one-ton allocation.");

    tender.Cargo = default;
    var site = game.At(new SectorId(2));
    var surveyed = site.Rocks.First(rock => rock.TraceRemaining > 0);
    game.Flagship.Sector = game.Flagship.Next = site.Id;
    game.Flagship.Docked = false;
    game.Flagship.Position = surveyed.Position - new Vector2(65, 0);
    game.Flagship.Velocity = Vector2.Zero;
    Check.Tick(game, 1, new(0, 0, true, true, false, false));
    var assay = game.QuotePosting(tender.Id, PostingDuty.AssayTender) ?? throw new InvalidOperationException("No known assay posting.");
    var rock = game.At(assay.Source).Rocks.Single(item => item.Id == assay.Survey);
    var traces = rock.TraceRemaining;
    var reports = game.State.Progress.Assayed;
    var former = tender.Order;
    Check.Give(game, new TakePosting(tender.Id, assay));
    for (var attempt = 0; attempt < 22 && tender.Posting is { SampleAboard: false }; attempt++)
        Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(tender.Posting is { SampleAboard: true } && tender.Cargo[assay.Material] == 1 &&
        rock.TraceRemaining == traces - 1 && game.State.Progress.Assayed == reports,
        "Assay did not take a single real sample, or credited it before delivery.");
    var recovered = Campaign.Deserialize(game.Serialize());
    Check.Tick(game, 56 * Campaign.TicksPerSecond);
    Check.Tick(recovered, 56 * Campaign.TicksPerSecond);
    Check.That(tender.LastPosting is { Outcome: PostingOutcome.Completed } && tender.Order == former &&
        game.State.Progress.Assayed == reports + 1 && game.Digest() == recovered.Digest() && Check.Money(game) == Check.Money(recovered),
        "The recovered tour did not close its verified sample once or resume its original order.");
}

static void HaulTarget()
{
    var game = Campaign.New();
    var origin = game.Local.Port!;
    var destination = game.At(new(2));
    destination.Port = new() { Owner = Banner.Freehold, Stock = new(Cells: 5) };
    origin.Stock = origin.Stock with { Cells = 45 };
    game.Of(Banner.Freehold).Credits = 2200;
    for (var index = 0; index < 2; index++)
    {
        Check.Give(game, new Commission(Hull.Hauler, Catalog.Home));
        var ship = game.State.Ships[^1];
        Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
        Check.Give(game, new Assign(ship.Id, new(Duty.Haul, Catalog.Home, new(2), Material.Cells, StockTarget: 15)));
    }
    Check.Tick(game, 60);
    Check.That(game.Inventory(new(2), Material.Cells).PrivateInbound == 10, "Concurrent orders overshot the stock target.");
    Check.That(origin.Stock.Cells >= 34, "Restock bound did not protect goods for other routes.");
    Check.Tick(game, 12 * 60);
    Check.That(destination.Port.Stock.Cells == 15 && game.Inventory(new(2), Material.Cells).PrivateInbound == 0,
        "Stock target delivery did not settle the intended quantity.");
    Check.World(game);

    var empty = game.State.Ships.First(ship => ship.Banner == Banner.Freehold && ship.Hull == Hull.Hauler);
    empty.Sector = empty.Next = Catalog.Home;
    empty.TransitSeconds = 0;
    empty.Cargo = default;
    origin.Stock = origin.Stock with { Alloy = 25 };
    destination.CivilianSpend = 0;
    destination.Port.Facilities |= Facilities.Exchange;
    destination.Port.MarketStock = new(Alloy: destination.Port.MarketQuota);
    Check.Give(game, new Assign(empty.Id, new(Duty.Haul, Catalog.Home, destination.Id, Material.Alloy, SettleAtExchange: true)));
    Check.Tick(game, 60);
    Check.That(empty.Status == "Exchange intake full · buyer accepts 0 t" && empty.Cargo.Total == 0,
        "The empty hauler hid the full buyer behind a generic hold message.");
    origin.Stock = origin.Stock with { Alloy = 8 };
    Check.Tick(game, 60);
    Check.That(empty.Status == "Origin stock 8 t · reserve 10 t", "The hauler did not disclose the actual origin stock and reserve.");
}

static void PlottedRoute()
{
    var game = Campaign.New(41702);
    var home = Catalog.Home;
    var target = new SectorId(4);
    Check.Park(game, home);
    game.Of(Banner.Freehold).Credits = 4500;
    Check.Give(game, new Commission(Hull.Hauler, home));
    var carrier = game.State.Ships[^1];
    Check.Give(game, new Recruit(carrier.Id, carrier.RequiredCrew));
    var order = new Order(Duty.Haul, home, target, Material.Alloy);
    var digest = game.Digest();
    var preview = game.PreviewOrder(carrier.Id, order);
    Check.That(game.FindLane(home, target, carrier.Banner, false, out var first, out var hops) &&
        preview.Transfer.Length == hops && preview.Transfer[0] == first && preview.Transfer[^1] == target &&
        preview.NextHops == hops && game.Digest() == digest, "The preview used a different route or changed the sim.");
    var alternate = game.FindAlternateBuyer(carrier.Id, order);
    Check.That(alternate is { } quote && quote.Destination != target && quote.Cost == 0 &&
        game.QuoteBuyer(quote.Destination, order.Material, quote.Units).ExecutableValue == quote.Revenue &&
        game.Digest() == digest, "The alternate buyer did not use the live funded quote.");

    carrier.Cargo = new(Alloy: 5);
    Check.Give(game, new Assign(carrier.Id, order));
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(carrier.TransitSeconds > 0 && carrier.Next == first, "The first freight hop went off the plotted route.");
    var committed = carrier.Next;
    var redirect = new Order(Duty.Patrol, new SectorId(6), home);
    preview = game.PreviewOrder(carrier.Id, redirect);
    Check.That(preview.Start == committed && preview.CommittedHop == committed,
        "The preview replaced a committed hop.");
    Check.Give(game, new Assign(carrier.Id, redirect));
    Check.That(carrier.TransitSeconds > 0 && carrier.Next == committed, "Transmission replaced a committed hop.");
    carrier.Sector = target;
    carrier.TransitSeconds = 0;
    preview = game.PreviewOrder(carrier.Id, order);
    Check.That(preview.NextHops == 0 && preview.Condition == RouteCondition.Ready,
        "A loaded carrier at its buyer was told it needed fuel before unloading.");
}

static void SupplyAndBuyer()
{
    var game = Campaign.New(41702);
    var home = Catalog.Home;
    var port = game.At(home).Port!;
    Check.Park(game, home);
    var initial = game.ForecastSupply(home, Material.Cells, StockPool.Depot);
    Check.That(initial.Condition == SupplyCondition.Observing && initial.Stock == port.Stock.Cells,
        "Fresh depot presented an invented burn rate.");
    Check.Give(game, new Store(Material.Cells, 2));
    Check.Give(game, new Store(Material.Cells, -1));
    var observed = game.ForecastSupply(home, Material.Cells, StockPool.Depot);
    Check.That(observed is { Delivered: 1, Consumed: 2 } && observed.Stock == initial.Stock - 1 &&
        game.ForecastSupply(home, Material.Cells, StockPool.Exchange).Delivered == 0,
        "A private warehouse transfer was missing or attributed to the exchange.");

    var before = game.QuoteBuyer(home, Material.Relics, 5);
    var rival = game.State.Ships.First(ship => ship.Banner == Banner.Meridian && ship.Hull == Hull.Hauler);
    Check.That(before.ExecutableUnits == 5 && before.RivalInbound == 0, "A parked rival was reported as committed.");
    rival.Sector = home;
    rival.Cargo = new(Relics: 5);
    rival.Shipment = new(home, home, port.Owner, Material.Relics, 5, 0, 100, 0, true);
    var booked = game.QuoteBuyer(home, Material.Relics, 5);
    Check.That(booked.Intake == before.Intake - 5 && booked.RivalInbound == 5 && booked.LeadingRival == Banner.Meridian,
        "Reserved rival tonnage did not reduce actual available intake.");
    var incoming = game.ForecastSupply(home, Material.Relics, StockPool.Exchange);
    Check.That(incoming.Inbound == 5 && incoming.ArrivalSeconds == 1 && incoming.Delivered == 0,
        "The arrival forecast treated a booking as delivered stock.");
    var saved = Campaign.Deserialize(game.Serialize());
    Check.That(saved.ForecastSupply(home, Material.Cells, StockPool.Depot) == observed &&
        saved.QuoteBuyer(home, Material.Relics, 5) == booked, "Save did not preserve forecast inputs.");
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.Tick(saved, Campaign.TicksPerSecond);
    var received = game.ForecastSupply(home, Material.Relics, StockPool.Exchange);
    Check.That(received.Delivered == 5 && received.Inbound == 0 && game.Digest() == saved.Digest(),
        "A physical delivery did not settle forecast inputs exactly once.");

    port.Funds = 0;
    var unfunded = game.QuoteBuyer(home, Material.Relics, 5);
    Check.That(unfunded.Bid > 0 && unfunded.Intake > 0 && unfunded.ExecutableUnits == 0 && unfunded.Status == BuyerStatus.Unfunded,
        "Indicative bid was confused with a funded order.");
}

static void FundedYard()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    var yard = game.Local.Port!;
    var quote = Catalog.Ship(Hull.Hauler);
    yard.Stock = new(Cells: 35, Silica: 13);
    game.Of(Banner.Freehold).Credits = quote.Price + 500;
    var finance = Check.Money(game);
    var credits = game.Credits;
    Check.Give(game, new QueueHull(Hull.Hauler, Catalog.Home));
    var first = game.AssessYard(Catalog.Home);
    Check.That(first is { Condition: YardCondition.MissingInputs, Project.Phase: YardPhase.AwaitingFunding } &&
        first.Missing.Alloy == quote.Materials.Alloy && game.Credits == credits &&
        game.ForecastSupply(Catalog.Home, Material.Alloy, StockPool.Depot).YardDemand == quote.Materials.Alloy,
        "An unpaid job had a physical charge or failed to publish its exact demand.");
    var awaiting = Campaign.Deserialize(game.Serialize());
    Check.That(awaiting.Digest() == game.Digest() && awaiting.AssessYard(Catalog.Home) == first,
        "A pending yard and its material bill did not survive reload.");
    Check.That(!game.Execute(new QueueHull(Hull.Miner, Catalog.Home)).Ok &&
        !game.Execute(new Commission(Hull.Miner, Catalog.Home)).Ok && yard.Build?.Id == first.Project!.Id && game.Credits == credits,
        "Another order used an occupied build berth.");
    Check.Give(game, new CancelHull(Catalog.Home, first.Project!.Id));
    Check.That(yard.Build is null && finance == Check.Money(game), "Cancellation of an unpaid project moved funds.");

    Check.Give(game, new QueueHull(Hull.Hauler, Catalog.Home));
    var second = yard.Build!;
    Check.That(second.Id != first.Project.Id, "The yard reused a project identity.");
    game.Flagship.Cargo = new(Alloy: quote.Materials.Alloy);
    Check.Give(game, new Store(Material.Alloy, -quote.Materials.Alloy));
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(yard.Build is { Phase: YardPhase.Building, Work: 0 } &&
        game.Credits == credits - quote.Price && yard.Stock.Alloy == 0 &&
        game.ForecastSupply(Catalog.Home, Material.Alloy, StockPool.Depot).YardDemand == 0,
        "Funding did not charge the physical allocation exactly once.");
    Check.That(!game.Execute(new CancelHull(Catalog.Home, second.Id)).Ok, "A funded hull disappeared through unpaid cancellation.");

    game.Local.HostileSeconds = 20;
    Check.Tick(game, 4 * Campaign.TicksPerSecond);
    Check.That(game.AssessYard(Catalog.Home).Condition == YardCondition.HaltedBySiege && yard.Build?.Work == 0,
        "The besieged berth advanced work.");
    game.Local.HostileSeconds = 0;
    yard.Integrity = 1;
    Check.That(game.AssessYard(Catalog.Home).Condition == YardCondition.Damaged, "Major yard damage did not pause work.");
    yard.Integrity = yard.MaximumIntegrity;
    while (yard.Build is { } progress && progress.Work + game.AssessYard(Catalog.Home).WorkPerSecond < progress.WorkTarget)
        Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(yard.Build is { Phase: YardPhase.Building, Work: > 0 }, "The pre-launch checkpoint missed active paid work.");
    var reopened = Campaign.Deserialize(game.Serialize());
    Check.Tick(game, 2 * Campaign.TicksPerSecond);
    Check.Tick(reopened, 2 * Campaign.TicksPerSecond);
    Check.That(yard.Build is null && yard.LastLaunchedHull is { } launched &&
        game.Find(launched) is { Hull: Hull.Hauler, Crew: 0 } && game.State.Progress.Commissioned == 1 &&
        Check.Money(game) == finance && game.Digest() == reopened.Digest(),
        "Resumed work did not launch exactly one paid hull or changed checkpoint outcomes.");

    var legacy = JsonNode.Parse(Campaign.New().Serialize())!.AsObject();
    legacy["Version"] = 1;
    legacy["State"]!.AsObject().Remove("NextYardProject");
    var older = Campaign.Deserialize(Encoding.UTF8.GetBytes(legacy.ToJsonString()));
    Check.That(older.State.NextYardProject == 1 && older.Local.Port?.Build is null,
        "An older campaign did not migrate to an empty shipyard queue.");
}

static void RivalFounding()
{
    var game = Campaign.New(41702);
    var yard = game.State.Sectors.Single(sector => sector.Port is { Owner: Banner.Vesper } port && port.Has(Facility.Shipyard));
    var founder = game.State.Ships.First(ship => ship.Banner == Banner.Vesper && ship.Hull is Hull.Hauler or Hull.Miner);
    var occupied = game.State.Sectors.First(sector => sector.Port is { Owner: not Banner.Vesper } &&
        game.FindLane(yard.Id, sector.Id, Banner.Vesper, false, out _, out var hops) && hops is > 0 and <= 3);
    var kit = Catalog.Station(Facility.Relay).Cost + new Load(Cells: 3);
    yard.Port!.Stock -= kit;
    founder.Cargo = kit;
    founder.Sector = yard.Id;
    founder.Order = new(Duty.Found, occupied.Id, yard.Id);
    var before = founder.TonsDelivered;
    var originalOwner = occupied.Port!.Owner;
    var credits = Check.Money(game);

    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(founder.Order is { Duty: Duty.Mine } order && order.Destination == yard.Id &&
        founder.Cargo.Total < kit.Total,
        "The displaced founder failed to start returning its purchased materials.");
    var restored = Campaign.Deserialize(game.Serialize());
    Check.Tick(game, 3 * Campaign.TicksPerSecond);
    Check.Tick(restored, 3 * Campaign.TicksPerSecond);
    Check.That(founder.TonsDelivered - before == kit.Total && founder.Cargo.Alloy == 0 && founder.Cargo.Cells == 0,
        $"Returned {founder.TonsDelivered - before}/{kit.Total} t and retained {founder.Cargo} after displaced construction.");
    Check.That(occupied.Port.Owner == originalOwner && Check.Money(game) == credits && game.Digest() == restored.Digest(),
        "Cancelling contested construction changed the rival port, credit supply, or replay consistency.");
    Check.World(game);
}

static void CharterFundingRecovery()
{
    var game = Campaign.New();
    var home = game.At(Catalog.Home);
    var treasury = home.Port!;
    var index = Enumerable.Range(0, Campaign.Charters.Count).Single(i => Campaign.Charters[i].Name == "Freehold corridor");
    var award = Campaign.Charters[index];
    var awardBit = 1UL << index;
    game.State.Progress.Earned = (awardBit << 1) - 1;
    game.State.Progress.Settled = awardBit - 1;
    home.CivilianSpend = 0;
    var carrier = game.State.Ships.First(ship => ship.Banner != Banner.Freehold);
    const int reserved = 200;
    carrier.Shipment = new(carrier.Sector, Catalog.Home, Banner.Freehold, Material.Ore, 10, 0, reserved, 0, true);
    treasury.Funds = award.Reward + reserved + 249;
    var before = game.Credits;
    Check.That(!game.Execute(new ClaimContract()).Ok && game.Credits == before && (game.State.Progress.Settled & awardBit) == 0,
        "The charter used money reserved for freight or the port's operating reserve.");
    treasury.Funds++;
    treasury.Owner = Banner.Meridian;
    Check.That(!game.Execute(new ClaimContract()).Ok && game.Credits == before,
        "The charter used the rival's treasury while Home was occupied.");
    treasury.Owner = Banner.Freehold;

    var money = Check.Money(game);
    var result = game.Execute(new ClaimContract());
    Check.That(result.Ok && result.Message.Contains("from Home treasury", StringComparison.Ordinal) &&
        game.Credits == before + award.Reward && treasury.Funds == reserved + 250 && home.CivilianSpend == 0 &&
        carrier.Shipment?.Payout == reserved && Check.Money(game) == money && (game.State.Progress.Settled & awardBit) != 0,
        "The earned commission did not settle exactly once with existing uncommitted Treasury funds.");
    Check.That(!game.Execute(new ClaimContract()).Ok && game.Credits == before + award.Reward && Check.Money(game) == money,
        "The same commission paid twice after changing its funding source.");
}

static void HostedYardRecovery()
{
    var game = Campaign.New();
    var refuge = new SectorId(9);
    Check.Park(game, refuge);
    var host = game.Local.Port!;
    host.Stock = new(Alloy: 60, Cells: 40);
    game.Of(Banner.Freehold).Credits = 4000;
    Check.That(!game.IsHostedYard(refuge) && !game.Execute(new QueueHull(Hull.Escort, refuge)).Ok,
        "The foreign yard opened regular military procurement while an owned yard survived.");
    game.At(Catalog.Home).Port!.Facilities &= ~Facilities.Shipyard;
    game.Flagship.HitPoints = 22;
    var repair = game.QuoteRepair(game.Flagship);
    var beforeRepair = (game.Credits, host.Funds, host.Stock);
    Check.That(game.IsHostedYard(refuge) && repair is { Blocker: null, Alloy: > 0 }, "The open refuge could not quote paid repair.");
    Check.Give(game, new Repair(game.Flagship.Id, repair.Price, repair.Alloy));
    Check.That(game.Flagship.HitPoints == game.Flagship.MaximumHull && game.Credits == beforeRepair.Credits - repair.Price &&
        host.Funds == beforeRepair.Funds + repair.Price && host.Stock.Alloy == beforeRepair.Stock.Alloy - repair.Alloy,
        "The host repaired without settling paid parts and credits exactly.");

    var hull = Catalog.Ship(Hull.Escort);
    var beforeBuild = (game.Credits, host.Funds, host.Stock);
    game.Flagship.Docked = false;
    Check.That(!game.Execute(new QueueHull(Hull.Escort, refuge)).Ok && host.Build is null && game.Credits == beforeBuild.Credits,
        "An undocked flagship could commit foreign yard resources.");
    game.Flagship.Docked = true;
    Check.Give(game, new QueueHull(Hull.Escort, refuge));
    Check.That(host.Build is { Buyer: Banner.Freehold, Phase: YardPhase.Building } && host.Stock == beforeBuild.Stock - hull.Materials &&
        game.Credits == beforeBuild.Credits - hull.Price && host.Funds == beforeBuild.Funds + hull.Price,
        "An open berth did not charge the guest and consume the host's stock exactly once.");

    var reopened = Campaign.Deserialize(game.CaptureSave().Bytes);
    var embargoed = Campaign.Deserialize(game.CaptureSave().Bytes);
    Check.Give(embargoed, new SetRelation(Banner.Vesper, Relation.War));
    Check.That(embargoed.AssessYard(refuge).Condition == YardCondition.AccessClosed && !embargoed.CanServiceAtYard(embargoed.Flagship),
        "A host still admitted work and repairs after diplomacy closed access.");
    var halted = embargoed.Local.Port!.Build;
    Check.Tick(embargoed, 2 * Campaign.TicksPerSecond);
    Check.That(embargoed.Local.Port?.Build == halted, "Embargoed shipyard work continued without access.");
    Check.Tick(game, 25 * Campaign.TicksPerSecond);
    Check.Tick(reopened, 25 * Campaign.TicksPerSecond);
    var commissioned = game.Find(host.LastLaunchedHull!.Value);
    Check.That(commissioned is { Banner: Banner.Freehold, Hull: Hull.Escort, Alive: true } && game.Digest() == reopened.Digest(),
        "The host did not launch exactly one guest hull, or resuming changed the result.");
    Check.Give(game, new Recruit(commissioned!.Id, commissioned.RequiredCrew - 1));
    Check.That(commissioned.Voyage == Voyage.Waiting && commissioned.Status.StartsWith("Crew shortfall", StringComparison.Ordinal),
        "An undermanned hosted ship did not disclose its crew shortage.");
    Check.Give(game, new Recruit(commissioned.Id, 1));
    Check.That(commissioned.Crew == commissioned.RequiredCrew && commissioned is { Voyage: Voyage.Idle, Status: "Crew ready" },
        "A fully crewed hosted ship still reported the recruitment blocker before the next logistics tick.");
    game.At(Catalog.Home).Port!.Facilities |= Facilities.Shipyard;
    Check.That(!game.IsHostedYard(refuge), "Guest emergency services remained open after the owned yard returned.");
}

static void RivalSoak()
{
    foreach (var seed in new[] { 41702, 17731, 50693 })
    {
        var game = Campaign.New(seed);
        var start = Check.Money(game);
        var initialPorts = game.State.Sectors.Count(sector => sector.Port is not null);
        var launches = new HashSet<ShipId>();
        var destinations = new HashSet<SectorId>();
        var kit = Catalog.Station(Facility.Relay).Cost + new Load(Cells: 3);
        for (var i = 0; i < 12; i++)
        {
            for (var second = 0; second < 40; second++)
            {
                Check.Tick(game, Campaign.TicksPerSecond, new(0, 0, true, false, false, false));
                destinations.Clear();
                foreach (var founder in game.State.Ships.Where(ship => ship.Alive && ship.Order.Duty == Duty.Found))
                {
                    Check.That(destinations.Add(founder.Order.Source),
                        $"Multiple founders reserved sector {founder.Order.Source.Value} in seed {seed}.");
                    if (launches.Add(founder.Id))
                        Check.That(founder.Cargo.Covers(kit), $"Founder departed without a full physical kit in seed {seed}.");
                }
            }
            Check.World(game);
            Check.That(Check.Money(game) == start, $"Currency drift in seed {seed} / phase {i}");
            var snapshot = game.CaptureSave();
            Check.That(Campaign.Deserialize(snapshot.Bytes).Digest() == game.Digest(),
                $"Rival activity could not round-trip through a saved generation in seed {seed} / phase {i}.");
        }
        var ports = game.State.Sectors.Count(sector => sector.Port is not null);
        var factions = game.State.Factions.Skip(1).ToArray();
        var losses = factions.Sum(faction => faction.Losses);
        var shipped = factions.Sum(faction => faction.Shipped);
        Console.WriteLine($"  seed={seed} ports={ports}/{initialPorts} shipped={shipped} losses={losses} credits={start}");
        Check.That(launches.Count > 0 && ports > initialPorts && shipped > 150 && losses > 0,
            "AI activity did not launch a founder, expand, ship, and fight.");
        Check.That(game.State.Sectors.Sum(sector => sector.Port?.IndustrialCycles ?? 0) > 100, "Industry starved in the soak.");
    }
}

static void RelayWarnings()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    var wake = game.Local.Port!;
    var warning = $"{Catalog.Sector(Catalog.Home).Name} relay low. Deliver flux cells to its depot.";
    for (var second = 0; second < 45; second++)
    {
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(!game.State.Log.Any(notice => notice.Kind == NoticeKind.Alert &&
            (notice.Text == warning || notice.Text.Contains("Supply reserve critical", StringComparison.Ordinal))),
            "A stocked capacitor cycle issued a critical supply warning.");
    }
    Check.That(wake.Stock.Cells > 0 && game.Supplied(Catalog.Home), "The stocked starting relay actually starved.");

    // Keep the fault local to the relay; remove the last usable depot fuel through berth services.
    wake.Stock = wake.Stock.Add(Material.Cells, 3 - wake.Stock.Cells);
    Check.Give(game, new Store(Material.Cells, 3));
    Check.Tick(game, 18 * Campaign.TicksPerSecond);
    var firstWarning = game.State.Log.Single(notice => notice.Text == warning);
    Check.That(firstWarning.Kind == NoticeKind.Alert, "A depleted depot and short buffer issued no named alert.");
    Check.Give(game, new Store(Material.Cells, -2));
    Check.Tick(game, 35 * Campaign.TicksPerSecond);
    var latestWarning = game.State.Log.Where(notice => notice.Text == warning).MaxBy(notice => notice.Tick);
    Check.That(latestWarning.Tick > firstWarning.Tick, "A real refill failed to rearm the next supply warning.");
    Console.WriteLine("  stocked relay cycles stayed quiet; the exhausted Wake depot warned again only after resupply.");
}

static void Strategy()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 28000;
    game.Local.Port!.Stock = new(Alloy: 100, Cells: 90);
    Check.Give(game, new Upgrade(Catalog.Home));
    Check.Give(game, new Upgrade(Catalog.Home));
    for (var i = 0; i < 4; i++)
    {
        Check.Give(game, new Commission(Hull.Capital, Catalog.Home));
        var capital = game.State.Ships[^1];
        Check.Give(game, new Recruit(capital.Id, capital.RequiredCrew));
        Check.Give(game, new Assign(capital.Id, new(Duty.Assault, new(5), Catalog.Home)));
        game.Local.Port.Stock = new(Alloy: 95, Cells: 85);
    }
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    Check.Tick(game, 70 * 60);
    Check.That(game.At(new(5)).Port is { Owner: Banner.Freehold, FrameOrigin: Banner.Cinder },
        "Assault group did not capture the station while preserving its construction frame.");
    Check.That(Campaign.Deserialize(game.Serialize()).At(new(5)).Port?.FrameOrigin == Banner.Cinder,
        "Restoring a captured station dropped the original frame.");
    Check.That(game.State.Progress.Captures > 0, "Campaign did not record military success.");

    var fixtureClaims = new SectorId[] { new(0), new(1), new(2), new(3), new(5), new(6), new(7) };
    foreach (var at in fixtureClaims)
    {
        var sector = game.At(at);
        sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Stock = new(Cells: 70) };
        sector.Controller = Banner.Freehold;
        sector.ControlSeconds = 22;
        sector.HostileSeconds = 0;
    }
    foreach (var ship in game.State.Ships.Where(ship => ship.Banner == Banner.Freehold && ship.Id != game.Flagship.Id))
        Check.Give(game, new Assign(ship.Id, new(Duty.Standby, ship.Sector, ship.Sector)));
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.Trade));
    game.State.Progress.Delivered = 180;
    var reserve = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance) ?? throw new InvalidOperationException("No endurance pair fit the claims.");
    Check.Give(game, new PledgeCorridor(reserve.Mode, reserve.First, reserve.Second));
    Check.Tick(game, 75 * 60);
    Check.That(game.ConnectedClaims() >= 7 && game.State.Progress.Won, "Supplied connected territory failed the victory hold.");
    var victoryBefore = (game.Credits, game.State.Progress.Settled);
    Check.That(game.CanFileRatification && !Campaign.New().Execute(new FileRatification()).Ok,
        "The final registry action was available before a witnessed victory.");
    Check.Give(game, new FileRatification());
    Check.That(game.Credits == victoryBefore.Credits && !game.CanFileRatification &&
        (game.State.Progress.Settled ^ victoryBefore.Settled) == 1UL << 22 && !game.Execute(new FileRatification()).Ok,
        "Direct filing did not settle only the final award, once and without credits.");
    Check.That(!Campaign.Deserialize(game.Serialize()).CanFileRatification,
        "An ordinary restore reopened a filed ratification.");
    var cut = game.At(new(7));
    cut.Port!.Stock = default;
    Check.Tick(game, 65 * 60);
    Check.That(cut.Controller is null && !game.Supplied(cut.Id), "Unsupported relay retained its claim.");
    cut.Port.Stock = new(Cells: 12);
    Check.Tick(game, 40 * 60);
    Check.That(cut.Controller == Banner.Freehold && game.Supplied(cut.Id), "Restored supply did not reassert control.");
}

static void CorridorProofs()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    for (var i = 0; i <= 6; i++)
    {
        var sector = game.At(new(i));
        sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Stock = new(Cells: i == 0 ? 12 : 0) };
        sector.Controller = Banner.Freehold;
        sector.ControlSeconds = Campaign.MaximumClaimStrength;
    }
    var offer = game.QuoteCorridorProof(CorridorEvidence.FrontierDelivery) ?? throw new InvalidOperationException("Fixture has no proof offer.");
    Check.That(!game.Execute(new PledgeCorridor(offer.Mode, offer.First, offer.First)).Ok,
        "A same-port circuit passed as frontier freight.");
    Check.Give(game, new PledgeCorridor(offer.Mode, offer.First, offer.Second));
    Check.Give(game, new Store(Material.Cells, 2));
    Check.Give(game, new Store(Material.Cells, -2));
    Check.That(game.State.Progress.CorridorProof is { InHold: 0, InDepot: 0, Carrier: null }, "Returning to the origin counted as delivery.");
    Check.Give(game, new Store(Material.Cells, 2));
    var resumed = Campaign.Deserialize(game.Serialize());
    Check.Park(game, offer.Second);
    Check.Park(resumed, offer.Second);
    Check.Give(game, new Store(Material.Cells, -2));
    Check.Give(resumed, new Store(Material.Cells, -2));
    Check.That(game.State.Progress.CorridorProof is { InDepot: 2, InHold: 0, SecondRecharged: false },
        "Delivery was treated as an actual recharge.");
    var diverted = Campaign.Deserialize(game.Serialize());
    Check.Give(diverted, new Store(Material.Cells, 1));
    Check.Tick(diverted, Campaign.TicksPerSecond);
    Check.That(diverted.State.Progress.CorridorProof is { InDepot: 0, SecondRecharged: false },
        "The frontier was credited for a disrupted witness lot.");
    Check.Tick(resumed, Campaign.TicksPerSecond);
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(game.State.Progress.CorridorProof is { SecondRecharged: true } && game.Local.Port!.Stock.Cells == 1 &&
        game.Digest() == resumed.Digest(), "An actual recharge did not consume a witnessed cell exactly once across restore.");

    game.State.Progress.CampaignHolds = 12;
    var reserves = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance)!.Value;
    Check.That(!game.CanPledgeCorridorProof() && !game.Execute(new PledgeCorridor(reserves.Mode, reserves.First, reserves.Second)).Ok,
        "A pledge changed during a live hold while its endpoints remained connected.");
    game.At(offer.Second).Port!.Owner = Banner.Vesper;
    var replacement = game.QuoteCorridorProof(offer.Mode)!.Value;
    Check.That(game.CanPledgeCorridorProof() && !game.ProofEndpointsInCorridor(offer) && replacement != offer &&
        !game.Execute(new PledgeCorridor(offer.Mode, offer.First, offer.Second)).Ok,
        "The lost endpoint still qualified or could not be replaced while a live hold remained.");
    Check.Give(game, new PledgeCorridor(replacement.Mode, replacement.First, replacement.Second));
    Check.That(game.State.Progress.CorridorProof == new CorridorProof(replacement) && game.State.Progress.CampaignHolds == 12,
        "Repledging inherited the old physical witness or discarded the existing corridor hold.");

    var legacy = JsonNode.Parse(Campaign.New().Serialize())!.AsObject();
    legacy["Version"] = 3;
    legacy["State"]!["Progress"]!.AsObject().Remove("RequiresCorridorProof");
    Check.That(!Campaign.Deserialize(Encoding.UTF8.GetBytes(legacy.ToJsonString())).State.Progress.RequiresCorridorProof,
        "An existing campaign was forced to replay a physical proof it never had.");
}

static void CommittedAssault()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    var at = new SectorId(4);
    var place = game.At(at);
    place.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Battery, Integrity = 380, Stock = new(Cells: 1) };
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    Check.Give(game, new SetBatteryPolicy(at, BatteryPolicy.HoldForAssaults));
    var attacker = game.State.Ships.First(ship => ship.Banner == Banner.Cinder && ship.Hull == Hull.Escort);
    game.State.Ships.RemoveAll(ship => ship.Id != attacker.Id && ship.Id != game.Flagship.Id);
    attacker.Sector = at;
    attacker.Next = at;
    attacker.Order = new(Duty.Assault, at, at);
    attacker.Shield = 12;
    attacker.ShieldDelay = 4 * Campaign.TicksPerSecond;
    var initial = place.Port.Integrity;
    Check.Tick(game, Campaign.TicksPerSecond);
    Check.That(attacker.Assault is { Interrupted: false } commit && commit.DueAt == 3 * Campaign.TicksPerSecond &&
        place.Port.Stock.Cells == 1 && place.Port.Integrity == initial &&
        game.AssessBattery(at) is { Threats: 1, NextStrikeSeconds: 2 },
        "Assault struck early or the hold policy spent a reserve during alignment.");

    var saved = Campaign.Deserialize(game.Serialize());
    var dry = Campaign.Deserialize(game.Serialize());
    dry.At(at).Port!.Stock = default;
    var aboveBreak = Campaign.Deserialize(game.Serialize());
    aboveBreak.Find(attacker.Id)!.Shield = aboveBreak.Find(attacker.Id)!.MaximumShield;
    Check.Tick(game, 2 * Campaign.TicksPerSecond);
    Check.Tick(saved, 2 * Campaign.TicksPerSecond);
    Check.Tick(dry, 2 * Campaign.TicksPerSecond);
    Check.Tick(aboveBreak, 2 * Campaign.TicksPerSecond);
    var mitigated = aboveBreak.At(at).Port!;
    Check.That(place.Port.Stock.Cells == 0 && place.Port.Integrity == initial && attacker.Assault is { Interrupted: true } &&
        attacker.Shield == 0 && game.Digest() == saved.Digest(),
        "The paid battery shot failed to interrupt the due strike or its result changed after reloading.");
    Check.That(dry.At(at).Port!.Integrity < mitigated.Integrity && mitigated.Integrity < initial && mitigated.Stock.Cells == 0,
        "The last funded burst failed to reduce damage, or an empty battery mitigated a strike.");

    var supply = Campaign.Deserialize(game.Serialize());
    supply.Of(Banner.Freehold).Credits = 2000;
    supply.At(Catalog.Home).Port!.Stock = new(Alloy: 40, Cells: 40);
    Check.Give(supply, new Commission(Hull.Hauler, Catalog.Home));
    var freighter = supply.State.Ships[^1];
    Check.Give(supply, new Recruit(freighter.Id, freighter.RequiredCrew));
    Check.Give(supply, new Assign(freighter.Id, new(Duty.Haul, Catalog.Home, at, Material.Cells)));
    freighter.Sector = at;
    freighter.Next = at;
    freighter.Fuel = 23;
    freighter.Cargo = new(Cells: 1);
    freighter.Shipment = new(Catalog.Home, at, Banner.Freehold, Material.Cells, 1, 0, 0, 3, false);
    var threat = supply.Find(attacker.Id)!;
    threat.Shield = 12;
    threat.Assault = new(at, Banner.Freehold, supply.State.Tick + Campaign.TicksPerSecond);
    Check.Tick(supply, Campaign.TicksPerSecond);
    Check.That(freighter.Deliveries == 1 && freighter.Cargo.Cells == 0 && supply.At(at).Port?.Stock.Cells == 0 &&
        supply.At(at).Port?.Integrity == initial && threat.Assault is { Interrupted: true },
        "The due battery ignored a physical same-tick delivery or debited a second cell.");
}

static void WithdrawalRecovery()
{
    var game = Campaign.New(41702);
    Check.Park(game, Catalog.Home);
    var home = game.Local.Port!;
    home.Stock = new(Alloy: 48, Cells: 12);
    game.Of(Banner.Freehold).Credits = 3700;
    Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
    var ship = game.State.Ships[^1];
    Check.Give(game, new Recruit(ship.Id, ship.RequiredCrew));
    var at = new SectorId(1);
    var order = new Order(Duty.Patrol, at, Catalog.Home);
    Check.Give(game, new Assign(ship.Id, order));
    var hostile = game.State.Ships.First(other => other.Banner == Banner.Cinder);
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    game.State.Ships.RemoveAll(other => other.Id != game.Flagship.Id && other.Id != hostile.Id && other.Id != ship.Id);
    game.At(at).Port = null;
    game.At(at).Controller = null;
    home.Stock = home.Stock with { Cells = 0 };
    ship.Sector = ship.Next = at;
    ship.HitPoints = ship.MaximumHull * .72f;
    ship.Shield = 0;
    ship.ShieldDelay = 800;
    ship.Fuel = 1;
    var fuel = ship.Fuel;
    Check.Give(game, new Withdraw(ship.Id, Catalog.Home));
    Check.Tick(game, 2 * Campaign.TicksPerSecond);
    Check.That(ship.Withdrawal is { Phase: WithdrawalPhase.Spooling } spool && ship.Fuel == fuel && ship.Order == order &&
        !game.Execute(new ResumeDuty(ship.Id)).Ok, "Withdrawal consumed fuel while spooling or lost the retained order.");

    game.Flagship.Docked = false;
    game.Flagship.Sector = game.Flagship.Next = at;
    game.Flagship.Position = new(520, 240);
    ship.Position = new(-650, 0);
    var due = ship.Withdrawal!.ReadyAt;
    Shoot();
    Check.That(ship.Withdrawal is { Extended: true } && ship.Withdrawal.ReadyAt == due + Campaign.TicksPerSecond,
        "An actual hull hit did not extend the spool.");
    Shoot();
    Check.That(ship.Withdrawal.ReadyAt == due + Campaign.TicksPerSecond, "Two hits extended the same entry twice.");

    var restored = Campaign.Deserialize(game.Serialize());
    var stranded = Campaign.Deserialize(game.Serialize());
    stranded.Find(ship.Id)!.Fuel = 0;
    Check.Tick(stranded, 2 * Campaign.TicksPerSecond);
    Check.That(stranded.Find(ship.Id) is { Withdrawal.Phase: WithdrawalPhase.WaitingForFuel, Fuel: 0, TransitSeconds: 0 },
        "The stranded ship entered the lane or failed to show the missing cell.");
    Check.Tick(game, 14 * Campaign.TicksPerSecond);
    Check.Tick(restored, 14 * Campaign.TicksPerSecond);
    Check.That(ship is { Withdrawal.Phase: WithdrawalPhase.AtYard, Fuel: 0 } && ship.Sector == Catalog.Home &&
        game.Digest() == restored.Digest(), "Withdrawal failed to arrive after a single fuel debit and exact restore.");
    var balance = Check.Money(game);
    var parts = home.Stock.Alloy;
    var credits = game.Credits;
    Check.Give(game, new Repair(ship.Id));
    Check.Give(game, new ResumeDuty(ship.Id));
    Check.That(game.Credits < credits && home.Stock.Alloy < parts && Check.Money(game) == balance &&
        ship.Withdrawal is null && ship.Order == order && ship.HitPoints == ship.MaximumHull,
        "Repair and resume did not pay, consume parts and restore the original station duty.");

    void Shoot()
    {
        game.State.Shots.Add(new() { Owner = hostile.Id, Banner = hostile.Banner, Position = ship.Position - new Vector2(53, 0),
            Damage = 12, TicksLeft = 30, Velocity = new(5500, 0) });
        Check.Tick(game, 1);
    }
}

static void Persistence()
{
    var game = Campaign.New(-343);
    var folder = Path.Combine(Path.GetTempPath(), "farclaim-test-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(folder);
    try
    {
        var path = Path.Combine(folder, "campaign.json");
        var initial = game.Digest();
        game.Save(path);
        Check.Tick(game, 197, new(0, 0.8f, false, true, true, false, new(350, 170)));
        game.Save(path);
        var after = game.Digest();
        Check.That(Campaign.Open(path).Campaign.Digest() == after, "Primary save diverged.");
        File.WriteAllText(path, "{truncated");
        var restore = Campaign.Open(path);
        Check.That(restore.Recovered && restore.Campaign.Digest() == initial, "Backup recovery returned the wrong snapshot.");
        game.Save(path);
        Check.That(Campaign.Open(path).Campaign.Digest() == after, "Resave after corruption lost current state.");
        File.WriteAllText(path, "{truncated");
        Check.That(Campaign.Open(path).Campaign.Digest() == initial, "Resave overwrote the last valid backup with corruption.");
        var issues = new[] { "{}", "[]", "{\"Version\":1,\"State\":{\"Tick\":-1}}", "null" };
        foreach (var fault in issues)
        {
            try { Campaign.Deserialize(System.Text.Encoding.UTF8.GetBytes(fault)); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Corrupted save decoded.");
        }

        var backup = path + ".bak";
        var previousBackup = File.ReadAllBytes(backup);
        var currentVersion = JsonNode.Parse(game.Serialize())!["Version"]!.GetValue<int>();
        var future = Encoding.UTF8.GetBytes($"{{\"Version\":{currentVersion + 1},\"State\":[]}}");
        File.WriteAllBytes(path, future);
        RejectNewer(() => Campaign.Open(path));
        RejectNewer(() => game.Save(path));
        Check.That(File.ReadAllBytes(path).SequenceEqual(future) && File.ReadAllBytes(backup).SequenceEqual(previousBackup),
            "Refusing a newer primary changed a save generation.");

        File.WriteAllBytes(path, game.Serialize());
        future = Encoding.UTF8.GetBytes($"{{\"Metadata\":\"{new string('x', 5000)}\",\"Version\":{currentVersion + 1}}}");
        File.WriteAllBytes(backup, future);
        RejectNewer(() => game.Save(path));
        Check.That(Campaign.Open(path).Campaign.Digest() == after && File.ReadAllBytes(backup).SequenceEqual(future),
            "Refusing a newer backup changed a save generation.");

        File.WriteAllBytes(backup, previousBackup);
        var nextShip = game.State.NextShip;
        game.State.NextShip = 0;
        try
        {
            game.Save(path);
            throw new InvalidOperationException("An invalid campaign was published.");
        }
        catch (InvalidDataException) { }
        finally { game.State.NextShip = nextShip; }
        Check.That(Campaign.Open(path).Campaign.Digest() == after && File.ReadAllBytes(backup).SequenceEqual(previousBackup),
            "Rejecting an invalid snapshot changed a save generation.");
    }
    finally { Directory.Delete(folder, true); }

    static void RejectNewer(Action useSave)
    {
        try { useSave(); }
        catch (NewerCampaignSaveException) { return; }
        throw new InvalidOperationException("The newest generation was treated as a corrupt save.");
    }
}

static void SaveProcessInterruption()
{
    var root = Directory.CreateTempSubdirectory("farclaim-save-kill-");
    try
    {
        foreach (var boundary in Enum.GetValues<SaveBoundary>())
        {
            var path = Path.Combine(root.CreateSubdirectory(boundary.ToString()).FullName, "campaign.json");
            var campaign = Campaign.New(318);
            Check.Park(campaign, Catalog.Home);
            campaign.Save(path);
            var older = campaign.Digest();
            Check.Tick(campaign, 67);
            campaign.Save(path);
            var previous = campaign.Digest();
            Check.Tick(campaign, 77);
            var writing = campaign.Digest();

            var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate this scenario's executable.");
            var args = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true };
            if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
                args.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location);
            args.ArgumentList.Add("--interrupt-save");
            args.ArgumentList.Add(path);
            args.ArgumentList.Add(boundary.ToString());
            using var process = Process.Start(args) ?? throw new InvalidOperationException("Cannot launch the save writer.");
            try
            {
                var observed = process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6)).GetAwaiter().GetResult();
                Check.That(observed == boundary.ToString() && !process.HasExited, $"Writer missed {boundary} (observed {observed}).");
                process.Kill();
                Check.That(process.WaitForExit(5000) && process.ExitCode != 0, $"Writer was not interrupted at {boundary}.");
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }

            var expectedPrimary = boundary == SaveBoundary.PrimaryPublished ? writing : previous;
            var expectedBackup = boundary is SaveBoundary.BackupPublished or SaveBoundary.PrimaryPublished ? previous : older;
            Check.That(Campaign.Open(path).Campaign.Digest() == expectedPrimary &&
                Campaign.Open(path + ".bak").Campaign.Digest() == expectedBackup,
                $"Interrupted publication produced incomplete archive generations at {boundary}.");
            var continued = Campaign.Open(path).Campaign;
            Check.Tick(continued, 25);
            continued.Save(path);
            Check.That(Campaign.Open(path).Campaign.Digest() == continued.Digest(), $"Saving after {boundary} did not recover normally.");
        }
        Console.WriteLine("  killed a separate writer at four publication boundaries and reopened the exact primary and backup generations.");
    }
    finally { root.Delete(recursive: true); }
}

static void HistorySave()
{
    var game = Campaign.New(4713);
    game.Of(Banner.Freehold).Credits = 700;
    Check.Park(game, Catalog.Home);
    Check.Give(game, new Construct(Catalog.Home, Facility.Refinery));
    Check.Tick(game, 22 * Campaign.TicksPerSecond);
    var state = JsonNode.Parse(game.Serialize())!["State"]!.AsObject();
    Check.That(game.Local.Port!.Processing.ExchangeCycles > 0 && game.Local.Port.Processing.LastRefinedAt > 0 &&
        game.State.Telemetry.Initialized,
        "Fixture did not exercise industry and telemetry histories.");

    var roundTrip = Campaign.Deserialize(game.Serialize());
    Check.That(roundTrip.Local.Port!.Processing.LastOperateClock == game.Local.Port.Processing.LastOperateClock &&
        roundTrip.Local.Port.Processing.LastRefinedAt == game.Local.Port.Processing.LastRefinedAt &&
        roundTrip.State.Progress.Ratification.EvaluationTick == game.State.Progress.Ratification.EvaluationTick,
        "Save dropped live industry or charter history.");
    Check.Tick(game, 90);
    Check.Tick(roundTrip, 90);
    Check.That(game.Digest() == roundTrip.Digest(), "An active history diverged after save and resume.");

    state.Remove("Telemetry");
    state["Progress"]!.AsObject().Remove("Ratification");
    foreach (var sector in state["Sectors"]!.AsArray())
    {
        sector!.AsObject().Remove("Jurisdiction");
        sector["Port"]?.AsObject().Remove("Processing");
    }
    var legacyEnvelope = new JsonObject { ["Version"] = 1, ["State"] = state.DeepClone() };
    var legacy = Campaign.Deserialize(Encoding.UTF8.GetBytes(legacyEnvelope.ToJsonString()));
    Check.That(legacy.State.Seed == game.State.Seed && legacy.Flagship.Name == game.Flagship.Name &&
        legacy.Local.Port!.Has(Facility.Refinery), "Earlier save lost its seed, ship, or refinery during migration.");
    Check.Tick(legacy, 180);
    var reopened = Campaign.Deserialize(legacy.Serialize());
    Check.That(legacy.Digest() == reopened.Digest(), "Migrated state did not persist in the new envelope.");
}

static void ReplayCadence()
{
    const int count = 120;
    const int initialSeed = 41702;
    var baseline = Campaign.New(initialSeed);
    var forward = new FlightInput(.45f, .7f, false, false, false, false);
    var values = new byte[count * ReplayRecording.ProofSize];
    var trade = new SetRelation(Banner.Vesper, Relation.Trade);
    for (var i = 0; i < count; i++)
    {
        if (i == 60) Check.Give(baseline, trade);
        baseline.Step(forward);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(values.AsSpan(i * ReplayRecording.ProofSize), baseline.ReplayHash());
    }
    var recording = new ReplayRecording(initialSeed, [new(60, forward, []), new(60, forward, [trade])], baseline.Digest(),
        ReplayRecording.CurrentVersion, values);
    foreach (var hertz in new[] { 30, 60, 120 })
    {
        var observed = Campaign.New(initialSeed);
        var clock = new FlightClock();
        var applications = 0;
        for (var frame = 0; frame < hertz * 2; frame++)
        {
            for (var available = clock.Advance(1.0 / hertz); available > 0; available--)
            {
                if (observed.State.Tick == 60) { Check.Give(observed, trade); applications++; }
                observed.Step(forward);
                recording.VerifyTick(observed, observed.State.Tick <= 60 ? 0 : 1);
            }
        }
        Check.That(observed.Digest() == recording.FinalDigest && applications == 1 && clock.DiscardedSeconds == 0,
            $"The {hertz} Hz schedule changed frame-derived simulation or applied the policy more than once.");
    }
    var stalled = new FlightClock();
    Check.That(stalled.Advance(.4) == FlightClock.MaximumStepsPerUpdate && stalled.DiscardedSeconds > .26 &&
        stalled.Advance(1.0 / 60) == 1, "A long frame exceeded the catch-up budget or lost its next live tick.");

    var broken = Campaign.New(initialSeed);
    for (var i = 1; i < 24; i++)
    {
        broken.Step(forward);
        recording.VerifyTick(broken, 0);
    }
    broken.Step(forward with { Thrust = .1f });
    try { recording.VerifyTick(broken, 0); }
    catch (InvalidDataException failure)
    {
        Check.That(failure.Message.Contains("tick 24, segment 1", StringComparison.Ordinal), failure.Message);
        return;
    }
    throw new InvalidOperationException("A perturbed input did not trip the first divergent tick.");
}

static void ProjectileImpact()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
    Ship Contact(Hull hull, Vector2 position, bool docked = false)
    {
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Name = "Collision fixture", Banner = Banner.Cinder, Hull = hull,
            Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(hull), Position = position,
            HitPoints = 90, Shield = 20, Crew = 1, Docked = docked, Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ship);
        return ship;
    }
    var start = new Vector2(915, 120);
    var nearCenterMiss = Contact(Hull.Rig, start + new Vector2(10, 25));
    var docked = Contact(Hull.Capital, start + new Vector2(20, 0), true);
    var firstHit = Contact(Hull.Capital, start + new Vector2(48, 0));
    var secondHit = Contact(Hull.Frigate, start + new Vector2(42, 0));
    game.State.Shots.Add(new()
    {
        Owner = game.Flagship.Id, Banner = Banner.Freehold, Position = start,
        Velocity = new(860, 0), Damage = 15, TicksLeft = 20
    });
    var reopened = Campaign.Deserialize(game.Serialize());
    game.Step();
    reopened.Step();
    Check.That(game.Digest() == reopened.Digest(), "Reopening with a live projectile changed the next impact.");

    Check.That(firstHit.Shield < 7 && firstHit.HitPoints == 90 && game.State.Shots.Count == 0,
        "A closer center hid the first hull actually intersected by the bolt.");
    Check.That(nearCenterMiss.Shield >= 20 && secondHit.Shield >= 20 && docked.Shield >= 20 && docked.Velocity == Vector2.Zero,
        "One bolt hit multiple hulls or treated a docked fixture as an active target.");
    Check.That(game.Signals.Any(signal => signal.Kind == NoticeKind.Hit && signal.From.X > start.X + 3 &&
        signal.From.X < start.X + 7 && signal.To == firstHit.Position && signal.Source == game.Flagship.Id &&
        signal.Subject == firstHit.Id && signal.Impact == ImpactOutcome.Shield),
        "Hit feedback did not land where the projectile entered the hull.");
}

static void CombinedLoad()
{
    var game = SimulationLoad.Create();
    Check.That(game.State.Ships.Count == Campaign.MaximumShips &&
        game.State.Ships.Count(ship => ship.Sector == Catalog.Home) == 250, "Workload did not begin with 250 local and 70 remote ships.");
    var money = Check.Money(game);
    var snapshot = Campaign.Deserialize(game.Serialize());
    var brake = new FlightInput(0, 0, true, false, false, false);
    Check.Tick(game, 22 * Campaign.TicksPerSecond, brake);
    Check.Tick(snapshot, 22 * Campaign.TicksPerSecond, brake);
    var losses = game.State.Factions.Sum(faction => faction.Losses);
    var remote = game.State.Sectors.Count(sector => sector.Id != Catalog.Home && sector.LastBattle > 0);
    Check.That(game.State.Progress.Delivered > 0 && losses > 0 && remote > 0 && game.Digest() == snapshot.Digest() &&
        Check.Money(game) == money, $"Workload: {game.State.Progress.Delivered} t, {losses} losses, {remote} remote battles, " +
        $"identical={game.Digest() == snapshot.Digest()}, credits {money}/{Check.Money(game)}.");
}

static void Stress()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    for (var i = 0; i < 249; i++)
    {
        var banner = i % 2 == 0 ? Banner.Cinder : Banner.Vesper;
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Banner = banner, Hull = Hull.Capital, Name = $"Fixture {i}", Sector = Catalog.Home,
            Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Capital), Position = new((i % 17 - 8) * 77, (i / 17 - 7) * 76),
            HitPoints = 620, Shield = 80, Crew = 6, Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ship);
    }
    var elapsed = new double[360];
    var maxShots = 0;
    var shotsFired = 0;
    var hits = 0;
    for (var i = 0; i < elapsed.Length; i++)
    {
        var tick = Stopwatch.GetTimestamp();
        game.Step();
        elapsed[i] = Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
        maxShots = Math.Max(maxShots, game.State.Shots.Count);
        foreach (var cue in game.Signals)
        {
            if (cue.Kind == NoticeKind.Shot) shotsFired++;
            if (cue.Kind == NoticeKind.Hit) hits++;
        }
        game.ClearSignals();
    }
    Array.Sort(elapsed);
    Console.WriteLine($"  headless 250 initial active ships, emitted={shotsFired}, hits={hits}, max live bolts={maxShots}, p95={elapsed[341]:F3} ms p99={elapsed[356]:F3} ms");
    Check.That(shotsFired > 500 && hits > 200 && maxShots <= 1024 && elapsed[341] < 16.7,
        "Stress fixture stopped exercising combat or exceeded the headless step budget.");
}

static void SquadronsAndOutliner()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    var home = game.At(Catalog.Home).Port!;
    home.Stock = home.Stock + new Load(Alloy: 80, Cells: 40);
    game.Of(Banner.Freehold).Credits = 6000;

    var order = new Order(Duty.Patrol, Catalog.Home, Catalog.Home);
    var r1 = game.Execute(new CreateSquadron("Wake Guard", Catalog.Home, order, Hull.Escort, 2));
    Check.That(r1.Ok, r1.Message);
    var squadId = game.State.Squadrons![0].Id;

    var r2 = game.Execute(new ReinforceSquadron(squadId));
    Check.That(r2.Ok, r2.Message);
    Check.That(home.Build is { Squadron: { } sq } && sq == squadId, "Reinforce did not queue a squadron hull.");
    var snapDuring = game.GetOutlinerSnapshot();
    Check.That(snapDuring.Squadrons.Count == 1 && snapDuring.Squadrons[0].Queued == 1, "Outliner missed queued squadron reinforcement.");

    Check.Tick(game, 30 * Campaign.TicksPerSecond);
    var squad = game.FindSquadron(squadId)!;
    Check.That(squad.Members.Count == 1, $"Launched hull did not auto-join squadron (members={squad.Members.Count}).");
    var escort = game.Find(squad.Members[0])!;
    Check.That(escort.Crew >= escort.RequiredCrew && escort.Order.Duty == Duty.Patrol, "Launched squadron hull did not crew and assume standing order.");

    // Verify player auto-repair and auto-resume withdrawal toggle.
    var r3 = game.Execute(new SetAutoResumeWithdrawals(true));
    Check.That(r3.Ok, r3.Message);
    escort.HitPoints = escort.MaximumHull * 0.4f;
    var r4 = game.Execute(new Withdraw(escort.Id, Catalog.Home));
    Check.That(r4.Ok, r4.Message);
    Check.Tick(game, 10 * Campaign.TicksPerSecond);
    Check.That(escort.Withdrawal is null && escort.HitPoints >= escort.MaximumHull * 0.9f && escort.Order.Duty == Duty.Patrol,
        $"Auto-resume withdrawal failed: withdrawal={escort.Withdrawal?.Phase}, hp={escort.HitPoints}/{escort.MaximumHull}.");
    var snapAfter = game.GetOutlinerSnapshot();
    Check.That(snapAfter.AutoResumeWithdrawals && snapAfter.Ships.Count >= 1 && snapAfter.Relays.Count >= 1,
        "Outliner snapshot missing fleet or relay telemetry.");
}

static void FitDoctrinesAndUndo()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 4000;
    var ship = game.Flagship;
    var initialFit = ship.Fit;
    var proposed = initialFit.With(Slot.Core, Module.HotCore).With(Slot.Drive, Module.Torch).With(Slot.Gun, Module.ArcLance);

    var ghost = game.SimulateFit(ship.Id, proposed);
    Check.That(ghost.Blocker is null && ghost.ChangedSlots == 3 && ghost.ProposedProfile.WeaponBurstDps > ghost.CurrentProfile.WeaponBurstDps,
        $"Ghost fit preview failed: blocker={ghost.Blocker}, changed={ghost.ChangedSlots}.");

    var saveRes = game.Execute(new SaveFitDoctrine("Strike Rig", ship.Hull, proposed));
    Check.That(saveRes.Ok, saveRes.Message);
    var docId = game.State.FitDoctrines![0].Id;

    var creditsBefore = game.Credits;
    var applyRes = game.Execute(new ApplyFitDoctrine(ship.Id, docId));
    Check.That(applyRes.Ok, applyRes.Message);
    Check.That(ship.Fit == proposed && game.Credits == creditsBefore - ghost.NetCost,
        $"Doctrine apply mismatch: credits {game.Credits} vs expected {creditsBefore - ghost.NetCost}.");
    Check.That(game.CanUndoRefit(ship.Id), "UndoRefit should be available right after doctrine refit.");

    var undoRes = game.Execute(new UndoRefit(ship.Id));
    Check.That(undoRes.Ok, undoRes.Message);
    Check.That(ship.Fit == initialFit && game.Credits == creditsBefore,
        $"UndoRefit did not restore exact fit and credits ({game.Credits} vs {creditsBefore}).");
}

static void OverheatAndDamageMatrix()
{
    // Verify 3-damage-type vs shield/armor counter matrix.
    Check.That(Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.ArcLance), true) >
               Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.Coilgun), true),
        "EM ArcLance should deal higher multiplier to shields than Kinetic Coilgun.");
    Check.That(Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.Coilgun), false) >
               Campaign.DamageMultiplier(Campaign.WeaponDamageType(Module.ArcLance), false),
        "Kinetic Coilgun should deal higher multiplier to hull/armor than EM ArcLance.");

    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 1000;
    var ship = game.Flagship;

    var buyRes = game.Execute(new BuyRepairPaste(ship.Id, 2));
    Check.That(buyRes.Ok && ship.RepairPaste == 2, buyRes.Message);

    // Undock to run active overheating until burnout.
    Check.That(game.Execute(new Dock()).Ok, "Flagship failed to undock.");
    var ovhRes = game.Execute(new ToggleOverheat(ship.Id, Slot.Gun));
    Check.That(ovhRes.Ok && Campaign.OverheatOutputMultiplier(ship, Slot.Gun) > 1.4f, "Overheat did not boost Gun output.");

    Check.Tick(game, 8 * Campaign.TicksPerSecond);
    Check.That(Campaign.IsModuleBurnedOut(ship, Slot.Gun) && Campaign.OverheatOutputMultiplier(ship, Slot.Gun) == 0f,
        $"Gun did not burn out after sustained overheat (wear={Campaign.GetModuleWear(ship, Slot.Gun)}).");

    var pasteRes = game.Execute(new ApplyRepairPaste(ship.Id));
    Check.That(pasteRes.Ok && !Campaign.IsModuleBurnedOut(ship, Slot.Gun) && ship.RepairPaste == 1 &&
               Campaign.OverheatOutputMultiplier(ship, Slot.Gun) == 1f,
        $"RepairPaste failed to restore burned-out module (wear={Campaign.GetModuleWear(ship, Slot.Gun)}).");
}

static void CombinedArmsAndTactics()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    var home = game.At(Catalog.Home).Port!;
    home.Stock = home.Stock + new Load(Alloy: 80, Cells: 40);
    game.Of(Banner.Freehold).Credits = 6000;

    // Spawn 2 player escorts (one EWAR Webber, one Repair Tender) + 1 hostile Meridian ship in Home.
    var ewar = new Ship
    {
        Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Webber-1",
        Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
        Position = new(240, 0), HitPoints = 180, Shield = 40, Crew = 3, Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
    };
    var tender = new Ship
    {
        Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Tender-1",
        Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
        Position = new(260, 40), HitPoints = 180, Shield = 40, Crew = 3, Order = new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: ewar.Id)
    };
    var raider = new Ship
    {
        Id = new(game.State.NextShip++), Banner = Banner.Meridian, Hull = Hull.Escort, Name = "Raider-1",
        Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
        Position = new(420, 0), HitPoints = 180, Shield = 40, Crew = 3, Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
    };
    game.State.Ships.Add(ewar);
    game.State.Ships.Add(tender);
    game.State.Ships.Add(raider);
    game.Execute(new SetRelation(Banner.Meridian, Relation.War));

    ewar.HitPoints = 100f;
    ewar.Shield = 5f;
    Check.That(game.Execute(new SetShipDoctrine(ewar.Id, TargetingDoctrine.HuntRaiders, FleetRole.EwarWebber, DroneMode.Defense)).Ok, "Failed to configure EWAR ship.");
    Check.That(game.Execute(new SetShipDoctrine(tender.Id, TargetingDoctrine.ProtectHaulers, FleetRole.RepairTender, DroneMode.Repair)).Ok, "Failed to configure Tender ship.");
    Check.That(game.Execute(new SetFocusTarget(Catalog.Home, raider.Id)).Ok && game.GetFocusTarget(Catalog.Home) == raider.Id, "Failed to set focus target.");
    Check.That(game.Execute(new SetTacticalPause(true)).Ok && game.State.TacticalPaused, "Failed to engage tactical pause.");
    Check.That(game.Execute(new SetTacticalPause(false)).Ok && !game.State.TacticalPaused, "Failed to release tactical pause.");

    Check.Tick(game, 2 * Campaign.TicksPerSecond);
    Check.That(raider.EwarSlowRemaining > 0f && Campaign.EffectiveSpeedMultiplier(raider) < 0.7f,
        $"EWAR Webber did not slow raider (slow={raider.EwarSlowRemaining}).");
    Check.That(ewar.HitPoints > 100f && ewar.Shield > 5f,
        $"Repair Tender did not restore ward HP/Shield (hp={ewar.HitPoints}, shield={ewar.Shield}).");
}

static void HubsFeedersAndReinforcement()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    var home = game.At(Catalog.Home).Port!;
    home.Stock = home.Stock + new Load(Alloy: 40, Cells: 20);
    game.Of(Banner.Freehold).Credits = 4000;

    // Specialize Home as Industrial, install a Depot, and designate it a Core Depot.
    Check.That(game.Execute(new Construct(Catalog.Home, Facility.Depot)).Ok, "Failed to build Home Depot.");
    Check.That(game.Execute(new SetHubSpecialization(Catalog.Home, HubSpecialization.Industrial)).Ok, "Failed to specialize Home.");
    Check.That(game.Execute(new DesignateCoreDepot(Catalog.Home, true)).Ok && home.IsCoreDepot, "Failed to designate Core Depot.");

    // Place a Freehold feeder outpost on an adjacent sector with surplus ore and specialize it as Bastion.
    var neighbor = Catalog.Neighbors(Catalog.Home)[0];
    var feederPort = new Port
    {
        Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot, Level = 1, Integrity = 220,
        Stock = new Load(Ore: 45, Alloy: 10, Cells: 10), SupplySeconds = 20
    };
    game.At(neighbor).Port = feederPort;
    game.At(neighbor).Controller = Banner.Freehold;
    Check.That(game.Execute(new SetHubSpecialization(neighbor, HubSpecialization.Bastion)).Ok && feederPort.ReinforcementArmed,
        "Bastion specialization did not arm reinforcement.");

    // Connected supply-line manufacturing bonus should recognize 2 specialized linked hubs.
    var bonus = game.EvaluateSupplyLineBonus(Catalog.Home);
    Check.That(bonus.ConnectedSpecializedHubs == 2 && bonus.PartTier == 2 && bonus.HullMultiplier > 1.15f,
        $"Supply-line bonus mismatch: hubs={bonus.ConnectedSpecializedHubs}, tier={bonus.PartTier}, mult={bonus.HullMultiplier}.");

    // Auto-feeder transfers surplus ore to Core Depot.
    var homeOreBefore = home.Stock.Ore;
    Check.Tick(game, 3 * Campaign.TicksPerSecond);
    Check.That(home.Stock.Ore > homeOreBefore && feederPort.Stock.Ore < 45,
        $"Feeder did not auto-transfer surplus ore (home={home.Stock.Ore}, feeder={feederPort.Stock.Ore}).");

    // Siege reinforcement timer triggers at 25% integrity and blocks instant capture.
    feederPort.Integrity = feederPort.MaximumIntegrity / 4 + 1;
    var attacker = new Ship
    {
        Id = new(game.State.NextShip++), Banner = Banner.Meridian, Hull = Hull.Capital, Name = "Siege-1",
        Sector = neighbor, Next = neighbor, Fit = Catalog.DefaultFit(Hull.Capital),
        HitPoints = 620, Shield = 80, Crew = 6, Order = new(Duty.Assault, neighbor, neighbor)
    };
    game.State.Ships.Add(attacker);
    game.Execute(new SetRelation(Banner.Meridian, Relation.War));
    Check.Tick(game, 5 * Campaign.TicksPerSecond);
    Check.That(feederPort.Owner == Banner.Freehold && feederPort.ReinforcedSeconds > 0 && feederPort.Integrity >= feederPort.MaximumIntegrity / 4,
        $"Siege reinforcement failed: owner={feederPort.Owner}, reinforced={feederPort.ReinforcedSeconds}, hp={feederPort.Integrity}.");
}

static void OfficersDoctrinesAndDirectives()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 3000;

    // Recruit and assign a Captain + Station Chief; verify trait bonuses and loyalty skimming/recovery.
    Check.That(game.Execute(new RecruitOfficer("Capt. Vance", OfficerRole.Captain, OfficerTrait.PrecisionCutter)).Ok, "Failed to recruit Captain.");
    Check.That(game.Execute(new RecruitOfficer("Chief Orlov", OfficerRole.StationChief, OfficerTrait.ChiefMetallurgist)).Ok, "Failed to recruit Station Chief.");
    var vance = game.Governance.Officers[0];
    var orlov = game.Governance.Officers[1];
    Check.That(game.Execute(new AssignOfficer(vance.Id, Ship: game.Flagship.Id)).Ok, "Failed to assign Captain.");
    Check.That(game.Execute(new AssignOfficer(orlov.Id, Sector: Catalog.Home)).Ok, "Failed to assign Chief.");
    Check.That(game.OfficerYieldMultiplier(game.Flagship) > 1.15f && game.OfficerRefineryMultiplier(Catalog.Home) > 1.18f,
        "Officer trait multipliers did not apply.");

    vance.Loyalty = 20;
    Check.That(game.OfficerYieldMultiplier(game.Flagship) < 0.8f, "Low-loyalty officer should incur skimming penalty.");
    Check.That(game.Execute(new RewardOfficer(vance.Id, 400)).Ok && vance.Loyalty >= 60, "Officer bonus did not restore loyalty.");

    // Doctrine unlock + XP-debt Respec + debt payoff.
    game.AwardOperationalData(350);
    Check.That(game.Execute(new UnlockDoctrineRank(DoctrineBranch.Extraction)).Ok, "Rank 1 Extraction unlock failed.");
    Check.That(game.Execute(new UnlockDoctrineRank(DoctrineBranch.Extraction)).Ok, "Rank 2 Extraction unlock failed.");
    Check.That(game.GetDoctrineRank(DoctrineBranch.Extraction) == 2 && game.Governance.OperationalData == 50, "Doctrine rank/data mismatch.");
    Check.That(game.Execute(new RespecDoctrines()).Ok && game.GetDoctrineRank(DoctrineBranch.Extraction) == 0 && game.Governance.RespecDebt == 150,
        $"Respec failed: debt={game.Governance.RespecDebt}, data={game.Governance.OperationalData}.");
    Check.That(!game.Execute(new UnlockDoctrineRank(DoctrineBranch.Logistics)).Ok, "Unlock should be blocked while XP-debt remains.");
    game.AwardOperationalData(150);
    Check.That(game.Governance.RespecDebt == 0 && game.Execute(new UnlockDoctrineRank(DoctrineBranch.Logistics)).Ok,
        "Clearing XP-debt did not re-enable doctrine unlocks.");

    // Operating policy + Charter Authority directive.
    Check.That(game.Execute(new SetOperatingPolicy(OperatingPolicy.HazardPay)).Ok, "Failed to set operating policy.");
    game.Governance.CharterAuthority = 40;
    var alloyBefore = game.At(Catalog.Home).Port!.Stock.Alloy;
    Check.That(game.Execute(new IssueDirective(ExecutiveDirective.RequisitionConvoy, Catalog.Home)).Ok &&
               game.At(Catalog.Home).Port!.Stock.Alloy == alloyBefore + 12 && game.Governance.CharterAuthority == 20,
        "RequisitionConvoy directive did not deliver alloy or deduct Charter Authority.");
    var neighbor = Catalog.Neighbors(Catalog.Home)[0];
    Check.That(game.Execute(new IssueDirective(ExecutiveDirective.DeepScanSweep, neighbor)).Ok &&
               game.At(neighbor).Rocks.All(r => r.Scanned),
        "DeepScanSweep directive did not scan all rocks in target sector.");
}

static void ExplorationRelicsAndIntel()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 3000;
    game.AwardOperationalData(300);

    // Find a foreign sector to probe and verify graded Intel progression.
    var foreignSector = game.State.Sectors.First(s => s.Port is { Owner: not Banner.Freehold });
    var foreignBanner = foreignSector.Port!.Owner;
    Check.That(game.GetIntelTier(foreignBanner) == IntelTier.None, "Initial rival intel should be None.");
    Check.That(game.Execute(new LaunchScanProbe(foreignSector.Id)).Ok && game.GetIntelTier(foreignBanner) == IntelTier.Low,
        $"Probe did not advance intel tier (intel={game.GetBannerIntel(foreignBanner)}).");

    // Probe Home and resolve anomaly to stabilize a collectible Relic, then activate its Triumph.
    Check.That(game.Execute(new LaunchScanProbe(Catalog.Home)).Ok, "Probe on Home failed.");
    var homeAnomaly = game.Exploration.Anomalies.First(a => a.Sector == Catalog.Home);
    for (var s = 0; s < homeAnomaly.StagesTotal; s++)
        Check.That(game.Execute(new ResolveAnomaly(homeAnomaly.Id, AnomalyChoice.StabilizeRelic)).Ok, "Anomaly resolution failed.");
    Check.That(homeAnomaly.Resolved && game.Exploration.Relics.Count == 1, "Relic was not stabilized.");
    var relic = game.Exploration.Relics[0];
    Check.That(game.Execute(new ActivateRelicTriumph(relic)).Ok, "Relic Triumph activation failed.");
    Check.That(!game.Execute(new ActivateRelicTriumph(relic)).Ok, "Shared Relic Triumph cooldown should block immediate reuse.");

    // Research Blueprint Original ME and TE and verify cost/work scaling.
    Check.That(game.Execute(new ResearchBlueprint(Hull.Escort, MaterialEfficiency: true)).Ok, "ME research failed.");
    Check.That(game.Execute(new ResearchBlueprint(Hull.Escort, MaterialEfficiency: false)).Ok, "TE research failed.");
    var (matScale, workScale) = game.BlueprintEfficiencyFor(Hull.Escort);
    Check.That(matScale < 0.99f && workScale < 0.99f, $"Blueprint ME/TE scaling failed: mat={matScale}, work={workScale}.");
}

static void StrategicDiplomacyAndMarkets()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    game.Of(Banner.Freehold).Credits = 6000;

    // 1. Claim Warrant + War Exhaustion forced Status Quo truce.
    var foreignSector = game.State.Sectors.First(s => s.Port is { Owner: Banner.Meridian });
    Check.That(game.Execute(new FileClaimWarrant(foreignSector.Id)).Ok, "Claim warrant failed.");
    Check.That(game.Execute(new SetRelation(Banner.Meridian, Relation.War)).Ok, "War declaration failed.");
    game.Strategic.WarExhaustion[(int)Banner.Meridian] = 100;
    Check.That(game.Execute(new EnforceStatusQuo(Banner.Meridian)).Ok && game.Between(Banner.Freehold, Banner.Meridian) == Relation.Neutral,
        "EnforceStatusQuo did not restore Neutral posture with truce.");

    // 2. Vassal pact + Commercial Influence peaceful flip.
    game.Strategic.WarExhaustion[(int)Banner.Vesper] = 85;
    Check.That(game.Execute(new OfferVassalage(Banner.Vesper, 15)).Ok && game.Strategic.VassalTributePercent[(int)Banner.Vesper] == 15,
        "OfferVassalage failed.");
    game.Strategic.CommercialInfluence[foreignSector.Id.Value] = 100;
    Check.That(game.Execute(new TriggerCommercialFlip(foreignSector.Id)).Ok && foreignSector.Port!.Owner == Banner.Freehold,
        "Commercial flip did not peacefully transfer foreign port.");

    // 3. Standing Limit Order + Price History + Collateralized Courier + Moon Drill.
    var homeQuote = game.Market(Catalog.Home, Material.Ore);
    Check.That(game.Execute(new PlaceLimitOrder(Catalog.Home, Material.Ore, IsBuy: true, LimitPrice: homeQuote.Ask + 5, Units: 5)).Ok,
        "PlaceLimitOrder failed.");
    Check.That(game.Execute(new InstallMoonDrill(Catalog.Home)).Ok, "InstallMoonDrill failed.");
    var creditsPreCourier = game.Credits;
    Check.That(game.Execute(new PostCollateralCourier(Catalog.Home, foreignSector.Id, Material.Alloy, 4, Reward: 80, Collateral: 200)).Ok,
        "PostCollateralCourier failed.");
    Check.That(game.Execute(new ResolveCollateralCourier(1, Delivered: false)).Ok && game.Credits == creditsPreCourier - 200,
        $"Failed courier did not forfeit exact collateral ({game.Credits} vs {creditsPreCourier - 200}).");

    var oreBefore = game.At(Catalog.Home).Port!.Stock.Ore;
    Check.Tick(game, 6 * Campaign.TicksPerSecond);
    Check.That(game.GetPriceHistory(Catalog.Home, Material.Ore).Count > 0 && game.At(Catalog.Home).Port!.Stock.Ore > oreBefore,
        "Limit order fill, price history, or passive Moon Drill did not execute.");
}

static void CrisisMegastructuresAndVictories()
{
    var game = Campaign.New();
    Check.Park(game, Catalog.Home);
    var home = game.At(Catalog.Home).Port!;
    home.Stock = home.Stock + new Load(Alloy: 200, Cells: 120);
    game.Of(Banner.Freehold).Credits = 10000;

    // 1. Multi-stage Megastructure (JumpGatePair + DeepCoreStripper).
    var neighbor = Catalog.Neighbors(Catalog.Home)[0];
    game.At(neighbor).Port = new Port { Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot, Level = 1, Integrity = 220, SupplySeconds = 30 };
    for (var stage = 0; stage < 3; stage++)
        Check.That(game.Execute(new AdvanceMegastructure(MegastructureKind.JumpGatePair, Catalog.Home, neighbor)).Ok, $"JumpGate stage {stage + 1} failed.");
    Check.That(game.HasJumpGateLink(Catalog.Home, neighbor), "Completed JumpGatePair did not link sectors.");

    for (var stage = 0; stage < 3; stage++)
        Check.That(game.Execute(new AdvanceMegastructure(MegastructureKind.DeepCoreStripper, Catalog.Home)).Ok, $"Stripper stage {stage + 1} failed.");

    // 2. Escalating Frontier Crisis + Situation Approach + Purge Victory.
    Check.That(game.Execute(new TriggerCrisis(CrisisKind.FluxStorm, neighbor)).Ok && game.Endgame.CrisisStage == 1, "Crisis did not ignite.");
    Check.That(game.Execute(new SetCrisisApproach(SituationApproach.Contain)).Ok, "Approach switch failed.");
    Check.Tick(game, 5 * Campaign.TicksPerSecond);
    Check.That(game.Endgame.SituationProgress > 10, "Crisis situation did not advance.");

    var defender = new Ship
    {
        Id = new(game.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Frigate, Name = "Vanguard",
        Sector = neighbor, Next = neighbor, Fit = Catalog.DefaultFit(Hull.Frigate),
        HitPoints = 320, Shield = 60, Crew = 4, Order = new(Duty.Patrol, neighbor, neighbor)
    };
    game.State.Ships.Add(defender);
    Check.That(game.Execute(new CounterCrisisSector(neighbor)).Ok && game.Endgame.CrisisDefeated, "Crisis purge did not defeat single-sector crisis.");

    // 3. Multi-metric Frontier Prestige Victory ratification (2 Megas = 50 + Crisis = 35 + 2 claims = 20 => 100%).
    var eval = game.EvaluateVictoryTracks();
    Check.That(eval.PrestigeReady && eval.PrestigePercent == 100, $"Prestige should be 100% (got {eval.PrestigePercent}%).");
    Check.That(game.Execute(new RatifyVictoryTrack(VictoryTrack.FrontierPrestige)).Ok && game.State.Progress.Won &&
               game.Endgame.AchievedVictory == VictoryTrack.FrontierPrestige,
        "RatifyVictoryTrack failed for FrontierPrestige.");
}

static void GalaxyConfigAndTelemetry()
{
    var baseline = Campaign.New(41702);
    var baselineOre = baseline.At(Catalog.Home).Rocks.Sum(r => r.Units);

    var richConfig = new CampaignConfig
    {
        Seed = 41702, AsteroidRichness = 1.5f, PeacefulSandbox = true, Ironman = true,
        DeadspaceSectors = [Catalog.Neighbors(Catalog.Home)[0].Value]
    };
    var game = Campaign.NewConfigured(richConfig);
    Check.That(game.IsIronman && game.At(Catalog.Home).Rocks.Sum(r => r.Units) > baselineOre,
        "CampaignConfig richness or Ironman flag did not apply.");
    Check.That(game.GetSecurityTier(Catalog.Home) == SecurityTier.CharteredCore &&
               game.GetSecurityTier(Catalog.Neighbors(Catalog.Home)[0]) == SecurityTier.UnstableDrift,
        "SecurityTier classification mismatch for Core vs Deadspace.");

    // Precondition-driven Side Objectives.
    game.Flagship.Heat = 82f;
    game.Flagship.Cargo = game.Flagship.Cargo.Add(Material.Ore, 12);
    var objectives = game.EvaluateSideObjectives();
    Check.That(objectives.Any(o => o.Kind == SideObjectiveKind.CoolHeat) &&
               objectives.Any(o => o.Kind == SideObjectiveKind.RefineSurplusOre),
        "Precondition-driven Side Objectives did not fire for heat and raw ore.");

    // Tactical Bookmarks + Tabbed Sector Overview + Atlas Lenses.
    Check.That(game.Execute(new DropBookmark(Catalog.Home, "Rich Seam Alpha", new Vector2(300, -150))).Ok, "DropBookmark failed.");
    var miningTab = game.GetSectorOverview(OverviewTab.Mining);
    var structTab = game.GetSectorOverview(OverviewTab.Structures);
    Check.That(miningTab.Count > 0 && structTab.Any(r => r.Label == "Rich Seam Alpha"),
        "Tabbed Sector Overview missed rocks or saved bookmark.");
    var oreLens = game.GetAtlasLensReading(Catalog.Home, AtlasLens.OreRichness);
    var fluxLens = game.GetAtlasLensReading(Catalog.Home, AtlasLens.FluxNetwork);
    Check.That(oreLens.Intensity > 0f && fluxLens.Intensity > 0f,
        $"Atlas lens readings failed: ore={oreLens.Intensity}, flux={fluxLens.Intensity}.");
}
