using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

// Interface readout checks. Each step reads the strings and hotspots the previous frame drew,
// so a step that changes state is followed by a step that inspects it.
internal sealed partial class FarClaimGame
{
    // Counts closed outlines: every vertex must join exactly two segments, then outlines are the
    // connected components of that vertex graph.
    private static int TerritoryOutlines((Banner Banner, Vector2 A, Vector2 B)[] segments)
    {
        var links = new Dictionary<Vector2, List<Vector2>>();
        foreach (var (_, a, b) in segments)
        {
            (links.TryGetValue(a, out var fromA) ? fromA : links[a] = []).Add(b);
            (links.TryGetValue(b, out var fromB) ? fromB : links[b] = []).Add(a);
        }
        if (links.Values.Any(list => list.Count != 2)) return -1;
        var seen = new HashSet<Vector2>();
        var outlines = 0;
        foreach (var start in links.Keys)
        {
            if (!seen.Add(start)) continue;
            outlines++;
            var stack = new Stack<Vector2>([start]);
            while (stack.Count > 0)
                foreach (var next in links[stack.Pop()])
                    if (seen.Add(next)) stack.Push(next);
        }
        return outlines;
    }

    private void ReadoutProbe(int frame, Action<string> click)
    {
        if (frame == 0) draw.DrawnStrings = [];
        switch (frame)
        {
            case 0:
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                campaign.Flagship.Cargo = new(Ore: 8);
                campaign.Local.Port!.MarketStock = new(Ore: 20);
                selectedSector = Catalog.Home;
                commodity = Material.Ore;
                marketQuantity = 5;
                maxMarketLot = false;
                freightBoard = false;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
                break;
            case 2:
            {
                var buy = campaign.TradeQuote(Catalog.Home, Material.Ore, 5);
                var sale = campaign.TradeQuote(Catalog.Home, Material.Ore, -5);
                var buyBox = hotspots.Single(h => h.Label == "BUY").Rect;
                var sellBox = hotspots.Single(h => h.Label == "SELL").Rect;
                var wholeHold = hotspots.Single(h => h.Label == "SELL HOLD").Rect;
                if (buyBox.Right > sellBox.Left || sellBox.Right >= wholeHold.Left || buyBox.Y != sellBox.Y)
                    throw new InvalidOperationException("The lot controls must align with their quotes and stay separate from Sell Hold.");
                Expect($"→ {campaign.Credits - buy:N0} CR", "The purchase preview did not show the balance after buying.");
                Expect($"→ {campaign.Credits + sale:N0} CR", "The sale preview did not show the balance after selling.");
                Console.WriteLine($"Exchange previews show the balance after the trade: {campaign.Credits:N0} CR → " +
                    $"{campaign.Credits - buy:N0} after buying and {campaign.Credits + sale:N0} after selling.");
                captureNext = "160-exchange-balance-preview";
                break;
            }
            case 3:
                if (hotspots.Any(h => h.Label is "LIMIT ORDERS" or "LEDGER"))
                    throw new InvalidOperationException("Closed order tools registered a hidden action.");
                click("ORDER TOOLS");
                captureNext = "160a-order-tools";
                // A locked purchase keeps its blocker and draws no balance for a trade that cannot happen.
                campaign.Of(Banner.Freehold).Credits = 0;
                break;
            case 5:
                if (Shown($"→ {-campaign.TradeQuote(Catalog.Home, Material.Ore, 5):N0} CR"))
                    throw new InvalidOperationException("A locked purchase still promised a negative balance.");
                Expect("BUY · BUYING FUNDS 0 CR", "The locked purchase lost its funding blocker.");
                click("LIMIT ORDERS");
                break;
            case 6:
                Expect("ACTIVE LIMIT ORDERS", "The limit book did not open.");
                if (hotspots.Any(h => h.Label is "SELL HOLD" or "STORE" or "WITHDRAW"))
                    throw new InvalidOperationException("Hidden cargo controls were active in limit orders.");
                click("BALANCES");
                break;
            case 7:
                click("LEDGER");
                break;
            case 8:
                click("BALANCES");
                break;
            case 9:
                Expect("YOUR SHIP", "The ledger did not return to the cargo comparison.");
                if (!hotspots.Any(h => h.Label == "SELL HOLD" && h.Enabled && h.PrimaryFocus))
                    throw new InvalidOperationException("Closing the ledger failed to restore the cargo controls.");
                if (campaign.Credits != 0 || campaign.Flagship.Cargo.Ore != 8 || commodity != Material.Ore ||
                    marketQuantity != 5 || campaign.Local.Port!.MarketStock.Ore != 20)
                    throw new InvalidOperationException("Inspecting orders and balances changed the trade.");
                click("LEDGER");
                break;
            case 10:
            {
                if (!exchangeLedgerOpen) throw new InvalidOperationException("Ledger failed to reopen.");
                Navigate(Deck.Cockpit);
                if (exchangeLedgerOpen || limitOrdersOpen || orderToolsOpen)
                    throw new InvalidOperationException("Leaving Station kept the cargo actions covered.");
                Console.WriteLine("Spot trades match their previews. Order panels hide cargo actions and restore Sell Hold focus on return.");
                campaign = Campaign.Legacy();
                toastSeconds = 0;
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                flightClock.Reset();
                laneLocked = false;
                constructionAnchor = null;
                var ship = campaign.Flagship;
                ship.Position = new(600, 0);
                ship.Heading = 0;
                camera = X(ship.Position);
                zoom = desiredZoom = 1;
                campaign.Local.Rocks.Clear();
                campaign.Local.Rocks.Add(new Rock
                {
                    Id = new(1), Position = new(1100, 0), Units = 44, Radius = 38, Grade = 3, Scanned = true
                });
                break;
            }
            case 12:
                if (AssessMiningJob(campaign.Flagship, campaign.Local) is not (MiningJob.WaitingForRange, > 0 and var gap))
                    throw new InvalidOperationException("A distant scanned rock did not read as waiting for range.");
                Expect($"RANGE {gap} U", "The mining strip did not show the gap to cutter range.");
                captureNext = "161-mining-wait-range";
                break;
            case 13:
                campaign.Local.Rocks[0].Position = new(750, 0);
                break;
            case 15:
                if (AssessMiningJob(campaign.Flagship, campaign.Local)?.Job != MiningJob.Ready || Shown("RANGE "))
                    throw new InvalidOperationException("A rock in cutter reach did not read as ready to mine.");
                Expect("READY TO MINE", "The mining strip lost its ready label.");
                navCooldown = 0;
                cutMode = 0;
                SetPlanningPause(false);
                for (var i = 0; i < 10; i++)
                    ReadInput(1d / Campaign.TicksPerSecond, new KeyboardState(Keys.R), default, true);
                break;
            case 17:
                if (AssessMiningJob(campaign.Flagship, campaign.Local)?.Job != MiningJob.Extracting)
                    throw new InvalidOperationException("A held cutter on a rock did not read as extracting.");
                captureNext = "162-mining-extracting";
                break;
            case 18:
                Expect("EXTRACTING", "The active cutter lost its work readout.");
                // Releasing the cutter drops back to ready. A full hold overrides ordinary extraction.
                navCooldown = 0;
                ReadInput(1d / Campaign.TicksPerSecond, default, default, true);
                if (AssessMiningJob(campaign.Flagship, campaign.Local)?.Job != MiningJob.Ready)
                    throw new InvalidOperationException("A released cutter still read as extracting.");
                campaign.Flagship.Cargo = new(Ore: campaign.Flagship.Capacity);
                break;
            case 20:
                if (AssessMiningJob(campaign.Flagship, campaign.Local)?.Job != MiningJob.HoldFull)
                    throw new InvalidOperationException("A full hold did not read as hold full.");
                Expect("HOLD FULL", "The mining strip lost its hold-full label.");
                captureNext = "163-mining-hold-full";
                break;
            case 21:
                campaign.Flagship.Docked = true;
                if (AssessMiningJob(campaign.Flagship, campaign.Local) is not null)
                    throw new InvalidOperationException("A docked ship still showed the mining strip.");
                Console.WriteLine("Mining strip read wait for range, ready, extracting and hold full; docked hides it.");
                break;
            case 22:
            {
                var ship = campaign.Flagship;
                ship.Docked = false;
                ship.Cargo = default;
                cutterHeld = true;
                ship.Heat = 93.99f;
                if (Campaign.CutterStatus(ship) != CutterState.Available ||
                    AssessMiningJob(ship, campaign.Local)?.Job != MiningJob.Ready)
                    throw new InvalidOperationException("Eligibility alone was mistaken for observed output.");
                ship.Heat = 94;
                captureNext = "163a-cutter-cooling";
                break;
            }
            case 23:
            case 24:
                Expect("CUTTER COOLING", "A blocked beam lost the heat lock.");
                Expect("Cool below 94%", "A blocked beam lost its recovery action.");
                if (Shown("READY TO MINE") || Shown("EXTRACTING") || Shown($"Hold {CutKey}"))
                    throw new InvalidOperationException("A blocked beam still prompted a cut.");
                campaign.Flagship.Heat = 97;
                cutterHeld = false;
                break;
            case 25:
            {
                var ship = campaign.Flagship;
                var rock = campaign.Local.Rocks[0];
                var stress = rock.Fracture;
                RunTicks(Campaign.StepTime, new(0, 0, false, false, true, false));
                if (rock.Fracture != stress || Campaign.CutterStatus(ship) != CutterState.Cooling)
                    throw new InvalidOperationException("A hot cutter still worked the rock.");
                for (var i = 0; i < 600 && ship.Heat >= 94; i++) RunTicks(Campaign.StepTime, default);
                if (AssessMiningJob(ship, campaign.Local)?.Job != MiningJob.Ready)
                    throw new InvalidOperationException("A cooled beam did not recover.");
                ship.Heat = 90;
                var fit = ship.Fit;
                ship.Fit = fit with { Tune = fit.Tune with { Shed = HeatGuard.Cutters } };
                if (AssessMiningJob(ship, campaign.Local)?.Job != MiningJob.Suspended)
                    throw new InvalidOperationException("The power guard failed to lock the cutter.");
                ship.Fit = fit;
                ship.ModuleWear = new float[8];
                ship.ModuleWear[(int)Slot.Beam] = 100;
                if (AssessMiningJob(ship, campaign.Local)?.Job != MiningJob.BurnedOut)
                    throw new InvalidOperationException("A burned out cutter looked usable.");
                ship.ModuleWear = null;
                cutMode = 3;
                if (AssessMiningJob(ship, campaign.Local)?.Job != MiningJob.Pulse)
                    throw new InvalidOperationException("Pulse was presented as bulk extraction.");
                cutMode = 4;
                if (AssessMiningJob(ship, campaign.Local) != null)
                    throw new InvalidOperationException("Skim displayed a rock-cutting prompt.");
                cutMode = 0;
                ship.Brownout = 1 << (int)Slot.Beam;
                if (AssessMiningJob(ship, campaign.Local)?.Job != MiningJob.Unpowered)
                    throw new InvalidOperationException("A shed beam still promised output.");
                ship.Brownout = 0;
                var obstacle = AddProbeShip(Hull.Miner);
                obstacle.Position = ship.Position + Campaign.Unit(ship.Heading) * 70;
                if (AssessMiningJob(ship, campaign.Local) is not (MiningJob.WaitingForRange, 0))
                    throw new InvalidOperationException("A ship between the bow and the seam failed to block the sight.");
                obstacle.Position += new System.Numerics.Vector2(0, 500);
                ship.Cargo = new(Ore: ship.Capacity);
                ship.Heat = 0;
                RunTicks(Campaign.StepTime, new(0, 0, false, false, false, false, Pulse: true));
                if (campaign.State.PulseTarget != rock.Id || campaign.State.PulseEnergy <= 0)
                    throw new InvalidOperationException("The full-hold pulse fixture did not energize the core.");
                campaign.State.PulseEnergy = 95;
                captureNext = "163b-full-hold-pulse";
                Console.WriteLine("Cutter lock matched simulation, release, cooldown, heat guard, burnout, pulse, skim, brownout and obstruction.");
                break;
            }
            case 27:
                Expect("Release ", "A full hold hid the pulse release warning.");
                Expect("100% VENTS", "A full hold hid the pulse energy band.");
                // The sound caption also says the hold is full, so only the strip's own label counts.
                if (Shown("Cutting paused") || draw.DrawnStrings?.Contains("HOLD FULL") == true)
                    throw new InvalidOperationException("The cockpit reported a stopped cutter during an active pulse.");
                break;
            case 30:
            {
                campaign = Campaign.Legacy();
                var destination = campaign.Network.Neighbors(Catalog.Home)[0];
                campaign.At(Catalog.Home).Port!.Stock = new Load(Ore: 42);
                campaign.At(destination).Port = new Port
                {
                    Owner = Banner.Freehold, Facilities = Facilities.Exchange | Facilities.Depot,
                    Level = 1, Funds = 4500, Integrity = 170
                };
                var hauler = AddProbeShip(Hull.Hauler);
                hauler.Order = new Order(Duty.Haul, Catalog.Home, destination);
                probeReadoutShip = hauler.Id;
                Navigate(Deck.Fleet);
                fleetAux = FleetAux.None;
                fleetFilter = FleetFilter.All;
                SelectShip(hauler);
                break;
            }
            case 32:
                if (hotspots.Any(item => item.Pending))
                    throw new InvalidOperationException("An unchanged live order was drawn as pending.");
                Expect("LIVE · STORE IN DEPOT", "Transmitted order was described as a draft.");
                click("PATROL");
                break;
            case 34:
                if (hotspots.SingleOrDefault(item => item.Label == "PATROL") is not { Pending: true } ||
                    hotspots.SingleOrDefault(item => item.Label == "TRANSMIT ORDER") is not { Pending: true })
                    throw new InvalidOperationException("An edited duty was not drawn as pending transmission.");
                Expect("PENDING", "The pending tag was not drawn.");
                captureNext = "164-fleet-pending-order";
                break;
            case 35:
                click("TRANSMIT ORDER");
                break;
            case 37:
                if (campaign.Find(probeReadoutShip)?.Order.Duty != Duty.Patrol || hotspots.Any(item => item.Pending))
                    throw new InvalidOperationException("A transmitted order was still drawn as pending.");
                Console.WriteLine("Fleet duty edits show PENDING until transmitted and clear once the ship holds the order.");
                break;
            case 40:
            {
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                var port = campaign.At(Catalog.Home).Port!;
                port.Facilities |= Facilities.Refinery;
                // Market priority holds back 4 - exchange stock of each input, so 3 of the 4 ore are reserved.
                port.Processing.SupplyPriority = PortSupplyPriority.Market;
                port.MarketStock = new(Ore: 1, Ice: 10);
                port.Stock = new(Ore: 4, Ice: 6);
                var neighbor = campaign.Network.Neighbors(Catalog.Home)[0];
                var hauler = AddProbeShip(Hull.Hauler);
                hauler.Sector = hauler.Next = neighbor;
                hauler.Cargo = new(Ore: 6);
                hauler.Shipment = new(neighbor, Catalog.Home, Banner.Freehold, Material.Ore, 6, 0, 0,
                    campaign.State.Tick / Campaign.TicksPerSecond);
                selectedSector = Catalog.Home;
                service = ServicePage.Facilities;
                Navigate(Deck.Station);
                break;
            }
            case 42:
            {
                var port = campaign.At(Catalog.Home).Port!;
                if (Campaign.DepotSpendable(port, Material.Ore, PortSupplyPriority.Industry) != 1)
                    throw new InvalidOperationException("The refinery probe expected one spendable ton of ore.");
                foreach (var header in new[] { "AVAILABLE", "RESERVED", "INBOUND" })
                    Expect(header, "The refinery input table lost a column header.");
                Expect("3 T", "The refinery did not show the reserved ore.");
                Expect("+6 T", "The refinery did not show inbound ore.");
                Expect("NEED 2 T ORE · CELLS", "The refinery status did not name the starved line.");
                captureNext = "165-refinery-inputs";
                break;
            }
            case 43:
                Console.WriteLine("Refinery rows show available, reserved, inbound and the 2 t batch need per input.");
                break;
            case 50:
            {
                campaign = Campaign.Legacy();
                var market = ProbeRivalMarket(out var banner);
                campaign.State.Exploration ??= new();
                campaign.State.Exploration.BannerIntel[(int)banner] = 40;
                Navigate(Deck.Atlas);
                selectedSector = market;
                OpenEmbassy(market, banner);
                break;
            }
            case 52:
                Expect($"FRONTIER PLANS · NEED INTEL {Campaign.FoundingIntel}/100", "Low intel did not name the founding intel threshold.");
                ProbeRivalMarket(out var lowBanner);
                campaign.State.Exploration!.BannerIntel[(int)lowBanner] = 70;
                campaign.Strategic.FoundingDecisions[lowBanner] =
                    new(null, "No legal anchor in reach", campaign.State.Tick + 12L * Campaign.TicksPerSecond);
                break;
            case 54:
                Expect("FOUNDING DEFERRED · RETRY IN 12S", "A deferred rival founding did not show its retry time.");
                Expect("NO LEGAL ANCHOR IN REACH", "A deferred rival founding did not show its blocker.");
                captureNext = "166-embassy-founding-retry";
                break;
            case 55:
            {
                ProbeRivalMarket(out var banner);
                var site = campaign.Network.Neighbors(Catalog.Home)[0];
                campaign.Strategic.FoundingProjects.Add(new FrontierFounding
                {
                    Id = 1, Banner = banner, Yard = Catalog.Home, Site = site, Founder = new(1),
                    Phase = FoundingPhase.Commissioning, ChangedAt = campaign.State.Tick, Blocker = "The relay requires Flux Cells"
                });
                break;
            }
            case 57:
                // An active project hides the stale retry; its own phase and blocker lead.
                Expect($"COMMISSIONING · {campaign.Spec(campaign.Network.Neighbors(Catalog.Home)[0]).Name.ToUpperInvariant()}",
                    "An active rival founding did not show its phase and site.");
                Expect("THE RELAY REQUIRES FLUX CELLS", "An active rival founding did not show its blocker.");
                captureNext = "167-embassy-founding-active";
                if (Shown("RETRY IN")) throw new InvalidOperationException("An active founding still showed a retry time.");
                Console.WriteLine("Embassy founding readout shows the intel gate, a deferred retry time and an active phase with its blocker.");
                break;
            case 60:
            {
                campaign = Campaign.Legacy();
                campaign.Of(Banner.Freehold).Credits = 4000;
                campaign.Local.Port!.MarketStock = new(Ore: 30, Ice: 30, Alloy: 30, Cells: 30);
                var hauler = AddProbeShip(Hull.Hauler);
                probeReadoutShip = hauler.Id;
                // The nearest visited port that runs a refinery out of ore posts an ore lot from Home.
                FreightTerms? offer = null;
                foreach (var sector in campaign.State.Sectors)
                {
                    if (sector.Id == Catalog.Home || sector.Port is not { } port) continue;
                    port.Facilities |= Catalog.Flag(Facility.Refinery);
                    port.Stock = default;
                    port.Funds = 5000;
                    campaign.State.Progress.VisitedMask |= 1 << sector.Id.Value;
                    if ((offer = campaign.QuoteFreight(Banner.Freehold, Catalog.Home, sector.Id, Material.Ore)) is not null) break;
                }
                var terms = offer ?? throw new InvalidOperationException("No port within reach accepted an ore lot.");
                if (!campaign.Execute(new SignFreight(hauler.Id, terms)).Ok)
                    throw new InvalidOperationException("The readout probe could not sign a freight contract.");
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Routes);
                selectedSector = Catalog.Home;
                break;
            }
            case 62:
            {
                var hauler = campaign.Find(probeReadoutShip)!;
                var outlook = campaign.AssessFreight(hauler)!.Value;
                var terms = hauler.Freight!.Terms;
                Expect($"{terms.Units} T {ShortMaterial(terms.Material)} · {outlook.RemainingSeconds}S · ETA {outlook.ArrivalSeconds}S",
                    "The Routes layer did not draw the contract load, deadline and arrival.");
                captureNext = "168-routes-freight-contract";
                break;
            }
            case 63:
                campaign.Find(probeReadoutShip)!.Fuel = 0;
                break;
            case 65:
                Expect("· FUEL SHORT", "A blocked contract did not show its blocker on the Routes layer.");
                captureNext = "169-routes-freight-blocked";
                break;
            case 66:
                Console.WriteLine("Routes layer draws signed contracts with load, deadline and ETA, and a blocker when stalled.");
                break;
            case 70:
            {
                campaign = Campaign.Legacy();
                campaign.Of(Banner.Freehold).Credits = 5000;
                var port = campaign.At(Catalog.Home).Port!;
                port.Stock = default;
                port.MarketStock = default;
                if (!Apply(new QueueHull(Hull.Hauler, Catalog.Home)).Ok || port.Build is null)
                    throw new InvalidOperationException("The readout probe could not queue a yard hull.");
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Claims);
                selectedSector = Catalog.Home;
                break;
            }
            case 71:
                click("PORT DETAILS");
                break;
            case 72:
            {
                if (expandedPort != selectedSector) throw new InvalidOperationException("Port details did not expand over the active yard.");
                Expect("NEEDS", "The yard hint did not name its missing inputs.");
                Expect("ALLOY · NONE INBOUND", "A starved yard did not say that nothing is inbound.");
                var neighbor = campaign.Network.Neighbors(Catalog.Home)[0];
                var hauler = AddProbeShip(Hull.Hauler);
                hauler.Sector = hauler.Next = neighbor;
                hauler.Cargo = new(Alloy: 6);
                hauler.Shipment = new(neighbor, Catalog.Home, Banner.Freehold, Material.Alloy, 6, 0, 0,
                    campaign.State.Tick / Campaign.TicksPerSecond);
                break;
            }
            case 74:
            {
                var eta = campaign.ForecastSupply(Catalog.Home, Material.Alloy, StockPool.Depot).ArrivalSeconds;
                Expect($"ALLOY · +6 T ETA {eta}S", "A yard waiting on alloy did not show the booked inbound and its ETA.");
                captureNext = "170-yard-inbound";
                break;
            }
            case 75:
            {
                campaign = Campaign.Legacy();
                campaign.Of(Banner.Freehold).Credits = 4200;
                var destination = new SectorId(1);
                campaign.At(destination).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay };
                var hauler = AddProbeShip(Hull.Hauler);
                if (!Apply(new Assign(hauler.Id, new(Duty.Haul, Catalog.Home, destination, Material.Cells))).Ok)
                    throw new InvalidOperationException("Could not assign the origin stock readout fixture.");
                campaign.Local.Port!.Stock = default;
                campaign.Local.Port.MarketStock = new(Cells: 16);
                for (var tick = 0; tick < Campaign.TicksPerSecond * 2 && !hauler.Status.StartsWith(OriginStockStatus, StringComparison.Ordinal); tick++)
                    campaign.Step();
                if (!hauler.Status.StartsWith(OriginStockStatus, StringComparison.Ordinal))
                    throw new InvalidOperationException($"The readout hauler did not wait on origin stock: {hauler.Status}");
                probeReadoutShip = hauler.Id;
                SelectShip(hauler);
                Navigate(Deck.Fleet);
                break;
            }
            case 77:
            {
                Expect("depot stock 0 t · reserve 10 t · none inbound", "A hauler waiting on origin stock did not say nothing is inbound.");
                var supplier = AddProbeShip(Hull.Hauler);
                var neighbor = campaign.Network.Neighbors(Catalog.Home)[1];
                supplier.Sector = supplier.Next = neighbor;
                supplier.Cargo = new(Cells: 5);
                supplier.Shipment = new(neighbor, Catalog.Home, Banner.Freehold, Material.Cells, 5, 0, 0,
                    campaign.State.Tick / Campaign.TicksPerSecond);
                break;
            }
            case 79:
            {
                var eta = campaign.ForecastSupply(Catalog.Home, Material.Cells, StockPool.Depot).ArrivalSeconds;
                Expect($"+5 t ETA {eta}s", "A hauler waiting on origin stock did not show the inbound lot and ETA.");
                captureNext = "171-fleet-origin-inbound";
                break;
            }
            case 80:
                Console.WriteLine("Yard and fleet waits name the inbound tonnage and ETA, or say nothing is inbound.");
                break;
            case 85:
            {
                campaign = Campaign.Legacy();
                foreach (var value in new[] { 0, 1, 2, 3, 4, 5, 6 })
                {
                    var sector = campaign.At(new(value));
                    sector.Controller = Banner.Freehold;
                    sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Stock = new(Cells: 14), SupplySeconds = 14 };
                }
                var quote = campaign.QuoteCorridorProof(CorridorEvidence.FrontierDelivery)
                    ?? throw new InvalidOperationException("The readout probe could not quote a corridor proof.");
                if (!Apply(new PledgeCorridor(quote.Mode, quote.First, quote.Second)).Ok)
                    throw new InvalidOperationException("The readout probe could not pledge a corridor proof.");
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Claims);
                selectedSector = quote.Second;
                break;
            }
            case 87:
            {
                var offer = campaign.State.Progress.CorridorProof!.Offer;
                Expect($"NEXT · LOAD 2 T CELLS AT {campaign.Spec(offer.First).Name.ToUpperInvariant()}",
                    "An unloaded frontier proof did not say where to load the witness lot.");
                campaign.State.Progress.CorridorProof = new(offer, campaign.Flagship.Id, InHold: 2);
                break;
            }
            case 89:
            {
                var offer = campaign.State.Progress.CorridorProof!.Offer;
                Expect($"NEXT · STORE 2 T CELLS IN {campaign.Spec(offer.Second).Name.ToUpperInvariant()} DEPOT",
                    "A loaded frontier proof did not say where to store the lot.");
                campaign.State.Progress.CorridorProof = new(offer, campaign.Flagship.Id, InDepot: 2);
                break;
            }
            case 91:
                Expect("RECHARGES AT 6S CHARGE · NOW 14S", "A stored frontier proof did not explain the pending relay recharge.");
                captureNext = "172-corridor-proof-next";
                campaign.At(campaign.State.Progress.CorridorProof!.Offer.Second).Port!.Stock = default;
                break;
            case 93:
            {
                Expect("NEXT · STOCK A CELL IN", "A relay with no spendable cell did not ask for one.");
                var proof = campaign.State.Progress.CorridorProof!;
                campaign.State.Progress.CorridorProof = proof with { SecondRecharged = true };
                campaign.At(proof.Offer.Second).HostileSeconds = 9;
                break;
            }
            case 95:
                // A witnessed recharge still certifies only while both relays are supplied and clear.
                Expect("NEXT · KEEP BOTH RELAYS CLAIMED, SUPPLIED AND CLEAR", "A contested witnessed proof did not name the hold condition.");
                Console.WriteLine("Corridor proof dossier names the next step: load, store, recharge, stock a cell, then hold.");
                break;
            case 100:
            {
                campaign = Campaign.Legacy();
                var flagship = campaign.Flagship;
                flagship.Position = default;
                flagship.Velocity = default;
                flagship.Docked = false;
                camera = default;
                zoom = desiredZoom = 1;
                var escort = AddProbeShip(Hull.Escort);
                escort.Position = new(380, 120);
                escort.Order = new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: flagship.Id);
                probeReadoutShip = escort.Id;
                var hauler = AddProbeShip(Hull.Hauler);
                hauler.Position = new(470, -190);
                hauler.Order = new(Duty.Haul, Catalog.Home, campaign.Network.Neighbors(Catalog.Home)[0]);
                var second = AddProbeShip(Hull.Escort);
                second.Position = new(560, 40);
                second.Order = new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: hauler.Id);
                second.Shield = 0;
                Navigate(Deck.Cockpit);
                break;
            }
            case 101:
                captureNext = "173-tactical-ward-status";
                break;
            case 102:
                if (campaign.AssessWard(campaign.Find(probeReadoutShip)!).Condition != WardCondition.Ready)
                    throw new InvalidOperationException("The readout probe escort was not in ready shield range.");
                Expect("WARD READY", "A ready escort did not show its shield link in its contact label.");
                Expect("WARD SHIELDS DOWN", "An escort with empty shields did not show the broken link.");
                Expect("WARDED SHIELDS DOWN", "A guarded hauler did not show its escort's link state.");
                campaign.Find(probeReadoutShip)!.Position = new(-520, -120);
                break;
            case 104:
                Expect("WARD OUT OF RANGE", "An escort beyond shield range did not report it.");
                Console.WriteLine("Tactical contact labels show escort and ward shield-link status.");
                break;
            case 110:
            {
                campaign = Campaign.Legacy();
                var escort = AddProbeShip(Hull.Escort);
                probeReadoutShip = escort.Id;
                AddProbeShip(Hull.Hauler);
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Routes);
                var draft = DraftFor(escort, Catalog.Home);
                routeDraft = draft with { Order = NormalizeAtlasDraft(draft.Order with { Duty = Duty.Escort }, Duty.Escort) };
                break;
            }
            case 112:
                Expect("SCREEN FROM · ", "An escort draft did not name its first pick as the screen start.");
                Expect("PICK ON THE MAP · SCREEN FROM", "An escort draft did not name the pick it is waiting for.");
                click("WARD · NONE · LANE SCREEN");
                break;
            case 114:
            {
                if (routeDraft?.Order.Ward is not { } ward || campaign.Find(ward) is not { } guarded)
                    throw new InvalidOperationException("The escort draft ward control did not choose a ward.");
                Expect(guarded.Name, "The escort draft did not show the chosen ward.");
                captureNext = "174-route-draft-escort-ward";
                break;
            }
            case 115:
                click("TRANSMIT ORDER");
                break;
            case 117:
            {
                var escort = campaign.Find(probeReadoutShip)!;
                if (escort.Order is not { Duty: Duty.Escort, Ward: not null })
                    throw new InvalidOperationException("Transmitting the escort draft did not assign its ward.");
                var rig = AddProbeShip(Hull.Rig);
                routeDraft = DraftFor(rig, Catalog.Home) with { Order = new(Duty.Mine, Catalog.Home, Catalog.Home) };
                break;
            }
            case 119:
                Expect("BELT · ", "A mining draft did not name its first pick as the belt.");
                Expect("DELIVER TO · ", "A mining draft did not name its delivery port.");
                click("PROSPECT · FIXED");
                break;
            case 121:
            {
                if (routeDraft?.Order.ProspectNearby != true)
                    throw new InvalidOperationException("The mining draft prospect control did not set nearby prospecting.");
                var market = ProbeRivalMarket(out var banner);
                var escort = campaign.Find(probeReadoutShip)!;
                routeDraft = DraftFor(escort, Catalog.Home) with { Order = new(Duty.Assault, Catalog.Home, market) };
                break;
            }
            case 123:
                Expect("STAGING · ", "An assault draft did not name its first pick as staging.");
                Expect("TARGET HELD BY", "An assault draft did not state who holds the target.");
                Expect("STAGES UNTIL WAR", "An assault draft at peace did not say it will stage until war.");
                CancelRouteDraft();
                Console.WriteLine("Route drafts name duty-specific picks and offer ward, prospect and target fields.");
                break;
            case 130:
                campaign = Campaign.Legacy();
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Routes);
                selectedSector = Catalog.Home;
                break;
            case 132:
            {
                if (atlasBoard.LaneCount < 3) throw new InvalidOperationException("The readout probe needs three charted lanes.");
                for (var i = 0; i < atlasBoard.LaneCount; i++)
                {
                    var lane = atlasBoard.Lanes[i];
                    if (AssessLaneRisk(lane.A, lane.B, out _) != LaneRisk.None)
                        throw new InvalidOperationException("A fresh campaign showed raid risk on a lane.");
                }
                var strategic = campaign.Strategic;
                // Each lane end gets its own level; overlapping ends take the worse value.
                var watch = atlasBoard.Lanes[0];
                strategic.RaiderHeat[watch.A.Value] = 40f;
                var high = atlasBoard.Lanes[atlasBoard.LaneCount / 2];
                strategic.RaiderHeat[high.B.Value] = 85f;
                var strike = atlasBoard.Lanes[atlasBoard.LaneCount - 1];
                strategic.RaiderWarnings[strike.A.Value] = new(campaign.Flagship.Id, campaign.State.Tick + 6L * Campaign.TicksPerSecond);
                break;
            }
            case 134:
            {
                var seen = new HashSet<LaneRisk>();
                for (var i = 0; i < atlasBoard.LaneCount; i++)
                    seen.Add(AssessLaneRisk(atlasBoard.Lanes[i].A, atlasBoard.Lanes[i].B, out _));
                if (!seen.Contains(LaneRisk.Watch) || !seen.Contains(LaneRisk.High) || !seen.Contains(LaneRisk.Strike) || !seen.Contains(LaneRisk.None))
                    throw new InvalidOperationException($"Lane risk tiers were not all present: {string.Join(", ", seen)}.");
                Expect("STRIKE 6S", "A lane with a raider strike warning did not show its countdown.");
                Expect("HATCHING · RAID RISK", "The Routes legend did not explain the raid-risk hatching.");
                captureNext = "175-routes-lane-risk";
                break;
            }
            case 135:
                Console.WriteLine("Routes layer hatches watch, high-heat and strike lanes, and leaves quiet lanes clean.");
                break;
            case 140:
            {
                campaign = Campaign.Legacy();
                foreach (var sector in campaign.State.Sectors) sector.Controller = null;
                // Home and a neighbour merge into one Freehold region; a distant rival holds its own.
                campaign.At(Catalog.Home).Controller = Banner.Freehold;
                // A jump lane can cross other sectors. Borders use chart distance.
                var adjacent = campaign.State.Sectors.Where(s => s.Id != Catalog.Home)
                    .MinBy(s => Vector2.DistanceSquared(MapPoint(s.Id), MapPoint(Catalog.Home)))!;
                adjacent.Controller = Banner.Freehold;
                campaign.At(ProbeRivalMarket(out var rival)).Controller = rival;
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Claims);
                break;
            }
            case 142:
            {
                var borders = TerritoryBorders();
                foreach (var banner in new[] { Banner.Freehold, borders.First(item => item.Banner != Banner.Freehold).Banner })
                {
                    var segments = borders.Where(item => item.Banner == banner).ToArray();
                    if (segments.Length < 8) throw new InvalidOperationException($"{banner} has no traced territory border.");
                    if (TerritoryOutlines(segments) != 1)
                        throw new InvalidOperationException($"{banner} territory is not one continuous closed outline.");
                }
                captureNext = "176-claims-territory-borders";
                break;
            }
            case 143:
            {
                // Losing the neighbour splits nothing and shrinks the region; losing everything clears it.
                foreach (var sector in campaign.State.Sectors)
                    if (sector.Controller == Banner.Freehold && sector.Id != Catalog.Home) sector.Controller = null;
                var before = TerritoryBorders().Count(item => item.Banner == Banner.Freehold);
                if (before == 0 || TerritoryOutlines(TerritoryBorders().Where(item => item.Banner == Banner.Freehold).ToArray()) != 1)
                    throw new InvalidOperationException("A single Freehold sector did not keep one closed outline.");
                campaign.At(Catalog.Home).Controller = null;
                if (TerritoryBorders().Any(item => item.Banner == Banner.Freehold))
                    throw new InvalidOperationException("Freehold kept a territory border after losing every sector.");
                Console.WriteLine("Claims layer traces one continuous border per controller region.");
                break;
            }
            case 150:
                campaign = Campaign.Legacy();
                branch = Branch.Passage;
                charterRewardAward = -1;
                Navigate(Deck.Charter);
                break;
            case 152:
                if (hotspots.Any(item => item.Label.StartsWith("OPEN DESK · Weight", StringComparison.Ordinal)))
                    throw new InvalidOperationException("A locked charter offered a desk link.");
                click("OPEN DESK · First echo");
                break;
            case 154:
                if (deck != Deck.Cockpit) throw new InvalidOperationException("The survey charter did not open the cockpit.");
                // Earn and file the first three Passage charters so The rig is yours opens.
                campaign.State.Progress.Earned |= 0b111;
                Navigate(Deck.Charter);
                break;
            case 156:
                if (hotspots.Any(item => item.Label == "OPEN DESK · Cash at the Wake"))
                    throw new InvalidOperationException("An earned charter still offered a desk link.");
                captureNext = "177-charter-desk-links";
                break;
            case 157:
                click("OPEN DESK · The rig is yours");
                break;
            case 159:
                if (deck != Deck.Station || service != ServicePage.Fittings)
                    throw new InvalidOperationException("The refit charter did not open the Fittings desk.");
                branch = Branch.Security;
                Navigate(Deck.Charter);
                break;
            case 161:
                if (hotspots.Any(item => item.Label == "OPEN DESK · The Far Claim"))
                    throw new InvalidOperationException("The ratification row linked away from its own proof page.");
                Console.WriteLine("Charter requirement rows open the desk that works them, and only while open.");
                break;
            case 165:
                if (HoverDescription("TRANSMIT ORDER", "TRANSMIT ORDER") is not null ||
                    HoverDescription("WARD", "WARD · Tin Finch") is not null ||
                    HoverDescription("LESS", "-") != "LESS" || HoverDescription("SHIP · Probe Escort", "SHIP · Pro..") is null)
                    throw new InvalidOperationException("Hover descriptions did not follow the hidden-name rule.");
                campaign = Campaign.Legacy();
                branch = Branch.Passage;
                Navigate(Deck.Charter);
                break;
            case 167:
                cursor = hotspots.First(item => item.Label == "OPEN DESK · First echo").Rect.Center.ToVector2();
                break;
            case 170:
                if (hoverHint is not { Text: "OPEN DESK · First echo" })
                    throw new InvalidOperationException("Hovering a shortened control did not record its full name.");
                if (hoverDwellFrames >= HoverHintDelayFrames)
                    throw new InvalidOperationException("The hover description skipped its rest delay.");
                break;
            case 196:
                if (hoverHint is not { Text: "OPEN DESK · First echo" } || hoverDwellFrames < HoverHintDelayFrames)
                    throw new InvalidOperationException("A rested hover did not reach the description delay.");
                captureNext = "178-hover-description";
                break;
            case 197:
                cursor = cursorInitial;
                break;
            case 199:
                if (hoverHint is not null || hoverDwellFrames != 0)
                    throw new InvalidOperationException("Moving the pointer away did not clear the hover description.");
                Console.WriteLine("Controls with a shortened caption show their full name after a short hover rest.");
                break;
            case 205:
                campaign = Campaign.Legacy();
                fleetFilter = FleetFilter.All;
                fleetOffset = 0;
                Navigate(Deck.Fleet);
                break;
            case 207:
                if (hotspots.Any(item => item.Label == "SCROLL REGISTRY"))
                    throw new InvalidOperationException("A registry that fits on screen showed a scroll bar.");
                for (var n = 0; n < 14; n++) AddProbeShip(n % 2 == 0 ? Hull.Hauler : Hull.Rig);
                break;
            case 209:
            {
                var bar = hotspots.FirstOrDefault(item => item.Label == "SCROLL REGISTRY") ??
                    throw new InvalidOperationException("A long registry showed no scroll bar.");
                if (bar.AccessibleText != "SCROLL REGISTRY · ROWS 1 TO 10 OF 15")
                    throw new InvalidOperationException($"The registry scroll bar read '{bar.AccessibleText}'.");
                captureNext = "179-registry-scroll-top";
                break;
            }
            case 210:
                cursor = new(428, hotspots.First(item => item.Label == "SCROLL REGISTRY").Rect.Bottom - 3);
                ActivateAt(cursor);
                cursor = cursorInitial;
                break;
            case 212:
                if (fleetOffset != 5 || !hotspots.Any(item => item.AccessibleText == "SCROLL REGISTRY · ROWS 6 TO 15 OF 15"))
                    throw new InvalidOperationException($"Clicking below the thumb left the registry at row {fleetOffset + 1}.");
                captureNext = "180-registry-scroll-end";
                break;
            case 213:
                click("SCROLL REGISTRY");
                break;
            case 215:
                if (fleetOffset != 0) throw new InvalidOperationException("Paging past the end did not wrap the registry to the top.");
                selectedSector = campaign.Flagship.Sector;
                SelectShip(campaign.Flagship);
                service = ServicePage.Fittings;
                slot = Catalog.Slots.First(item => Catalog.ModulesForSlot(item).Length > FittingRows);
                fittingPage = 0;
                Navigate(Deck.Station);
                break;
            case 217:
            {
                var modules = Catalog.ModulesForSlot(slot).Length;
                if (hotspots.FirstOrDefault(item => item.Label == "SCROLL MODULES") is not { } bar ||
                    bar.AccessibleText != $"SCROLL MODULES · ROWS 1 TO {FittingRows} OF {modules}")
                    throw new InvalidOperationException("The fittings list did not show its scroll position.");
                click("SCROLL MODULES");
                break;
            }
            case 219:
                if (fittingPage != 1) throw new InvalidOperationException("The fittings scroll bar did not page the module list.");
                captureNext = "181-fittings-scroll";
                break;
            case 220:
                Console.WriteLine("Fleet registry and fittings lists show scroll bars that page on click.");
                break;
            case 225:
                campaign = Campaign.Legacy();
                Navigate(Deck.Atlas);
                settings.LastSeenRelease = null;
                if (ReviewWhatsNew(firstLaunch: true) != true || whatsNewOpen || settings.LastSeenRelease != WhatsNewRelease)
                    throw new InvalidOperationException("A first-ever launch did not record the release silently.");
                settings.LastSeenRelease = "FAR CLAIM · AN OLDER RELEASE";
                ReviewWhatsNew(firstLaunch: false);
                if (!whatsNewOpen) throw new InvalidOperationException("A changed release did not open What's New.");
                break;
            case 227:
                if (hotspots.Count != 2 || hotspots.Any(item => !item.Label.Contains("WHAT'S NEW", StringComparison.Ordinal)))
                    throw new InvalidOperationException("What's New left controls underneath it active.");
                Expect(WhatsNewRelease, "What's New did not name its release.");
                Expect("Exchange previews show your balance", "What's New did not list the changes.");
                captureNext = "182-whats-new";
                break;
            case 228:
                click("CLOSE WHAT'S NEW");
                break;
            case 230:
                if (whatsNewOpen || settings.LastSeenRelease != WhatsNewRelease || deck != Deck.Atlas)
                    throw new InvalidOperationException("Closing What's New did not record the release.");
                if (ReviewWhatsNew(firstLaunch: false) || whatsNewOpen)
                    throw new InvalidOperationException("What's New opened again for a release already seen.");
                whatsNewOpen = true;
                break;
            case 232:
                click("OPEN WHAT'S NEW IN HANDBOOK");
                break;
            case 234:
                if (whatsNewOpen || deck != Deck.Help || handbookPage != HandbookPage.WhatsNew)
                    throw new InvalidOperationException("What's New did not open its handbook page.");
                Expect("Claims now show one continuous border", "The handbook What's New page did not list the changes.");
                captureNext = "183-handbook-whats-new";
                break;
            case 235:
                handbookPage = HandbookPage.Controls;
                Console.WriteLine("What's New opens once per release, blocks controls underneath, and stays in the handbook.");
                break;
            case 236:
            {
                if (reasonlessDisabled.Count > 0)
                    throw new InvalidOperationException($"Disabled controls without a reason: {string.Join("; ", reasonlessDisabled)}.");
                Console.WriteLine("Every disabled control drawn during the probe gave its reason.");
                break;
            }
            case 240:
                campaign = Campaign.Legacy();
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Claims);
                break;
            case 241:
                captureNext = "184-atlas-secured-collar";
                break;
            case 242:
            {
                // Home starts Freehold, relay supplied and quiet: the node reads as secured.
                if (!campaign.HasUncontestedSupply(Catalog.Home) || !NodeReads(Catalog.Home, "SECURED · SUPPLIED AND UNCONTESTED"))
                    throw new InvalidOperationException("A supplied, uncontested Freehold node did not read as secured.");
                if (hotspots.Any(item => item.ChartSector is { } other && other != Catalog.Home &&
                        campaign.At(other).Controller != Banner.Freehold && item.AccessibleText?.Contains("SECURED") == true))
                    throw new InvalidOperationException("A node Freehold does not control read as secured.");
                campaign.At(Catalog.Home).HostileSeconds = 20;
                break;
            }
            case 243:
                captureNext = "185-atlas-unknown-threat";
                campaign.At(Catalog.Home).HostileSeconds = 20;
                break;
            case 244:
            {
                // Fire with no identifiable at-war hull keeps the side unknown and drops the secured collar.
                if (!NodeReads(Catalog.Home, "UNDER FIRE · SIDE UNKNOWN"))
                    throw new InvalidOperationException("A contested node with no known contender did not show the neutral threat mark.");
                if (!Apply(new SetRelation(Banner.Cinder, Relation.War)).Ok)
                    throw new InvalidOperationException("The probe could not declare war on Cinder.");
                AddProbeShip(Hull.Escort).Banner = Banner.Cinder;
                campaign.At(Catalog.Home).HostileSeconds = 20;
                break;
            }
            case 245:
                captureNext = "186-atlas-known-contender";
                campaign.At(Catalog.Home).HostileSeconds = 20;
                break;
            case 246:
            {
                var expected = $"UNDER FIRE · {Catalog.Faction(Banner.Cinder).ShortName}";
                if (!NodeReads(Catalog.Home, expected))
                    throw new InvalidOperationException($"A contested node with an at-war hull did not read '{expected}'.");
                Console.WriteLine("Atlas nodes show a secured collar, a known contender, or a neutral threat mark with an unknown side.");
                break;
            }
            case 250:
                Console.WriteLine("Interface readout probe passed.");
                draw.DrawnStrings = null;
                break;
        }
        draw.DrawnStrings?.Clear();
    }

    private ShipId probeReadoutShip;

    private SectorId ProbeRivalMarket(out Banner banner)
    {
        foreach (var sector in campaign.State.Sectors)
            if (sector.Port is { Owner: not Banner.Freehold and var owner } && owner == Banner.Meridian)
            {
                banner = owner;
                return sector.Id;
            }
        throw new InvalidOperationException("The readout probe found no Meridian market.");
    }

    private bool NodeReads(SectorId id, string standing) =>
        hotspots.Any(item => item.ChartSector == id && item.AccessibleText == $"{campaign.Spec(id).Name} · {standing}");

    private Ship AddProbeShip(Hull hull)
    {
        var ship = new Ship
        {
            Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Name = $"Probe {hull}",
            Hull = hull, Fit = Catalog.DefaultFit(hull), Sector = Catalog.Home, Next = Catalog.Home,
            Order = Order.StandbyAt(Catalog.Home)
        };
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
        ship.Crew = ship.RequiredCrew;
        campaign.State.Ships.Add(ship);
        return ship;
    }

    private bool Shown(string fragment) => draw.DrawnStrings?.Exists(text => text.Contains(fragment, StringComparison.Ordinal)) == true;

    private void Expect(string fragment, string failure)
    {
        if (Shown(fragment)) return;
        var lead = fragment.Split(' ')[0];
        var near = draw.DrawnStrings?.Where(text => text.Contains(lead, StringComparison.Ordinal)).Take(6) ?? [];
        throw new InvalidOperationException($"{failure} Missing: \"{fragment}\". Drawn: {string.Join(" | ", near)}");
    }
}
