using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class CareerProgressionScenarios
{
    public static void Run()
    {
        Tariff();
        EscalatingFrontier();
        RatificationStress();
        TradeRatification();
        CouncilLicenses();
        JamRetargetAfterRestore();
        AppliedCareerWork();
        OpeningExchanges();
        YardWorkReadout();
    }

    private static void Tariff()
    {
        var game = Corridor(3);
        Check.Tick(game, Campaign.TicksPerSecond);
        var crisis = game.State.CorridorCrises ?? throw new InvalidOperationException("No Meridian customs crisis triggered.");
        Check.That(crisis.ActiveKind == CorridorCrisisKind.MeridianTariffSqueeze
            && game.ActiveCorridorCrisis is { Resolved: false }, "Three claims did not activate the tariff.");
        var origin = new SectorId(crisis.TargetSectorA);
        var destination = new SectorId(crisis.TargetSectorB);
        var payment = game.MeridianTransitDuty(origin, destination);
        Check.That(origin != destination && payment > 0, "The tariff did not name and charge a crossing.");

        var flagship = game.Flagship;
        flagship.Sector = flagship.Next = origin;
        flagship.Docked = false;
        flagship.Position = game.GatePosition(origin, destination);
        flagship.Cargo = new Load(Ore: 1);
        var playerFunds = game.Credits;
        var meridianFunds = game.Of(Banner.Meridian).Credits;
        game.Of(Banner.Freehold).Credits = payment - 1;
        Check.That(!game.Execute(new Jump(destination)).Ok && flagship.Sector == origin &&
            game.Of(Banner.Meridian).Credits == meridianFunds, "Blocked cargo transit mutated position or recipient funds.");
        game.Of(Banner.Freehold).Credits = playerFunds;

        Check.Give(game, new Jump(destination));
        Check.That(game.Credits == playerFunds - payment && game.Of(Banner.Meridian).Credits == meridianFunds + payment,
            "Loaded crossing failed to transfer the quoted tariff atomically.");
        Check.That(Campaign.Deserialize(game.Serialize()).MeridianTransitDuty(origin, destination) == payment,
            "Restoring an active tariff changed its crossing terms.");

        game.At(origin).Port!.Facilities |= Facilities.Battery;
        Check.That(game.MeridianTransitDuty(origin, destination) == 0 &&
            game.QuoteTacticalCrisisSector() == origin, "Local defense did not screen the tariff lane.");
        Check.Give(game, new RespondToCrisis(CorridorCrisisResponse.TacticalSteel, origin, 0));
        Check.That(game.ActiveCorridorCrisis is { Resolved: true }, "Tactical screening did not settle the crisis.");
    }

    private static void EscalatingFrontier()
    {
        var game = Corridor(5);
        Check.Tick(game, 41 * Campaign.TicksPerSecond);
        Check.That(game.State.Endgame is { FrontierCrisis: true, Crisis: CrisisKind.RogueSwarm, CrisisDefeated: false },
            "Untreated raider pressure did not ignite the frontier swarm.");
        var first = new SectorId(game.Endgame.AffectedSectors.Single());
        var restored = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 16 * Campaign.TicksPerSecond);
        Check.Tick(restored, 16 * Campaign.TicksPerSecond);
        Check.That(game.Digest() == restored.Digest() && game.Endgame.AffectedSectors.Count > 1,
            "The swarm did not spread consistently after a mid-crisis restore.");
        Check.That(!game.Execute(new CounterCrisisSector(first)).Ok, "A remote sector was purged without a screen.");
        var relay = game.At(first).Port!;
        relay.Facilities |= Facilities.Battery;
        Check.Give(game, new CounterCrisisSector(first));
        Check.That(!game.Endgame.AffectedSectors.Contains(first.Value) &&
            !game.Execute(new AdvanceMegastructure(MegastructureKind.DeepCoreStripper, first)).Ok,
            "Purging a frontier sector failed or released ratification-gated construction.");
    }

    private static void RatificationStress()
    {
        var stressed = Corridor(7);
        var quiet = Corridor(7, crises: false);
        var jammed = Catalog.Neighbors(Catalog.Home)[0];
        foreach (var game in new[] { stressed, quiet })
        {
            game.State.Progress.Delivered = 100;
            game.State.Progress.Captures = 1;
            game.State.Progress.CampaignHolds = 1;
        }
        stressed.State.CorridorCrises = new CorridorCrisisState
        {
            ActiveKind = CorridorCrisisKind.RatificationStressTest, HasActive = true, TriggeredMask = 14,
            ResolvedMask = 3, RequiredClaims = 7, DeadlineTick = 120 * Campaign.TicksPerSecond, JammedSector = jammed.Value,
            ContestRival = Banner.Meridian
        };
        Check.Tick(stressed, 10 * Campaign.TicksPerSecond);
        Check.Tick(quiet, 10 * Campaign.TicksPerSecond);
        Check.That(stressed.At(Catalog.Home).Port!.SupplySeconds < quiet.At(Catalog.Home).Port!.SupplySeconds &&
            stressed.At(Catalog.Home).Port!.Stock.Cells == quiet.At(Catalog.Home).Port!.Stock.Cells,
            "Stress should drain actual relay charge faster while conserving unspent Cells.");
        Check.That(!stressed.IsCorridorContested(jammed), "Rival jam started during its warning period.");
        Check.Tick(stressed, 20 * Campaign.TicksPerSecond);
        Check.That(stressed.IsCorridorContested(jammed) && !stressed.HasUncontestedSupply(jammed) &&
            stressed.At(jammed).HostileSeconds == 0, "The timed jam did not enter ratification topology independently of combat.");
        stressed.At(jammed).Port!.Facilities |= Facilities.Battery;
        Check.That(!stressed.IsCorridorContested(jammed), "Local defenses did not screen the jam.");
        stressed.At(jammed).HostileSeconds = 4;
        Check.Give(stressed, new RespondToCrisis(CorridorCrisisResponse.TacticalSteel, jammed, 0));
        Check.That(stressed.At(jammed).HostileSeconds == 4 && stressed.State.CareerMilestones?.LastBottleneckResolved is
            { Crisis: CorridorCrisisKind.RatificationStressTest }, "Crisis response erased active combat or lost the intervention record.");
    }

    private static void TradeRatification()
    {
        var game = Corridor(7, crises: false);
        var progress = game.State.Progress;
        progress.Delivered = 250;
        Check.That(game.QuoteRatification(RatificationPath.SevenClaim).HoldSeconds == 180 &&
            !game.QuoteRatification(RatificationPath.TradeAlliance).Qualified &&
            !game.QuoteRatification(RatificationPath.FrontierDefense).Qualified &&
            !game.QuoteRatification(RatificationPath.Logistics).Qualified, "Specialized paths lacked independent live qualifications.");
        var home = game.At(Catalog.Home).Port!;
        home.IsCoreDepot = true;
        Check.That(game.QuoteRatification(RatificationPath.Logistics).Qualified, "A supplied Core Depot did not qualify logistics.");
        foreach (var treaty in game.State.Diplomacy.Where(t => t.A == Banner.Freehold).Take(2))
        {
            treaty.Status = Relation.Trade;
            treaty.TradeVolume = 2500;
        }
        Check.That(game.QuoteRatification(RatificationPath.TradeAlliance).Qualified, "Two supplied trade agreements did not qualify.");
        Check.Give(game, new SelectRatificationPath(RatificationPath.TradeAlliance));
        progress.CampaignHolds = 119;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(!progress.Won && progress.CampaignHolds == 120 &&
            !game.Execute(new SelectRatificationPath(RatificationPath.SevenClaim)).Ok,
            "A capped trade hold won without proof or allowed a mid-hold path switch.");

        var offer = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance)
            ?? throw new InvalidOperationException("No corridor proof offered.");
        Check.That(!game.Execute(new PledgeCorridor(offer.Mode, offer.First, offer.First)).Ok, "A duplicate endpoint was accepted.");
        offer = offer with { First = offer.Second, Second = offer.First };
        Check.Give(game, new PledgeCorridor(offer.Mode, offer.First, offer.Second));
        Check.That(game.CorridorProofRoute(offer).First() == offer.First &&
            game.CorridorProofRoute(offer).Last() == offer.Second, "Custom proof preview did not connect the selected endpoints.");
        game.At(offer.First).Port!.SupplySeconds = game.At(offer.Second).Port!.SupplySeconds = 1;
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(progress.Won && game.State.RatificationRecord is
            { Path: RatificationPath.TradeAlliance, Delivered: 250 } record && record.Proof == offer &&
            (progress.Earned & (1UL << Campaign.RatificationAward)) != 0 && game.ActiveCorridorCrisis is null,
            "Witnessed recharges failed to file the selected path or disabled crises still activated.");
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.State.RatificationRecord == game.State.RatificationRecord,
            "The campaign summary changed across a round trip.");
        Check.Give(reopened, new ChooseCharterReward(Campaign.RatificationAward, CharterRewardKind.Blueprint, 0));
        Check.That(!reopened.CanFileRatification, "The closing grant did not settle the ratification.");
    }

    public static void AlternateVictoryPaths()
    {
        // Each alternate charter is completed from a fresh campaign fixture
        // through its own qualification, hold, corridor proof, filing and save.
        foreach (var path in new[] { RatificationPath.Logistics, RatificationPath.FrontierDefense })
        {
            var game = Corridor(7, crises: false);
            var progress = game.State.Progress;
            progress.Delivered = 250;
            if (path == RatificationPath.Logistics)
            {
                game.At(Catalog.Home).Port!.IsCoreDepot = true;
                Check.That(game.QuoteRatification(path).HoldSeconds == 150 &&
                    game.QuoteRatification(path).Qualified,
                    "A supplied Core Depot did not qualify Logistics Hegemony for a 150 s hold.");
            }
            else
            {
                progress.Defeated = 3;
                foreach (var sector in game.State.Sectors.Where(sector => sector.Controller == Banner.Freehold &&
                    sector.Port is { Owner: Banner.Freehold }).Take(5))
                    sector.Port!.Facilities |= Facilities.Battery;
                Check.That(game.QuoteRatification(path).HoldSeconds == 120 &&
                    game.QuoteRatification(path).Qualified,
                    "Five fortified supplied claims and three neutralized hostiles did not qualify Frontier Defense.");
            }
            foreach (var other in new[] { RatificationPath.Logistics, RatificationPath.TradeAlliance, RatificationPath.FrontierDefense })
                if (other != path)
                    Check.That(!game.QuoteRatification(other).Qualified,
                        $"The {path} fixture accidentally qualified {other}.");

            Check.Give(game, new SelectRatificationPath(path));
            progress.CampaignHolds = game.QuoteRatification(path).HoldSeconds - 1;
            Check.Tick(game, Campaign.TicksPerSecond);
            Check.That(!progress.Won && progress.CampaignHolds == game.QuoteRatification(path).HoldSeconds &&
                !game.Execute(new SelectRatificationPath(RatificationPath.SevenClaim)).Ok,
                $"The {path} hold capped without requiring the physical corridor witness.");

            var offer = game.QuoteCorridorProof(CorridorEvidence.ReserveEndurance)
                ?? game.QuoteCorridorProof(CorridorEvidence.FrontierDelivery)
                ?? throw new InvalidOperationException($"No legal corridor proof was offered for {path}.");
            Check.That(offer.First != offer.Second &&
                game.CorridorProofRoute(offer).First() == offer.First && game.CorridorProofRoute(offer).Last() == offer.Second,
                $"{path} corridor proof did not join its two selected supplied endpoints.");
            Check.Give(game, new PledgeCorridor(offer.Mode, offer.First, offer.Second));
            foreach (var endpoint in new[] { offer.First, offer.Second })
                if (game.At(endpoint).Port is { } port) port.SupplySeconds = 1;
            Check.Tick(game, Campaign.TicksPerSecond);
            Check.That(progress.Won && game.State.RatificationRecord is { } record && record.Path == path &&
                record.Delivered == 250 && record.Proof == offer &&
                (progress.Earned & (1UL << Campaign.RatificationAward)) != 0,
                $"{path} did not complete its own qualification, hold threshold and corridor proof.");
            var reopened = Campaign.Deserialize(game.Serialize());
            Check.That(reopened.State.RatificationRecord == game.State.RatificationRecord && reopened.State.Progress.Won,
                $"{path} ratification did not survive a save round trip.");
            Check.Give(reopened, new ChooseCharterReward(Campaign.RatificationAward, CharterRewardKind.Blueprint, 0));
            Check.That(!reopened.CanFileRatification, $"{path} closing grant did not settle the ratification.");
        }
    }

    private static void CouncilLicenses()
    {
        var game = Campaign.Legacy();
        Check.That(!game.Execute(new ChooseCouncilLicense(CouncilLicense.BondedFreight)).Ok,
            "Council granted an opening license before construction.");
        game.State.Progress.PortUpgrades = 1;
        var destination = Catalog.Neighbors(Catalog.Home)[0];
        game.State.Progress.VisitedMask |= 1 << destination.Value;
        var relation = game.State.Diplomacy.Single(t => t.A == Banner.Freehold && t.B == Banner.Meridian);
        relation.Status = Relation.Neutral;
        game.At(destination).Port = new Port
        {
            Owner = Banner.Meridian, Facilities = Facilities.Depot | Facilities.Relay,
            Funds = 1800, SupplySeconds = 2
        };
        var wake = game.At(Catalog.Home).Port!;
        wake.MarketStock = wake.MarketStock.Add(Material.Cells, 15 - wake.MarketStock.Cells);
        var prior = game.QuoteFreight(Banner.Freehold, Catalog.Home, destination, Material.Cells)
            ?? throw new InvalidOperationException("Neutral-port contract missing.");
        Check.Give(game, new ChooseCouncilLicense(CouncilLicense.BondedFreight));
        var current = game.QuoteFreight(Banner.Freehold, Catalog.Home, destination, Material.Cells);
        Check.That(prior.Collateral > 0 && current == prior with { Collateral = prior.Collateral / 2 } &&
            !game.Execute(new ChooseCouncilLicense(CouncilLicense.SurveyAuthority)).Ok,
            "The bonded license did not affect real terms or bypassed its second-license requirement.");
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.QuoteFreight(Banner.Freehold, Catalog.Home, destination, Material.Cells) == current,
            "Bonded freight collateral changed after restore.");
    }

    private static void JamRetargetAfterRestore()
    {
        var game = Corridor(5);
        Check.Tick(game, Campaign.TicksPerSecond);
        var state = game.State.CorridorCrises ?? throw new InvalidOperationException("Missing raider surge.");
        var original = new SectorId(state.JammedSector);
        Check.That(game.IsCorridorContested(original), "The original raid target was not jammed.");
        var lost = game.At(original);
        lost.Port = null;
        lost.Controller = null;
        lost.ControlSeconds = 0;
        lost.HostileSeconds = 8;

        var restored = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.Tick(restored, Campaign.TicksPerSecond);
        Check.That(restored.Digest() == game.Digest() && state.JammedSector != original.Value && state.JammedSector >= 0,
            "The same destroyed relay did not deterministically retarget on restore.");
        var replacement = new SectorId(state.JammedSector);
        var remainingCombat = lost.HostileSeconds;
        Check.That(game.IsCorridorContested(replacement) && remainingCombat > 0 &&
            game.At(replacement).HostileSeconds == 0, "Retargeting changed independent hostile presence.");
        game.At(replacement).Port!.Facilities |= Facilities.Battery;
        Check.Give(game, new RespondToCrisis(CorridorCrisisResponse.TacticalSteel, replacement, 0));
        Check.That(!game.IsCorridorContested(replacement) && lost.HostileSeconds == remainingCombat,
            "Clearing the replacement jammer erased combat at the former target.");
    }

    private static void AppliedCareerWork()
    {
        var game = Corridor(2, crises: false);
        var home = game.At(Catalog.Home);
        var endpoint = game.State.Sectors.Single(s => s.Id != Catalog.Home && s.Port?.Owner == Banner.Freehold);
        home.Port!.Facilities |= Facilities.Shipyard;
        endpoint.Port!.Stock = new(Cells: 12);
        var order = new Order(Duty.Haul, Catalog.Home, endpoint.Id, Material.Cells, StockTarget: 18);
        Check.Give(game, new CreateSquadron("Packet flight", Catalog.Home, order, Hull.Hauler, 2));
        var squadron = game.State.Squadrons!.Single();
        var pair = game.State.Ships.Where(s => s.Hull == Hull.Hauler).Take(2).ToArray();
        foreach (var ship in pair)
        {
            ship.Fuel = 0;
            Check.Give(game, new AssignToSquadron(squadron.Id, ship.Id));
        }
        // Start from a loaded booking whose supplier has run out of additional refueling stock.
        // The already loaded two Cells move from the warehouse to the carrier in this fixture.
        home.Port.Stock = default;
        var carrier = pair[0];
        carrier.Cargo = new(Cells: 2);
        carrier.Shipment = new Shipment(Catalog.Home, endpoint.Id, Banner.Freehold, Material.Cells, 2, 0, 0, 0)
        {
            RecordSoloRun = true
        };
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(game.CompletedSquadronTons == 0 && game.State.FirstSoloRun is null,
            "An unflown reservation granted career cargo credit.");
        Check.That(carrier.Shipment!.WaitingSeconds > 0, "The stranded booked leg did not record waiting time.");
        game.State.Progress.Earned |= 1UL << 9;
        (game.State.CharterRewards ??= new()).SquadronTons = 118;
        var restored = Campaign.Deserialize(game.Serialize());
        carrier.Fuel = restored.Find(carrier.Id)!.Fuel = 10;
        Check.Tick(game, 12 * Campaign.TicksPerSecond);
        Check.Tick(restored, 12 * Campaign.TicksPerSecond);
        Check.That(game.CompletedSquadronTons == 120 && (game.State.Progress.Earned & (1UL << 11)) != 0 &&
            game.State.FirstSoloRun is
            { Units: 2, FuelHops: 1, WaitingSeconds: > 0 } receipt && restored.State.FirstSoloRun == receipt,
            "Physical squadron cargo and its solo receipt did not reconcile after reopening.");

        home.Port.IsCoreDepot = true;
        game.State.Progress.Earned |= (1UL << 12) | (1UL << 13);
        game.State.Progress.Commissioned = 4;
        endpoint.Port.Stock = endpoint.Port.Stock.Add(Material.Ore, 46);
        Check.Tick(game, 14 * Campaign.TicksPerSecond);
        Check.That(game.CompletedFeederTons == 24 && home.Port.Stock.Ore >= 24 &&
            (game.State.Progress.Earned & (1UL << 14)) != 0,
            "Feeder career progress did not qualify Slipways through actual Core Depot arrivals.");

        var progress = game.State.Progress;
        progress.Earned |= (1UL << 4) | (1UL << 5);
        progress.Charters = 1;
        game.Governance.OperationalData = 300;
        Check.Give(game, new UnlockDoctrineRank(DoctrineBranch.Security));
        Check.That((progress.Earned & (1UL << 16)) == 0, "A first doctrine rank was sufficient for Under your colors.");
        Check.Give(game, new UnlockDoctrineRank(DoctrineBranch.Security));
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That((progress.Earned & (1UL << 16)) != 0, "The commissioned Security doctrine did not unlock Under your colors.");

        game.Exploration.Relics.Add(RelicKind.AegisMatrix);
        Check.That((progress.Earned & (1UL << 6)) == 0, "Simply holding a relic earned Material memory.");
        Check.Give(game, new ActivateRelicTriumph(RelicKind.AegisMatrix));
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That((progress.Earned & (1UL << 6)) != 0, "An actual Relic Triumph did not qualify Material memory.");

        progress.Repairs = 1;
        progress.LargestHull = (int)Hull.Escort;
        game.Flagship.Docked = false;
        var hostile = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Cinder, Hull = Hull.Escort, Name = "Harrier",
            Sector = home.Id, Next = home.Id, HitPoints = 170, Fit = Catalog.DefaultFit(Hull.Escort),
            Order = new(Duty.Standby, home.Id, home.Id)
        };
        game.State.Diplomacy.Single(t => t.A == Banner.Freehold && t.B == Banner.Cinder).Status = Relation.War;
        game.State.Ships.Add(hostile);
        Check.Give(game, new SetShipDoctrine(game.Flagship.Id, TargetingDoctrine.Balanced, FleetRole.EwarWebber, DroneMode.None));
        Check.Tick(game, Campaign.TicksPerSecond);
        Check.That(hostile.EwarSlowRemaining > 0 && (progress.Earned & (1UL << 17)) != 0,
            "Using an actual specialist role in contact did not qualify Escort season.");
    }

    private static void OpeningExchanges()
    {
        var game = Campaign.Legacy();
        var home = game.At(Catalog.Home);
        foreach (var sector in game.State.Sectors)
            if (sector.Port is { } other) other.Funds = 0;
        game.Flagship.Cargo = new Load(Ore: Campaign.FirstSaleTons);
        var destination = Catalog.Neighbors(Catalog.Home)[0];
        game.At(destination).Port = new Port { Owner = Banner.Freehold, Facilities = Facilities.Exchange, Funds = 500 };
        Check.That(game.FindOpeningSaleLead() is { } buyer && buyer.Buyer == destination && buyer.NextHop == destination &&
            buyer.Units > 0 && buyer.Value <= 500, "Opening navigation named an unfunded or unreachable buyer.");
        game.State.Progress.Sold = Campaign.FirstSaleTons;
        Check.That(game.FindOpeningSaleLead() is null, "The first-sale prompt remained active after settlement.");
    }

    private static void YardWorkReadout()
    {
        var game = Campaign.Legacy();
        Check.Park(game, Catalog.Home);
        var sector = game.Local;
        var port = sector.Port!;
        game.Of(Banner.Freehold).Credits = 6000;
        var recipe = game.QuoteHullInputs(Hull.Hauler);
        port.Stock = new(Cells: recipe.Cells + 24);
        Check.Give(game, new QueueHull(Hull.Hauler, sector.Id));
        var shortage = game.GetYardWorkStatus(sector.Id);
        Check.That(shortage.Assessment.Condition == YardCondition.MissingInputs && !shortage.ToolsRunning &&
            shortage.ShortMaterial == Material.Alloy && shortage.ShortUnits == recipe.Alloy && shortage.WorkFraction == 0,
            "The unstarted gantry did not expose the missing physical yard input.");
        game.Flagship.Cargo = new(Alloy: recipe.Alloy);
        Check.Give(game, new Store(Material.Alloy, -recipe.Alloy));
        Check.Tick(game, 2 * Campaign.TicksPerSecond);
        var running = game.GetYardWorkStatus(sector.Id);
        Check.That(running.ToolsRunning && running.WorkFraction > 0 && running.ShortUnits == 0,
            "Funding the quoted parts did not start the frame.");
        sector.HostileSeconds = 18;
        Check.Tick(game, Campaign.TicksPerSecond);
        var halted = game.GetYardWorkStatus(sector.Id);
        Check.That(halted.Assessment.Condition == YardCondition.HaltedBySiege &&
            !halted.ToolsRunning && halted.WorkFraction == running.WorkFraction &&
            Campaign.Deserialize(game.Serialize()).GetYardWorkStatus(sector.Id) == halted,
            "Siege did not freeze the frame and its worker status through checkpoint restore.");
        sector.HostileSeconds = 0;
        port.Level = 2;
        port.Processing.UpkeepSeconds = 119;
        Check.Tick(game, Campaign.TicksPerSecond);
        var slow = game.GetYardWorkStatus(sector.Id);
        Check.That(slow.UpkeepLimited && slow.ToolsRunning && slow.UpkeepMissing is { Alloy: 1, Silica: 1 },
            "An unpaid physical upkeep cycle did not expose its shortages and slow the live job.");
        port.Stock += new Load(Alloy: 1, Silica: 1);
        port.Processing.UpkeepSeconds = 119;
        Check.Tick(game, Campaign.TicksPerSecond);
        var restored = game.GetYardWorkStatus(sector.Id);
        Check.That(!restored.UpkeepLimited && restored.ToolsRunning && restored.Assessment.WorkPerSecond > slow.Assessment.WorkPerSecond &&
            restored.WorkFraction > slow.WorkFraction, "Supplied upkeep did not restore the gantry's pace.");
    }

    internal static Campaign Corridor(int claims, bool crises = true)
    {
        var game = Campaign.NewConfigured(new CampaignConfig { CrisisEnabled = crises });
        var connected = new List<SectorId> { Catalog.Home };
        for (var scan = 0; connected.Count < claims; scan++)
            foreach (var neighbor in game.Network.Neighbors(connected[scan]))
            {
                if (connected.Contains(neighbor)) continue;
                connected.Add(neighbor);
                if (connected.Count == claims) break;
            }
        game.State.Ships.RemoveAll(s => s.Banner != Banner.Freehold);
        foreach (var sector in game.State.Sectors.Where(s => connected.Contains(s.Id)))
        {
            sector.Port = new Port
            {
                Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay,
                Stock = new(Cells: 20), SupplySeconds = 20, Integrity = 200
            };
            sector.Controller = Banner.Freehold;
            sector.ControlSeconds = Campaign.MaximumClaimStrength;
            sector.HostileSeconds = 0;
        }

        var count = game.State.Ships.Count(s => s.Crew >= s.RequiredCrew);
        for (; count < 5; count++)
        {
            var spec = Catalog.Ship(Hull.Hauler);
            game.State.Ships.Add(new Ship
            {
                Id = new(game.State.NextShip++), Hull = Hull.Hauler, Banner = Banner.Freehold, Crew = spec.Crew,
                Name = $"Carrier {count}", Fit = Catalog.DefaultFit(Hull.Hauler), HitPoints = spec.HullPoints,
                Sector = Catalog.Home, Next = Catalog.Home, Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
            });
        }
        return game;
    }
}
