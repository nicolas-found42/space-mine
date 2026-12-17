using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

// Helm-capture probe steps for the fleet and wing order work. Runs after the
// fleet autonomy probe and ends the helm capture run.
internal sealed partial class FarClaimGame
{
    private ShipId probeWingTarget;
    private ShipId probeHunter;
    private PostingOffer probeChosenOffer;

    private void PrepareMiningPickProbe()
    {
        campaign = Campaign.New();
        var miner = new Ship
        {
            Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = "Probe miner",
            Hull = Hull.Miner, Fit = Catalog.DefaultFit(Hull.Miner), Sector = Catalog.Home, Next = Catalog.Home,
            Order = new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ore)
        };
        miner.HitPoints = miner.MaximumHull;
        miner.Crew = miner.RequiredCrew;
        campaign.State.Ships.Add(miner);
        probeHunter = miner.Id;
        Navigate(Deck.Fleet);
        fleetAux = FleetAux.None;
        fleetFilter = FleetFilter.All;
        showCrewPostings = false;
        SelectShip(miner);
        toastSeconds = 0;
    }

    private void PrepareRouteRecordProbe()
    {
        campaign = Campaign.New();
        campaign.State.RouteRecords =
        [
            new() { Source = new(1), Destination = new(3), Deliveries = 3, Tons = 72, Margin = -45 },
            new() { Source = Catalog.Home, Destination = new(1), Deliveries = 9, Tons = 216, Margin = 1840, Losses = 3, LostTons = 72 },
            new() { Source = new(2), Destination = new(5), Deliveries = 4, Tons = 96, Margin = 300 }
        ];
        routeRecordOpen = false;
        atlasDeskOpen = false;
        Navigate(Deck.Atlas);
        SelectChartSector(new(1));
        ChooseAtlasLayer(ChartLayer.Routes);
        toastSeconds = 0;
    }

    private void PrepareRefineProbe()
    {
        campaign = Campaign.New();
        campaign.At(new(1)).Port = new()
        {
            Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Refinery, Funds = 1500, SupplySeconds = 18
        };
        var hauler = new Ship
        {
            Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = "Probe smelter run",
            Hull = Hull.Hauler, Fit = Catalog.DefaultFit(Hull.Hauler), Sector = Catalog.Home, Next = Catalog.Home,
            Order = new(Duty.Haul, Catalog.Home, new(1), Material.Ore)
        };
        hauler.HitPoints = hauler.MaximumHull;
        hauler.Crew = hauler.RequiredCrew;
        campaign.State.Ships.Add(hauler);
        probeHunter = hauler.Id;
        Navigate(Deck.Fleet);
        fleetAux = FleetAux.None;
        fleetFilter = FleetFilter.All;
        showCrewPostings = false;
        SelectShip(hauler);
        toastSeconds = 0;
    }

    private void PrepareFlagshipTowProbe()
    {
        campaign = Campaign.New();
        var flagship = campaign.Flagship;
        flagship.Sector = flagship.Next = new(1);
        flagship.Docked = false;
        Navigate(Deck.Fleet);
        fleetAux = FleetAux.Tactics;
        fleetFilter = FleetFilter.All;
        SelectShip(flagship);
        showCrewPostings = false;
        toastSeconds = 0;
    }

    private void PrepareFlagshipWreck()
    {
        if (!Apply(new SetRelation(Banner.Cinder, Relation.War)).Ok)
            throw new InvalidOperationException("The tow probe could not establish hostile fire.");
        var ship = campaign.Flagship;
        var enemy = campaign.State.Ships.First(item => item.Banner == Banner.Cinder);
        campaign.Of(Banner.Freehold).Credits = 3000;
        ship.Position = new(350, 0);
        ship.Velocity = default;
        ship.Cargo = new(Alloy: 9, Cells: 5);
        ship.HitPoints = 4;
        ship.Shield = 0;
        campaign.State.Shots.Add(new() { Owner = enemy.Id, Banner = enemy.Banner, Position = ship.Position - new System.Numerics.Vector2(53, 0),
            Damage = 30, TicksLeft = 30, Velocity = new(5500, 0) });
        laneLocked = true;
        Navigate(Deck.Cockpit);
        flightClock.Reset();
    }

    private void PrepareSquadronCloneProbe()
    {
        campaign = Campaign.New();
        campaign.Of(Banner.Freehold).Credits = 6000;
        campaign.Local.Port!.Stock = new(Alloy: 60, Cells: 40);
        var ship = new Ship
        {
            Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = "Probe picket",
            Hull = Hull.Escort, Fit = Catalog.DefaultFit(Hull.Escort), Sector = Catalog.Home, Next = Catalog.Home,
            Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
        };
        ship.HitPoints = ship.MaximumHull;
        ship.Crew = ship.RequiredCrew;
        campaign.State.Ships.Add(ship);
        if (!campaign.Execute(new CreateSquadron("Probe Guard", Catalog.Home, ship.Order, Hull.Escort, 2)).Ok)
            throw new InvalidOperationException("The clone probe could not create its squadron.");
        Navigate(Deck.Fleet);
        fleetFilter = FleetFilter.All;
        SelectShip(ship);
        fleetAux = FleetAux.Squadrons;
        showCrewPostings = false;
        toastSeconds = 0;
    }

    private void PrepareEscortPostingProbe()
    {
        campaign = Campaign.New();
        campaign.State.Progress.Delivered = 18;
        var depot = new SectorId(1);
        campaign.At(depot).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Funds = 1500, SupplySeconds = 18 };
        Ship Add(Hull hull, Order order)
        {
            var ship = new Ship
            {
                Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = $"Probe {hull}",
                Hull = hull, Fit = Catalog.DefaultFit(hull), Sector = Catalog.Home, Next = Catalog.Home, Order = order
            };
            ship.HitPoints = ship.MaximumHull;
            ship.Shield = ship.MaximumShield;
            ship.Crew = ship.RequiredCrew;
            campaign.State.Ships.Add(ship);
            return ship;
        }
        Add(Hull.Hauler, new(Duty.Haul, Catalog.Home, depot, Material.Cells)).Deliveries = 1;
        var farDepot = new SectorId(2);
        campaign.At(farDepot).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Funds = 1500, SupplySeconds = 18 };
        Add(Hull.Hauler, new(Duty.Haul, Catalog.Home, farDepot, Material.Cells)).Cargo = new(Cells: 6);
        var escort = Add(Hull.Escort, new(Duty.Patrol, Catalog.Home, Catalog.Home));
        probeHunter = escort.Id;
        Navigate(Deck.Fleet);
        fleetAux = FleetAux.None;
        fleetFilter = FleetFilter.All;
        SelectShip(escort);
        showCrewPostings = true;
        toastSeconds = 0;
    }

    private void PrepareRaiderHuntProbe()
    {
        campaign = Campaign.New();
        var hunter = new Ship
        {
            Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = "Probe hunter",
            Hull = Hull.Escort, Fit = Catalog.DefaultFit(Hull.Escort), Sector = Catalog.Home, Next = Catalog.Home,
            Order = new(Duty.Patrol, Catalog.Home, Catalog.Home)
        };
        hunter.HitPoints = hunter.MaximumHull;
        hunter.Shield = hunter.MaximumShield;
        hunter.Crew = hunter.RequiredCrew;
        campaign.State.Ships.Add(hunter);
        probeHunter = hunter.Id;
        var lair = Catalog.Neighbors(Catalog.Home)[0];
        campaign.State.NextRaiderSpawnTick = 100_000;
        campaign.State.RaiderFleets =
        [
            new() { Id = ++campaign.State.NextRaiderFleetId, Sector = lair, Next = lair, Hull = 52, MaximumHull = 52,
                Target = lair, NextMoveTick = 100_000 }
        ];
        Navigate(Deck.Fleet);
        fleetAux = FleetAux.Tactics;
        fleetFilter = FleetFilter.All;
        SelectShip(hunter);
        toastSeconds = 0;
    }

    private void FleetOrdersProbe(int frame, Action<string> click)
    {
        switch (frame)
        {
            case 73:
                PrepareWingOrderProbe();
                break;
            case 74:
                ProbeWingQuickOrders();
                captureNext = "160-wing-order-hud";
                break;
            case 75:
                if (!WingOrderBadgeShown || !WingOrderLabel().StartsWith("WING ATTACK", StringComparison.Ordinal))
                    throw new InvalidOperationException("The wing order badge was not shown on the flight HUD.");
                PrepareRaiderHuntProbe();
                break;
            case 76:
                click($"HUNT · {Campaign.RaiderFleetLabel(campaign.RaiderFleets[0]).ToUpperInvariant()}");
                break;
            case 77:
                if (campaign.Find(probeHunter)?.Hunt?.Fleet != campaign.RaiderFleets[0].Id)
                    throw new InvalidOperationException("The Fleet tactics HUNT control did not send the ship after the flotilla.");
                captureNext = "161-raider-hunt-fleet";
                break;
            case 78:
                if (!hotspots.Any(item => item.Label == "SQUADRON HUNT" && !item.Enabled &&
                    item.DisabledReason == "SHIP IS NOT IN A SQUADRON"))
                    throw new InvalidOperationException("The squadron hunt control did not explain why it was unavailable.");
                Console.WriteLine("Raider hunt passed: the Fleet tactics panel sent the selected escort after the named flotilla.");
                PrepareEscortPostingProbe();
                captureNext = "162-escort-posting-offer";
                break;
            case 79:
                if (!hotspots.Any(item => item.Label == "ACCEPT OFFER 1" && item.Enabled))
                    throw new InvalidOperationException("The postings panel did not offer a choice of two postings.");
                probeChosenOffer = campaign.PostingChoices(probeHunter)[1];
                click("ACCEPT OFFER 2");
                break;
            case 80:
                if (campaign.Find(probeHunter) is not { Posting.Offer.Duty: PostingDuty.Escort, Order.Duty: Duty.Escort } posted ||
                    posted.Posting.Offer != probeChosenOffer)
                    throw new InvalidOperationException("The second posting card did not post the escort on that offer.");
                captureNext = "163-escort-posting-active";
                break;
            case 81:
                Console.WriteLine("Escort posting passed: the second of two posting cards put the armed crew on its named-ward escort term.");
                PrepareSquadronCloneProbe();
                break;
            case 82:
                click("CLONE");
                break;
            case 83:
                if (campaign.State.Squadrons is not [var original, var copy] || copy.Name != $"{original.Name} II" ||
                    campaign.SquadronQueuedCount(copy.Id) == 0)
                    throw new InvalidOperationException("The squadron CLONE control did not copy the squadron and queue a hull.");
                captureNext = "164-squadron-clone";
                break;
            case 84:
                Console.WriteLine("Squadron clone passed: CLONE copied the squadron and queued its first hull.");
                PrepareFlagshipTowProbe();
                break;
            case 85:
                click("FLAGSHIP TOW: OFF");
                break;
            case 86:
                if (!campaign.State.FlagshipTow || !hotspots.Any(item => item.Label == "FLAGSHIP TOW: ON" && item.Enabled) ||
                    campaign.QuoteFlagshipTow() is not { Hops: > 0 })
                    throw new InvalidOperationException("The flagship tow toggle did not enable a quoted tow.");
                captureNext = "165-flagship-tow";
                break;
            case 87:
                PrepareFlagshipWreck();
                break;
            case 88:
                RunTicks(Campaign.StepTime * 20, default);
                break;
            case 89:
                if (campaign.Flagship is not { Docked: true, Name: "Tin Finch" } towed || towed.Sector != Catalog.Home ||
                    towed.Cargo != new Load(Alloy: 9, Cells: 5) || campaign.State.Progress.LastRecovery is not null ||
                    deck != Deck.Fleet || selectedShip != towed.Id || laneLocked ||
                    !hotspots.Any(item => item.Label.StartsWith("REPAIR", StringComparison.Ordinal) && item.Enabled))
                    throw new InvalidOperationException("The wrecked flagship was not towed to the yard with its cargo and a repair offer.");
                captureNext = "166-flagship-towed";
                break;
            case 90:
                Console.WriteLine("Flagship tow passed: the toggle enabled a quoted tow; a wreck docked the flagship at the yard with its cargo and a repair offer.");
                PrepareMiningPickProbe();
                break;
            case 91:
                click("CUT / HIGH GRADE");
                break;
            case 92:
                if (!hotspots.Any(item => item.Label == "CUT / BULK" && item.Enabled))
                    throw new InvalidOperationException("The mining pick toggle did not switch the draft to bulk.");
                click("TRANSMIT ORDER");
                break;
            case 93:
                if (campaign.Find(probeHunter) is not { Order: { Duty: Duty.Mine, Pick: MiningPick.Bulk } })
                    throw new InvalidOperationException("TRANSMIT ORDER did not carry the bulk mining pick.");
                captureNext = "167-miner-bulk-pick";
                break;
            case 94:
                Console.WriteLine("Mining pick passed: the miner's order draft switched to bulk cuts and transmitted it.");
                PrepareRefineProbe();
                campaign.At(new(1)).Port!.Facilities = Facilities.Depot;
                break;
            case 95:
                if (!hotspots.Any(item => item.Label == "REFINE / ONE WAY" && !item.Enabled))
                    throw new InvalidOperationException("The refine toggle was offered for a destination with no refinery.");
                campaign.At(new(1)).Port!.Facilities = Facilities.Depot | Facilities.Refinery;
                break;
            case 96:
                click("REFINE / ONE WAY");
                break;
            case 97:
                if (!hotspots.Any(item => item.Label == "REFINE / RETURN PRODUCT" && item.Enabled) ||
                    !hotspots.Any(item => item.Label == "STOCK TARGET" && item.Enabled))
                    throw new InvalidOperationException("The refine toggle did not switch the haul draft to refine and return.");
                click("TRANSMIT ORDER");
                break;
            case 98:
                if (campaign.Find(probeHunter) is not { Order: { Duty: Duty.Haul, Refine: true, StockTarget: 0, SettleAtExchange: false } })
                    throw new InvalidOperationException("TRANSMIT ORDER did not carry the refine-and-return haul.");
                captureNext = "168-refine-return";
                break;
            case 99:
                Console.WriteLine("Refine return passed: the toggle stayed off without a refinery, then transmitted a refine-and-return haul.");
                PrepareRouteRecordProbe();
                break;
            case 100:
                if (routeRecordOpen || !hotspots.Any(item => item.Label == "ROUTE RECORD" && item.Enabled && item.Rect.Bottom <= 751) ||
                    !hotspots.Any(item => item.Label == "PLOT FLEET ORDER" && item.Enabled))
                    throw new InvalidOperationException("The Routes inspector did not offer the route record beside the fleet order.");
                click("ROUTE RECORD");
                break;
            case 101:
                if (!routeRecordOpen || campaign.RouteRecordsAt(new(1)) is not [{ Deliveries: 9, LossPercent: 25 }, { Deliveries: 3, Losses: 0 }])
                    throw new InvalidOperationException("ROUTE RECORD did not open the sector's routes, busiest first.");
                captureNext = "169-route-record";
                break;
            case 102:
                click("ROUTE RECORD");
                break;
            case 103:
                if (routeRecordOpen || layer != ChartLayer.Routes)
                    throw new InvalidOperationException("ROUTE RECORD did not return to the traffic view.");
                Console.WriteLine("Route record passed: the Routes inspector listed runs, loss rate and margin per route, then returned to traffic.");
                Console.WriteLine("Fleet order probes passed.");
                break;
            case >= 104:
                EconomyEndgameProbe(frame - 104, click);
                break;
        }
    }

    private void PrepareWingOrderProbe()
    {
        campaign = Campaign.New();
        campaign.Local.Rocks.Clear();
        var pilot = campaign.Flagship;
        pilot.Docked = false;
        pilot.Position = new(750, 0);
        pilot.Velocity = default;
        pilot.Heading = 0;
        for (var i = 0; i < 2; i++)
        {
            var escort = new Ship
            {
                Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = $"Probe wing {i + 1}",
                Hull = Hull.Escort, Fit = Catalog.DefaultFit(Hull.Escort), Sector = pilot.Sector, Next = pilot.Sector,
                Position = new(680, i == 0 ? 90 : -90), Order = new(Duty.Escort, pilot.Sector, pilot.Sector, Ward: pilot.Id)
            };
            escort.HitPoints = escort.MaximumHull;
            escort.Shield = escort.MaximumShield;
            escort.Crew = escort.RequiredCrew;
            escort.Fuel = 12;
            campaign.State.Ships.Add(escort);
        }
        var raider = new Ship
        {
            Id = new(campaign.State.NextShip++), Banner = Banner.Meridian, Name = "Probe raider",
            Hull = Hull.Escort, Fit = Catalog.DefaultFit(Hull.Escort), Sector = pilot.Sector, Next = pilot.Sector,
            Position = new(-900, 900), Crew = 3, Order = new(Duty.Patrol, pilot.Sector, pilot.Sector)
        };
        raider.HitPoints = raider.MaximumHull;
        raider.Shield = raider.MaximumShield;
        campaign.State.Ships.Add(raider);
        probeWingTarget = raider.Id;
        if (!campaign.Execute(new SetRelation(Banner.Meridian, Relation.War)).Ok)
            throw new InvalidOperationException("The wing probe could not declare war on its raider.");
        selectedShip = pilot.Id;
        selectedSector = pilot.Sector;
        selectedOverviewContact = null;
        reference = Reference.None;
        showHelm = false;
        toastSeconds = 0;
        Navigate(Deck.Cockpit);
        camera = X(pilot.Position);
        zoom = desiredZoom = 0.9f;
    }

    private void ProbeWingQuickOrders()
    {
        var wheel = lastMouse.ScrollWheelValue;
        var pointer = ProbePointer(700, 300, wheel);
        navCooldown = 0;
        void Frame(params Keys[] keys) => ReadInput(Campaign.StepTime, new KeyboardState(keys), pointer, true);
        void Pad(Buttons buttons) =>
            ReadInput(Campaign.StepTime, default, pointer, true, new GamePadState(default, default, 0, 0, buttons));
        void Expect(WingOrder order, string action)
        {
            if (campaign.ActiveWingOrder != order)
                throw new InvalidOperationException($"{action} left the wing on {campaign.ActiveWingOrder}, expected {order}.");
        }

        Frame();
        Frame(Keys.LeftControl);
        Frame(Keys.LeftControl, Keys.D3);
        Expect(WingOrder.Regroup, "Ctrl+3");
        if (reference != Reference.None)
            throw new InvalidOperationException("Ctrl+3 also changed the helm reference.");
        Frame(Keys.LeftControl);
        Frame(Keys.LeftControl, Keys.D4);
        Expect(WingOrder.Hold, "Ctrl+4");
        Frame(Keys.LeftControl);
        Frame(Keys.LeftControl, Keys.D2);
        Expect(WingOrder.Cover, "Ctrl+2");
        Frame();
        Frame(Keys.D3);
        if (campaign.ActiveWingOrder != WingOrder.Cover || reference != Reference.Seam && reference != Reference.None)
            throw new InvalidOperationException("A plain digit issued a wing order instead of a helm reference.");
        reference = Reference.None;
        showHelm = false;

        // Controller: hold the brake shoulder and press the D-pad.
        var mode = cutMode;
        var gateLocked = laneLocked;
        Pad(0);
        Pad(Buttons.LeftShoulder);
        Pad(Buttons.LeftShoulder | Buttons.DPadDown);
        Expect(WingOrder.Regroup, "LB+D-pad down");
        Pad(Buttons.LeftShoulder);
        Pad(Buttons.LeftShoulder | Buttons.DPadRight);
        Expect(WingOrder.Hold, "LB+D-pad right");
        if (cutMode != mode || laneLocked != gateLocked)
            throw new InvalidOperationException("A controller wing order also ran the plain D-pad action.");
        Pad(Buttons.LeftShoulder);
        Pad(Buttons.LeftShoulder | Buttons.DPadLeft);
        Expect(WingOrder.Cover, "LB+D-pad left");
        Pad(0);

        // Attack uses the selected overview contact when it is hostile.
        SelectOverviewContact(new(OverviewContactKind.Vessel, probeWingTarget.Value), revealRow: false);
        Frame();
        Frame(Keys.LeftControl);
        Frame(Keys.LeftControl, Keys.D1);
        Expect(WingOrder.Attack, "Ctrl+1");
        if (campaign.WingAttackTarget?.Id != probeWingTarget)
            throw new InvalidOperationException("Ctrl+1 did not send the wing at the selected hostile contact.");
        Frame();
        showHelm = false;
        reference = Reference.None;
        Console.WriteLine("Wing quick orders passed: Ctrl+1-4 and LB+D-pad set Attack, Cover, Regroup and Hold; Attack took the selected contact.");
    }
}
