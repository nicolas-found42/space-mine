using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly bool expeditionCapture = Environment.GetEnvironmentVariable("FAR_CLAIM_EXPEDITION_CAPTURE") == "1";

    private void ExpeditionProbe(int frameIndex)
    {
        void Select(string label)
        {
            var control = hotspots.FirstOrDefault(x => x.Label == label && x.Enabled) ??
                throw new InvalidOperationException($"No enabled {label} in {deck} [{string.Join(", ", hotspots.Select(h => h.Label))}]");
            var center = control.Rect.Center;
            ProbeClick(center.X, center.Y);
        }

        switch (frameIndex)
        {
            case 1:
                setup.Seed = 41702;
                Navigate(Deck.Setup);
                break;
            case 3:
                ProbeClick(396, 327);
                break;
            case 5:
                ProbeClick(633, 382);
                break;
            case 6: Select("CORE SECURITY · 1 HOP FROM HOME"); break;
            case 7:
                ProbeClick(520, 633);
                captureNext = "01-expedition-setup";
                break;
            case 9:
                if (campaign.State.Tick != 0) throw new InvalidDataException("Setup advanced the clock.");
                ReadInput(0, new KeyboardState(Keys.PageDown), default, true);
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Cockpit || !campaign.IsIronman ||
                    campaign.State.Config is not { SecurityRadius: 2, Uncharted.Count: 1, DeadspaceSectors.Count: 1 })
                    throw new InvalidDataException("Setup did not launch the selected chart.");
                campaign.Local.Port!.SupplySeconds = 3;
                campaign.Exploration.Relics.Add(RelicKind.FluxCondenser);
                campaign.Local.Flotsam.Add(new() { Units = 4, Position = campaign.Flagship.Position + new System.Numerics.Vector2(48, 0), TicksLeft = 600 });
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.V), default, true);
                break;
            case 11: Select("FIELD INSTRUMENTS"); break;
            case 12:
                Select("SURVEY · FULL CIRCLE");
                Select("TOGGLE OVERVIEW TOOLS");
                break;
            case 13:
                if (!campaign.State.DirectionalScan) throw new InvalidDataException("Survey still omnidirectional.");
                Select("SAVE POSITION");
                break;
            case 15: Select("STRUCTURES"); break;
            case 17: Select("TOW NEAREST CARGO"); break;
            case 19:
                if (campaign.TowedCargo?.Units != 4 || campaign.State.Bookmarks?.Count != 1)
                    throw new InvalidDataException("Cargo tether or position fix missing.");
                Select("ACTIVATE TRIUMPH");
                toastSeconds = 0;
                captureNext = "02-instruments";
                break;
            case 21:
                if (campaign.Local.Port!.SupplySeconds != 18) throw new InvalidDataException("Failed to apply relic.");
                Select("RELEASE TOW · 4 T");
                break;
            case 23: Select("STOW TOOLS"); break;
            case 25: Select("APPROACH"); break;
            case 26:
                Select("COMMAND MENU");
                captureNext = "02a-command-menu";
                break;
            case 27:
                if (deck != Deck.Cockpit || !campaign.Flagship.ToolsStowed || ResolveFix() is null)
                    throw new InvalidDataException("Saved waypoint not connected to helm.");
                Select("TACTICS");
                break;
            case 29: Select("PAUSE FOR ORDERS"); captureNext = "03-tactical-pause"; break;
            case 31:
                var tick = campaign.State.Tick;
                RunTicks(.1, default);
                if (!campaign.State.TacticalPaused || campaign.State.Tick != tick)
                    throw new InvalidDataException("Tactical orders did not stop the clock.");
                Select("PAUSE FOR ORDERS");
                break;
            case 33:
                if (campaign.State.TacticalPaused) throw new InvalidDataException("Tactical pause did not release.");
                OpenMiningOperations();
                break;
            case 35: Select("FIELD INSTRUMENTS"); break;
            case 37: Select("STANDARD  >"); break;
            case 39: Select("SHOW IN ATLAS"); break;
            case 41:
                if (deck != Deck.Atlas || atlasLens != AtlasLens.OreRichness) throw new InvalidDataException("Lens lost.");
                toastSeconds = 0;
                captureNext = "04-ore-lens";
                break;
            case 42: Select("COMMAND MENU"); break;
            case 43:
                Select("OUTLINER");
                captureNext = "05-atlas-outliner";
                break;
            case 45:
                Select("OUTLINER");
                SelectChartSector(new(4));
                break;
            case 47:
                Select("OPEN EMBASSY");
                captureNext = "06-embassy";
                break;
            case 49:
                Select($"LAUNCH INTEL PROBE · {campaign.ScanProbePrice} CR");
                break;
            case 51:
                if (campaign.GetBannerIntel(Banner.Meridian) == 0) throw new InvalidDataException("Intel unchanged.");
                campaign.CaptureSave();
                PrepareHandlingView();
                break;
            case 53: Select("SHIP DESIGNER"); break;
            case 54: Select("GHOST FITTING"); break;
            case 55: Select("TACTICAL DOCTRINE"); captureNext = "07-doctrine"; break;
            case 57:
                if (!ghostDoctrine) throw new InvalidDataException("Doctrine preview not opened.");
                Navigate(Deck.Atlas);
                ChooseAtlasLayer(ChartLayer.Claims);
                SelectChartSector(new(4));
                campaign.Of(Banner.Freehold).Credits = Math.Max(campaign.Credits, Campaign.ClaimWarrantCost);
                probeEnvoyBalance = campaign.Credits;
                break;
            case 59: Select("OPEN EMBASSY"); break;
            case 61:
                Select("REVIEW WARRANT");
                toastSeconds = 0;
                captureNext = "08-warrant-terms";
                break;
            case 63:
                Select($"FILE WARRANT · {Campaign.ClaimWarrantCost} CR");
                if (campaign.GetClaimWarrant(new(4)) is not { Respondent: Banner.Meridian } ||
                    campaign.Credits != probeEnvoyBalance - Campaign.ClaimWarrantCost ||
                    campaign.At(new(4)).Port?.Owner != Banner.Meridian)
                    throw new InvalidDataException("Filing through the Atlas did not record the paid warrant.");
                break;
            case 65:
                toastSeconds = 0;
                captureNext = "09-warrant-active";
                break;
            case 67:
                Select("WITHDRAW WARRANT");
                if (campaign.GetClaimWarrant(new(4)) is not null ||
                    campaign.Credits != probeEnvoyBalance - Campaign.ClaimWarrantCost)
                    throw new InvalidDataException("Withdrawing through the Atlas did not clear only the warrant.");
                Console.WriteLine("Launched the selected chart, tracked a fix, towed cargo, stowed tools, activated a relic, paused combat, used an Atlas lens, probed a rival, inspected a doctrine, and filed and withdrew a paid warrant.");
                // Seed only the prerequisites for the later desks. Their controls execute the real commands.
                campaign.State.Progress.Sold = Campaign.FirstSaleTons;
                campaign.State.Progress.Won = true;
                campaign.Of(Banner.Freehold).Credits = 3000;
                campaign.Local.Port!.Stock = new(Alloy: 75, Cells: 45);
                selectedSector = Catalog.Home;
                selectedShip = campaign.Flagship.Id;
                Navigate(Deck.Fleet);
                break;
            case 69: Select("FLEET COMMAND"); break;
            case 71: Select("TACTICS"); break;
            case 73: Select($"ROLE · {HumanName(FleetRole.Standard)}"); break;
            case 75: Select($"STANCE · {HumanName(TargetingDoctrine.Balanced)}"); break;
            case 77: Select($"DRONES · {HumanName(DroneMode.None)}"); break;
            case 79:
                if (campaign.Flagship is not { Role: FleetRole.EwarWebber, Doctrine: TargetingDoctrine.ScreenEscorts, Drones: DroneMode.Mining })
                    throw new InvalidDataException("Fleet tactics did not update the selected hull.");
                toastSeconds = 0;
                captureNext = "10-fleet-tactics";
                break;
            case 81: Select("COMPANY"); break;
            case 83: Select("PAID FLAGSHIP YARD REPAIR · OFF"); break;
            case 85:
                if (campaign.State.Governance?.FlagshipAutoRepair != true)
                    throw new InvalidDataException("Company repair policy did not commit.");
                toastSeconds = 0;
                captureNext = "11-company";
                break;
            case 87: Select("TENDERS"); captureNext = "12-tenders"; break;
            case 89:
                service = ServicePage.Facilities;
                Navigate(Deck.Station);
                break;
            case 91: Select("INDUSTRY"); break;
            case 93:
                if (campaign.Local.Port!.Processing.SupplyPriority != PortSupplyPriority.Industry)
                    throw new InvalidDataException("Hub priority unchanged.");
                captureNext = "13-hub";
                break;
            case 95: Select("OPEN SECTOR"); break;
            case 97: Select("GRAND DRYDOCK · 0/3"); break;
            case 99: Select("GRAND DRYDOCK · 1/3"); break;
            case 101: Select("GRAND DRYDOCK · 2/3"); break;
            case 103:
                if (campaign.State.Endgame?.Megastructures.Single() is not { Kind: MegastructureKind.GrandDrydock, Complete: true } ||
                    campaign.Credits != 1200 || campaign.Local.Port!.Stock.Total != 0)
                    throw new InvalidDataException("Drydock inputs or progress disagree with the panel.");
                captureNext = "14-open-sector";
                break;
            case 105:
                Console.WriteLine("Changed stance, role, drones, paid repairs and depot priority, then funded all three Grand Drydock stages.");
                Navigate(Deck.Setup);
                break;
            case 107:
                Select("LANES · STANDARD");
                captureNext = "15-seeded-setup";
                break;
            case 109:
                Select("LAUNCH EXPEDITION");
                if (!denseLanes || !campaign.Network.Generated || !campaign.Network.Reaches(campaign.State.Config!.Uncharted) ||
                    !campaign.State.Config.Geography!.SequenceEqual(PreviewConfig().Geography!) ||
                    !campaign.State.Config.Lanes!.SequenceEqual(PreviewConfig().Lanes!))
                    throw new InvalidDataException("The expedition did not launch the previewed lane network.");
                Navigate(Deck.Atlas);
                captureNext = "16-seeded-atlas";
                break;
            case 111:
                Console.WriteLine("Seeded expedition opened a connected Atlas.");
                demoMode = true;
                Navigate(Deck.Cockpit);
                campaign.State.Tick = Campaign.DemoTickLimit - 1;
                RunTicks(.1, default);
                if (!demoEnded || deck != Deck.Setup || campaign.State.Tick != Campaign.DemoTickLimit)
                    throw new InvalidDataException("Demo exceeded its clock limit.");
                captureNext = "17-demo-end";
                break;
            case 113:
                Select("CHART ANOTHER EXPEDITION");
                if (demoEnded || deck != Deck.Setup) throw new InvalidDataException("Demo could not restart.");
                BeginExpedition();
                campaign.State.Progress.Earned = Campaign.DemoCharterMask;
                CheckDemoEnd();
                if (!demoEnded || !campaign.DemoPassageDone) throw new InvalidDataException("Passage did not end the demo.");
                Console.WriteLine("Demo stopped on the clock and on completion of Passage.");
                demoMode = demoEnded = false;
                break;
            case 115:
                Select("PRACTICE");
                break;
            case 117:
                Select("DRILL CATEGORY 1");
                break;
            case 118:
                Select("DRILL 5 Bulk cut");
                if (practice is null) throw new InvalidDataException("Mining drill did not start.");
                captureNext = "18-mining-drill";
                break;
            case 119:
                var real = practice!.Campaign;
                var digest = real.Digest();
                var history = Campaign.ListSaveGenerations(saveFile).Count;
                Save(true);
                DrainSavePublisher();
                for (var stepIndex = 0; stepIndex < 1800 && practice != null; stepIndex++)
                    RunTicks(Campaign.StepTime, new FlightInput { Mine = true, Thrust = .6f });
                if (practice != null || drillProgress.Get(5)?.Medal != MedalTier.Gold)
                    throw new InvalidDataException($"Bulk cut did not finish with a gold medal (active={practice != null}, mined={campaign.State.Progress.HandMined}, progress={drillProgress.Get(5)}).");
                if (campaign != real || campaign.Digest() != digest || Campaign.ListSaveGenerations(saveFile).Count != history)
                    throw new InvalidDataException("Practice changed the campaign or its save history.");
                captureNext = "19-drill-scores";
                break;
            case 120:
                Select("DRILL CATEGORY 2");
                break;
            case 121:
                Select("DRILL 9 Destroy the rig");
                if (practice is null) throw new InvalidDataException("Combat drill did not start.");
                for (var stepIndex = 0; stepIndex < 30; stepIndex++) RunTicks(Campaign.StepTime, new FlightInput { Fire = true });
                EndDrill();
                break;
            case 122:
                Select("DRILL CATEGORY 0");
                break;
            case 123:
                Select("DRILL 1 Brake zone");
                if (practice is null) throw new InvalidDataException("Flight drill did not start.");
                for (var stepIndex = 0; stepIndex < 30; stepIndex++) RunTicks(Campaign.StepTime, new FlightInput { Thrust = 1 });
                EndDrill();
                Console.WriteLine("Bulk cut earned gold without changing the campaign or save history. Combat and flight drills started and exited.");
                break;
            case 124:
                OpenDrillAtlas();
                break;
            case 125:
                ProbeDrillAtlas();
                break;
            case 126:
                ProbeDrillCatalog();
                Select("LEAVE RANGE");
                probeModRoot = Directory.CreateTempSubdirectory("farclaim-mod-probe-").FullName;
                Directory.CreateDirectory(ModsFolder);
                File.WriteAllText(Path.Combine(ModsFolder, "demo.json"),
                    """{"Version":1,"Id":"cinder","Modules":[],"Hulls":[],"Prices":{"Ice":19}}""");
                ReadMods();
                break;
            case 127: Select("DATA MODS"); break;
            case 129:
                Select("cinder");
                if (ReadMods()?.Id != "cinder" || Catalog.ActivePack != null)
                    throw new InvalidDataException("Mod selection did not persist independently of the live campaign.");
                captureNext = "20-data-mods";
                break;
            case 131:
                Select("DISABLE MODS");
                if (ReadMods() != null) throw new InvalidDataException("Could not disable the selected mod.");
                Directory.Delete(probeModRoot!, recursive: true);
                Console.WriteLine("Data mods selected and disabled in the isolated slot.");
                Navigate(Deck.FirstRun);
                captureNext = "21-control-picker";
                break;
            case 133:
                Select("FIRST RUN KEYBOARD + MOUSE");
                if (deck != Deck.Setup || !settings.FirstRunCompleted || bindings.FirstConflict() != null ||
                    bindings.Get(Bind.Reverse) != Keys.S || bindings.Get(Bind.TurnLeft) != Keys.Left ||
                    bindings.Get(Bind.StrafeLeft) != Keys.A || bindings.Get(Bind.BrakeAlt) != Keys.None)
                    throw new InvalidDataException("The picker did not apply the keyboard and mouse scheme.");
                LeaveTraining(true);
                Navigate(Deck.Help);
                break;
            case 135:
                Select("PHYSICS GUIDE");
                captureNext = "22-ship-physics";
                break;
            case 137:
                var resting = ProbePointer(300, 420, 0);
                ReadInput(0, default, resting, true);
                Navigate(Deck.Cockpit);
                navCooldown = 0;
                var pilot = campaign.Flagship;
                pilot.Heading = pilot.TurnSpeed = 0;
                ReadInput(Campaign.StepTime, new KeyboardState(Keys.A), resting, true);
                if (pilot.DriveOutput.Strafe >= 0 || pilot.TurnSpeed != 0)
                    throw new InvalidDataException("A should strafe without turning toward a resting cursor.");
                ReadInput(Campaign.StepTime, default, ProbePointer(310, 420, 0), true);
                if (pilot.TurnSpeed == 0) throw new InvalidDataException("Moving the cursor did not engage aim.");
                Console.WriteLine("Keyboard and mouse picker, strafe and cursor aim passed.");
                break;
            case >= 138:
                OpeningControlsProbe(frameIndex - 138);
                break;
        }
    }
}
