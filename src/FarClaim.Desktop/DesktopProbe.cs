using System.Diagnostics;
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Probe fixture helper: the legacy Commission command now queues through the yard;
    // probes settle the queued project without simulating its construction clock.
    private ActionResult ProbeCommission(Hull hull, SectorId at)
    {
        var result = Apply(new QueueHull(hull, at));
        if (result.Ok) campaign.CompleteQueuedHullForSetup(at);
        return result;
    }

    private ReplayRecording? replay;
    private int segmentIndex;
    private int ticksRemaining;
    private int markerWarmup;
    private string? marker;
    private bool entry;
    private bool confirmedHelmHit;
    private int openingClick;
    private int openingActions;
    private ActionResult? lastOpeningResult;
    private bool sortieTargetPresented;
    private bool anchorRangePresented;
    private bool lockedGateCuePresented;
    private bool berthCuePresented;
    private enum CaptureLayer { Scene, Sky, Hulls }
    private CaptureLayer captureLayer;
    private bool checkedMidgameRestore;
    private Banner probeEnvoy;
    private Point probeOriginalClient;
    private int probeEnvoyBalance;
    private ShipId probeRelayCarrier;
    private string? probeRelayDigest;
    private long probePlanningTick;
    private string? requestedSaveDigest;
    private readonly int[] presentedTransitions = new int[Enum.GetValues<NoticeKind>().Length];
    private const string FrontierRouteMarker = "20-claim-routes-";
    private readonly int replayTickBudget = Environment.GetEnvironmentVariable("FAR_CLAIM_PLAYTEST_EVERY_TICK") == "1" ? 1 : 120;
    private readonly List<double> fragmentSamples = [];
    private readonly List<double> cockpitSamples = [];
    private readonly List<double> renderSamples = new(3600);

    private void RunProbeFrame()
    {
        try
        {
            if (Environment.GetEnvironmentVariable("FAR_CLAIM_GALAXY_CAPTURE") == "1") GalaxyProbe(++probeFrame);
            else if (promoProbe) RunPromoFrame();
            else if (driveProbe) PlayProbe();
            else if (expeditionCapture) ExpeditionProbe(++probeFrame);
            else if (helmCapture) HelmProbe(++probeFrame);
            else CaptureProbe();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            ProbeExitCode = 1;
            Exit();
        }
    }

    private void GalaxyProbe(int frame)
    {
        switch (frame)
        {
            case 1:
                setup.Seed = 41702;
                Navigate(Deck.Setup);
                break;
            case 3: captureNext = "galaxy-setup"; break;
            case 5:
                BeginExpedition();
                Navigate(Deck.Atlas);
                break;
            case 7: captureNext = "galaxy-atlas"; break;
            case 9:
                var target = new SectorId(99);
                campaign.Flagship.Sector = campaign.Flagship.Next = target;
                selectedSector = target;
                selectedJump = FirstLane(target);
                Navigate(Deck.Cockpit);
                break;
            case 12: captureNext = "galaxy-flight"; break;
            case 14: Exit(); break;
        }
    }

    private void CaptureProbe()
    {
        switch (++probeFrame)
        {
            case 2:
                captureLayer = CaptureLayer.Hulls;
                draw.DrawnStrings = [];
                beamModPlate = true;
                captureNext = "00-data-pack-beam";
                break;
            case 3:
                Expect("QUARTZ CUTTER  /  RELOADED", "The data-pack beam capture did not render.");
                draw.DrawnStrings = null;
                beamModPlate = false;
                captureLayer = CaptureLayer.Scene;
                break;
            case 4: captureNext = "01-cockpit"; break;
            case 5:
                if (hotspots.Any(h => h.Label.StartsWith("RADIAL MODE ", StringComparison.Ordinal)))
                    throw new InvalidOperationException("The tool wheel leaked closed actions.");
                ProbeClick(ToolMenuButton.Center.X, ToolMenuButton.Center.Y);
                captureNext = "01a-cutter-menu";
                break;
            case 7:
                var bulkControl = hotspots.Single(h => h.Label == "RADIAL MODE BULK").Rect.Center;
                ProbeClick(bulkControl.X, bulkControl.Y);
                if (RadialOpen || cutMode != 0) throw new InvalidOperationException("The tool wheel failed to select Bulk.");
                break;
            case 8:
                var survey = hotspots.Single(h => h.Label == "SURVEY SCAN").Rect.Center;
                ProbeClick(survey.X, survey.Y);
                if (!pendingSurvey) throw new InvalidOperationException("Clicking Scan did not queue a survey.");
                break;
            case 9:
                var atlasTab = hotspots.Single(h => h.Label == "ATLAS TAB").Rect.Center;
                ProbeClick(atlasTab.X, atlasTab.Y);
                break;
            case 30: captureNext = "02-atlas"; break;
            case 31:
                var details = hotspots.Single(h => h.Label == "PORT DETAILS").Rect.Center;
                ProbeClick(details.X, details.Y);
                captureNext = "02a-port-details";
                break;
            case 32:
                if (expandedPort != selectedSector) throw new InvalidOperationException("Port details did not open.");
                var collapsePort = hotspots.Single(h => h.Label == "PORT DETAILS").Rect.Center;
                ProbeClick(collapsePort.X, collapsePort.Y);
                break;
            case 33:
                var preview = atlasDepartures.First();
                var inspect = hotspots.Single(h => h.Label == $"INSPECT {campaign.Spec(preview).Name}").Rect.Center;
                var previousLane = selectedJump;
                ProbeClick(inspect.X, inspect.Y);
                if (deck != Deck.Atlas || selectedSector != preview || laneLocked || selectedJump != previousLane)
                    throw new InvalidOperationException("Inspecting a direct lane must only select the chart sector.");
                captureNext = "02b-inspect-lane";
                break;
            case 34:
                SelectChartSector(campaign.Flagship.Sector);
                ProbeClick(1334, 160);
                break;
            case 36: captureNext = "03-markets"; break;
            case 40: ProbeClick(869, 42); break;
            case 61: captureNext = "04-charters"; break;
            case 62:
                ProbeClick(1254, 128);
                if (!operationsOpen) throw new InvalidOperationException("Company Operations did not open from Charters.");
                captureNext = "04a-company-operations";
                break;
            case 63:
                ProbeClick(176, 803);
                if (operationsOpen) throw new InvalidOperationException("Back to Charters did not close Company Operations.");
                PrintRenderSamples();
                renderSamples.Clear();
                PrepareStressView();
                break;
            case 75: captureNext = "05-tactical-battle"; break;
            case 175:
                PrintRenderSamples();
                PrintFlightLayout();
                PrepareHandlingView();
                break;
            case 192: captureNext = "06-loaded-refit"; break;
            case 193:
                if (hotspots.Any(h => h.Label is "KIT TEMPLATES" or "DESIGNS" or "SELECT SHIP"))
                    throw new InvalidOperationException("Closed fitting tools left a hidden action.");
                var manage = hotspots.Single(h => h.Label == "MANAGE SHIP").Rect.Center;
                ProbeClick(manage.X, manage.Y);
                captureNext = "06a-ship-tools";
                break;
            case 194:
                if (hotspots.Count(h => h.Label is "KIT TEMPLATES" or "DESIGNS" or "SELECT SHIP") != 3)
                    throw new InvalidOperationException("Manage ship did not expose all fitting tools.");
                break;
            case 195: ProbeClick(1200, 790); break;
            case 210: captureNext = "07-hot-helm"; break;
            case 213: CaptureVista(new(0), "08-needles-wake"); break;
            case 215: CaptureVista(new(1), "09-glass-orchard"); break;
            case 217: CaptureVista(new(2), "10-rime-cut"); break;
            case 219: CaptureVista(new(4), "11-morrow-sound"); break;
            case 221: CaptureVista(new(6), "12-lacuna"); break;
            case 223: CaptureVista(new(0), "13-needles-wake-pan", new(1430, 380)); break;
            case 225: PrepareAtlasDraft(); break;
            case 242: ProbeClick(1200, 731); break;
            case 244: ProbeClick(1102, 364); break;
            case 245:
                // The duty button cycles Mine, Salvage, Haul; the second press reaches freight.
                ProbeClick(1102, 364);
                if (routeDraft is not { Order.Duty: Duty.Haul })
                    throw new InvalidOperationException("The duty control did not reach Haul in two presses.");
                break;
            case 246: ClickChartSector(Catalog.Home); break;
            case 248: ClickChartSector(new(4)); break;
            case 249:
                ProbeClick(1200, 729);
                if (routeDraft is not { Order: { Destination.Value: not 4 } } alternate ||
                    campaign.Find(alternate.Ship) is not { Order.Duty: Duty.Mine })
                    throw new InvalidOperationException("The alternate buyer did not edit only the draft.");
                break;
            case 250: ClickChartSector(new(4)); break;
            case 251: captureNext = "14-atlas-order"; break;
            case 253: ProbeClick(1290, 778); break;
            case 255:
                if (routeDraft is not null || campaign.Find(selectedShip) is not { Order: { Duty: Duty.Haul } } hauler ||
                    hauler.Order.Source != Catalog.Home || hauler.Order.Destination != new SectorId(4))
                    throw new InvalidOperationException("The Atlas plot did not transmit the selected standing order.");
                Console.WriteLine("Atlas plot transmitted a freight order using visible ship, duty and map controls.");
                ProbeClick(1200, 731);
                break;
            case 257: ClickChartSector(new(6)); break;
            case 259:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.Escape), default, true);
                break;
            case 261:
                if (deck != Deck.Atlas || routeDraft is not null || selectedSector != new SectorId(4))
                    throw new InvalidOperationException("Escape did not cancel the Atlas plot and restore the selected sector.");
                break;
            case 262:
                captureLayer = CaptureLayer.Hulls;
                art.VerifyPartConnections();
                art.VerifyStationFrames();
                assemblyPlate = true;
                captureNext = "14a-modular-assembly";
                break;
            case 263:
                assemblyPlate = false;
                VerifyHullSilhouettes();
                captureLayer = CaptureLayer.Hulls;
                captureNext = "15-faction-hulls";
                break;
            case 264:
                campaign = Campaign.New(41702);
                portPlate = true;
                captureNext = "15a-port-frames";
                break;
            case 265:
                portPlate = false;
                architecturePlate = true;
                captureNext = "15b-station-architecture";
                break;
            case 266:
                architecturePlate = false;
                foreach (var tile in architecturePreviews) tile.Dispose();
                architecturePreviews.Clear();
                PrepareDriveProbe();
                break;
            case 267:
                RunTicks(Campaign.StepTime, new(0, 1, false, false, false, false));
                if (campaign.Flagship.DriveOutput.Thrust is < .61f or > .66f)
                    throw new InvalidOperationException("The hot-drive visual probe did not use accepted thrust.");
                captureNext = "16-applied-thrust";
                break;
            case 269:
                RunTicks(Campaign.StepTime, default);
                if (campaign.Flagship.DriveOutput != default)
                    throw new InvalidOperationException("Coasting still showed applied drive output.");
                captureNext = "17-drift";
                break;
            case 271:
                RunTicks(Campaign.StepTime, new(0, 0, true, false, false, false));
                if (campaign.Flagship.DriveOutput.Brake <= 0)
                    throw new InvalidOperationException("The brake fixture did not receive applied braking.");
                captureNext = "18-braking";
                break;
            case 272:
            {
                campaign = Campaign.Legacy();
                var pilot = campaign.Flagship;
                SelectShip(pilot);
                effects.Clear();
                toastSeconds = 0;
                navCooldown = 0;
                flightClock.Reset();
                SetPlanningPause(false);
                pilot.Hull = Hull.Dredger;
                pilot.Fit = Catalog.DefaultFit(Hull.Dredger);
                pilot.Crew = pilot.RequiredCrew;
                pilot.HitPoints = pilot.MaximumHull;
                pilot.Shield = pilot.MaximumShield;
                UpdateRibbon(0);
                pilot.Position = new(600, 0);
                pilot.Heading = 0;
                pilot.Heat = 78;
                camera = X(pilot.Position);
                zoom = desiredZoom = 1.4f;
                cutMode = 0;
                campaign.Local.Rocks.Clear();
                campaign.Local.Rocks.Add(new Rock
                {
                    Id = new(1), Position = new(803, 0), Units = 44, Radius = 42, Grade = 3, Scanned = true
                });
                ReadInput(1d / Campaign.TicksPerSecond, new KeyboardState(Keys.R), default, true);
                if (AssessMiningJob(pilot, campaign.Local)?.Job != MiningJob.Extracting ||
                    campaign.CutterAim() is not { Aligned: 3, Total: 3 })
                    throw new InvalidOperationException("Dredger sight failed to track three cutting lanes.");
                draw.DrawnStrings = [];
                captureNext = "18-mining-bank";
                break;
            }
            case 273:
                Expect("EXTRACTING", "Dredger lock did not reach the flight readout.");
                Expect("3/3 ON", "Target panel omitted the aligned heads.");
                draw.DrawnStrings = null;
                ReadInput(1d / Campaign.TicksPerSecond, default, default, true);
                break;
            case 274:
            {
                var pilot = campaign.Flagship;
                campaign.Local.Rocks.Clear();
                effects.Clear();
                pilot.Hull = Hull.Capital;
                pilot.Fit = Catalog.DefaultFit(pilot.Hull);
                pilot.HitPoints = pilot.MaximumHull;
                pilot.Crew = pilot.RequiredCrew;
                pilot.Shield = pilot.MaximumShield * .4f;
                pilot.ShieldDelay = 200;
                pilot.Heat = 0;
                RunTicks(5d / Campaign.TicksPerSecond, new() { Fire = true });
                if (campaign.State.Shots.Count(shot => shot.Owner == pilot.Id) < 4)
                    throw new InvalidOperationException("Capital battery capture did not fire a full volley.");
                captureNext = "18-volley";
                break;
            }
            case 275:
                Console.WriteLine("Helm presentation distinguished heat-limited thrust, coasting and active braking.");
                PrepareYardProbe();
                break;
            case 276: ProbeClick(868, 258); break;
            case 278: ProbeClick(102, 471); break;
            case 280:
                if (yardPreview != Hull.Dredger || campaign.Local.Port!.Build != null)
                    throw new InvalidOperationException("Inspecting the Osprey should leave the slipway empty.");
                captureNext = "18a-specialist-yard";
                break;
            case 282: ProbeClick(880, 474); break;
            case 284:
                if (campaign.Local.Port?.Build?.Hull != Hull.Dredger)
                    throw new InvalidOperationException("Specialist tab did not queue the displayed dredger.");
                PrepareYardProbe();
                break;
            case 286: ProbeClick(685, 258); break;
            case 287:
                campaign = Campaign.New(41702);
                captureLayer = CaptureLayer.Hulls;
                equipmentPlate = true;
                captureNext = "18a2-fitted-fleet";
                break;
            case 288:
                equipmentPlate = false;
                captureLayer = CaptureLayer.Scene;
                var tender = campaign.State.Ships.First(s => s.Sector.Value >= 12 && s.Banner != Banner.Freehold);
                campaign.Flagship.Sector = campaign.Flagship.Next = tender.Sector;
                campaign.Flagship.Position = new(175, 55);
                effects.Clear();
                toastSeconds = 0;
                tender.Position = new(256, -84);
                tender.Heading = -.22f;
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                zoom = desiredZoom = 1.63f;
                camera = new(79, 0);
                captureNext = "18b-frontier-station";
                break;
            case 289:
                selectedSector = campaign.Flagship.Sector;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
                captureNext = "18c-generated-port";
                break;
            case 290:
                PrepareYardProbe();
                break;
            case 292: ProbeClick(880, 479); break;
            case 295:
                if (campaign.Local.Port?.Build is not { Hull: Hull.Hauler, Phase: YardPhase.AwaitingFunding })
                    throw new InvalidOperationException("The shipyard did not queue the selected unfunded hull.");
                captureNext = "19-yard-awaiting-alloy";
                break;
            case 296: ProbeClick(781, 163); break;
            case 299:
                var alloyRow = hotspots.Single(item => item.Label == $"SELECT {MaterialLabel(Material.Alloy)}").Rect.Center;
                ProbeClick(alloyRow.X, alloyRow.Y);
                break;
            case 301:
            case 303:
                var storeLot = hotspots.Single(item => item.Label == "STORE").Rect.Center;
                ProbeClick(storeLot.X, storeLot.Y);
                break;
            case 305:
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.Local.Port?.Build is not { Phase: YardPhase.Building })
                    throw new InvalidOperationException("Depositing the missing alloy did not fund the project.");
                break;
            case 307: ProbeClick(1126, 161); break;
            case 311: captureNext = "20-yard-funded-hull"; break;
            case 313:
                for (var tick = 0; tick < 25 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.Local.Port is not { Build: null, LastLaunchedHull: { } launched } ||
                    campaign.Find(launched) is not { Alive: true, Hull: Hull.Hauler })
                    throw new InvalidOperationException("The funded project did not launch its hull exactly once.");
                break;
            case 315: captureNext = "21-yard-hull-launched"; break;
            case 318:
                ProbeClick(1204, 692);
                if (deck != Deck.Fleet || selectedShip != campaign.Local.Port?.LastLaunchedHull)
                    throw new InvalidOperationException("The launched hull could not be managed through the yard.");
                Console.WriteLine("Yard controls queued an unfunded hull, deposited missing alloy, and opened the launched ship in Fleet.");
                break;
            case 320:
                PrepareAtlasDraft();
                var market = campaign.State.Sectors.First(sector => sector.Port is { Owner: not Banner.Freehold } foreign &&
                    foreign.Has(Facility.Exchange) && campaign.Between(Banner.Freehold, foreign.Owner) == Relation.Neutral);
                probeEnvoy = market.Port!.Owner;
                probeEnvoyBalance = campaign.Credits;
                selectedSector = market.Id;
                ChooseAtlasLayer(ChartLayer.Markets);
                if (!Apply(new Assign(selectedShip, new(Duty.Haul, Catalog.Home, market.Id, Material.Alloy))).Ok)
                    throw new InvalidOperationException("The diplomacy fixture could not assign its standing trade order.");
                break;
            case 341: ProbeClick(1288, 674); break;
            case 343:
                if (postureDraft is not { Target: Relation.War } warning || warning.Review.Routes.Count != 1 ||
                    !warning.Review.Routes[0].LosesPort)
                    throw new InvalidOperationException("War review did not show the closed route endpoint.");
                captureNext = "22-war-posture-review";
                break;
            case 345:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.Escape), default, true);
                break;
            case 347:
                if (deck != Deck.Atlas || postureDraft is not null || campaign.Credits != probeEnvoyBalance ||
                    campaign.Between(Banner.Freehold, probeEnvoy) != Relation.Neutral)
                    throw new InvalidOperationException("Escape did not return to Atlas with relation and credits intact.");
                ProbeClick(1113, 674);
                break;
            case 349: captureNext = "23-trade-posture-review"; break;
            case 351: ProbeClick(1294, 730); break;
            case 353:
                if (postureDraft is not null || campaign.Credits != probeEnvoyBalance - 210 ||
                    campaign.Between(Banner.Freehold, probeEnvoy) != Relation.Trade)
                    throw new InvalidOperationException("Trade review did not apply the exact fee and relation.");
                Console.WriteLine("Atlas diplomacy reviewed a real closure, cancelled it without changes, and then enacted the quoted trade fee.");
                PrepareBerthProbe();
                break;
            case 375:
                ToggleHelmBerth();
                campaign.Flagship.Position = new(0, 104);
                campaign.Flagship.Velocity = new(Campaign.MaximumDockSpeed + 1, 0);
                ToggleHelmBerth();
                if (campaign.Flagship.Docked || clampLeft != 0 || presentedTransitions[(int)NoticeKind.Dock] != 0)
                    throw new InvalidOperationException("A rejected helm request presented a berth confirmation.");
                campaign.Flagship.Velocity = Numerics.Zero;
                break;
            case 377:
                ProbeClick(DockAction.Center.X, DockAction.Center.Y);
                if (!campaign.Flagship.Docked || deck != Deck.Station || presentedTransitions[(int)NoticeKind.Dock] != 1)
                    throw new InvalidOperationException("The helm berth control failed to commit exactly one clamp.");
                captureNext = "24-berth-committed";
                break;
            case 382: captureNext = "25-berth-midpoint"; break;
            case 392:
                if (!hotspots.Any(spot => spot.Enabled && spot.Rect.Contains(new Point(1193, 788))))
                    throw new InvalidOperationException("The dock service did not have a control in its displayed berth slot.");
                captureNext = "26-berth-settled";
                break;
            case 394:
                ProbeClick(1193, 788);
                if (campaign.Flagship.Docked || deck != Deck.Cockpit || presentedTransitions[(int)NoticeKind.Undock] != 1)
                    throw new InvalidOperationException("Berth release did not commit exactly one undock.");
                captureNext = "27-berth-release";
                break;
            case 408:
                JumpFromHelm();
                if (presentedTransitions[(int)NoticeKind.Jump] != 0 || laneRevealLeft != 0 || campaign.Flagship.Sector != Catalog.Home)
                    throw new InvalidOperationException("A rejected lane attempt presented an arrival.");
                campaign.Flagship.Position = campaign.GatePosition(Catalog.Home, selectedJump);
                break;
            case 410:
                JumpFromHelm();
                var ship = campaign.Flagship;
                if (ship.Sector != new SectorId(1) || selectedJump != Catalog.Home ||
                    presentedTransitions[(int)NoticeKind.Jump] != 1 || (laneRevealLeft == 0) != reducedMotion ||
                    Numerics.DistanceSquared(N(Unproject(Project(ship.Position))), ship.Position) > .01f ||
                    Vector2.DistanceSquared(camera, X(ship.Position)) > 1600)
                    throw new InvalidOperationException("The committed jump did not preserve immediate destination focus and picking.");
                captureNext = "28-lane-arrival";
                break;
            case 415: captureNext = "29-lane-midpoint"; break;
            case 422:
                if (laneRevealLeft != 0 || presentedTransitions[(int)NoticeKind.Dock] != 1 ||
                    presentedTransitions[(int)NoticeKind.Undock] != 1 || presentedTransitions[(int)NoticeKind.Jump] != 1)
                    throw new InvalidOperationException("Berth or jump replay failed to settle or repeated a committed cue.");
                captureNext = "30-lane-settled";
                break;
            case 424:
                Console.WriteLine($"Helm berth and lane controls presented one committed clamp, release and reveal; zero false confirmations. Reduced motion {reducedMotion}.");
                PrepareEscortProbe();
                break;
            case 445: ProbeClick(1167, 544); break;
            case 447: ProbeClick(1208, 633); break;
            case 449: ProbeClick(604, 697); break;
            case 451:
                if (campaign.Find(selectedShip) is not { Order: { Duty: Duty.Escort, Ward: { } guarded } } protecting ||
                    guarded != campaign.Flagship.Id || campaign.AssessWard(protecting).Condition != WardCondition.Ready)
                    throw new InvalidOperationException("Fleet did not commit the selected escort to the flagship.");
                captureNext = "31-named-ward";
                break;
            case 453: ProbeClick(740, 42); break;
            case 473:
                var battery = hotspots.Single(item => item.Label.StartsWith("BATTERY ·", StringComparison.Ordinal));
                ProbeClick(battery.Rect.Center.X, battery.Rect.Center.Y);
                break;
            case 475:
                if (campaign.AssessBattery(Catalog.Home).Policy != BatteryPolicy.HoldForAssaults)
                    throw new InvalidOperationException("Battery policy control did not authorize the defensive hold mode.");
                if (!Apply(new SetRelation(Banner.Cinder, Relation.War)).Ok)
                    throw new InvalidOperationException("The battery fixture could not put an attack in range.");
                var attacker = campaign.State.Ships.First(ship => ship.Banner == Banner.Cinder && ship.Hull == Hull.Escort);
                attacker.Sector = attacker.Next = Catalog.Home;
                attacker.Order = new(Duty.Assault, Catalog.Home, Catalog.Home);
                attacker.Position = new(-720, 30);
                attacker.Shield = 10;
                attacker.ShieldDelay = 600;
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.AssessBattery(Catalog.Home).NextStrikeSeconds != 2)
                    throw new InvalidOperationException("Battery reserve did not display the pending hostile assault.");
                captureNext = "32-battery-reserve";
                break;
            case 477:
                for (var tick = 0; tick < 2 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.AssessBattery(Catalog.Home) is not { NextStrikeSeconds: null, Interrupted: 1 })
                    throw new InvalidOperationException("Battery reserve did not display the interrupted hostile assault.");
                captureNext = "33-battery-interruption";
                break;
            case 479:
                Console.WriteLine("Fleet linked a crew escort to its named flagship and the station authorized a battery hold.");
                PrepareContractProbe();
                break;
            case 500: ProbeClick(860, 268); break;
            case 502: captureNext = "34-freight-offer"; break;
            case 504: ProbeClick(233, 691); break;
            case 506:
                if (campaign.Flagship.Freight is not { Phase: FreightPhase.AwaitingPickup, Terms.Units: 7 })
                    throw new InvalidOperationException("No funded seven-ton contract came from the Freight office.");
                ProbeClick(233, 691);
                break;
            case 508:
                if (campaign.Flagship.Freight is not { Phase: FreightPhase.Loaded } || campaign.Flagship.Cargo.Cells != 7)
                    throw new InvalidOperationException("The accepted freight did not load physical cargo.");
                captureNext = "35-freight-loaded";
                break;
            case 510: ProbeClick(1195, 789); break;
            case 512:
                campaign.Flagship.Position = campaign.GatePosition(Catalog.Home, new SectorId(1));
                selectedJump = new(1);
                JumpFromHelm();
                break;
            case 514:
                campaign.Flagship.Position = new(0, 104);
                campaign.Flagship.Velocity = Numerics.Zero;
                ToggleHelmBerth();
                break;
            case 535: ProbeClick(860, 268); break;
            case 537: ProbeClick(233, 691); break;
            case 539:
                if (campaign.Flagship.LastFreight is not { Outcome: FreightOutcome.Delivered } receipt ||
                    campaign.Local.Port?.Stock.Cells != 17 || campaign.Flagship.Cargo.Cells != 0 ||
                    campaign.Credits != probeEnvoyBalance - receipt.Terms.Purchase + receipt.Terms.Payout)
                    throw new InvalidOperationException("Delivery did not settle the exact freight in its receiving depot.");
                captureNext = "36-freight-delivered";
                break;
            case 541:
                Console.WriteLine("Station controls signed a funded lot, loaded seven tonnes, and paid the exact depot delivery once.");
                PreparePledgeProbe();
                break;
            case 562: ProbeClick(181, 502); break;
            case 564: captureNext = "37-corridor-proof-offers"; break;
            case 566: ProbeClick(626, 757); break;
            case 568:
                if (campaign.State.Progress.CorridorProof is not { Offer.Mode: CorridorEvidence.FrontierDelivery })
                    throw new InvalidOperationException("The Charter Office did not record the chosen physical proof.");
                campaign.At(new(1)).Port!.Owner = Banner.Vesper;
                campaign.At(new(4)).Controller = null;
                campaign.At(new(5)).HostileSeconds = 9;
                ChooseAtlasLayer(ChartLayer.Claims);
                Navigate(Deck.Atlas);
                break;
            case 589: ClickChartSector(new(1)); break;
            case 591: captureNext = "38-atlas-split-authority"; break;
            case 593: ClickChartSector(new(4)); break;
            case 595: captureNext = "39-atlas-unclaimed-port"; break;
            case 597: ClickChartSector(new(5)); break;
            case 599: captureNext = "40-atlas-hostile-signal"; break;
            case 600:
                ClickChartSector(new(7));
                if (selectedSector != new SectorId(7) || campaign.At(selectedSector).Port is not null)
                    throw new InvalidOperationException("The Atlas construction preview did not select an uncharted destination.");
                captureNext = "40a-atlas-anchor-costs";
                break;
            case 601:
                Console.WriteLine("Charters selected a named corridor proof. Atlas captured occupied, unclaimed and contested status independently of the port owner.");
                PrepareCrewPostingProbe();
                break;
            case 623: ProbeClick(1050, 313); break;
            case 625:
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.Find(selectedShip)?.Withdrawal is not { Phase: WithdrawalPhase.AtYard })
                    throw new InvalidOperationException("Fleet withdrawal did not enter the repair berth.");
                captureNext = "41-withdrawal-at-yard";
                break;
            case 627: ProbeClick(620, 788); break;
            case 629: ProbeClick(1050, 313); break;
            case 631:
                if (campaign.Find(selectedShip) is not { Withdrawal: null, Order.Duty: Duty.Haul } repaired || repaired.HitPoints != repaired.MaximumHull)
                    throw new InvalidOperationException("Repair and resume did not restore the crew's freight order.");
                ProbeClick(1050, 261);
                break;
            case 633: captureNext = "42-regional-posting-terms"; break;
            case 635: ProbeClick(1212, 429); break;
            case 637:
                if (campaign.Find(selectedShip) is not { Posting.Offer.Duty: PostingDuty.PacketCarrier })
                    throw new InvalidOperationException("Fleet did not commit the selected packet posting.");
                captureNext = "43-regional-posting-active";
                break;
            case 640:
                Save(announce: true);
                RunTicks(Campaign.StepTime, default);
                requestedSaveDigest = campaign.Digest();
                Save(announce: false);
                Restore();
                DrainSavePublisher();
                Restore();
                if (campaign.Digest() != requestedSaveDigest || lastSavedTick != campaign.State.Tick)
                    throw new InvalidOperationException("Queued manual and automatic save snapshots did not restore the latest request.");
                break;
            case 642:
                Console.WriteLine("Fleet withdrew, repaired, resumed and posted the carrier. Overlapping save requests reopened the latest completed tick.");
                PrepareContractProbe();
                if (!ProbeCommission(Hull.Hauler, Catalog.Home).Ok)
                    throw new InvalidOperationException("The blocked freight fixture could not commission a carrier.");
                var carrier = campaign.State.Ships[^1];
                if (!Apply(new Recruit(carrier.Id, carrier.RequiredCrew)).Ok)
                    throw new InvalidOperationException("The blocked freight fixture could not recruit its carrier.");
                carrier.Fuel = 0;
                Navigate(Deck.Station);
                break;
            case 664: ProbeClick(860, 268); break;
            case 666: ProbeClick(270, 322); break;
            case 668:
                var emptyCarrier = campaign.Find(freightCarrier ?? campaign.Flagship.Id);
                if (emptyCarrier is null || emptyCarrier.Id == campaign.Flagship.Id || emptyCarrier.Fuel != 0 ||
                    hotspots.LastOrDefault(item => item.Rect.Contains(new Point(233, 691))) is not { Enabled: false })
                    throw new InvalidOperationException("Freight did not display a disabled signing control for the unfueled crew.");
                var balance = campaign.Credits;
                ActivateAt(new Vector2(233, 691));
                if (emptyCarrier.Freight is not null || campaign.Credits != balance)
                    throw new InvalidOperationException("Clicking the disabled control changed the freight commitment or credits.");
                captureNext = "44-freight-insufficient-fuel";
                break;
            case 670:
                ProbeClick(564, 691);
                if (deck != Deck.Fleet || selectedShip != freightCarrier)
                    throw new InvalidOperationException("The blocked freight office did not open the selected crew's fleet record.");
                break;
            case 672:
                PreparePledgeProbe();
                break;
            case 692: ProbeClick(181, 502); break;
            case 694: ProbeClick(626, 757); break;
            case 696:
                if (campaign.State.Progress.CorridorProof is not { Offer: var pledged })
                    throw new InvalidOperationException("The changed-corridor fixture did not pledge its initial endpoints.");
                campaign.State.Progress.CampaignHolds = 12;
                campaign.At(pledged.Second).Port!.Owner = Banner.Vesper;
                if (campaign.QuoteCorridorProof(CorridorEvidence.FrontierDelivery) is not { } newQuote || newQuote == pledged ||
                    campaign.State.Progress.CorridorProof.Offer != pledged || !campaign.CanPledgeCorridorProof())
                    throw new InvalidOperationException("The changed corridor did not retain a pledge distinct from its new quote.");
                break;
            case 698:
                captureNext = "45-corridor-pledge-and-new-quote";
                break;
            case 700:
                ChooseAtlasLayer(ChartLayer.Claims);
                Navigate(Deck.Atlas);
                break;
            case 722: ClickChartSector(campaign.State.Progress.CorridorProof!.Offer.Second); break;
            case 724: captureNext = "46-atlas-pledged-relay-lost"; break;
            case 726:
                ProbeClick(1209, 829);
                if (deck != Deck.Charter || branch != Branch.Security)
                    throw new InvalidOperationException("The lost relay's Atlas action did not open the Security pledge.");
                break;
            case 748: ProbeClick(626, 757); break;
            case 750:
                if (campaign.State.Progress.CorridorProof is not { } replacement ||
                    campaign.QuoteCorridorProof(CorridorEvidence.FrontierDelivery) != replacement.Offer ||
                    campaign.State.Progress.CampaignHolds != 12 || replacement.SecondRecharged)
                    throw new InvalidOperationException("The displayed replacement did not clear the obsolete pledge and preserve its live hold.");
                Console.WriteLine("Freight blocked unfueled crews and opened their fleet record. The lost relay opened Security and let the Charter button replace the invalid pledge while preserving the hold.");
                PrepareBerthProbe();
                toastSeconds = 0;
                var originalClient = Window.ClientBounds;
                probeOriginalClient = new(originalClient.Width, originalClient.Height);
                ResizeProbeWindow(1280, 560);
                break;
            case 775:
                if (Window.ClientBounds is not { Width: 1280, Height: 560 } || viewport.Width < 1278)
                    throw new InvalidOperationException("The flight composition did not fill the wide native client.");
                var outside = new MouseState(-5, 350, 120, ButtonState.Pressed, ButtonState.Released,
                    ButtonState.Pressed, ButtonState.Released, ButtonState.Released);
                var originalZoom = desiredZoom;
                var originalHeading = campaign.Flagship.Heading;
                ReadInput(Campaign.StepTime, new KeyboardState(Keys.LeftShift), outside, true);
                if (cursor != cursorInitial || campaign.Flagship.FireCooldown != 0 ||
                    campaign.Flagship.Heading != originalHeading || originalZoom != desiredZoom)
                    throw new InvalidOperationException("The wide resize gutter sent pointer input to the active flight view.");
                ReadInput(Campaign.StepTime, new KeyboardState(Keys.F),
                    new MouseState(-5, 350, 120, ButtonState.Released, ButtonState.Released, ButtonState.Released,
                        ButtonState.Released, ButtonState.Released), true);
                if (campaign.Flagship.FireCooldown == 0)
                    throw new InvalidOperationException("The keyboard could not fire while the pointer was in a resize gutter.");
                captureNext = "47-resized-wide-cockpit";
                break;
            case 776:
                var menu = hotspots.Single(h => h.Label == "COMMAND MENU").Rect.Center;
                ReadInput(0, default, ProbePointer(menu.X, menu.Y, wheel: 120, left: ButtonState.Pressed), true);
                ReadInput(0, default, ProbePointer(menu.X, menu.Y, wheel: 120), true);
                break;
            case 777:
                var help = hotspots.Single(h => h.Label == "F10").Rect.Center;
                ReadInput(0, default, ProbePointer(help.X, help.Y, wheel: 120, left: ButtonState.Pressed), true);
                if (deck != Deck.Help)
                    throw new InvalidOperationException("The canvas-scale click did not open the handbook after the wide resize.");
                break;
            case 800: captureNext = "48-resized-wide-handbook"; break;
            case 802: ResizeProbeWindow(820, 700); break;
            case 825:
                if (Window.ClientBounds is not { Width: 820, Height: 700 } || viewport.Y <= 0)
                    throw new InvalidOperationException("The native client did not reach 820×700 with top and bottom gutters.");
                ReadInput(0, default, ProbePointer(495, -100, wheel: 120), true);
                ReadInput(0, default, ProbePointer(495, -100, wheel: 120, left: ButtonState.Pressed), true);
                if (deck != Deck.Help || cursor != cursorInitial)
                    throw new InvalidOperationException("The top gutter activated a control after the tall resize.");
                ReadInput(0, default, ProbePointer(495, 41, wheel: 120), true);
                ReadInput(0, default, ProbePointer(495, 41, wheel: 120, left: ButtonState.Pressed), true);
                if (deck != Deck.Atlas)
                    throw new InvalidOperationException("The canvas-scale click did not open the Atlas after the tall resize.");
                break;
            case 846:
                if (!stackedAtlas || !atlasDossier || hotspots.All(item => item.Label != "OPEN STATION RECORD"))
                    throw new InvalidOperationException("The tall Atlas did not show its chart and sector inspector together.");
                ReadInput(0, default, ProbePointer(880, 161, wheel: 120), true);
                ReadInput(0, default, ProbePointer(880, 161, wheel: 120, left: ButtonState.Pressed), true);
                if (atlasDossier) throw new InvalidOperationException("The tall inspector could not enlarge its context chart.");
                break;
            case 848: captureNext = "49-resized-tall-atlas"; break;
            case 849:
                if (hotspots.Any(item => item.Label == "OPEN STATION RECORD"))
                    throw new InvalidOperationException("The tall full chart exposed a hidden inspector action.");
                ReadInput(0, default, ProbePointer(880, 161, wheel: 120), true);
                ReadInput(0, default, ProbePointer(880, 161, wheel: 120, left: ButtonState.Pressed), true);
                if (!atlasDossier) throw new InvalidOperationException("The tall chart could not open its sector inspector.");
                break;
            case 850: captureNext = "49b-resized-tall-inspector"; break;
            case 851:
                var contextNode = MapPoint(new(1));
                if (!hotspots.Any(item => item.Label == "OPEN STATION RECORD") ||
                    !hotspots.Any(item => item.Rect.Contains(contextNode.ToPoint())))
                    throw new InvalidOperationException("The tall dossier lost its context map or the station record entry point.");
                ReadInput(0, default, ProbePointer((int)contextNode.X, (int)contextNode.Y, wheel: 120), true);
                ReadInput(0, default, ProbePointer((int)contextNode.X, (int)contextNode.Y, wheel: 120, left: ButtonState.Pressed), true);
                if (selectedSector != new SectorId(1) || !atlasDossier || deck != Deck.Atlas)
                    throw new InvalidOperationException("The tall dossier did not accept a click on the smaller context chart.");
                break;
            case 853:
                Console.WriteLine("Resized to 1280×560 and 820×700. Gutters ignored aim, clicks and the wheel; the wide handbook and tall chart/inspector opened from mapped canvas clicks.");
                ResizeProbeWindow(probeOriginalClient.X, probeOriginalClient.Y);
                PrepareBerthProbe();
                campaign.Flagship.Position = new(90, -51);
                campaign.Flagship.Cargo = new(Ore: 20);
                var homePort = campaign.Local.Port!;
                homePort.Stock = homePort.Stock.Add(Material.Cells, -homePort.Stock.Cells);
                homePort.SupplySeconds = 4;
                camera = X(campaign.Flagship.Position);
                desiredZoom = zoom = 1.06f;
                break;
            case 873:
                if (!berthCuePresented || !berthRangePresented || !hotspots.Any(item => item.Enabled && item.Rect == DockAction) ||
                    FlightSafe.Intersects(DockAction))
                    throw new InvalidOperationException("The close berth lost its physical or dock-ready cue, or covered the flight region with the dock button.");
                captureNext = "50-close-berth-approach";
                break;
            case 874:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.C), default, true);
                captureNext = "50a-locked-gate-at-berth";
                break;
            case 875:
                var dockAtGate = hotspots.Single(item => item.Label == "LOCAL DOCK" && item.Enabled);
                if (!hotspots.Any(item => item.Label.EndsWith("U TO JUMP ENVELOPE", StringComparison.Ordinal)))
                    throw new InvalidOperationException("The berth suppressed the locked gate's bearing and range instruments.");
                ProbeClick(dockAtGate.Rect.Center.X, dockAtGate.Rect.Center.Y);
                if (deck != Deck.Station || !campaign.Flagship.Docked)
                    throw new InvalidOperationException("The cockpit HUD did not dock at the visible berth.");
                break;
            case 898:
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Down), default, true);
                if (focus < 0 || !hotspots[focus].Rect.Contains(new Point(780, 161)))
                    throw new InvalidOperationException("The first keyboard focus did not reach the selected Exchange tab.");
                captureNext = "51-exchange-keyboard-focus";
                break;
            case 900:
                ProbeKeyboardSale();
                Console.WriteLine($"Kept a physical berth cue on close approach. Opened the berth from the HUD and sold {campaign.State.Progress.Sold} t after focusing Sell Hold with Page Down.");
                PrepareAnchorProbe();
                break;
            case 923:
                if (campaign.AssessAnchor(campaign.Flagship.Sector) is not { Distance: 800, InRange: false } ||
                    hotspots.LastOrDefault(item => item.Rect.Contains(new Point(875, 689))) is not { Enabled: false })
                    throw new InvalidOperationException("Construction did not disclose the range and withhold deployment at the distant anchor.");
                captureNext = "52-anchor-out-of-range";
                break;
            case 925:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "LOCATE ANCHOR")
                    throw new InvalidOperationException("Page Down did not focus the high-priority approach to the anchor.");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                break;
            case 950:
                if (deck != Deck.Cockpit || constructionAnchor != campaign.Flagship.Sector || !anchorRangePresented)
                    throw new InvalidOperationException("Locate Anchor did not show the in-world bearing and range in the cockpit.");
                captureNext = "53-anchor-bearing";
                break;
            case 952:
                campaign.Flagship.Position = new(Campaign.AnchorRange, 0);
                campaign.Flagship.Velocity = new(0, Campaign.AnchorSpeed + 1);
                service = ServicePage.Exchange;
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.F4), default, true);
                if (deck != Deck.Station || service != ServicePage.Facilities)
                    throw new InvalidOperationException("F4 on a marked anchor did not open its deployment facilities.");
                break;
            case 976:
                if (campaign.AssessAnchor(campaign.Flagship.Sector) is not { InRange: true, BelowSpeedLimit: false } ||
                    hotspots.LastOrDefault(item => item.Rect.Contains(new Point(875, 689))) is not { Enabled: false })
                    throw new InvalidOperationException("Construction at the range edge allowed a ship with excess drift.");
                campaign.Flagship.Velocity = new(0, Campaign.AnchorSpeed);
                break;
            case 978: ProbeClick(875, 689); break;
            case 980:
                if (campaign.Local.Port is not { Owner: Banner.Freehold } built || !built.Has(Facility.Relay) || campaign.Flagship.Cargo.Total != 0)
                    throw new InvalidOperationException("The same orbital kit could not build at the actual range and velocity limits.");
                if (campaign.Supplied(campaign.Flagship.Sector) || !toast.Contains("Store Flux cells", StringComparison.Ordinal) ||
                    !hotspots.Any(item => item is { Enabled: true, Label: "DOCK TO SUPPLY [F1]" }))
                    throw new InvalidOperationException("The relay installation did not disclose the unpowered state and next action.");
                Console.WriteLine("Facilities showed the unbuilt anchor's range and drift. Locate Anchor produced a cockpit bearing, and the physical kit built at the exact limits.");
                captureNext = "86-relay-installed-unpowered";
                break;
            case 982:
                PrepareRescueProbe();
                break;
            case 1004:
                RunTicks(Campaign.StepTime, default);
                if (campaign.State.Progress.LastRecovery is not { LostShip: "Tin Finch", LostAt.Value: 1, CargoAboard: 14, Acknowledged: false } recovery ||
                    campaign.CanUndoRefit(campaign.Flagship.Id) || campaign.Flagship.ModuleWear != null ||
                    recovery.Refuge != Catalog.Home || deck != Deck.Recovery || selectedSector != Catalog.Home || constructionAnchor is not null)
                    throw new InvalidOperationException("Flagship loss in Atlas did not preserve and show the correct rescue.");
                Save(announce: false);
                DrainSavePublisher();
                Navigate(Deck.Atlas);
                Restore();
                if (deck != Deck.Recovery || campaign.State.Progress.LastRecovery != recovery)
                    throw new InvalidOperationException("Reopening dropped or bypassed an unacknowledged rescue.");
                break;
            case 1027: captureNext = "54-flagship-rescue"; break;
            case 1030:
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Station || campaign.Flagship.Cargo.Total != 0 || campaign.Credits != probeEnvoyBalance ||
                    campaign.State.Progress.LastRecovery is not { Acknowledged: true })
                    throw new InvalidOperationException("Acknowledging the rescue did not reach the correct loaner berth and balance.");
                Save(announce: false);
                DrainSavePublisher();
                Restore();
                if (deck != Deck.Station || campaign.State.Progress.LastRecovery is not { Acknowledged: true })
                    throw new InvalidOperationException("Reopening the acknowledged receipt showed the rescue a second time.");
                Console.WriteLine("A real bolt destroyed the flagship while Atlas was open. Rescue survived save and restore, then Enter resumed at the refuge berth exactly once.");
                PrepareHostedYardProbe();
                break;
            case 1053:
                ProbeClick(620, 787);
                if (campaign.Flagship.HitPoints != campaign.Flagship.MaximumHull || campaign.Local.Port?.Stock.Alloy >= 60)
                    throw new InvalidOperationException("The hosted Fleet repair did not consume alloy and restore the ship.");
                ProbeClick(740, 41);
                break;
            case 1076: ProbeClick(1125, 160); break;
            case 1078: captureNext = "55-hosted-yard"; break;
            case 1080:
                ProbeClick(875, 552);
                if (campaign.Local.Port?.Build is not { Hull: Hull.Escort, Buyer: Banner.Freehold, Phase: YardPhase.Building })
                    throw new InvalidOperationException("The hosted yard did not start the paid guest hull.");
                for (var tick = 0; tick < 25 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                break;
            case 1084: ProbeClick(1200, 692); break;
            case 1107: ProbeClick(909, 697); break;
            case 1109:
                if (campaign.Find(selectedShip) is not { Banner: Banner.Freehold, Hull: Hull.Escort } guest || guest.Crew != guest.RequiredCrew ||
                    guest is not { Voyage: Voyage.Idle, Status: "Crew ready" })
                    throw new InvalidOperationException("The hosted ship did not clear its shortfall immediately after recruitment.");
                Console.WriteLine("Hosted services repaired a hull and built and crewed a paid Freehold escort at the foreign berth.");
                captureNext = "56-hosted-crew-ready";
                break;
            case 1110:
                var remoteShip = campaign.Find(selectedShip)!;
                remoteShip.Sector = remoteShip.Next = Catalog.Home;
                break;
            case 1111:
                ProbeClick(1195, 699);
                if (toastGood || !toast.Contains("same sector", StringComparison.Ordinal) || ToastBounds().Top < 843 ||
                    hotspots.Any(item => item.Rect.Intersects(ToastBounds())))
                    throw new InvalidOperationException("The remote helm denial did not fit the status area beneath Fleet.");
                captureNext = "57-fleet-feedback";
                break;
            case 1113:
                Navigate(Deck.Cockpit);
                if (FlightSafe.Intersects(ToastBounds()) || ToastBounds().Bottom > 733 + FlightHudOffset)
                    throw new InvalidOperationException("The cockpit status area crossed the flight or instrument panel.");
                captureNext = "58-flight-feedback";
                break;
            case 1115:
                Console.WriteLine("The real remote helm rejection fit in the Fleet footer and cockpit status band without covering controls or flight instruments.");
                var staged = campaign.Find(selectedShip)!;
                staged.Sector = staged.Next = campaign.Flagship.Sector;
                if (!Apply(new Assign(staged.Id, new(Duty.Assault, staged.Sector, staged.Sector, Material.Ore, false))).Ok)
                    throw new InvalidOperationException("The Fleet scheduler rejected a staged assault during peace.");
                SelectShip(staged);
                RunTicks(Campaign.StepTime, default);
                probeEnvoyBalance = campaign.Credits;
                toastSeconds = 0;
                Navigate(Deck.Fleet);
                break;
            case 1138:
                if (campaign.Find(selectedShip) is not { Assault: null } peaceShip || campaign.AssaultAwaitingWar(peaceShip) != Banner.Vesper)
                    throw new InvalidOperationException("The staged assault did not identify the peace-time restriction.");
                var targetControls = hotspots.Where(h => h.Enabled && h.Rect.Top == 615).ToArray();
                if (targetControls is not [{ Label: "<" }, { Label: ">" }])
                    throw new InvalidOperationException("The assault draft did not isolate the selectable target sector.");
                captureNext = "59-assault-staged-at-peace";
                break;
            case 1140:
                ProbeClick(1195, 786);
                if (deck != Deck.Atlas || postureDraft is not { Target: Relation.War, Banner: Banner.Vesper } stagedReview ||
                    stagedReview.Market != campaign.Find(selectedShip)?.Sector ||
                    campaign.Credits != probeEnvoyBalance || campaign.Between(Banner.Freehold, Banner.Vesper) == Relation.War)
                    throw new InvalidOperationException("Review Diplomacy did not show the intended war terms without enacting them.");
                break;
            case 1163: captureNext = "60-assault-diplomacy-review"; break;
            case 1164:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "CONFIRM WAR" ||
                    campaign.Between(Banner.Freehold, Banner.Vesper) == Relation.War || campaign.Credits != probeEnvoyBalance)
                    throw new InvalidOperationException("Page Down did not focus the war authorization without changing posture or credits.");
                break;
            case 1165:
                ProbeClick(1115, 730);
                if (postureDraft is not null || campaign.Credits != probeEnvoyBalance || campaign.Between(Banner.Freehold, Banner.Vesper) == Relation.War)
                    throw new InvalidOperationException("Cancelling Fleet's war review changed the posture or treasury.");
                Console.WriteLine("The staged assault named the neutral faction and opened its exact war terms without starting a war or charging credits.");
                campaign = Campaign.Legacy();
                var awardIndex = Enumerable.Range(0, Campaign.Charters.Count).Single(i => Campaign.Charters[i].Name == "Freehold corridor");
                var awardBit = 1UL << awardIndex;
                campaign.State.Progress.Earned = (awardBit << 1) - 1;
                campaign.State.Progress.Settled = awardBit - 1;
                campaign.Local.CivilianSpend = 0;
                campaign.Local.Port!.Funds = 1100;
                probeEnvoyBalance = campaign.Credits;
                branch = Branch.Security;
                Navigate(Deck.Charter);
                break;
            case 1188: captureNext = "61-civic-charter-backing"; break;
            case 1190:
                ProbeClick(194, 785);
                if (!toastGood || !toast.Contains("740 cr from Home treasury", StringComparison.Ordinal) ||
                    campaign.Local.Port is not { Funds: 360 } || campaign.Credits != probeEnvoyBalance + 740)
                    throw new InvalidOperationException("The visible Charter Office could not settle an earned award from eligible Home treasury funds.");
                captureNext = "62-charter-backed-redeemed";
                break;
            case 1192:
                Console.WriteLine("The Charter Office disclosed Home backing and the ordinary redemption control settled a real 740 cr from the port when the civic reserve was empty.");
                campaign = Campaign.Legacy();
                for (var i = 0; i < 10; i++)
                    campaign.State.Ships.Add(new()
                    {
                        Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Rig, Name = $"Wren test {i + 1}",
                        Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Rig),
                        HitPoints = Catalog.Ship(Hull.Rig).HullPoints, Crew = Catalog.Ship(Hull.Rig).Crew,
                        Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
                    });
                SelectShip(campaign.Flagship);
                toastSeconds = 0;
                Navigate(Deck.Fleet);
                break;
            case 1215: ProbeClick(331, 806); break;
            case 1217:
                if (fleetOffset != 1 || OwnedFleet().Length != 11)
                    throw new InvalidOperationException("Fleet did not advance to the second registry slice before the loss.");
                focus = hotspots.FindIndex(item => item.Label == "LOCATE ON ATLAS");
                captureNext = "63-fleet-second-slice";
                break;
            case 1219: OwnedFleet()[^1].HitPoints = 0; break;
            case 1221:
                if (focus < 0 || hotspots[focus].Label != "LOCATE ON ATLAS")
                    throw new InvalidOperationException("Removing a roster row moved focus to a different action.");
                captureNext = "64-fleet-after-loss";
                break;
            case 1223:
                focus = -1;
                ReadInput(0, default, default, true);
                for (var step = 0; step < hotspots.Count &&
                    (focus < 0 || !hotspots[focus].Rect.Contains(new Point(244, 327))); step++)
                {
                    ReadInput(0, new KeyboardState(Keys.Down), default, true);
                    ReadInput(0, default, default, true);
                }
                if (focus < 0 || !hotspots[focus].Rect.Contains(new Point(244, 327)))
                    throw new InvalidOperationException("Keyboard navigation could not reach the first Fleet registry row.");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (fleetOffset != 0 || OwnedFleet().Length != 10 || selectedShip != campaign.Flagship.Id)
                    throw new InvalidOperationException("A lost hull left the flagship hidden behind an unreachable registry slice.");
                Console.WriteLine("Losing a hull on the second Fleet slice restored the first row and Down and Enter selected the flagship.");
                campaign = Campaign.Legacy();
                campaign.State.Progress.Sold = Campaign.FirstSaleTons;
                var morrow = new SectorId(4);
                campaign.At(morrow).Port = new() { Owner = Banner.Freehold };
                campaign.Flagship.Sector = campaign.Flagship.Next = morrow;
                SetKilnApproach(618);
                ChooseAtlasLayer(ChartLayer.Claims);
                selectedSector = new(8);
                Navigate(Deck.Atlas);
                break;
            case 1246: ProbeClick(1200, 790); break;
            case 1269:
                if (!lockedGateCuePresented || !FlightInstruction(campaign.Flagship, campaign.Local).Hint.StartsWith("618 U TO GATE", StringComparison.Ordinal))
                    throw new InvalidOperationException("The Atlas-selected gate or its range was hidden on the far approach from Morrow.");
                captureNext = "65-kiln-gate-far-bearing";
                break;
            case 1271: SetKilnApproach(79); break;
            case 1294:
                if (!lockedGateCuePresented || !FlightInstruction(campaign.Flagship, campaign.Local).Hint.StartsWith("79 U TO GATE", StringComparison.Ordinal))
                    throw new InvalidOperationException("The selected gate lost its cue while closing in on Kiln Meridian.");
                JumpFromHelm();
                if (toastGood || !toast.Contains("79 u to go", StringComparison.Ordinal))
                    throw new InvalidOperationException("The cockpit jump cue disagreed with the command's range check.");
                captureNext = "66-kiln-gate-near-bearing";
                break;
            case 1296:
                SetKilnApproach(-1);
                JumpFromHelm();
                if (campaign.Flagship.Sector != new SectorId(8) || laneLocked)
                    throw new InvalidOperationException("Entering the real gate ring did not complete the jump and release the old lock.");
                Console.WriteLine("Atlas lock kept the selected Kiln gate visible at 618 u and 79 u to go. J used the same range and the lane jumped on arrival.");
                Navigate(Deck.Help);
                break;
            case 1318: captureNext = "66a-flight-handbook"; break;
            case 1319: Navigate(Deck.Settings); break;
            case 1320:
                if (CompactWorkspace)
                {
                    var audioPage = hotspots.Single(item => item.Label == "SETTINGS AUDIO PAGE").Rect.Center;
                    ReadInput(0, default, ProbePointer(audioPage.X, audioPage.Y, 0), true);
                    ReadInput(0, default, ProbePointer(audioPage.X, audioPage.Y, 0, ButtonState.Pressed), true);
                }
                break;
            case 1321:
                focus = hotspots.FindIndex(item => item.Label == "MASTER");
                if (focus < 0) throw new InvalidOperationException("Settings could not focus its Master mixer control.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Right), default, true);
                if (focus < 0 || hotspots[focus].Label != "EFFECTS")
                    throw new InvalidOperationException("Right did not move across matching controls in the same row.");
                var beforeMix = settings.EffectsLevel;
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.LeftShift, Keys.Left), default, true);
                if (focus < 0 || hotspots[focus].Label != "EFFECTS" || Math.Abs(settings.EffectsLevel - (beforeMix - .05f)) > .001f)
                    throw new InvalidOperationException("Shift+Left did not adjust the selected level while keeping focus.");
                var slider = hotspots[focus].Rect;
                ProbeClick(slider.Center.X, slider.Center.Y);
                if (settings.EffectsLevel is < .48f or > .52f)
                    throw new InvalidOperationException("The pointer did not set the mixer position.");
                Console.WriteLine("Fleet retained focus across reflow. Right moved from Master to Effects, Shift+Left reduced Effects by five points, and the pointer set its position.");
                campaign.State.Progress.Won = true;
                campaign.State.Progress.Earned |= 1;
                campaign.State.Progress.CampaignHolds = campaign.QuoteRatification(campaign.State.RatificationPath).HoldSeconds;
                campaign.State.Progress.Earned |= 1UL << Campaign.RatificationAward;
                campaign.State.Progress.CorridorProof = new(new(CorridorEvidence.ReserveEndurance, new(5), new(8)),
                    FirstRecharged: true, SecondRecharged: true);
                branch = Branch.Security;
                probeEnvoyBalance = campaign.Credits;
                Navigate(Deck.Charter);
                break;
            case 1342: captureNext = "67-file-ratification-and-proof"; break;
            case 1344:
                if (hotspots.All(item => item.Label != "CLAIM BLUEPRINT"))
                    throw new InvalidOperationException("The completed proof did not offer a direct ratification action.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "CLAIM BLUEPRINT" || !campaign.CanFileRatification)
                    throw new InvalidOperationException("Page Down did not focus the unfiled charter action.");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (!toastGood || campaign.CanFileRatification || campaign.Credits != probeEnvoyBalance ||
                    (campaign.State.Progress.Settled & 1) != 0)
                    throw new InvalidOperationException("The filing action altered credits or settled an unrelated commission.");
                captureNext = "68-ratification-filed";
                break;
            case 1346:
                Console.WriteLine("Charters displayed the completed Reserve Endurance endpoints and filed only the ratification with credits unchanged.");
                campaign.Flagship.Sector = campaign.Flagship.Next = new SectorId(4);
                toastSeconds = 0;
                Navigate(Deck.Cockpit);
                SetBerthApproach(480);
                break;
            case 1369:
                var farBerth = campaign.Flagship.Position;
                var ringPoint = Project(Numerics.Normalize(farBerth) * Campaign.BerthRadius);
                if (berthCuePresented || berthRangePresented != BerthMarkerOnscreen(ringPoint) ||
                    (!berthRangePresented && !sortieTargetPresented) || GapToBerthRing(farBerth.Length()) != 334)
                    throw new InvalidOperationException($"The out-of-frame Morrow berth did not get a bounded bearing at 480 u. " +
                        $"Cue {berthCuePresented}, range {berthRangePresented}, waypoint {sortieTargetPresented}; " +
                        $"station {Project(Numerics.Zero)}, pilot {Project(campaign.Flagship.Position)}, safe {FlightSafe}.");
                captureNext = "69-morrow-berth-bearing";
                break;
            case 1371: SetBerthApproach(248); break;
            case 1394:
                if (!berthRangePresented || GapToBerthRing(campaign.Flagship.Position.Length()) != 102)
                    throw new InvalidOperationException($"Closing to 248 u did not retain the Morrow berth range. " +
                        $"Range {campaign.Flagship.Position.Length():0}, docked {campaign.Flagship.Docked}, " +
                        $"shown {ShowDockAction(campaign.Flagship, campaign.Local)}, access {campaign.Accessible(Banner.Freehold, campaign.Local.Id)}.");
                captureNext = "70-morrow-berth-close";
                break;
            case 1396:
                Console.WriteLine("The Morrow berth kept an in-bounds cue at both approach distances with the full station outside safe bounds.");
                Console.WriteLine("Morrow's 480 and 248 U center ranges showed actual 334 and 102 U ring gaps. The near scene marker attached to the visible boundary and the clipped cases kept an offscreen bearing.");
                campaign = Campaign.Legacy();
                var tradingShip = campaign.Flagship;
                tradingShip.Docked = true;
                tradingShip.Cargo = new(Ore: tradingShip.Capacity - 3);
                campaign.Local.Port!.MarketStock = new(Ore: 10);
                selectedSector = Catalog.Home;
                commodity = Material.Ore;
                maxMarketLot = false;
                freightBoard = false;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
                break;
            case 1404:
                var maxLot = hotspots.Single(item => item.Label == "MAX").Rect.Center;
                ProbeClick(maxLot.X, maxLot.Y);
                break;
            case 1408:
                probeEnvoyBalance = campaign.Credits;
                var buyQuote = campaign.TradeQuote(Catalog.Home, Material.Ore, 3);
                var buyLot = hotspots.Single(h => h.Label == "BUY").Rect.Center;
                ProbeClick(buyLot.X, buyLot.Y);
                if (campaign.Flagship.Cargo.Total != campaign.Flagship.Capacity ||
                    campaign.Local.Port!.MarketStock.Ore != 7 || campaign.Credits != probeEnvoyBalance - buyQuote)
                    throw new InvalidOperationException("MAX purchase did not settle exactly the available three tons of hold space.");
                captureNext = "71-market-max-full-hold";
                break;
            case 1412:
                if (hotspots.Single(h => h.Label == "BUY").Enabled)
                    throw new InvalidOperationException("MAX offered a purchase against a full hold.");
                if (hotspots.Single(h => h.Label == "SELL") is not { Enabled: true })
                    throw new InvalidOperationException("MAX lost a funded sale when buy became unavailable.");
                var sellLot = hotspots.Single(h => h.Label == "SELL").Rect.Center;
                ProbeClick(sellLot.X, sellLot.Y);
                if (campaign.Flagship.Cargo.Total != 1 || campaign.Local.Port!.MarketStock.Ore != 26)
                    throw new InvalidOperationException("MAX sale ignored buyer intake or sold the final unmatched ton.");
                Console.WriteLine("The Max ticket bought the three tons that fit, disabled buying at 20/20 t, then sold exactly 19 t of open buyer intake.");
                captureNext = "72-market-max-sale";
                break;
            case 1416:
                if (hotspots.Single(h => h.Label == "SELL HOLD").Enabled)
                    throw new InvalidOperationException("Sell Hold was enabled after the only carried commodity maxed out buyer storage.");
                break;
            case 1420:
                var hull = campaign.Flagship;
                foreach (var variant in new[] { Hull.Frigate, Hull.Capital })
                {
                    var plate = art.Ship(hull.Banner, variant);
                    if (plate.Width != Procedural.EngineeringTextureSize || plate.Height != Procedural.EngineeringTextureSize)
                        throw new InvalidOperationException("The engineering plate did not use the refit-resolution hull texture.");
                }
                hull.Hull = Hull.Frigate;
                hull.Fit = Catalog.DefaultFit(hull.Hull);
                SelectShip(hull);
                Navigate(Deck.Fleet);
                break;
            case 1422:
                ProbeClick(911, 785);
                slot = Slot.Gun;
                break;
            case 1423: captureNext = "73-frigate-hardpoint"; break;
            case 1425:
                campaign.Flagship.Hull = Hull.Capital;
                campaign.Flagship.Fit = Catalog.DefaultFit(Hull.Capital);
                Navigate(Deck.Fleet);
                break;
            case 1427:
                ProbeClick(911, 785);
                slot = Slot.Plant;
                break;
            case 1428: captureNext = "74-capital-hardpoint"; break;
            case 1431:
                Console.WriteLine("Frigate and capital each drew a high-resolution refit hull plate and the selected hardpoint.");
                ResizeProbeWindow(820, 700);
                break;
            case 1440:
                if (!portraitConsole || consolePane != ConsolePane.Overview)
                    throw new InvalidOperationException("Tall station did not show its overview with an adaptive pane control.");
                ReadInput(0, default, ProbePointer(1003, 196, wheel: 120, left: ButtonState.Pressed), true);
                if (consolePane != ConsolePane.Main) throw new InvalidOperationException("Tall workspace toggle did not activate.");
                break;
            case 1443:
                if (!hotspots.Any(item => item.Label == "INSTALL") || hotspots.Any(item => item.Label == "DEPART BERTH"))
                    throw new InvalidOperationException("Workspace exposed a hidden berth action or lost the fitting option.");
                captureNext = "75-tall-fitting-workspace";
                break;
            case 1446:
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Right), default, true);
                if (focus < 0 || hotspots[focus].Label != "HULL PREVIEW")
                    throw new InvalidOperationException("Keyboard focus did not move from the workspace to the visible hull preview.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (consolePane != ConsolePane.Sidebar) throw new InvalidOperationException("Tall preview toggle did not activate by keyboard.");
                break;
            case 1449:
                if (!hotspots.Any(item => item.Label == "DEPART BERTH") || hotspots.Any(item => item.Label == "INSTALL"))
                    throw new InvalidOperationException("Tall preview exposed a hidden fitting action or lost the berth command.");
                captureNext = "76-tall-hull-preview";
                break;
            case 1450:
                var shipBeforePreview = campaign.Find(selectedShip) ?? campaign.Flagship;
                var fitBeforePreview = shipBeforePreview.Fit;
                var compare = hotspots.Single(item => item.Label == "COMPARE NEXT MODULE").Rect.Center;
                lastMouse = ProbePointer(compare.X, compare.Y, 120);
                ReadInput(0, default, ProbePointer(compare.X, compare.Y, 120, left: ButtonState.Pressed), true);
                if (fittingPreview is not { } viewed || Catalog.Part(viewed).Slot != slot || shipBeforePreview.Fit != fitBeforePreview)
                    throw new InvalidOperationException("The expanded fittings view did not stage a real comparison without installing it.");
                captureNext = "76a-tall-hull-comparison";
                break;
            case 1451:
                Console.WriteLine("Tall console separated overview, workspace and hull preview. Pointer and keyboard navigation retained only visible fitting and berth actions.");
                ResizeProbeWindow(1280, 560);
                break;
            case 1465:
                if (!landscapeConsole) throw new InvalidOperationException("Wide station did not present its side service controls.");
                ReadInput(0, default, ProbePointer(780, 161, wheel: 120), true);
                ReadInput(0, default, ProbePointer(780, 161, wheel: 120, left: ButtonState.Pressed), true);
                if (service != ServicePage.Exchange) throw new InvalidOperationException("The wide service rail did not open Exchange.");
                captureNext = "77-wide-station-workspace";
                break;
            case 1469:
                Console.WriteLine("Wide station mapped the side service rail to the original Exchange action.");
                ResizeProbeWindow(probeOriginalClient.X, probeOriginalClient.Y);
                PrepareStressView();
                var war = campaign.Execute(new SetRelation(Banner.Cinder, Relation.War));
                if (!war.Ok) throw new InvalidOperationException($"Could not establish hostile tactical case: {war.Message}");
                break;
            case 1473:
                if (tacticalView.Hostiles == 0 || !highlightedHostile || priorityReadout.IsEmpty ||
                    !FlightSafe.Contains(priorityReadout) || contactGroups.Any(group => group.Box.Intersects(priorityReadout)) ||
                    nearestHostile is { } contact && contact.Id != priorityTarget && nearestHostileTip is null)
                    throw new InvalidOperationException("The tactical field did not give its priority hostile a clear, on-screen readout.");
                Console.WriteLine($"Tactical positive control classified {tacticalView.Hostiles} actual enemy contacts and gave the bracketed threat its own spatial readout.");
                captureNext = "78-tactical-hostile-priority";
                break;
            case 1478:
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                campaign.Flagship.Cargo = new(Ore: 15);
                campaign.Local.Port!.MarketStock = new(Ore: 1);
                selectedSector = Catalog.Home;
                commodity = Material.Ore;
                marketQuantity = 5;
                maxMarketLot = false;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
                break;
            case 1480:
                focus = hotspots.FindIndex(item => item.Label == $"SELECT {Campaign.MaterialName(Material.Cells)}");
                if (focus < 0) throw new InvalidOperationException("The Flux cells selection was unavailable by keyboard.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                break;
            case 1481:
                if (commodity != Material.Cells || focus < 0 || hotspots[focus].Label != $"SELECT {Campaign.MaterialName(Material.Cells)}")
                    throw new InvalidOperationException("Commodity focus reset when its selection changed.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Down), default, true);
                if (focus < 0 || hotspots[focus].Label != $"SELECT {Campaign.MaterialName(Material.Relics)}")
                    throw new InvalidOperationException("Arrow movement did not continue from the selected commodity row.");
                commodity = Material.Ore;
                Console.WriteLine("Selecting Flux cells kept its focus, and Down moved to the following Relics row.");
                break;
            case 1482:
                focus = hotspots.FindIndex(hotspot => hotspot is { Label: "SELL", Enabled: true });
                if (focus < 0) throw new InvalidOperationException("The first sale had no enabled control.");
                probeEnvoyBalance = campaign.TradeQuote(Catalog.Home, Material.Ore, -5);
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Flagship.Cargo.Ore != 10)
                    throw new InvalidOperationException("The first keyboard sale did not settle five tons.");
                break;
            case 1485:
                if (campaign.TradeQuote(Catalog.Home, Material.Ore, -5) == probeEnvoyBalance ||
                    focus < 0 || hotspots[focus] is not { Label: "SELL", Enabled: true })
                    throw new InvalidOperationException("Sell focus did not survive an actual quote change.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Flagship.Cargo.Ore != 5)
                    throw new InvalidOperationException("A second keyboard sale required refocusing the ticket.");
                Console.WriteLine("Sell kept focus while its quote changed and accepted a second keyboard sale.");
                break;
            case 1488:
                campaign.Local.Port!.Facilities |= Facilities.Relay;
                campaign.Local.Port.SupplySeconds = 0;
                campaign.Local.Port.Stock = default;
                service = ServicePage.Facilities;
                break;
            case 1490:
                if (hotspots.Single(hotspot => hotspot.Rect.Contains(new Point(880, 688))).Label != "OFFLINE")
                    throw new InvalidOperationException("Facilities showed an intact but unpowered relay as online.");
                captureNext = "79-facilities-relay-offline";
                break;
            case 1492:
                campaign.Local.Port!.SupplySeconds = 12;
                break;
            case 1494:
                if (hotspots.Single(hotspot => hotspot.Rect.Contains(new Point(880, 688))).Label != "ONLINE")
                    throw new InvalidOperationException("Facilities failed to recognize the charged relay.");
                Console.WriteLine("Facilities states separated a depleted installed relay from a charged installation.");
                break;
            case 1496:
                campaign = Campaign.Legacy();
                campaign.Of(Banner.Freehold).Credits = 1200;
                campaign.Local.Port!.Stock = new(Alloy: 12, Cells: 8);
                if (!ProbeCommission(Hull.Rig, Catalog.Home).Ok)
                    throw new InvalidOperationException("Could not commission the keyboard hire fixture.");
                SelectShip(campaign.State.Ships[^1]);
                Navigate(Deck.Fleet);
                break;
            case 1501:
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "RECRUIT CREW" || campaign.Find(selectedShip)?.Crew != 0)
                    throw new InvalidOperationException("Page Down must focus Recruit Crew without hiring.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                break;
            case 1504:
                if (focus < 0 || hotspots[focus] is not { Enabled: true, Label: "TRANSMIT ORDER" })
                    throw new InvalidOperationException("Hiring the last crew did not focus the newly available order action.");
                captureNext = "80-fleet-recruit-focus-handoff";
                ReadInput(0, default, default, true);
                break;
            case 1507:
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Find(selectedShip)?.Order.Duty != Duty.Mine)
                    throw new InvalidOperationException("Enter did not transmit the selected mining order after hire.");
                captureNext = "84-fleet-depot-delivery";
                break;
            case 1509:
                var depot = hotspots.Single(item => item.Label == "VIEW DELIVERY DEPOT");
                ProbeClick(depot.Rect.Center.X, depot.Rect.Center.Y);
                if (deck != Deck.Station || service != ServicePage.Exchange || selectedSector != Catalog.Home || commodity != Material.Ore)
                    throw new InvalidOperationException("The unpaid mining order did not open its freight recipient and own commodity.");
                Navigate(Deck.Fleet);
                var hired = campaign.Find(selectedShip)!;
                hired.Crew = 0;
                orderDuty = Duty.Haul;
                break;
            case 1510:
                focus = hotspots.FindIndex(item => item is { Enabled: true, Label: "RECRUIT CREW" });
                if (focus < 0) throw new InvalidOperationException("Could not focus the second hire case.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                break;
            case 1513:
                if (focus < 0 || hotspots[focus].Label != "HAUL" || hotspots.Any(item => item is { Enabled: true, Label: "TRANSMIT ORDER" }))
                    throw new InvalidOperationException("A blocked haul did not retain keyboard focus on its order draft.");
                Console.WriteLine("Page Down focused Recruit Crew without hiring. Keyboard hire focused the available mining order; Enter transmitted it. An incomplete haul kept draft focus.");
                break;
            case 1516:
                campaign = Campaign.Legacy();
                campaign.Flagship.Position = new(345, 115);
                campaign.Flagship.Velocity = new(126, 48);
                campaign.Flagship.Heading = MathHelper.ToRadians(359);
                campaign.Flagship.Cargo = new(Ore: 15);
                camera = X(campaign.Flagship.Position);
                zoom = desiredZoom = 1.14f;
                compressedContacts = false;
                toastSeconds = 0;
                Navigate(Deck.Cockpit);
                break;
            case 1519:
                if (!driftVectorShown || !berthRangePresented || CompassDegrees(-1) != 359 || CompassDegrees(360) != 0)
                    throw new InvalidOperationException("The flight instruments lost berth range or visible drift, or mishandled the heading wrap.");
                Console.WriteLine("The loaded Wren approaching the berth showed local range, visible drift and a wrapped heading tape.");
                captureNext = "81-berth-drift-instruments";
                break;
            case 1522:
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                selectedSector = Catalog.Home;
                service = ServicePage.Facilities;
                Navigate(Deck.Station);
                break;
            case 1523:
                if (ribbonClaims < 1) throw new InvalidOperationException("The link-loss fixture did not start with a linked claim.");
                campaign.Local.Port!.SupplySeconds = 0;
                campaign.Local.Port.Stock = default;
                corridorSampleIn = 0;
                break;
            case 1525:
                if (ribbonClaims != 0 || ribbonClaimLossSeconds <= 0)
                    throw new InvalidOperationException("A depleted home relay did not mark the charter ribbon's loss.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "OPEN FLUX CELLS")
                    throw new InvalidOperationException("The depleted relay offered no keyboard route to supply.");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                break;
            case 1528:
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (service != ServicePage.Exchange || commodity != Material.Cells || marketQuantity != 1 ||
                    focus < 0 || hotspots[focus].Label != "BUY" || campaign.Flagship.Cargo.Cells != 0 ||
                    hotspots.Single(item => item.Label == "STORE").Enabled || hotspots.Single(item => item.Label == "WITHDRAW").Enabled)
                    throw new InvalidOperationException("Relay navigation did not focus an uncommitted one-cell purchase.");
                captureNext = "82-relay-supply-purchase";
                break;
            case 1531: ReadInput(0, new KeyboardState(Keys.Enter), default, true); break;
            case 1534:
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "STORE" || campaign.Flagship.Cargo.Cells != 1 ||
                    campaign.Local.Port!.Stock.Cells != 0)
                    throw new InvalidOperationException("A purchased relay cell did not direct focus to the depot transfer.");
                captureNext = "83-relay-supply-deposit";
                break;
            case 1537:
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Flagship.Cargo.Cells != 0 || campaign.Local.Port!.Stock.Cells != 1)
                    throw new InvalidOperationException("The marked depot transfer did not store its selected cell.");
                Console.WriteLine("Depleted relay opened the Flux cells order and marked Buy and Store in turn. Separate activation bought and transferred one cell.");
                captureNext = "85-relay-supply-settled";
                break;
            case 1540:
                campaign = Campaign.Legacy();
                campaign.Of(Banner.Freehold).Credits = 4200;
                campaign.Local.Port!.Stock = new(Alloy: 48, Cells: 42);
                var destination = new SectorId(1);
                campaign.At(destination).Port = new()
                {
                    Owner = Banner.Freehold,
                    Facilities = Facilities.Relay
                };
                if (!ProbeCommission(Hull.Hauler, Catalog.Home).Ok)
                    throw new InvalidOperationException("Could not commission the origin stock fixture.");
                var supplyHauler = campaign.State.Ships[^1];
                if (!Apply(new Recruit(supplyHauler.Id, supplyHauler.RequiredCrew)).Ok ||
                    !Apply(new Assign(supplyHauler.Id, new(Duty.Haul, Catalog.Home, destination, Material.Cells))).Ok)
                    throw new InvalidOperationException("Could not assign the origin stock fixture.");
                campaign.Local.Port.Stock = default;
                campaign.Local.Port.MarketStock = new(Cells: 16);
                for (var tick = 0; tick < Campaign.TicksPerSecond * 2 && !supplyHauler.Status.StartsWith(OriginStockStatus, StringComparison.Ordinal); tick++)
                    campaign.Step();
                if (!supplyHauler.Status.StartsWith(OriginStockStatus, StringComparison.Ordinal))
                    throw new InvalidOperationException($"The hauler did not wait on its own depot stock: {supplyHauler.Status}");
                SelectShip(supplyHauler);
                Navigate(Deck.Fleet);
                captureNext = "87-haul-owns-depot-stock";
                break;
            case 1544:
                var originStock = hotspots.Single(item => item.Label == "VIEW ORIGIN STOCK");
                ProbeClick(originStock.Rect.Center.X, originStock.Rect.Center.Y);
                if (deck != Deck.Station || selectedSector != Catalog.Home || commodity != Material.Cells ||
                    campaign.Local.Port is not { Stock.Cells: 0, MarketStock.Cells: > 0 })
                    throw new InvalidOperationException("The waiting haul did not connect to the actual origin inventory.");
                Console.WriteLine("A hauler waited on zero owned depot cells despite available Exchange stock. The origin stock action selected the actual port and commodity.");
                break;
            case 1545:
                var stockHauler = campaign.Find(selectedShip)!;
                campaign.At(stockHauler.Order.Destination).Port!.Stock = new(Cells: 20);
                if (!Apply(new Assign(stockHauler.Id, stockHauler.Order with { StockTarget = 15 })).Ok)
                    throw new InvalidOperationException("Could not assign the stock-target case.");
                for (var tick = 0; tick < Campaign.TicksPerSecond * 2 && !AtStockTarget(stockHauler); tick++) campaign.Step();
                if (!AtStockTarget(stockHauler) || FleetAlert(stockHauler))
                    throw new InvalidOperationException("A fulfilled stock target raised a fleet alert.");
                SelectShip(stockHauler);
                Navigate(Deck.Fleet);
                break;
            case 1546:
                focus = hotspots.FindIndex(item => item.Label == "STOCK TARGET");
                if (focus < 0) throw new InvalidOperationException("The satisfied route lost its stock target control.");
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deliveryStockTarget != 30 || campaign.Find(selectedShip)?.Order.StockTarget != 15)
                    throw new InvalidOperationException("The focused stock target did not advance only the editable draft.");
                captureNext = "91-haul-stock-target-met";
                break;
            case 1547:
                if (focus < 0 || hotspots[focus].Label != "STOCK TARGET")
                    throw new InvalidOperationException("The stock target label change discarded keyboard focus.");
                ReadInput(0, new KeyboardState(Keys.Left), default, true);
                if (focus < 0 || hotspots[focus].Label != "EXCHANGE SETTLEMENT")
                    throw new InvalidOperationException("Left from Stock Target did not reach the adjacent settlement control.");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (!sellFleetCargo || campaign.Find(selectedShip)?.Order.SettleAtExchange != false)
                    throw new InvalidOperationException("Switching the draft settlement did not preserve the active depot order.");
                SelectShip(campaign.Find(selectedShip)!);
                var home = campaign.At(Catalog.Home).Port!;
                home.Integrity = home.MaximumIntegrity;
                if (!Apply(new SetRelation(Banner.Vesper, Relation.War)).Ok)
                    throw new InvalidOperationException("The home defence fixture could not enter war with Vesper.");
                var raider = campaign.State.Ships.First(ship => ship.Banner == Banner.Vesper && ship.Alive);
                raider.Sector = raider.Next = Catalog.Home;
                raider.Position = new(460, 0);
                raider.TransitSeconds = 0;
                raider.Docked = false;
                raider.Crew = raider.RequiredCrew;
                raider.Order = new(Duty.Assault, Catalog.Home, Catalog.Home);
                for (var tick = 0; tick < Campaign.TicksPerSecond * 2 && raider.Assault is null; tick++) campaign.Step();
                if (home.Integrity != home.MaximumIntegrity || raider.Assault is null ||
                    HomeDefenceAlert() is not { Defence: { } raidStatus } ||
                    !raidStatus.Contains("1 HOSTILE SHIP · NEXT STRIKE", StringComparison.Ordinal))
                    throw new InvalidOperationException("The home siege did not warn before the hostile ship's first strike.");
                Navigate(Deck.Fleet);
                break;
            case 1549:
                var homeAlert = hotspots.Single(item => item.Label == "REVIEW HOME DEFENCE");
                captureNext = "88-home-siege-in-fleet";
                if (!homeAlert.Rect.Intersects(CommandAlertRow))
                    throw new InvalidOperationException("The home defence shortcut did not fit in the command rail.");
                if (AdaptiveConsole && (!MapConsolePointer(new(homeAlert.Rect.Center.X, homeAlert.Rect.Center.Y),
                    toCanvas: false, out var alertPoint) ||
                    !consoleHeader.Contains(alertPoint.ToPoint())))
                    throw new InvalidOperationException("The resized console lost its command ribbon or home alert.");
                break;
            case 1551:
                var homeAction = hotspots.Single(item => item.Label == "REVIEW HOME DEFENCE").Rect.Center;
                lastMouse = ProbePointer(homeAction.X, homeAction.Y, 0);
                ReadInput(0, default, ProbePointer(homeAction.X, homeAction.Y, 0, ButtonState.Pressed), true);
                if (deck != Deck.Station || service != ServicePage.Facilities || selectedSector != Catalog.Home)
                    throw new InvalidOperationException("Without a local escort, the home alert did not open the threatened port's defence facilities.");
                campaign.State.Ships.Add(new()
                {
                    Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Relief Pike", Fit = Catalog.DefaultFit(Hull.Escort),
                    Sector = Catalog.Home, Next = Catalog.Home, Crew = Catalog.Ship(Hull.Escort).Crew,
                    HitPoints = Catalog.Ship(Hull.Escort).HullPoints, Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
                });
                break;
            case 1552:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.F7), default, true);
                if (deck != Deck.Fleet || campaign.Find(selectedShip) is not { Name: "Relief Pike", Order.Duty: Duty.Standby } ||
                    orderDuty != Duty.Patrol || orderStart != Catalog.Home || orderEnd != Catalog.Home)
                    throw new InvalidOperationException("F7 during the siege did not prepare an explicit, untransmitted home patrol.");
                captureNext = "90-home-patrol-draft";
                break;
            case 1553:
                campaign.State.Ships.RemoveAll(ship => ship.Name == "Relief Pike");
                SelectShip(campaign.State.Ships.Single(ship => ship.Banner == Banner.Freehold && ship.Order.Duty == Duty.Haul));
                campaign.At(Catalog.Home).Port!.Integrity = 1;
                for (var tick = 0; tick < Campaign.TicksPerSecond * 5 && campaign.At(Catalog.Home).Port!.Owner == Banner.Freehold; tick++)
                    campaign.Step();
                if (campaign.At(Catalog.Home).Port!.Owner != Banner.Vesper ||
                    HomeDefenceAlert()?.Heading.Contains("HELD BY VESPER", StringComparison.Ordinal) != true ||
                    campaign.Find(selectedShip) is not { } stranded || BlockedHaulPort(stranded) != Catalog.Home)
                    throw new InvalidOperationException("The actual port capture did not identify the lost haul origin.");
                for (var tick = 0; tick < Campaign.TicksPerSecond &&
                    !campaign.State.Log.Any(entry => entry.TextOrEmpty().Contains("port captured by Vesper", StringComparison.Ordinal)); tick++)
                    campaign.Step();
                var captureNotice = campaign.State.Log.FirstOrDefault(entry => entry.TextOrEmpty()
                    .Contains("port captured by Vesper", StringComparison.Ordinal));
                if (!NamedRadioText(captureNotice).StartsWith("Needle's Wake port captured by Vesper.", StringComparison.Ordinal))
                    throw new InvalidOperationException("The radio omitted the captured station's sector name.");
                var lostClaim = new Radio("Sector 2 control lost.", NoticeKind.Alert, campaign.State.Tick);
                if (NamedRadioText(lostClaim) != "Glass Orchard control lost.")
                    throw new InvalidOperationException("The lost-claim radio copy did not name Glass Orchard.");
                Console.WriteLine("Radio named Needle's Wake in the live capture report and Glass Orchard in the lost-claim fixture.");
                Navigate(Deck.Fleet);
                break;
            case 1554:
                captureNext = "89-haul-origin-captured";
                break;
            case 1556:
                var routeBlocker = hotspots.Single(item => item.Label == "VIEW ROUTE BLOCKER");
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus] != routeBlocker || deck != Deck.Fleet)
                    throw new InvalidOperationException("Page Down did not focus the current haul blocker without leaving Fleet.");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Atlas || layer != ChartLayer.Routes || selectedSector != Catalog.Home)
                    throw new InvalidOperationException("The blocked haul did not open its lost origin in Atlas.");
                Navigate(Deck.Help);
                break;
            case 1559:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.F7), default, true);
                if (deck != Deck.Atlas || layer != ChartLayer.Claims || selectedSector != Catalog.Home)
                    throw new InvalidOperationException("F7 did not open the same home status as the command alert button.");
                Console.WriteLine("The home siege warned before damage. The mapped action opened home facilities, F7 prepared a defence draft without deployment, and after capture each shortcut retained the correct home sector.");
                campaign = Campaign.Legacy();
                campaign.State.Progress.Earned = 1UL << 5;
                Navigate(Deck.Charter);
                break;
            case 1562:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || !hotspots[focus].Label.StartsWith("REDEEM NEXT AWARD · ", StringComparison.Ordinal))
                    throw new InvalidOperationException("The charter offer was not focusable by keyboard.");
                campaign.State.Progress.Earned |= 1;
                break;
            case 1565:
                if (focus >= 0 || campaign.State.Progress.Settled != 0)
                    throw new InvalidOperationException("A newly prioritized charter retained focus on a different award.");
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                var localDepot = campaign.Local.Port!;
                localDepot.Stock = localDepot.Stock.Add(Material.Alloy, 20 - localDepot.Stock.Alloy);
                localDepot.MarketStock = localDepot.MarketStock.Add(Material.Alloy, -localDepot.MarketStock.Alloy);
                selectedSector = Catalog.Home;
                service = ServicePage.Exchange;
                commodity = Material.Alloy;
                marketQuantity = 5;
                maxMarketLot = false;
                toastSeconds = 0;
                Navigate(Deck.Station);
                break;
            case 1568:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "WITHDRAW" || campaign.Flagship.Cargo.Alloy != 0)
                    throw new InvalidOperationException("Page Down did not focus the selected depot lot without transferring it.");
                captureNext = "92-depot-withdraw-focus";
                break;
            case 1569:
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Flagship.Cargo.Alloy != 5 || campaign.Local.Port!.Stock.Alloy != 15)
                    throw new InvalidOperationException("Enter did not withdraw the focused 5 t lot from the actual depot.");
                Console.WriteLine("A selected depot-only alloy lot exposed a direct Page Down path and a separate 5 t withdrawal.");
                campaign = Campaign.Legacy();
                var rimeCut = new SectorId(2);
                campaign.Flagship.Sector = campaign.Flagship.Next = rimeCut;
                campaign.Flagship.Position = new(1033, 0);
                campaign.Flagship.Cargo = new(Alloy: 10, Cells: 10);
                campaign.At(rimeCut).Port = new() { Owner = Banner.Vesper, Facilities = Facilities.Relay };
                selectedSector = rimeCut;
                toastSeconds = 0;
                ChooseAtlasLayer(ChartLayer.Claims);
                Navigate(Deck.Atlas);
                break;
            case 1571:
                Navigate(Deck.Help);
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.Tab), default, true);
                if (deck != Deck.Atlas || !planningPaused)
                    throw new InvalidOperationException("Opening Atlas from the paused handbook resumed the campaign.");
                break;
            case 1572:
                if (AlternateClaimAnchor() is not { Destination.Value: 1, Hops: 2 })
                    throw new InvalidOperationException("The occupied Rime Cut anchor did not prioritize Glass Orchard's Home link.");
                lastKeyboard = default;
                var pauseTick = campaign.State.Tick;
                ReadInput(6, new KeyboardState(Keys.PageDown), default, true);
                if (!planningPaused || campaign.State.Tick != pauseTick ||
                    focus < 0 || hotspots[focus].Label != "REVIEW GLASS ORCHARD")
                    throw new InvalidOperationException("Planning pause did not keep the alternate review stable and focusable.");
                if (stackedAtlas && !new Rectangle(0, 0, Width, AtlasMastheadHeight)
                    .Contains(hotspots.Single(item => item.Label == "ATLAS PLANNING PAUSE").Rect))
                    throw new InvalidOperationException("The planning control was partially outside the tall Atlas masthead.");
                captureNext = "93-occupied-anchor-alternative";
                break;
            case 1573:
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (selectedSector != new SectorId(1) || campaign.Flagship.Sector != new SectorId(2) || claimCourse is not null)
                    throw new InvalidOperationException("Reviewing the alternate anchor changed the helm before plotting.");
                break;
            case 1576:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                if (focus < 0 || hotspots[focus].Label != "PLOT CLAIM COURSE" || atlasBoard.FirstHop[1] != Catalog.Home ||
                    atlasBoard.LaneOnSelectedPath.Count(active => active) != 2 || NeighboringHomeLink(new(1)) != Catalog.Home ||
                    NeighboringHomeLink(new(6)) is not null)
                    throw new InvalidOperationException("The Atlas preview did not match the two-hop route through Home.");
                captureNext = "94-plot-alternate-claim";
                break;
            case 1577:
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Cockpit || planningPaused || !laneLocked || selectedJump != Catalog.Home ||
                    claimCourse is not { Destination.Value: 1, Hops: 2 } || campaign.Flagship.Sector != new SectorId(2))
                    throw new InvalidOperationException("Plotting failed to resume time and lock the first leg without jumping.");
                captureNext = "95-alternate-claim-first-leg";
                break;
            case 1578:
                if (!lockedGateCuePresented)
                    throw new InvalidOperationException("The planned first leg lost its visible next-gate cue.");
                break;
            case 1580:
                ProbeJumpClaimLeg();
                if (campaign.Flagship.Sector != Catalog.Home || selectedJump != new SectorId(1) ||
                    claimCourse is not { Destination.Value: 1, Hops: 1 })
                    throw new InvalidOperationException("The first real jump did not reveal the remaining Glass Orchard leg.");
                captureNext = "96-alternate-claim-second-leg";
                break;
            case 1583:
                campaign.At(new(1)).Port = new() { Owner = Banner.Vesper, Facilities = Facilities.Relay };
                captureNext = "97-alternate-claim-interrupted";
                break;
            case 1585:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.P), default, true);
                if (deck != Deck.Atlas || !planningPaused || campaign.Flagship.Sector != Catalog.Home ||
                    claimCourse is not null || selectedSector != new SectorId(1))
                    throw new InvalidOperationException("Review Claim did not open its exact destination in paused Atlas via P.");
                campaign.At(new(1)).Port = null;
                break;
            case 1588:
                lastKeyboard = default;
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Cockpit || claimCourse is not { Hops: 1 })
                    throw new InvalidOperationException("A now-available anchor could not be explicitly replotted.");
                break;
            case 1591:
                ProbeJumpClaimLeg();
                if (campaign.Flagship.Sector != new SectorId(1) || claimCourse is not null || laneLocked ||
                    constructionAnchor != new SectorId(1) || campaign.Local.Port is not null ||
                    campaign.Flagship.Cargo is not { Alloy: 10, Cells: 10 })
                    throw new InvalidOperationException("The final jump did not hand off to manual construction with its cargo intact.");
                captureNext = "98-alternate-claim-arrival";
                break;
            case 1593:
                if (!anchorRangePresented)
                    throw new InvalidOperationException("Arrival lost the visible orbital anchor cue.");
                foreach (var frontier in campaign.State.Sectors.Where(IsOpenClaimAnchor))
                    frontier.Port = new() { Owner = Banner.Vesper, Facilities = Facilities.Relay };
                selectedSector = campaign.Flagship.Sector;
                toastSeconds = 0;
                Navigate(Deck.Atlas);
                break;
            case 1596:
                ProbeFocusPrimary("REVIEW CLAIM OPTIONS");
                captureNext = "99-no-alternate-anchors";
                break;
            case 1597:
                var tradeReview = hotspots.Single(item => item.Label == "REVIEW TRADE").Rect.Center;
                ProbeClick(tradeReview.X, tradeReview.Y);
                if (postureDraft is not { Target: Relation.Trade } ||
                    campaign.Between(Banner.Freehold, Banner.Vesper) != Relation.Neutral ||
                    campaign.Local.Port?.Owner != Banner.Vesper)
                    throw new InvalidOperationException("Opening trade review changed the rival's access or ownership.");
                captureNext = "99a-occupied-frontier-trade-review";
                break;
            case 1598:
                Console.WriteLine("The Atlas paused campaign time while the player reviewed an alternate. Plotting resumed time. Two manual jumps followed the route, rival construction interrupted a leg, and the final approach preserved construction materials. With all anchors occupied, the chart explained the missing alternative.");
                PrepareRelaySupplyProbe();
                break;
            case 1601:
                ProbeFocusPrimary("VIEW SUPPLY ROUTES");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (layer != ChartLayer.Routes || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Opening relay supply changed the campaign.");
                break;
            case 1603:
                ProbeFocusPrimary("DRAFT CELL HAUL");
                captureNext = "100-relay-supply-offer";
                break;
            case 1604:
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (routeDraft is not { RelaySupply: true, Order: { Duty: Duty.Haul, Material: Material.Cells,
                        Source.Value: 0, Destination.Value: 1, StockTarget: RelayStockTarget, SettleAtExchange: false } } planned ||
                    planned.Ship != probeRelayCarrier || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("The relay supply review did not preserve the crew's active mining order.");
                captureNext = "101-relay-supply-draft";
                break;
            case 1606:
                ReadInput(0, new KeyboardState(Keys.Escape), default, true);
                if (routeDraft is not null || selectedSector != new SectorId(1) || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Canceling the cell haul changed the selected relay or standing order.");
                campaign.At(Catalog.Home).Port!.Stock = new(Cells: DepotHaulReserve);
                break;
            case 1608:
                if (hotspots.Any(item => item is { Enabled: true, Label: "DRAFT CELL HAUL" }))
                    throw new InvalidOperationException("The planner offered stock inside the hauling reserve.");
                captureNext = "102-relay-supply-reserve";
                break;
            case 1609:
                campaign.At(Catalog.Home).Port!.Stock = new(Cells: 30);
                break;
            case 1610:
                var draftControl = hotspots.Single(item => item.Label == "DRAFT CELL HAUL").Rect.Center;
                lastMouse = ProbePointer(draftControl.X, draftControl.Y, 0);
                ReadInput(0, default, ProbePointer(draftControl.X, draftControl.Y, 0, ButtonState.Pressed), true);
                if (routeDraft is not { RelaySupply: true })
                    throw new InvalidOperationException("A mapped click did not open the relay supply draft.");
                break;
            case 1612:
                ProbeFocusPrimary("TRANSMIT ORDER");
                campaign.At(Catalog.Home).Port!.Stock = new(Cells: DepotHaulReserve);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (routeDraft is not { RelaySupply: true } || campaign.Find(probeRelayCarrier)?.Order.Duty != Duty.Mine)
                    throw new InvalidOperationException("The stale relay supply quote overwrote the mining order.");
                captureNext = "103-relay-supply-stale-draft";
                break;
            case 1614:
                if (hotspots.Any(item => item is { Enabled: true, Label: "TRANSMIT ORDER" }))
                    throw new InvalidOperationException("An unavailable relay supply draft could still be transmitted.");
                campaign.At(Catalog.Home).Port!.Stock = new(Cells: 30);
                toastSeconds = 0;
                break;
            case 1616:
                ProbeFocusPrimary("TRANSMIT ORDER");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                var supplyShip = campaign.Find(probeRelayCarrier)!;
                if (supplyShip.Order is not { Duty: Duty.Haul, Source.Value: 0, Destination.Value: 1, Material: Material.Cells,
                        StockTarget: RelayStockTarget, SettleAtExchange: false } || routeDraft is not null)
                    throw new InvalidOperationException("The explicit transmit did not install the exact supply order.");
                for (var tick = 0; tick < Campaign.TicksPerSecond * 30 && supplyShip.Deliveries == 0; tick++) campaign.Step();
                if (supplyShip.Deliveries != 1 || campaign.At(new(1)).Port is not { Stock.Cells: > 0, SupplySeconds: > 0 } ||
                    campaign.At(Catalog.Home).Port!.Stock.Cells < DepotHaulReserve)
                    throw new InvalidOperationException("The confirmed supply order did not deliver cells and energize the relay.");
                captureNext = "104-relay-supply-delivered";
                break;
            case 1618:
                Console.WriteLine("Relay supply used the owned depot, kept the reserve, preserved the original order through review and cancel, rejected stale stock, and powered the relay after explicit transmission.");
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                campaign.Local.Port!.Stock = new(Cells: 7);
                commodity = Material.Cells;
                marketQuantity = 1;
                maxMarketLot = false;
                service = ServicePage.Exchange;
                SetPlanningPause(false);
                probePlanningTick = campaign.State.Tick;
                ProbeNavigation(Keys.P, 0, Deck.Atlas, expectedPause: true);
                break;
            case 1620:
                ProbeNavigation(Keys.F4, 4, Deck.Station, expectedPause: true);
                if (campaign.Local.Port!.Stock.Cells != 7 || campaign.State.Tick != probePlanningTick)
                    throw new InvalidOperationException("The depot and campaign advanced during the paused Atlas to Station handoff.");
                captureNext = "105-paused-station-supply";
                break;
            case 1622:
                var withdraw = hotspots.Single(item => item.Label == "WITHDRAW");
                ProbeClick(withdraw.Rect.Center.X, withdraw.Rect.Center.Y);
                ProbeNavigation(Keys.F2, 4, Deck.Fleet, expectedPause: true);
                if (campaign.Local.Port!.Stock.Cells != 6 || campaign.Flagship.Cargo.Cells != 1 || campaign.State.Tick != probePlanningTick)
                    throw new InvalidOperationException("The paused depot transfer or Fleet handoff altered unrelated campaign time or stock.");
                captureNext = "106-paused-fleet";
                break;
            case 1624:
                ProbeNavigation(Keys.F3, 4, Deck.Charter, expectedPause: true);
                if (campaign.State.Tick != probePlanningTick)
                    throw new InvalidOperationException("The Charter office resumed a paused campaign.");
                captureNext = "107-paused-charters";
                break;
            case 1626:
                ProbeNavigation(Keys.P, 1, Deck.Charter, expectedPause: false);
                if (campaign.State.Tick <= probePlanningTick)
                    throw new InvalidOperationException("The in-place keyboard resume did not advance campaign time.");
                ProbeNavigation(Keys.P, 0, Deck.Atlas, expectedPause: true);
                ProbeNavigation(Keys.F4, 0, Deck.Station, expectedPause: true);
                break;
            case 1628:
                var resume = hotspots.Single(item => item.Label == "RESUME CAMPAIGN").Rect.Center;
                lastMouse = ProbePointer(resume.X, resume.Y, 0);
                ReadInput(0, default, ProbePointer(resume.X, resume.Y, 0, ButtonState.Pressed), true);
                if (planningPaused || deck != Deck.Station)
                    throw new InvalidOperationException("The visible resume control did not resume time in place.");
                ProbeNavigation(Keys.P, 0, Deck.Atlas, expectedPause: true);
                ProbeNavigation(Keys.F1, 0, Deck.Cockpit, expectedPause: false);
                Console.WriteLine("An explicit planning pause kept the clock and depot stable through Station, Fleet and Charters. Manual withdrawals worked, both resume inputs stayed on their deck, and Pilot resumed flight.");
                campaign = Campaign.Legacy();
                toastSeconds = 0;
                var homeRelay = campaign.At(Catalog.Home);
                homeRelay.Controller = null;
                homeRelay.Port!.Stock = default;
                homeRelay.Port.SupplySeconds = 0;
                var settledClaim = campaign.At(new SectorId(1));
                settledClaim.Controller = Banner.Freehold;
                settledClaim.ControlSeconds = 16;
                settledClaim.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, SupplySeconds = 12 };
                selectedSector = settledClaim.Id;
                ChooseAtlasLayer(ChartLayer.Claims);
                Navigate(Deck.Atlas);
                SetPlanningPause(true);
                break;
            case 1630:
                if (ribbonClaims != 1 || atlasBoard.HomeLinkedClaims != 0 ||
                    atlasBoard.CorridorReachable[selectedSector.Value])
                    throw new InvalidOperationException("An isolated supplied claim was mistaken for a Home-linked relay.");
                focus = hotspots.FindIndex(item => item.Label == campaign.Spec(selectedSector).Name);
                if (focus < 0)
                    throw new InvalidOperationException("The selected Atlas sector was unavailable to keyboard focus.");
                captureNext = "108-isolated-claim-supplied-group";
                break;
            case 1632:
                var homeRelayControl = hotspots.Single(item => item.Label == "REVIEW HOME RELAY").Rect.Center;
                lastMouse = ProbePointer(homeRelayControl.X, homeRelayControl.Y, 0);
                ReadInput(0, default, ProbePointer(homeRelayControl.X, homeRelayControl.Y, 0, ButtonState.Pressed), true);
                if (selectedSector != Catalog.Home || layer != ChartLayer.Routes || !planningPaused)
                    throw new InvalidOperationException("The isolated claim did not open the paused Home supply record.");
                captureNext = "109-home-relay-supply-record";
                break;
            case 1634:
                campaign.At(Catalog.Home).Controller = Banner.Freehold;
                campaign.At(Catalog.Home).Port!.SupplySeconds = 18;
                SelectChartSector(new(1));
                ChooseAtlasLayer(ChartLayer.Claims);
                break;
            case 1636:
                if (ribbonClaims != 2 || atlasBoard.HomeLinkedClaims != 2 ||
                    !atlasBoard.CorridorReachable[selectedSector.Value])
                    throw new InvalidOperationException("Restoring Home did not bring the physical and ratification counts together.");
                captureNext = "110-restored-home-links";
                break;
            case 1638:
                Console.WriteLine("The Atlas distinguished one isolated supplied claim from zero Home links, opened the Home supply record, and displayed two for both counts after Home was restored.");
                var dryHome = campaign.At(Catalog.Home).Port!;
                dryHome.SupplySeconds = 0;
                campaign.At(Catalog.Home).Controller = null;
                campaign.At(Catalog.Home).ControlSeconds = 0;
                foreach (var marketSector in campaign.State.Sectors)
                    if (marketSector.Port is { } stockedPort)
                        stockedPort.MarketStock = stockedPort.MarketStock.Add(Material.Cells, -stockedPort.MarketStock.Cells);
                dryHome.MarketStock = dryHome.MarketStock.Add(Material.Cells, 6);
                campaign.Flagship.Sector = campaign.Flagship.Next = new(1);
                SelectChartSector(Catalog.Home);
                ChooseAtlasLayer(ChartLayer.Routes);
                probeRelayDigest = campaign.Digest();
                break;
            case 1640:
                var findCells = hotspots.Single(item => item.Label == "FIND FLUX CELLS");
                ProbeClick(findCells.Rect.Center.X, findCells.Rect.Center.Y);
                if (layer != ChartLayer.Markets || commodity != Material.Cells || selectedSector != Catalog.Home ||
                    ribbonClaims != 1 || !planningPaused || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("The remote recovery action failed to review the stocked cell market without spending or advancing time.");
                captureNext = "111-relay-recovery-market";
                break;
            case 1642:
                campaign.Flagship.Sector = campaign.Flagship.Next = Catalog.Home;
                campaign.Flagship.Docked = true;
                commodity = Material.Alloy;
                marketQuantity = 5;
                maxMarketLot = true;
                ChooseAtlasLayer(ChartLayer.Routes);
                probeRelayDigest = campaign.Digest();
                break;
            case 1644:
                ProbeFocusPrimary("OPEN FLUX CELL TICKET");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Station || service != ServicePage.Exchange || commodity != Material.Cells ||
                    marketQuantity != 1 || maxMarketLot || !planningPaused || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("The docked recovery shortcut did not open the exact lot without buying or advancing time.");
                captureNext = "112-relay-recovery-cell-ticket";
                break;
            case 1646:
                Console.WriteLine("Relay recovery found the stocked reachable market by pointer and opened the exact local 1 T ticket by keyboard. Both actions kept the campaign paused and unchanged.");
                campaign.Of(Banner.Freehold).Credits = 26;
                campaign.Flagship.Cargo = new(Silica: 8);
                probePlanningTick = campaign.State.Tick;
                break;
            case 1648:
                if (hotspots.Single(item => item.Label == "BUY").Enabled)
                    throw new InvalidOperationException("The relay quote unexpectedly accepted a purchase beyond available credits.");
                probeRelayDigest = campaign.Digest();
                ProbeFocusPrimary("SELL HOLD");
                if (campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Focusing the suggested sale changed the campaign.");
                captureNext = "113-relay-recovery-fund-purchase";
                break;
            case 1650:
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Credits < campaign.TradeQuote(Catalog.Home, Material.Cells, 1) || campaign.Flagship.Cargo.Silica >= 8)
                    throw new InvalidOperationException("The confirmed cargo sale did not fund the cell purchase.");
                break;
            case 1652:
                ProbeFocusPrimary("BUY");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Flagship.Cargo.Cells != 1 || campaign.Local.Port!.Stock.Cells != 0)
                    throw new InvalidOperationException("The cell purchase did not leave one cell in the ship awaiting an explicit deposit.");
                break;
            case 1654:
                ProbeFocusPrimary("STORE");
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (campaign.Flagship.Cargo.Cells != 0 || campaign.Local.Port!.Stock.Cells != 1 ||
                    campaign.State.Tick != probePlanningTick || !planningPaused)
                    throw new InvalidOperationException("The separate depot transfer did not settle a cell or unpaused campaign time.");
                captureNext = "114-relay-recovery-funded-and-stored";
                break;
            case 1656:
                Console.WriteLine("Short on credits, the paused relay ticket focused Sell Hold, then Buy and Store after three explicit confirmations. One cell reached the depot without advancing the campaign clock.");
                campaign = Campaign.Legacy();
                var furnaceLog = campaign.State.Progress;
                furnaceLog.Earned = (1UL << 4) - 1;
                furnaceLog.Settled = furnaceLog.Earned;
                furnaceLog.FacilityMask = 1 << (int)Facility.Refinery;
                furnaceLog.Smelted = 6;
                campaign.Local.Port!.Facilities |= Facilities.Refinery;
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) campaign.Step();
                if ((furnaceLog.Earned & (1UL << 12)) != 0 || Campaign.Charters[12].IsPrerequisiteSatisfied(furnaceLog.Earned))
                    throw new InvalidOperationException("First Furnace unexpectedly earned before its Passage prerequisite.");
                branch = Branch.Industry;
                Navigate(Deck.Charter);
                SetPlanningPause(true);
                toastSeconds = 0;
                captureNext = "115-furnace-awaits-passage";
                break;
            case 1658:
                campaign.State.Progress.Commissioned = 1;
                campaign.State.Progress.CrewHired = 2;
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) campaign.Step();
                if ((campaign.State.Progress.Earned & (1UL << 12)) == 0)
                    throw new InvalidOperationException("The previously met refinery criteria did not open First Furnace after its Passage prerequisite.");
                captureNext = "116-furnace-ready-to-file";
                break;
            case 1660:
                Console.WriteLine("First Furnace stayed locked with six tons made until An Extra Watch earned. The Industry dossier then marked the existing refinery award ready to file.");
                SelectChartSector(new(1));
                Navigate(Deck.Atlas);
                probeRelayDigest = campaign.Digest();
                break;
            case 1662:
                ProbeNavigation(Keys.D2, 0, Deck.Atlas, expectedPause: true);
                if (layer != ChartLayer.Routes) throw new InvalidOperationException("2 did not open Routes.");
                ProbeNavigation(Keys.D3, 0, Deck.Atlas, expectedPause: true);
                if (layer != ChartLayer.Markets) throw new InvalidOperationException("3 did not open Markets.");
                ProbeNavigation(Keys.D1, 0, Deck.Atlas, expectedPause: true);
                if (layer != ChartLayer.Claims || selectedSector != new SectorId(1) || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("The Atlas layer shortcuts did not preserve the sector and campaign.");
                ProbeNavigation(Keys.PageUp, 0, Deck.Atlas, expectedPause: true);
                if (focus < 0 || hotspots[focus].Label != campaign.Spec(selectedSector).Name)
                    throw new InvalidOperationException("Page Up did not focus the selected chart marker.");
                captureNext = "117-atlas-keyboard-map-jump";
                break;
            case 1664:
                campaign = Campaign.Legacy();
                var iceDepot = campaign.Local.Port!;
                iceDepot.Facilities = Facilities.Relay;
                iceDepot.Stock = new(Ice: 94, Cells: 14);
                var iceMiner = new Ship
                {
                    Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Miner, Name = "Icebound Kestrel",
                    Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Miner),
                    Crew = Catalog.Ship(Hull.Miner).Crew, Fuel = 23,
                    HitPoints = Catalog.Ship(Hull.Miner).HullPoints, Cargo = new(Ice: Catalog.Ship(Hull.Miner).Cargo),
                    Order = new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ice)
                };
                campaign.State.Ships.Add(iceMiner);
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) campaign.Step();
                if (!WaitingForDepotRoom(iceMiner) || iceMiner.Deliveries != 0)
                    throw new InvalidOperationException($"The ice miner did not wait at its depot limit. {iceMiner.Status}");
                SelectShip(iceMiner);
                Navigate(Deck.Fleet);
                probeRelayDigest = campaign.Digest();
                break;
            case 1666:
                ProbeNavigation(Keys.PageUp, 0, Deck.Fleet, expectedPause: true);
                if (focus < 0 || hotspots[focus].Label != "MINE" || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Page Up did not reach the retained mining duty without changing it.");
                captureNext = "118-fleet-waiting-for-depot-room";
                break;
            case 1668:
                var automaticMiner = campaign.Find(selectedShip)!;
                campaign.Local.Port!.Facilities |= Facilities.Refinery;
                for (var tick = 0; tick < Campaign.TicksPerSecond * 30 && automaticMiner.Deliveries == 0; tick++) campaign.Step();
                if (automaticMiner.Deliveries == 0 || automaticMiner.Order.Duty != Duty.Mine)
                    throw new InvalidOperationException("A refinery did not free room for the unchanged standing order to retry delivery.");
                captureNext = "119-fleet-depot-delivery-resumed";
                break;
            case 1670:
                Console.WriteLine("Atlas keys 1–3 switched layers and Page Up reached the selected map marker or Fleet duty. The depot-limited miner delivered as soon as the refinery made room, without a new order.");
                campaign = Campaign.Legacy();
                campaign.Local.Port!.Stock = new(Cells: 11);
                campaign.At(new(1)).Port = new Port { Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, SupplySeconds = 14 };
                campaign.Flagship.Docked = false;
                campaign.Flagship.Position = default;
                campaign.Flagship.Cargo = new(Cells: 2);
                var fuelCarrier = new Ship
                {
                    Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Rig, Name = "Relay Shuttle",
                    Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Rig), Crew = Catalog.Ship(Hull.Rig).Crew,
                    Fuel = 11, HitPoints = Catalog.Ship(Hull.Rig).HullPoints, Position = new(360, 0),
                    Order = new(Duty.Haul, Catalog.Home, new(1), Material.Cells, StockTarget: 15)
                };
                campaign.State.Ships.Add(fuelCarrier);
                SelectShip(fuelCarrier);
                Navigate(Deck.Fleet);
                probeRelayDigest = campaign.Digest();
                break;
            case 1672:
                var fuelButton = hotspots.Single(item => item.Label == "DELIVER ONE FUEL CELL");
                if (fuelButton.Enabled || campaign.Find(selectedShip) is not { } remoteShuttle ||
                    FuelTransferBlocker(remoteShuttle) != "CLOSE WITHIN 310 U" ||
                    HaulRoundTrip(remoteShuttle.Banner, remoteShuttle.Order.Source, remoteShuttle.Order.Destination) != 2)
                    throw new InvalidOperationException("The haul route and out-of-range transfer were not disclosed correctly.");
                captureNext = "120-haul-fuel-plan-and-range";
                break;
            case 1674:
                var fuelDepotAction = hotspots.Single(item => item.Label == "REVIEW FUEL DEPOT").Rect.Center;
                ProbeClick(fuelDepotAction.X, fuelDepotAction.Y);
                if (deck != Deck.Station || service != ServicePage.Exchange || selectedSector != Catalog.Home || commodity != Material.Cells ||
                    !planningPaused || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Review Fuel Depot did not open the exact paused cell ticket without altering the campaign.");
                captureNext = "121-review-route-fuel-depot";
                break;
            case 1676:
                var automaticShuttle = campaign.Find(selectedShip)!;
                automaticShuttle.Fuel = 10;
                var fuelOrder = automaticShuttle.Order;
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) campaign.Step();
                if (automaticShuttle.Fuel != 22 || campaign.Local.Port!.Stock.Cells != 10 || automaticShuttle.Order != fuelOrder)
                    throw new InvalidOperationException("The real standing order did not turn one depot cell into twelve fuel hops at its existing threshold.");
                Navigate(Deck.Fleet);
                captureNext = "122-haul-fuel-depot-refill";
                break;
            case 1678:
                if (hotspots.Single(item => item.Label == "DELIVER ONE FUEL CELL").Enabled)
                    throw new InvalidOperationException("Manual transfer looked available without enough tank room.");
                var closeShuttle = campaign.Find(selectedShip)!;
                closeShuttle.Fuel = 12;
                closeShuttle.Position = campaign.Flagship.Position + new Numerics(310, 0);
                probePlanningTick = campaign.State.Tick;
                captureNext = "123-haul-manual-transfer-ready";
                break;
            case 1680:
                var transferCell = hotspots.Single(item => item.Label == "DELIVER ONE FUEL CELL");
                if (!transferCell.Enabled) throw new InvalidOperationException("The exact transfer range did not offer manual fuel.");
                ProbeClick(transferCell.Rect.Center.X, transferCell.Rect.Center.Y);
                if (campaign.Find(selectedShip)?.Fuel != 24 || campaign.Flagship.Cargo.Cells != 1 ||
                    campaign.State.Tick != probePlanningTick || !planningPaused)
                    throw new InvalidOperationException("Manual transfer did not consume exactly one cell and restore twelve hops while paused.");
                captureNext = "124-haul-manual-fuel-transfer";
                break;
            case 1682:
                Console.WriteLine("Haul fuel showed a two-hop round trip and opened the correct paused depot. The standing crew turned one depot cell into twelve hops at ten remaining; manual transfer rejected excessive distance or a full tank and accepted exactly 310 units.");
                toastSeconds = 0;
                SelectChartSector(Catalog.Home);
                ChooseAtlasLayer(ChartLayer.Claims);
                Navigate(Deck.Atlas);
                probeRelayDigest = campaign.Digest();
                break;
            case 1684:
                ProbeNavigation(Keys.PageUp, 0, Deck.Atlas, expectedPause: true);
                ProbeNavigation(Keys.Down, 0, Deck.Atlas, expectedPause: true);
                if (focus < 0 || hotspots[focus].ChartSector != new SectorId(97) || selectedSector != Catalog.Home ||
                    campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Down from Home did not focus Lumen Sound without selecting it.");
                captureNext = "125-atlas-directional-focus";
                break;
            case 1686:
                ProbeNavigation(Keys.Up, 0, Deck.Atlas, expectedPause: true);
                if (focus < 0 || hotspots[focus].ChartSector != Catalog.Home)
                    throw new InvalidOperationException("Up did not return the chart focus to Home.");
                ProbeNavigation(Keys.Down, 0, Deck.Atlas, expectedPause: true);
                ProbeNavigation(Keys.Enter, 0, Deck.Atlas, expectedPause: true);
                if (selectedSector != new SectorId(97) || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Enter did not inspect the focused Lumen Sound marker while preserving the campaign.");
                captureNext = "126-atlas-directional-selection";
                break;
            case 1688:
                Console.WriteLine("Atlas Down focused the visible Lumen Sound marker below Home, Up returned to Home, and Enter selected the focused sector without advancing campaign time.");
                campaign.State.Tick = 1174L * Campaign.TicksPerSecond;
                lastRibbonCredits = 947;
                campaign.Of(Banner.Freehold).Credits = 1567;
                Navigate(Deck.Charter);
                SetPlanningPause(true);
                captureNext = "127-ribbon-four-digit-values";
                break;
            case 1690:
                campaign.State.Tick = 123456L * Campaign.TicksPerSecond;
                campaign.Of(Banner.Freehold).Credits = int.MaxValue;
                captureNext = "128-ribbon-large-balance";
                break;
            case 1692:
                Console.WriteLine("The paused command ribbon captured the observed 1,567-credit threshold and the maximum balance with a six-digit cycle on the separate text anchors.");
                Navigate(Deck.Atlas);
                if (stackedAtlas) SetAtlasDossier(false);
                SelectChartSector(Catalog.Home);
                break;
            case 1694:
                ProbeNavigation(Keys.PageUp, 0, Deck.Atlas, expectedPause: true);
                if (!MapMarkerHasFocus || hotspots[focus].ChartSector != Catalog.Home || stackedAtlas && atlasDossier)
                    throw new InvalidOperationException("The chart control hint was not exercised in the expected map layout.");
                captureNext = "129-atlas-marker-bindings";
                break;
            case 1696:
                campaign = Campaign.Legacy();
                var replacementBelt = new SectorId(1);
                foreach (var sector in campaign.State.Sectors)
                    sector.Rocks.RemoveAll(rock => rock.Material == Material.Ice);
                campaign.At(replacementBelt).Rocks.Add(new()
                {
                    Id = new(campaign.State.NextRock++), Material = Material.Ice, Units = 60, Radius = 35
                });
                var prospectingMiner = new Ship
                {
                    Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Miner, Name = "Kestrel",
                    Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Miner),
                    Crew = Catalog.Ship(Hull.Miner).Crew, Fuel = 23, HitPoints = Catalog.Ship(Hull.Miner).HullPoints,
                    Order = new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ice)
                };
                campaign.State.Ships.Add(prospectingMiner);
                for (var tick = 0; tick < Campaign.TicksPerSecond; tick++) campaign.Step();
                if (!IsStalled(prospectingMiner) || !prospectingMiner.Status.Contains("enable prospecting", StringComparison.Ordinal))
                    throw new InvalidOperationException("The fixed mining order did not report the depleted local seam.");
                SelectShip(prospectingMiner);
                Navigate(Deck.Fleet);
                toastSeconds = 0;
                break;
            case 1698:
                var prospectingToggle = hotspots.Single(item => item.Label == "BELTS / FIXED SOURCE");
                ProbeClick(prospectingToggle.Rect.Center.X, prospectingToggle.Rect.Center.Y);
                ProbeNavigation(Keys.PageDown, 0, Deck.Fleet, expectedPause: true);
                probePlanningTick = campaign.State.Tick;
                ProbeNavigation(Keys.Enter, 0, Deck.Fleet, expectedPause: true);
                var newMineOrder = campaign.Find(selectedShip)!;
                if (!newMineOrder.Order.ProspectNearby || newMineOrder.Voyage != Voyage.Departing ||
                    !newMineOrder.Status.Contains("enable prospecting", StringComparison.Ordinal) ||
                    StandingOrderStatus(newMineOrder) != "Order accepted · starts on resume" ||
                    FleetAlert(newMineOrder) || campaign.State.Tick != probePlanningTick)
                    throw new InvalidOperationException("The accepted replacement did not get a paused status distinct from its previous stall.");
                captureNext = "130-prospecting-order-accepted";
                break;
            case 1700:
                ProbeNavigation(Keys.P, 0, Deck.Fleet, expectedPause: false);
                var prospectingCrew = campaign.Find(selectedShip)!;
                for (var tick = 0; tick < Campaign.TicksPerSecond * 15 && prospectingCrew.Cargo.Ice == 0; tick++) campaign.Step();
                if (prospectingCrew.ProspectingSector != new SectorId(1) || prospectingCrew.Cargo.Ice == 0 ||
                    prospectingCrew.Voyage != Voyage.Working || StandingOrderStatus(prospectingCrew) != prospectingCrew.Status)
                    throw new InvalidOperationException("The prospecting crew did not replace the pending status with an actual mining result.");
                captureNext = "131-prospecting-mining-resumed";
                break;
            case 1702:
                Console.WriteLine("A depleted fixed seam issued a prospecting order through Fleet. The paused receipt replaced the old stall while retaining the campaign tick. On resume the crew found ice in the neighboring belt and showed actual cutting.");
                PrepareOccupiedClaimProbe();
                break;
            case 1704:
                ProbeFocusPrimary("REVIEW CLAIM OPTIONS");
                ProbeNavigation(Keys.Enter, 0, Deck.Atlas, expectedPause: true);
                if (occupiedClaimReview != new SectorId(2) || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Claim review did not preserve the selected occupied port and paused campaign.");
                captureNext = "132-occupied-claim-options";
                break;
            case 1706:
                ProbeFocusPrimary("VIEW OWNED SHIPYARD");
                ProbeNavigation(Keys.Enter, 0, Deck.Station, expectedPause: true);
                if (service != ServicePage.Shipyard || selectedSector != Catalog.Home ||
                    campaign.Digest() != probeRelayDigest || occupiedClaimReview is not null)
                    throw new InvalidOperationException("The occupied claim's yard action did not open the owned yard without committing.");
                captureNext = "133-occupied-claim-owned-yard";
                break;
            case 1708:
                var availableEscort = new Ship
                {
                    Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Escort, Name = "Breakwater",
                    Sector = Catalog.Home, Next = Catalog.Home, Fit = Catalog.DefaultFit(Hull.Escort),
                    Crew = Catalog.Ship(Hull.Escort).Crew, Fuel = 17, HitPoints = Catalog.Ship(Hull.Escort).HullPoints,
                    Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
                };
                campaign.State.Ships.Add(availableEscort);
                SelectChartSector(new(2));
                Navigate(Deck.Atlas);
                probeRelayDigest = campaign.Digest();
                break;
            case 1710:
                var claimOptions = hotspots.Single(item => item.Label == "REVIEW CLAIM OPTIONS").Rect.Center;
                ProbeClick(claimOptions.X, claimOptions.Y);
                if (occupiedClaimReview != new SectorId(2) || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Pointer activation changed a paused occupied claim before explicit confirmation.");
                captureNext = "134-occupied-claim-ready-escort";
                break;
            case 1712:
                ProbeFocusPrimary("DRAFT FLEET ASSAULT");
                ProbeNavigation(Keys.Enter, 0, Deck.Fleet, expectedPause: true);
                if (campaign.Find(selectedShip) is not { Hull: Hull.Escort, Order.Duty: Duty.Standby } ||
                    orderDuty != Duty.Assault || orderStart != new SectorId(2) || orderEnd != new SectorId(2) ||
                    campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("The claim review prefilled the wrong escort or changed its active standing order.");
                captureNext = "135-occupied-claim-fleet-draft";
                break;
            case 1713:
                ProbeNavigation(Keys.PageUp, 0, Deck.Fleet, expectedPause: true);
                if (focus < 0 || hotspots[focus].Label != "ASSAULT")
                    throw new InvalidOperationException("The Fleet shortcut did not focus the prepared assault duty.");
                ProbeNavigation(Keys.Down, 0, Deck.Fleet, expectedPause: true);
                if (focus < 0 || hotspots[focus].Label != ">")
                    throw new InvalidOperationException("Down from Assault did not reach the target sector.");
                captureNext = "135a-fleet-assault-target-focus";
                break;
            case 1714:
                ProbeNavigation(Keys.Enter, 0, Deck.Fleet, expectedPause: true);
                if (orderStart != new SectorId(3) || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Selecting the next assault target changed the committed fleet or time.");
                orderStart = new SectorId(2);
                ProbeNavigation(Keys.Tab, 0, Deck.Atlas, expectedPause: true);
                break;
            case 1716:
                ProbeFocusPrimary("REVIEW CLAIM OPTIONS");
                ProbeNavigation(Keys.Enter, 0, Deck.Atlas, expectedPause: true);
                break;
            case 1718:
                var reviewTerms = hotspots.Single(item => item.Label == "REVIEW WAR TERMS").Rect.Center;
                ProbeClick(reviewTerms.X, reviewTerms.Y);
                if (postureDraft is not { Target: Relation.War, Banner: Banner.Vesper } terms ||
                    terms.Review.Routes.Count != 0 || !WarReleasesCurrentBerth(Banner.Vesper) ||
                    WarReleasesCurrentBerth(Banner.Meridian) ||
                    ProspectingClosure(Banner.Vesper)?.CrewAndBelt != "Kestrel 27 · Rime Cut" ||
                    campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException($"Unexpected war review. Target {postureDraft?.Banner}, " +
                        $"standing routes {postureDraft?.Review.Routes.Count}, berth releases {WarReleasesCurrentBerth(Banner.Vesper)}, " +
                        $"prospecting '{ProspectingClosure(Banner.Vesper)}', unchanged {campaign.Digest() == probeRelayDigest}.");
                captureNext = "136-occupied-claim-war-review";
                break;
            case 1720:
                ProbeNavigation(Keys.Escape, 0, Deck.Atlas, expectedPause: true);
                if (postureDraft is not null || occupiedClaimReview != new SectorId(2) ||
                    !campaign.Flagship.Docked || campaign.Digest() != probeRelayDigest)
                    throw new InvalidOperationException("Canceling the war review changed the berth or failed to return to claim options.");
                break;
            case 1722:
                var reopenTerms = hotspots.Single(item => item.Label == "REVIEW WAR TERMS").Rect.Center;
                ProbeClick(reopenTerms.X, reopenTerms.Y);
                probePlanningTick = campaign.State.Tick;
                break;
            case 1724:
                ProbeFocusPrimary("CONFIRM WAR");
                ProbeNavigation(Keys.Enter, 0, Deck.Atlas, expectedPause: true);
                if (campaign.Flagship.Docked || campaign.Between(Banner.Freehold, Banner.Vesper) != Relation.War ||
                    campaign.Local.Port?.Owner != Banner.Vesper || campaign.State.Tick != probePlanningTick ||
                    campaign.Find(selectedShip)?.Order.Duty != Duty.Standby || toast != "War confirmed · berth released.")
                    throw new InvalidOperationException("Confirming war failed to release the berth or changed the untransmitted assault.");
                captureNext = "137-occupied-claim-war-confirmed";
                break;
            case 1726:
                ClickChartSector(new(3));
                if (selectedSector != new SectorId(3) || occupiedClaimReview is not null)
                    throw new InvalidOperationException("Changing the inspected port did not clear the earlier claim review.");
                toastSeconds = 0;
                break;
            case 1728:
                ProbeFocusPrimary("REVIEW CLAIM OPTIONS");
                if (!hotspots.Any(item => item is { Enabled: true, Label: "OPEN STATION RECORD" }) ||
                    !hotspots.Any(item => item.Enabled && item.Label.StartsWith("LOCK LANE", StringComparison.Ordinal)))
                    throw new InvalidOperationException("The remote claim option displaced the station record or lane shortcut.");
                captureNext = "138-occupied-claim-remote-actions";
                break;
            case 1730:
                ClickChartSector(new(1));
                break;
            case 1732:
                if (selectedSector != new SectorId(1) || campaign.At(selectedSector).Port is not { Owner: Banner.Meridian } tradeAnchor ||
                    tradeAnchor.Has(Facility.Exchange) || campaign.Between(Banner.Freehold, Banner.Meridian) != Relation.Trade)
                    throw new InvalidOperationException("The foreign Trade state did not use a port lacking an Exchange.");
                captureNext = "139-trade-port-without-exchange";
                break;
            case 1734:
                Console.WriteLine("The occupied frontier opened read-only claim options, a reachable owned shipyard and a staged assault draft. It preserved the remote station and flight controls. War review disclosed berth release and the alternate prospecting belt; cancel preserved the berth and only explicit confirmation released it.");
                Console.WriteLine("Trade posture and trade review distinguish foreign ports without an installed Exchange.");
                Console.WriteLine("Fleet Down moved from the selected Assault duty to the target selector, and Enter changed only the draft target.");
                if (campaign.Find(selectedShip) is not { Name: "Breakwater", Order.Duty: Duty.Standby } readyEscort)
                    throw new InvalidOperationException("The manual assault receipt needs the unassigned escort.");
                SelectShip(readyEscort);
                Navigate(Deck.Fleet);
                probePlanningTick = campaign.State.Tick;
                probeEnvoyBalance = campaign.Credits;
                break;
            case 1736:
                ProbeNavigation(Keys.PageUp, 0, Deck.Fleet, expectedPause: true);
                ProbeNavigation(Keys.Right, 0, Deck.Fleet, expectedPause: true);
                ProbeNavigation(Keys.Enter, 0, Deck.Fleet, expectedPause: true);
                break;
            case 1737:
                ProbeNavigation(Keys.Down, 0, Deck.Fleet, expectedPause: true);
                if (focus < 0 || hotspots[focus].Label != ">")
                    throw new InvalidOperationException("The manual assault draft did not focus its next target.");
                ProbeNavigation(Keys.Enter, 0, Deck.Fleet, expectedPause: true);
                if (orderDuty != Duty.Assault || orderStart != selectedSector || orderEnd != Catalog.Home)
                    throw new InvalidOperationException("The manual assault draft did not target Glass Orchard with its original return field.");
                break;
            case 1738:
                ProbeFocusPrimary("TRANSMIT ORDER");
                ProbeNavigation(Keys.Enter, 0, Deck.Fleet, expectedPause: true);
                if (!toastGood || toast != "Breakwater · Assault order accepted for Glass Orchard." ||
                    campaign.Find(selectedShip) is not { Order.Duty: Duty.Assault } orderedEscort ||
                    orderedEscort.Order.Source != selectedSector || orderedEscort.Order.Destination != Catalog.Home ||
                    campaign.Between(Banner.Freehold, Banner.Meridian) != Relation.Trade ||
                    campaign.State.Tick != probePlanningTick || campaign.Credits != probeEnvoyBalance)
                    throw new InvalidOperationException("The manual assault receipt did not confirm only the target and preserve paused Trade.");
                captureNext = "140-assault-target-receipt";
                break;
            case 1740:
                campaign = Campaign.Legacy();
                selectedShip = campaign.Flagship.Id;
                selectedSector = Catalog.Home;
                campaign.Of(Banner.Freehold).Credits = Math.Max(campaign.Credits, 4000);
                commandTab = CommandTab.Mining;
                Navigate(Deck.Command);
                break;
            case 1744:
                if (deck != Deck.Command || hotspots.All(item => item.Label != "MINING   V"))
                    throw new InvalidOperationException("V did not open the consolidated Command Mining operations deck.");
                captureNext = "71-command-mining";
                break;
            case 1748:
                Console.WriteLine("V opens Mining and Field Instruments; officers, squadrons, heat, hubs and crisis controls live on Fleet and Station. F6 routes to Atlas.");
                PrepareHandlingView();
                toastSeconds = 0;
                campaign.Of(Banner.Freehold).Credits = 6000;
                campaign.Local.Port!.Stock = new(Alloy: 24, Cells: 8);
                break;
            case > 2470: HelmProbe(probeFrame - 2470); break;
            case > 2265: MiningProbe(probeFrame - 2265); break;
            case > 1780: WorkshopProbe(probeFrame - 1780); break;
        }
        if (probeFrame is > 63 and < 175)
        {
            if (probeFrame % 15 == 0)
            {
                for (var i = 0; i < 67; i++)
                {
                    var point = new Numerics((i % 12 - 6) * 97, (i / 12 - 2) * 94);
                    effects.Receive(new(NoticeKind.Break, point, default, (Banner)(i % 4), Material.Alloy), false);
                }
            }
            RunTicks(Campaign.StepTime, new(0, 0, true, false, false, false));
        }
    }

    private void ProbeJumpClaimLeg()
    {
        var ship = campaign.Flagship;
        ship.Position = campaign.GatePosition(ship.Sector, selectedJump);
        ship.JumpCooldown = 0;
        lastKeyboard = default;
        ReadInput(0, new KeyboardState(Keys.J), default, true);
    }

    private void SetKilnApproach(float remaining)
    {
        var ship = campaign.Flagship;
        var gate = campaign.GatePosition(ship.Sector, new(8));
        ship.Position = gate - Numerics.Normalize(gate) * (Campaign.JumpRadius + remaining - .1f);
        camera = X(ship.Position);
        zoom = desiredZoom = 1.06f;
    }

    private void SetBerthApproach(float range)
    {
        // Approach diagonally in a short viewport so the far berth lies outside the flight area.
        var bearing = range > 400 && FlightHudOffset < -200 ? Campaign.Unit(.5f) : Numerics.UnitX;
        campaign.Flagship.Position = bearing * range;
        campaign.Flagship.Velocity = Numerics.Zero;
        camera = X(campaign.Flagship.Position);
        zoom = desiredZoom = 2.1f;
    }

    private void PrepareHostedYardProbe()
    {
        campaign = Campaign.Legacy();
        var ship = campaign.Flagship;
        ship.Sector = ship.Next = new(9);
        ship.Docked = true;
        ship.HitPoints = 36;
        campaign.At(Catalog.Home).Port!.Facilities &= ~Facilities.Shipyard;
        campaign.Local.Port!.Stock = new(Alloy: 60, Cells: 40);
        campaign.Of(Banner.Freehold).Credits = 4200;
        service = ServicePage.Exchange;
        selectedSector = ship.Sector;
        SelectShip(ship);
        Navigate(Deck.Fleet);
        flightClock.Reset();
    }

    private void PrepareRescueProbe()
    {
        campaign = Campaign.Legacy();
        if (!Apply(new SetRelation(Banner.Cinder, Relation.War)).Ok)
            throw new InvalidOperationException("The rescue fixture could not establish hostile fire.");
        var ship = campaign.Flagship;
        var enemy = campaign.State.Ships.First(item => item.Banner == Banner.Cinder);
        campaign.State.RefitUndo = [new(ship.Id, Catalog.Home, ship.Fit, 100, campaign.State.Tick)];
        ship.ModuleWear = new float[8];
        ship.ModuleWear[(int)Slot.Drive] = 100;
        ship.Sector = ship.Next = new(1);
        ship.Position = new(350, 0);
        ship.Cargo = new(Alloy: 9, Cells: 5);
        ship.HitPoints = 4;
        ship.Shield = 0;
        probeEnvoyBalance = campaign.Credits;
        campaign.State.Shots.Add(new() { Owner = enemy.Id, Banner = enemy.Banner, Position = ship.Position - new Numerics(53, 0),
            Damage = 30, TicksLeft = 30, Velocity = new(5500, 0) });
        constructionAnchor = ship.Sector;
        selectedSector = new(4);
        Navigate(Deck.Atlas);
        flightClock.Reset();
    }

    private void PrepareAnchorProbe()
    {
        campaign = Campaign.Legacy();
        var ship = campaign.Flagship;
        ship.Sector = ship.Next = new(1);
        ship.Position = new(800, 0);
        ship.Cargo = Catalog.Station(Facility.Relay).Cost;
        campaign.Of(Banner.Freehold).Credits = 1600;
        constructionAnchor = null;
        service = ServicePage.Shipyard;
        Navigate(Deck.Cockpit);
        lastKeyboard = default;
        ReadInput(0, new KeyboardState(Keys.F4), default, true);
        if (deck != Deck.Station || selectedSector != ship.Sector || service != ServicePage.Facilities)
            throw new InvalidOperationException("F4 at an uncharted sector preserved the unrelated previous station service.");
        camera = X(ship.Position);
        toastSeconds = 0;
    }

    private void ProbeKeyboardSale()
    {
        var sellHold = hotspots.Single(item => item.Label == "SELL HOLD").Rect.Center;
        ReadInput(0, default, default, true);
        ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
        if (focus < 0 || !hotspots[focus].Rect.Contains(sellHold) || campaign.State.Progress.Sold != 0)
            throw new InvalidOperationException("Page Down must focus Sell Hold in the Exchange without selling.");
        ReadInput(0, new KeyboardState(Keys.Enter), default, true);
        var sold = campaign.State.Progress.Sold;
        if (sold < Campaign.FirstSaleTons || sold + campaign.Flagship.Cargo.Ore != 20)
            throw new InvalidOperationException($"Enter on Sell Hold failed to settle the first sale: {sold} t sold, " +
                $"{campaign.Flagship.Cargo.Ore} t aboard. {toast}");
    }

    private void ResizeProbeWindow(int width, int height)
    {
        graphics.PreferredBackBufferWidth = width;
        graphics.PreferredBackBufferHeight = height;
        graphics.ApplyChanges();
    }

    // Drift, dash, vent, toggle latches, the stick dead zone and rumble, driven through the real input path.
    private void ProbeFlightVerbsAndInputOptions()
    {
        var ship = campaign.Flagship;
        var wheel = lastMouse.ScrollWheelValue;
        var pointer = ProbePointer(700, 300, wheel);
        var saved = (settings.ToggleBoost, settings.ControllerRumble, settings.StickDeadZonePercent, mouseSteering);
        mouseSteering = false;
        navCooldown = 0;
        void Frame(params Keys[] keys) => ReadInput(Campaign.StepTime, new KeyboardState(keys), pointer, true);
        Frame();
        ship.Velocity = new(90, 0);
        ship.Heading = 0;
        for (var frame = 0; frame < 30; frame++) Frame(bindings.Get(Bind.Drift), bindings.Get(Bind.TurnRight), bindings.Get(Bind.Thrust));
        if ((ship.Velocity - new System.Numerics.Vector2(90, 0)).Length() > 1f || MathF.Abs(ship.Heading) < .5f || !drifting)
            throw new InvalidOperationException($"Drift key did not hold velocity while turning: v {ship.Velocity}, heading {ship.Heading}.");
        Frame();
        settings.ControllerRumble = true;
        ship.Shield = ship.MaximumShield;
        ship.DashCooldown = 0;
        Frame(bindings.Get(Bind.Dash), bindings.Get(Bind.StrafeRight));
        UpdateRumble(Campaign.StepTime);
        if (ship.DashCooldown == 0 || presentedRumble.Low <= 0)
            throw new InvalidOperationException("Dash key did not dash or the controller did not rumble.");
        settings.ControllerRumble = false;
        UpdateRumble(Campaign.StepTime);
        if (presentedRumble != (0, 0)) throw new InvalidOperationException("Rumble kept running after it was switched off.");
        Frame();
        ship.Heat = 90;
        Frame(bindings.Get(Bind.Vent));
        if (ship.VentTicks == 0 || ship.Shield > 0) throw new InvalidOperationException("Vent key did not vent.");
        for (var frame = 0; frame < Campaign.VentDuration + 2; frame++) Frame();
        settings.ToggleBoost = true;
        ship.Shield = ship.MaximumShield;
        ship.Heat = 0;
        ship.Velocity = default;
        Frame(bindings.Get(Bind.Boost));
        for (var frame = 0; frame < 8; frame++) Frame();
        if (!ship.DriveOutput.Boosting) throw new InvalidOperationException("Toggle boost did not latch after release.");
        Frame(bindings.Get(Bind.Boost));
        Frame();
        if (ship.DriveOutput.Boosting) throw new InvalidOperationException("A second press did not release toggle boost.");
        Frame(bindings.Get(Bind.Boost));
        Frame(bindings.Get(Bind.Brake));
        Frame();
        if (ship.DriveOutput.Boosting) throw new InvalidOperationException("Braking did not release toggle boost.");
        settings.StickDeadZonePercent = 26;
        CycleStickDeadZone();
        if (settings.StickDeadZonePercent != 34 || ControllerAxis(.3f) != 0 || ControllerAxis(1f) != 1)
            throw new InvalidOperationException("Stick dead zone did not cycle to 34% and rescale.");
        CycleStickDeadZone();
        if (settings.StickDeadZonePercent != 6 || ControllerAxis(.3f) <= 0)
            throw new InvalidOperationException("Stick dead zone did not wrap to 6%.");
        (settings.ToggleBoost, settings.ControllerRumble, settings.StickDeadZonePercent, mouseSteering) = saved;
        stickDeadZone = settings.StickDeadZonePercent / 100f;
        Frame();
        Console.WriteLine("Drift held velocity while turning; dash, vent, toggle boost, stick dead zone and rumble passed.");
    }

    // A held right button must keep firing; the quick-cut wheel opens on the middle button.
    private void ProbeHeldMouseFire()
    {
        var ship = campaign.Flagship;
        var wheel = lastMouse.ScrollWheelValue;
        navCooldown = 0;
        ship.FireCooldown = 0;
        ship.Heat = 0;
        var shots = 0;
        var previous = 0;
        for (var frame = 0; frame < 60; frame++)
        {
            ReadInput(Campaign.StepTime, default, ProbePointer(700, 300, wheel, right: ButtonState.Pressed), true);
            if (RadialOpen)
                throw new InvalidOperationException("Holding the right mouse button opened the quick-cut wheel.");
            if (ship.FireCooldown > previous) shots++;
            previous = ship.FireCooldown;
        }
        if (shots < 2)
            throw new InvalidOperationException($"A held right mouse button fired {shots} time(s) in one second.");
        ReadInput(Campaign.StepTime, default, ProbePointer(700, 300, wheel), true);
        for (var frame = 0; frame < 15; frame++)
            ReadInput(Campaign.StepTime, default, ProbePointer(700, 300, wheel, middle: ButtonState.Pressed), true);
        if (!RadialOpen)
            throw new InvalidOperationException("Holding the middle mouse button did not open the quick-cut wheel.");
        ReadInput(Campaign.StepTime, default, ProbePointer(700, 300, wheel), true);
        if (RadialOpen)
            throw new InvalidOperationException("Releasing the middle mouse button left the quick-cut wheel open.");
        Console.WriteLine($"A held right mouse button fired {shots} shots in one second; the middle button opened and closed the quick-cut wheel.");
    }

    private MouseState ProbePointer(int x, int y, int wheel, ButtonState left = ButtonState.Released, ButtonState right = ButtonState.Released,
        ButtonState middle = ButtonState.Released)
    {
        var bounds = Window.ClientBounds;
        var buffer = GraphicsDevice.PresentationParameters;
        var client = new Vector2(x, y);
        var pixel = new Vector2(viewport.X + x * viewport.Width / (float)Width, viewport.Y + y * viewport.Height / (float)canvasHeight);
        if (AdaptiveConsole && MapConsolePointer(client, toCanvas: false, out var consolePoint))
            pixel = consolePoint;
        else if (stackedAtlas && (MapPointBetween(client, atlasBodySource, atlasBodyViewport, out var atlasPoint) ||
            atlasDossier && MapPointBetween(client, AtlasChartSource, atlasOverviewViewport, out atlasPoint) ||
            MapPointBetween(client, new(0, 0, Width, AtlasMastheadHeight), atlasHeaderViewport, out atlasPoint)))
            pixel = atlasPoint;
        var clientX = (int)MathF.Round(pixel.X * bounds.Width / buffer.BackBufferWidth);
        var clientY = (int)MathF.Round(pixel.Y * bounds.Height / buffer.BackBufferHeight);
        if (clientX < 0 || clientX >= bounds.Width || clientY < 0 || clientY >= bounds.Height)
            throw new InvalidOperationException("The resize case pointed outside the native client.");
        return new(clientX, clientY, wheel, left, middle, right, ButtonState.Released, ButtonState.Released);
    }

    private void CaptureVista(SectorId sector, string name, Numerics position = default)
    {
        captureLayer = CaptureLayer.Sky;
        campaign.Flagship.Sector = sector;
        campaign.Flagship.Next = sector;
        campaign.Flagship.Position = position;
        campaign.Flagship.Velocity = default;
        camera = X(position);
        captureNext = name;
    }

    private void PrepareDriveProbe()
    {
        captureLayer = CaptureLayer.Scene;
        campaign = Campaign.Legacy();
        effects.Clear();
        campaign.Local.Rocks.Clear();
        campaign.Flagship.Position = new(-650, 0);
        campaign.Flagship.Heading = -.18f;
        campaign.Flagship.Velocity = new(178, -42);
        campaign.Flagship.Heat = 100;
        camera = X(campaign.Flagship.Position);
        desiredZoom = zoom = 1.31f;
        flightClock.Reset();
        Navigate(Deck.Cockpit);
    }

    private void PrepareYardProbe()
    {
        campaign = Campaign.Legacy();
        campaign.Flagship.Docked = true;
        campaign.Flagship.Position = new(0, 95);
        campaign.Flagship.Cargo = new(Alloy: 10);
        campaign.Local.Port!.Stock = new(Cells: 40, Silica: 16);
        campaign.Of(Banner.Freehold).Credits = 2400;
        selectedSector = Catalog.Home;
        service = ServicePage.Shipyard;
        marketQuantity = 5;
        flightClock.Reset();
        Navigate(Deck.Station);
    }

    private void PrepareBerthProbe()
    {
        campaign = Campaign.Legacy();
        campaign.Flagship.Position = new(430, 0);
        selectedJump = new(1);
        selectedSector = Catalog.Home;
        service = ServicePage.Exchange;
        camera = X(campaign.Flagship.Position);
        desiredZoom = zoom = 1;
        effects.Clear();
        flightClock.Reset();
        Array.Clear(presentedTransitions);
        Navigate(Deck.Cockpit);
    }

    private void PrepareEscortProbe()
    {
        campaign = Campaign.Legacy();
        campaign.Of(Banner.Freehold).Credits = 4200;
        campaign.Local.Port!.Stock = new(Alloy: 48, Cells: 42);
        if (!ProbeCommission(Hull.Escort, Catalog.Home).Ok || !Apply(new Construct(Catalog.Home, Facility.Battery)).Ok)
            throw new InvalidOperationException("The escort fixture could not commission its ship and battery.");
        var escort = campaign.State.Ships[^1];
        if (!Apply(new Recruit(escort.Id, escort.RequiredCrew)).Ok)
            throw new InvalidOperationException("The escort fixture could not recruit its crew.");
        campaign.Flagship.Position = new(0, 205);
        escort.Position = new(120, 205);
        selectedSector = Catalog.Home;
        service = ServicePage.Facilities;
        SelectShip(escort);
        Navigate(Deck.Fleet);
    }

    private void PrepareContractProbe()
    {
        campaign = Campaign.Legacy();
        campaign.Local.Port!.MarketStock = new(Cells: 15);
        campaign.At(new(1)).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay,
            Stock = new(Cells: 10), Funds = 2400 };
        campaign.Flagship.Docked = true;
        campaign.Flagship.Position = new(0, 95);
        campaign.State.Progress.VisitedMask |= 1 << 1;
        campaign.Of(Banner.Freehold).Credits = 1200;
        probeEnvoyBalance = campaign.Credits;
        selectedSector = Catalog.Home;
        service = ServicePage.Exchange;
        freightBoard = false;
        freightCarrier = null;
        flightClock.Reset();
    }

    private void PreparePledgeProbe()
    {
        campaign = Campaign.Legacy();
        foreach (var value in new[] { 0, 1, 2, 3, 4, 5, 6 })
        {
            var sector = campaign.At(new(value));
            sector.Controller = Banner.Freehold;
            sector.Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Stock = new(Cells: 14),
                SupplySeconds = 14 };
        }
        branch = Branch.Passage;
        Navigate(Deck.Charter);
    }

    private void PrepareCrewPostingProbe()
    {
        campaign = Campaign.Legacy();
        campaign.Local.Port!.Stock = new(Alloy: 47, Cells: 42);
        campaign.At(new(1)).Port = new() { Owner = Banner.Freehold, Facilities = Facilities.Relay, Funds = 2400 };
        campaign.At(new(1)).Controller = Banner.Freehold;
        campaign.Of(Banner.Freehold).Credits = 4200;
        if (!ProbeCommission(Hull.Hauler, Catalog.Home).Ok)
            throw new InvalidOperationException("The regional posting fixture could not commission its carrier.");
        var worker = campaign.State.Ships[^1];
        if (!Apply(new Recruit(worker.Id, worker.RequiredCrew)).Ok ||
            !Apply(new Assign(worker.Id, new(Duty.Haul, Catalog.Home, new(1), Material.Cells, StockTarget: 20))).Ok)
            throw new InvalidOperationException("The regional posting fixture could not crew and assign its carrier.");
        worker.HitPoints *= .57f;
        worker.Deliveries = 1;
        campaign.State.Progress.Delivered = 18;
        SelectShip(worker);
        Navigate(Deck.Fleet);
        flightClock.Reset();
    }

    private void PrepareAtlasDraft()
    {
        captureLayer = CaptureLayer.Scene;
        campaign = Campaign.Legacy();
        campaign.At(Catalog.Home).Port!.SupplySeconds = 18;
        foreach (var id in new[] { 1, 3, 6 })
            campaign.At(new(id)).Port = new()
            {
                Owner = Banner.Freehold, Facilities = Facilities.Relay, SupplySeconds = 18
            };
        campaign.Flagship.Position = new(0, 95);
        campaign.Flagship.Docked = true;
        campaign.Of(Banner.Freehold).Credits = 4500;
        if (!ProbeCommission(Hull.Hauler, Catalog.Home).Ok)
            throw new InvalidOperationException("The Atlas fixture could not commission a hauler.");
        var hauler = campaign.State.Ships[^1];
        if (!Apply(new Recruit(hauler.Id, hauler.RequiredCrew)).Ok)
            throw new InvalidOperationException("The Atlas fixture could not crew its hauler.");
        if (!Apply(new Assign(hauler.Id, new(Duty.Mine, Catalog.Home, Catalog.Home))).Ok)
            throw new InvalidOperationException("The Atlas fixture could not stage its starting order.");
        SelectShip(hauler);
        selectedSector = Catalog.Home;
        ChooseAtlasLayer(ChartLayer.Routes);
        Navigate(Deck.Atlas);
    }

    private void PrepareRelaySupplyProbe()
    {
        campaign = Campaign.Legacy();
        campaign.Of(Banner.Freehold).Credits = 4500;
        var ship = campaign.Flagship;
        var destination = new SectorId(1);
        var relay = Catalog.Station(Facility.Relay);
        ship.Sector = ship.Next = destination;
        ship.Docked = false;
        ship.Position = Numerics.Zero;
        ship.Cargo = relay.Cost;
        if (!Apply(new Construct(destination, Facility.Relay)).Ok || ship.Cargo.Cells != 0 || campaign.Supplied(destination))
            throw new InvalidOperationException("The construction recipe unexpectedly powered its new relay.");
        ship.Sector = ship.Next = Catalog.Home;
        ship.Docked = true;
        campaign.At(Catalog.Home).Port!.Stock = new(Alloy: 48, Cells: 42);
        if (!ProbeCommission(Hull.Hauler, Catalog.Home).Ok)
            throw new InvalidOperationException("Could not commission the relay supply carrier.");
        var carrier = campaign.State.Ships[^1];
        if (!Apply(new Recruit(carrier.Id, carrier.RequiredCrew)).Ok ||
            !Apply(new Assign(carrier.Id, new(Duty.Mine, Catalog.Home, Catalog.Home))).Ok)
            throw new InvalidOperationException("Could not crew the relay supply carrier and assign its original mining order.");
        campaign.At(Catalog.Home).Port!.Stock = new(Cells: 30);
        probeRelayCarrier = carrier.Id;
        probeRelayDigest = campaign.Digest();
        SelectChartSector(destination);
        ChooseAtlasLayer(ChartLayer.Claims);
        Navigate(Deck.Atlas);
        toastSeconds = 0;
    }

    private void PrepareOccupiedClaimProbe()
    {
        campaign = Campaign.Legacy();
        var target = new SectorId(2);
        var unaffected = new SectorId(1);
        foreach (var sector in campaign.State.Sectors)
            if (sector.Port is null) sector.Port = new() { Owner = Banner.Vesper, Facilities = Facilities.Relay };
        campaign.At(target).Port = new() { Owner = Banner.Vesper, Facilities = Facilities.Relay };
        campaign.At(unaffected).Port = new() { Owner = Banner.Meridian, Facilities = Facilities.Relay };
        campaign.At(unaffected).Controller = null;
        campaign.State.Diplomacy.Single(relation => relation.A == Banner.Freehold && relation.B == Banner.Meridian).Status = Relation.Trade;
        var home = campaign.At(Catalog.Home);
        home.Port!.Facilities |= Facilities.Shipyard;
        home.Port.SupplySeconds = 16;
        home.Controller = Banner.Freehold;
        var pilot = campaign.Flagship;
        pilot.Sector = pilot.Next = target;
        pilot.Position = default;
        pilot.Docked = true;
        foreach (var (name, belt) in new[] { ("Kestrel 27", target), ("Wayward", unaffected) })
            campaign.State.Ships.Add(new()
            {
                Id = new(campaign.State.NextShip++), Banner = Banner.Freehold, Hull = Hull.Miner, Name = name,
                Sector = Catalog.Home, Next = belt, TransitSeconds = 5, Fit = Catalog.DefaultFit(Hull.Miner),
                Crew = Catalog.Ship(Hull.Miner).Crew, Fuel = 17, HitPoints = Catalog.Ship(Hull.Miner).HullPoints,
                Order = new(Duty.Mine, Catalog.Home, Catalog.Home, Material.Ice, ProspectNearby: true),
                ProspectingSector = belt, Voyage = Voyage.InLane
            });
        SelectChartSector(target);
        ChooseAtlasLayer(ChartLayer.Claims);
        Navigate(Deck.Atlas);
        SetPlanningPause(true);
        toastSeconds = 0;
        probeRelayDigest = campaign.Digest();
    }

    private void ProbeFocusPrimary(string label)
    {
        lastKeyboard = default;
        ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
        if (focus < 0 || hotspots[focus].Label != label)
            throw new InvalidOperationException($"Page Down did not focus {label}.");
    }

    private void ProbeNavigation(Keys key, double elapsed, Deck expectedDeck, bool expectedPause)
    {
        lastKeyboard = default;
        ReadInput(elapsed, new KeyboardState(key), default, true);
        if (deck != expectedDeck || planningPaused != expectedPause)
            throw new InvalidOperationException($"{key} did not open {expectedDeck} with pause {expectedPause}.");
    }

    private void ClickChartSector(SectorId id)
    {
        var point = MapPoint(id);
        ProbeClick((int)point.X, (int)point.Y);
    }

    private void VerifyHullSilhouettes()
    {
        var signatures = new HashSet<ulong>();
        foreach (var banner in Catalog.Banners)
        foreach (var hull in Catalog.Hulls)
        {
            var texture = art.Ship(banner, hull);
            var pixels = new Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            ulong hash = 14695981039346656037;
            for (var y = 0; y < texture.Height; y++)
            for (var x = 0; x < texture.Width; x++)
            {
                var opaque = pixels[y * texture.Width + x].A >= 128;
                if (opaque && (x == 0 || y == 0 || x == texture.Width - 1 || y == texture.Height - 1))
                    throw new InvalidOperationException($"Hull art crosses its texture edge. {banner} / {hull}");
                hash = unchecked((hash ^ (opaque ? 1UL : 0UL)) * 1099511628211);
            }
            if (!signatures.Add(hash)) throw new InvalidOperationException($"Hull silhouette was reused. {banner} / {hull}");
        }
        Console.WriteLine($"Faction art has {signatures.Count} distinct alpha silhouettes within their texture bounds.");
    }

    private bool portPlate, assemblyPlate, architecturePlate, equipmentPlate, beamModPlate;

    private void DrawHullPlate()
    {
        if (beamModPlate)
        {
            DrawBeamModPlate();
            return;
        }
        if (equipmentPlate)
        {
            DrawEquipmentPlate();
            return;
        }
        if (architecturePlate)
        {
            DrawArchitecturePlate();
            return;
        }
        if (assemblyPlate)
        {
            DrawAssemblyPlate();
            return;
        }
        if (portPlate)
        {
            DrawPortPlate();
            return;
        }
        draw.Begin();
        draw.Head("Faction hulls", 64, 43, 44, Ink.Text);
        Label("FLIGHT ART · LARGE AND TACTICAL SIZES", 65, 99, Ink.Dim);
        foreach (var hull in Catalog.Hulls)
        {
            var x = 217 + (int)hull * 137;
            draw.Center(hull.ToString().ToUpperInvariant(), new(x, 154), 16, Ink.Dim);
        }
        foreach (var banner in Catalog.Banners)
        {
            var y = 211 + (int)banner * 161;
            Label(Catalog.Faction(banner).ShortName, 65, y + 49, Procedural.Banners[(int)banner]);
            draw.Rect(64, y - 8, 1307, 1, Ink.Line);
            foreach (var hull in Catalog.Hulls)
            {
                var x = 217 + (int)hull * 137;
                var texture = art.Ship(banner, hull);
                draw.Sprite(texture, new(x, y + 48), 114, 114, 0, Color.White);
                draw.Sprite(texture, new(x, y + 121), 24, 24, 0, Color.White);
            }
        }
        draw.End();
    }

    private void PrepareHandlingView()
    {
        campaign = Campaign.Legacy();
        effects.Clear();
        var ship = campaign.Flagship;
        ship.Position = new(0, 95);
        ship.Docked = true;
        ship.Fit = Catalog.Standard with { Drive = Module.Torch, Core = Module.HotCore, Hold = Module.ShieldedRack };
        ship.Cargo = new(Ore: 34);
        ship.Heat = 100;
        camera = X(ship.Position);
        selectedSector = ship.Sector;
        SelectShip(ship);
        service = ServicePage.Fittings;
        slot = Slot.Drive;
        desiredZoom = 1.06f;
        Navigate(Deck.Station);
        Console.WriteLine("Handling view uses a 34 t loaded Wren at 100 percent heat and 62 percent thrust.");
    }

    private void PrepareStressView()
    {
        campaign = Campaign.Legacy();
        var registry = campaign.State.Ships;
        var wing = new SectorId(0);
        for (var i = 0; i < 249; i++)
        {
            var position = new Numerics((i % 19 - 9) * 72, (i / 19 - 6) * 69 + 480);
            var banner = i % 2 == 0 ? Banner.Cinder : Banner.Vesper;
            var type = i % 4 == 0 ? Hull.Frigate : i % 7 == 0 ? Hull.Capital : Hull.Escort;
            var fitting = Catalog.DefaultFit(type);
            registry.Add(new()
            {
                Id = new(campaign.State.NextShip++), Banner = banner, Hull = type, Name = $"Stress contact {i}",
                Sector = wing, Next = wing, Fit = fitting, Position = position, Heading = i * .7f,
                HitPoints = Catalog.Ship(type).HullPoints, Shield = Catalog.Part(fitting.Shield).Rating,
                Crew = Catalog.Ship(type).Crew, Order = new(Duty.Patrol, wing, wing)
            });
        }
        campaign.Flagship.Position = new(30, 580);
        camera = X(campaign.Flagship.Position);
        desiredZoom = .66f;
        zoom = desiredZoom;
        Navigate(Deck.Cockpit);
        Console.WriteLine("Stress view starting with 250 active spacecraft and repeated 2,010-particle bursts.");
    }

    private void PlayProbe()
    {
        replay ??= ReplayRecording.Read(Path.Combine(probeDirectory!, "campaign.replay.json"));
        if (probeFrame++ == 0 && replay.Seed != campaign.State.Seed)
        {
            campaign = Campaign.New(replay.Seed);
            camera = X(campaign.Flagship.Position);
        }
        if (!openingProbe && !checkedMidgameRestore && campaign.State.Tick >= 18000 && marker is null)
        {
            // Exercise actual keyboard bindings, including the asynchronous publisher, in this replay's isolated slot.
            var before = campaign;
            var expected = campaign.Digest();
            ReadInput(0, new KeyboardState(bindings.Get(Bind.Save)), default, true);
            ReadInput(0, default, default, true);
            DrainSavePublisher();
            ReadInput(0, new KeyboardState(bindings.Get(Bind.Restore)), default, true);
            ReadInput(0, default, default, true);
            if (ReferenceEquals(before, campaign) || campaign.Digest() != expected)
                throw new InvalidDataException($"Midgame UI save and restore failed at tick {before.State.Tick}.");
            checkedMidgameRestore = true;
            Console.WriteLine($"Midgame UI save and restore matched at tick {campaign.State.Tick}.");
            return;
        }
        if (marker is not null)
        {
            var routeMarker = marker.StartsWith(FrontierRouteMarker, StringComparison.Ordinal);
            if (markerWarmup > 0)
            {
                if (routeMarker && markerWarmup == 8)
                {
                    ProbeClick(1205, 675);
                    if (layer != ChartLayer.Routes) throw new InvalidDataException("The atlas did not show supply routes.");
                }
                markerWarmup--;
                return;
            }
            if (routeMarker)
            {
                if (campaign.Flagship.Cargo.Cells < 3 || campaign.Flagship.Sector != Catalog.Home)
                    throw new InvalidDataException("No loaded replacement cells for the interrupted relay.");
                Console.WriteLine($"Atlas routes opened with a loaded flagship for relay {selectedSector.Value}.");
            }
            if (!routeMarker && marker.StartsWith("20-claim-", StringComparison.Ordinal))
            {
                var expectedLink = marker.StartsWith("20-claim-restored-", StringComparison.Ordinal) ||
                    marker.StartsWith("20-claim-stable-", StringComparison.Ordinal);
                if (atlasCorridorLinks.Contains(selectedSector) != expectedLink)
                    throw new InvalidDataException($"Atlas supply links disagree with the corridor at {marker}.");
                Console.WriteLine($"Atlas supply link verified at {marker}.");
            }
            if (openingProbe && marker == "01a-survey-return" && !sortieTargetPresented)
                throw new InvalidDataException("The first survey had no visible cutter target.");
            captureNext = marker;
            marker = null;
            return;
        }
        var budget = openingProbe ? 120 : replayTickBudget;
        while (budget > 0 && segmentIndex < replay.Segments.Length)
        {
            var segment = replay.Segments[segmentIndex];
            if (openingProbe && segment.Commands.Length != 0)
            {
                if (!entry)
                {
                    entry = true;
                    return;
                }
                ReplayOpeningAction(segment.Commands.Single());
                return;
            }
            if (!entry)
            {
                entry = true;
                ticksRemaining = segment.Ticks;
                for (int i = 0; i < segment.Commands.Length; i++)
                    segment.VerifyResult(i, Apply(segment.Commands[i]), campaign.State.Tick);
                segment.VerifyCheckpoint(campaign);
                if (segment.Capture is { } image)
                {
                    StageCapture(image);
                    segmentIndex++;
                    entry = false;
                    return;
                }
            }
            var step = Math.Min(budget, ticksRemaining);
            for (var i = 0; i < step; i++)
            {
                campaign.Step(segment.Input);
                replay.VerifyTick(campaign, segmentIndex);
            }
            if (step != 0)
            {
                foreach (var signal in campaign.Signals)
                {
                    effects.Receive(signal, reducedMotion);
                    if (campaign.State.Progress.Won && signal.Kind == NoticeKind.Hit &&
                        signal.Source == campaign.Flagship.Id)
                        confirmedHelmHit = true;
                }
                campaign.ClearSignals();
            }
            budget -= step;
            ticksRemaining -= step;
            if (ticksRemaining != 0) continue;
            segmentIndex++;
            entry = false;
        }
        if (segmentIndex != replay.Segments.Length) return;
        var digest = campaign.Digest();
        if (digest != replay.FinalDigest)
            throw new InvalidDataException($"Expected {replay.FinalDigest}, replay produced {digest}.");
        if (openingProbe)
        {
            var progress = campaign.State.Progress;
            if (progress.Sold < Campaign.FirstSaleTons || progress.Refit == 0 || progress.Delivered < 18 || openingActions == 0)
                throw new InvalidDataException("The opening UI did not reach the first independent delivery.");
            Console.WriteLine($"Opening UI matched {digest} using {openingActions} visible actions. Sold {progress.Sold} t and crew delivered {progress.Delivered} t.");
        }
        else
        {
            var recoveryOnly = replay.Segments.LastOrDefault()?.Capture?.StartsWith("20-claim-stable-", StringComparison.Ordinal) == true;
            if (!campaign.State.Progress.Won || !checkedMidgameRestore || !recoveryOnly && !confirmedHelmHit)
                throw new InvalidDataException("Replay missing ratification, midgame restore or its final recovery or combat proof.");
            Console.WriteLine($"Desktop replay matched {digest} after {campaign.State.Tick} ticks and won.");
        }
        PrintRenderSamples();
        WriteBenchmarkSeries("Cockpit draw CPU", cockpitSamples);
        WriteBenchmarkSeries("Fragment build CPU", fragmentSamples);
        PrintFlightLayout();
        Exit();
    }

    private void ReplayOpeningAction(Command command)
    {
        (int X, int Y) FindControl(string label)
        {
            var target = hotspots.FirstOrDefault(item => item.Enabled && item.Label == label) ??
                throw new InvalidDataException($"Opening {command} needs {label} in {deck}: {string.Join(", ", hotspots.Select(h => h.Label))}");
            return (target.Rect.Center.X, target.Rect.Center.Y);
        }
        (int X, int Y) AwardControl(ChooseCharterReward reward)
        {
            var charter = Campaign.Charters[reward.Award];
            return openingClick switch
            {
                0 => (871, 41),
                1 => FindControl(charter.Branch.ToString().ToUpperInvariant()),
                2 => FindControl($"REWARD OPTIONS · {charter.Name}"),
                _ => FindControl(reward.Award == Campaign.WakeAward ? "TAKE CASH" :
                    campaign.QuoteCharterRewards(reward.Award).Single(grant => grant.Kind == reward.Choice).Label)
            };
        }
        if (command is ChooseCharterReward or FileCharter)
        {
            var action = command is ChooseCharterReward reward ? AwardControl(reward) : openingClick switch
            {
                0 => (X: 871, Y: 41),
                1 => FindControl("PASSAGE"),
                2 => FindControl($"REWARD OPTIONS · {Campaign.Charters[Campaign.WakeAward].Name}"),
                _ => FindControl("FIT FAR-FIELD ARRAY")
            };
            ProbeClick(action.X, action.Y);
            if (++openingClick < 4) return;
        }
        else
        {
            // Coordinates are in the same logical canvas used for live pointer hit testing.
            (int X, int Y)[] clicks = command switch
            {
                Dock => [(DockAction.Center.X, DockAction.Center.Y)],
                TradeHold => [(740, 41), (780, 161), openingClick == 2 ? FindControl("SELL HOLD") : default],
                ClaimContract => [(871, 41), (195, 785)],
                Equip { Module: Module.Torch } => [(740, 41), (1300, 161), (878, 552)],
                QueueHull { Hull: Hull.Miner } => [(740, 41), (1120, 161), (874, 411)],
                Recruit => [(612, 41), (910, 697)],
                Assign => [(612, 41), (623, 697)],
                _ => throw new InvalidDataException($"Unexpected opening action {command}.")
            };
            var click = clicks[openingClick++];
            ProbeClick(click.X, click.Y);
            if (openingClick < clicks.Length) return;
        }
        replay!.Segments[segmentIndex].VerifyResult(0,
            lastOpeningResult ?? throw new InvalidDataException($"No control applied {command}."), campaign.State.Tick);
        lastOpeningResult = null;
        openingClick = 0;
        openingActions++;
        segmentIndex++;
        entry = false;
    }

    private void PrintFlightLayout()
    {
        Console.WriteLine($"Atlas layout verified at {viewport.Width}×{viewport.Height} across {atlasLayoutChecks} frames without foreground overlap or clipping.");
        Console.WriteLine($"Flight layout verified at {viewport.Width}×{viewport.Height} across {flightLayoutChecks} frames. " +
            $"Peak active non-player contacts {highestContactCount}. Dense mode rendered up to {mostDetailContacts} full hulls " +
            $"and {mostGroups} groups, with zero layout-bound or contact-overlap violations.");
    }

    private void StageCapture(string image)
    {
        if (image.StartsWith("19-helm-hit-", StringComparison.Ordinal) && !confirmedHelmHit)
            throw new InvalidDataException("Desktop replay reached the helm checkpoint without a confirmed flagship hit.");
        marker = image;
        markerWarmup = 13;
        selectedSector = campaign.Flagship.Sector;
        selectedShip = campaign.Flagship.Id;
        if (image == "02a-wake-award")
        {
            branch = Branch.Passage;
            Navigate(Deck.Charter);
        }
        else if (image.Contains("exchange") || image.Contains("market"))
        {
            service = ServicePage.Exchange;
            Navigate(Deck.Station);
        }
        else if (image.Contains("refit"))
        {
            service = ServicePage.Fittings;
            if (image == "04-survey-refit") slot = Slot.Scanner;
            Navigate(Deck.Station);
        }
        else if (image.Contains("industry"))
        {
            service = ServicePage.Facilities;
            Navigate(Deck.Station);
        }
        else if (image.Contains("fleet") || image.Contains("chain"))
        {
            Navigate(Deck.Fleet);
            var ship = OwnedFleet().LastOrDefault();
            if (ship is not null) SelectShip(ship);
        }
        else if (image.Contains("claim") || image.Contains("war") || image.Contains("victory"))
        {
            var last = image.LastIndexOf('-');
            if (last >= 0 && int.TryParse(image[(last + 1)..], out var id) && Campaign.Valid(new(id))) selectedSector = new(id);
            layer = ChartLayer.Claims;
            Navigate(Deck.Atlas);
            CheckFrontierMarker(image);
        }
        else Navigate(Deck.Cockpit);
        deckBlend = 1;
        camera = X(campaign.Flagship.Position);
        toastSeconds = 0;
        Console.WriteLine($"Captured {image} at tick {campaign.State.Tick}.");
    }

    private void CheckFrontierMarker(string image)
    {
        if (!image.StartsWith("20-claim-", StringComparison.Ordinal)) return;
        var sector = campaign.At(selectedSector);
        var supplied = campaign.Supplied(sector.Id);
        var expected = image.Split('-')[2] switch
        {
            "unpowered" => !supplied && sector.Controller == Banner.Freehold,
            "restored" or "stable" => supplied && sector.Controller == Banner.Freehold && campaign.ConnectedClaims() >= 7,
            "lost" or "routes" => !supplied && sector.Controller is null,
            _ => false
        };
        if (!expected || sector.Port is not { Owner: Banner.Freehold })
            throw new InvalidDataException($"Unexpected frontier state at {image}.");
    }

    private void ProbeClick(int x, int y)
    {
        cursor = new(x, y);
        if (hotspots.LastOrDefault(target => target.Rect.Contains(cursor.ToPoint())) is not { Enabled: true } ||
            !ActivateAt(cursor))
            throw new InvalidOperationException($"No enabled {deck} control at {x},{y}.");
        cursor = cursorInitial;
    }

    private void PrintRenderSamples()
    {
        if (renderSamples.Count < 2) return;
        var sorted = renderSamples.Order().ToArray();
        Console.WriteLine($"Hidden DesktopGL render CPU {sorted.Length} frames p50={sorted[sorted.Length / 2]:F2} ms " +
            $"p95={sorted[(int)(sorted.Length * .95f)]:F2} ms p99={sorted[(int)(sorted.Length * .99f)]:F2} ms.");
    }

    private void SampleRender(long began)
    {
        if ((benchmarkProbe ? benchmarkStarted > 0 : probeDirectory is not null && probeFrame > 3) && captureNext is null)
        {
            var elapsed = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            renderSamples.Add(elapsed);
            if (driveProbe && deck == Deck.Cockpit) cockpitSamples.Add(elapsed);
        }
    }
}
