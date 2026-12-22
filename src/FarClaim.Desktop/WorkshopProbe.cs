using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void WorkshopProbe(int frameNumber)
    {
        // The remaining legacy frames drove the former Station service/supplies layout with
        // hard-coded coordinates. Those flows now live on Fleet/Station redesign and are covered
        // by the scenario tests; stop before the outdated coordinate script.
        if (frameNumber >= 416) return;
        var ship = campaign.Flagship;
        void Key(Keys key)
        {
            ReadInput(0, default, default, true);
            ReadInput(0, new KeyboardState(key), default, true);
        }
        switch (frameNumber)
        {
            case 2: ProbeClick(210, 328); break;
            case 4: ProbeClick(615, 262); break;
            case 6:
                if (slot != Slot.Beam || fittingPage != 1) throw new InvalidOperationException("Missing specialist beams.");
                captureNext = "specialist-beams";
                break;
            case 7: ProbeClick(615, 262); break;
            case 8:
                if (fittingPage != 0) throw new InvalidOperationException("Could not return to starter beams.");
                ProbeClick(790, 328);
                break;
            case 10: ProbeClick(615, 262); break;
            case 12:
                if (slot != Slot.Gun || fittingPage != 1) throw new InvalidOperationException("Missing specialist guns.");
                captureNext = "specialist-guns";
                break;
            case 13: ProbeClick(880, 462); break;
            case 15:
                if (ship.Fit.Gun != Module.PrismDriver) throw new InvalidOperationException("Could not install the Prism driver.");
                var undo = hotspots.Single(h => h.Label == "UNDO REFIT").Rect.Center;
                ProbeClick(undo.X, undo.Y);
                break;
            case 17:
                if (ship.Fit.Gun == Module.PrismDriver) throw new InvalidOperationException("Could not undo the Prism refit.");
                ProbeClick(100, 328);
                break;
            case 18:
                focus = -1;
                Key(Keys.PageDown);
                if (focus < 0 || hotspots[focus].Label != "SHIP DESIGNER")
                    throw new InvalidOperationException("Page Down missed Ship Designer.");
                focus = -1;
                for (var i = 0; i < hotspots.Count; i++)
                {
                    Key(Keys.Down);
                    if (focus >= 0 && hotspots[focus].Label == "SHIP DESIGNER") break;
                }
                Key(Keys.Enter);
                break;
            case 20:
                if (workshopShip != ship) throw new InvalidOperationException("Keyboard could not enter designer.");
                focus = -1;
                var visited = new HashSet<int>();
                for (var i = 0; i < hotspots.Count; i++)
                {
                    Key(Keys.Down);
                    visited.Add(focus);
                }
                if (visited.Count != hotspots.Count(h => h.Focusable))
                    throw new InvalidOperationException("Fittings keyboard traversal skipped a control.");
                ProbeClick(530, 439);
                break;
            case 22:
                if (focus < 0 || hotspots[focus].Label != "SPLIT CUTTER")
                    throw new InvalidOperationException("Cycling a socket lost keyboard focus.");
                captureNext = "76-parts";
                break;
            case 24: ProbeClick(221, 260); break;
            case 26: ProbeClick(272, 376); break;
            case 28: ProbeClick(272, 460); break;
            case 30: ProbeClick(272, 549); break;
            case 32: captureNext = "77-tuning"; break;
            case 34: ProbeClick(308, 262); break;
            case 36:
            case 38: ProbeClick(317, 385); break;
            case 40: ProbeClick(726, 385); break;
            case 42: ProbeClick(318, 496); break;
            case 44: ProbeClick(722, 495); break;
            case 46: ProbeClick(318, 558); break;
            case 48: ProbeClick(724, 559); break;
            case 50: ProbeClick(280, 616); break;
            case 52:
                if (Draft.Paintwork.Hull != Paint.Glacier || Draft.Tune.Cutter != Optics.Longwave ||
                    Draft.Beam != Module.SplitBeam || ship.Fit == Draft || campaign.Credits != 6000)
                    throw new InvalidOperationException("Dry run changed live equipment or skipped a control.");
                captureNext = "78-livery";
                break;
            case 53: ProbeClick(610, 258); break;
            case 54: ProbeClick(135, 790); break;
            case 56:
                foreach (var c in "Ice Runner") TypeLetter(c);
                captureNext = "79-naming";
                break;
            case 58: Key(Keys.Enter); break;
            case 60:
                if (campaign.State.FitDoctrines?.Single().Name != "Ice Runner" || !ship.Docked)
                    throw new InvalidOperationException("Name entry did not isolate pilot controls.");
                captureNext = "80-library";
                break;
            case 62: ProbeClick(570, 313); break;
            case 64: ProbeClick(603, 465); break;
            case 66: ProbeClick(845, 784); break;
            case 68:
                if (ship.Fit != Draft || ship.Fit.Paintwork.Wings != Vanes.Swept || campaign.Credits != 5825)
                    throw new InvalidOperationException($"Draft installation diverged. {toast}");
                ProbeClick(877, 316);
                break;
            case 70:
                foreach (var c in "Deep Vein") TypeLetter(c);
                Key(Keys.Enter);
                break;
            case 72:
                if (ship.Name != "Deep Vein") throw new InvalidOperationException("Rename failed.");
                ProbeClick(513, 259);
                break;
            case 74: ProbeClick(263, 635); break;
            case 76: captureNext = "81-orders"; break;
            case 78: ProbeClick(803, 638); break;
            case 80:
                if (campaign.Local.Port?.Build is not { ExtraCopies: 1 } build || build.Design != Draft)
                    throw new InvalidOperationException("Build order failed to snapshot the draft.");
                captureNext = "82-custom-yard";
                break;
            case 82: ProbeClick(1170, 641); break;
            case 84:
                if (campaign.Local.Port?.Build is not { ExtraCopies: 0, Phase: YardPhase.Building })
                    throw new InvalidOperationException("Cancelling repeats lost the current hull.");
                Key(Keys.F2);
                break;
            case 101: captureNext = "83-custom-fleet"; break;
            case 103: Key(Keys.F1); break;
            case 122:
                Key(Keys.E);
                break;
            case 142:
                if (ship.Docked) Key(Keys.E);
                Key(Keys.B);
                break;
            case 164:
                if (ship.Fit.Tune.Power != PowerBus.Engines || ship.Docked)
                    throw new InvalidOperationException("In-flight power cycling failed.");
                zoom = desiredZoom = 2.1f;
                RunTicks(Campaign.StepTime, new(0, 1, false, false, false, false));
                captureNext = "84-custom-flight";
                break;
            case 167:
                Key(Keys.F4);
                break;
            case 185: ProbeClick(1302, 166); break;
            case 188: ProbeClick(610, 258); break;
            case 191: ProbeClick(610, 382); break;
            case 194: ProbeClick(825, 382); break;
            case 196: draw.DrawnStrings = []; break;
            case 197:
                if (bench != Bench.Trial || draftRun.Wear < 80 || !conditions.Loaded || ship.ModuleWear != null)
                    throw new InvalidOperationException("Trial missed the boost or wore live parts.");
                Expect("Hull footprint · entrance clearance / reach", "The trial did not show the hull footprint.");
                captureNext = "85-design-trial";
                break;
            case 198:
                // Show the modular layout page with a keel-only outline, then put the draft back untouched.
                footprintProbe = (bench, mockup.Fit);
                bench = Bench.Parts;
                layoutPage = true;
                mockup.Fit = mockup.Fit with { Frame = new() { Layout = HullLayout.Starter.Toggle(2).Toggle(12) } };
                draw.DrawnStrings = [];
                captureNext = "85b-hull-footprint";
                break;
            case 199:
                Expect($"FOOTPRINT  ·  ENTRANCE CLEARANCE {Campaign.PilotClearance(mockup):0} U", "The layout page did not show the footprint.");
                if (Campaign.PilotClearance(mockup) >= Campaign.RockCircle(mockup))
                    throw new InvalidOperationException("A keel-only layout kept the full circular clearance.");
                mockup.Fit = footprintProbe.Fit;
                layoutPage = false;
            {
                // Bolt a sister keel and a paired set of flanks on, then show the sections page without touching history.
                var hull = mockup.Hull;
                sectionProbe = mockup.Fit;
                pairedFlanks = true;
                var hybrid = NextSection(default, HullSection.Keel, hull, hull);
                hybrid = NextSection(hybrid, HullSection.Port, hull, hull);
                if (hybrid.Keel is null || hybrid.Port is null || hybrid.Port != hybrid.Starboard || hybrid.Blocker(hull) is not null)
                    throw new InvalidOperationException($"Section cycling did not pair the flanks on a {hull}: {hybrid}.");
                if (Enum.GetValues<Hull>().Where(h => !HullSections.Fits(hull, h)).Select(h => (Hull?)h).FirstOrDefault() is { } far &&
                    Campaign.DesignBlocker(hull, mockup.Fit with { Frame = mockup.Fit.Frame with { Sections = new(Keel: far) } }) is null)
                    throw new InvalidOperationException($"The yard accepted a {far} keel on a {hull}.");
                var fitted = mockup.Fit with { Frame = mockup.Fit.Frame with { Sections = hybrid } };
                if (art.Model(mockup.Banner, hull, fitted) == art.Model(mockup.Banner, hull, mockup.Fit with { Frame = mockup.Fit.Frame with { Sections = default } }))
                    throw new InvalidOperationException("Fitted sections drew the factory hull.");
                mockup.Fit = fitted;
                framePage = sectionsPage = true;
                draw.DrawnStrings = [];
                captureNext = "85c-hull-sections";
                break;
            }
            case 200:
                Expect("SECTIONS   ·", "The sections page did not total the fitted sections.");
                Expect(Catalog.Ship(mockup.Fit.Frame.Sections.Keel!.Value).Name.ToUpperInvariant(), "The keel row did not name its donor.");
                Expect("PAIRED FLANKS", "The flank pairing toggle was missing.");
                (bench, mockup.Fit) = (footprintProbe.Bench, sectionProbe);
                framePage = sectionsPage = false;
                draw.DrawnStrings = null;
                ProbeClick(705, 260);
                break;
            case 202: ProbeClick(165, 409); break;
            case 204: ProbeClick(165, 461); break;
            case 206:
                if (Draft.CrewPlan != new CrewPlan(FuelPolicy.FollowHelm, ReturnLoad.Half))
                    throw new InvalidOperationException("Crew settings did not reach the draft.");
                captureNext = "86-crew";
                break;
            case 209: ProbeClick(175, 565); break;
            case 212: ProbeClick(510, 566); break;
            case 215:
                if (campaign.State.Squadrons?.Single().Replacements?[ship.Hull] != Draft)
                    throw new InvalidOperationException("Crew panel did not bind the current pattern.");
                ProbeClick(820, 260);
                break;
            case 217: ProbeClick(794, 436); break;
            case 219: ProbeClick(905, 478); break;
            case 221:
                if (Draft.Rigs != new RigPair(RigKit.Radiator, RigKit.Brake))
                    throw new InvalidOperationException("Failed to load both utility rails.");
                captureNext = "87-utility";
                break;
            case 222: ProbeClick(141, 688); break;
            case 223:
                if (!Draft.Rigs.PortOffline || Draft.Rigs.Draw() != 3) throw new InvalidOperationException("Rig breaker failed.");
                ChangeDraft(Hull.Dredger, Catalog.DefaultFit(Hull.Dredger));
                break;
            case 225: ProbeClick(778, 436); break;
            case 227: ProbeClick(849, 478); break;
            case 229: ProbeClick(921, 508); break;
            case 231:
                if (Draft.Rigs is not { Port: RigKit.Radiator, Starboard: RigKit.Brake, Dorsal: RigKit.Aperture })
                    throw new InvalidOperationException("The Osprey lost a utility mount.");
                captureNext = "87a-dorsal-mount";
                break;
            case 233:
                PrepareHandlingView();
                campaign.Of(Banner.Freehold).Credits = 3000;
                if (!ProbeCommission(Hull.Miner, Catalog.Home).Ok)
                    throw new InvalidOperationException("Failed to commission swap partner.");
                slot = Slot.Beam;
                break;
            case 242: ProbeClick(1140, 716); break;
            case 245: captureNext = "88-exchange"; break;
            case 248: ProbeClick(1140, 716); break;
            case 251:
                if (ship.Fit.Beam != Module.SplitBeam || campaign.State.Ships[^1].Fit.Beam != Module.StarterBeam)
                    throw new InvalidOperationException("Parts did not change ships.");
                ProbeClick(851, 260);
                break;
            case 254: ProbeClick(413, 313); break;
            case 257: ProbeClick(840, 790); break;
            case 260:
                if (bench != Bench.Orders || mockup.Hull == ship.Hull || campaign.Local.Port?.Build != null)
                    throw new InvalidOperationException("Reviewing a different hull must open Orders without a purchase.");
                captureNext = "89-hull-review";
                break;
            case 262: ProbeClick(315, 260); break;
            case 264: ProbeClick(582, 612); break;
            case 266: ProbeClick(301, 384); break;
            case 268: ProbeClick(298, 441); break;
            case 270: ProbeClick(300, 553); break;
            case 272: ProbeClick(751, 553); break;
            case 274: ProbeClick(283, 613); break;
            case 276:
                if (Draft.Paintwork.Details is not { Port: Fairing.Float, Starboard: Fairing.Float, Decal: Stencil.Arrow, Mirror: true, Tilt: Angle.Rising })
                    throw new InvalidOperationException("Hull detailing controls missed their draft.");
                captureNext = "100-details";
                break;
            case 278: ProbeClick(110, 262); break;
            case 280: ProbeClick(866, 357); break;
            case 282: ProbeClick(281, 374); break;
            case 284: ProbeClick(281, 458); break;
            case 286: ProbeClick(281, 502); break;
            case 288:
                if (Draft.CargoGear is not { Bay: LaunchBay.Pod, Gate: Baffle.Fines, Reserve: Partition.Quarter })
                    throw new InvalidOperationException("Cargo settings missed their draft.");
                captureNext = "101-cargo";
                break;
            case 289:
                ProbeClick(1210, 260);
                break;
            case 290:
                if (Draft.CargoGear.Bay != LaunchBay.Empty) throw new InvalidOperationException("Draft undo lost its history.");
                ProbeClick(1325, 260);
                break;
            case 291:
                if (Draft.CargoGear.Bay != LaunchBay.Pod) throw new InvalidOperationException("Draft redo failed.");
                break;
            case 292:
                ProbeClick(710, 315);
                break;
            case 294: ProbeClick(280, 505); break;
            case 296: ProbeClick(871, 787); break;
            case 298: Key(Keys.E); break;
            case 315: Key(Keys.G); break;
            case 317:
                if (campaign.State.Tender is not { Bay: LaunchBay.Pod, Units: 12 } || ship.Cargo.Ore != 22)
                    throw new InvalidOperationException($"Pod launch did not clear the hold. {toast}");
                captureNext = "102-pod";
                break;
            case 320: Key(Keys.F4); break;
            case 340: ProbeClick(1290, 163); break;
            case 343: ProbeClick(855, 260); break;
            case 345: ProbeClick(612, 260); break;
            case 347: ProbeClick(147, 676); break;
            case 349: ProbeClick(108, 259); break;
            case 351: ProbeClick(505, 397); break;
            case 353:
                if (nextPart == null || pinned?.Fit != ship.Fit || Draft == ship.Fit)
                    throw new InvalidOperationException("Candidate preview or pinned trial failed.");
                captureNext = "103-next-part";
                break;
            case 355: ProbeClick(612, 260); break;
            case 357:
                if (referenceRun.Speed == draftRun.Speed) throw new InvalidOperationException("Trial ignored drive edit.");
                captureNext = "104-pin";
                break;
            case 359: ProbeClick(138, 786); break;
            case 361:
                foreach (var c in "Relay Tender") TypeLetter(c);
                Key(Keys.Enter);
                break;
            case 363: ProbeClick(872, 466); break;
            case 365: ProbeClick(465, 379); break;
            case 367: ProbeClick(708, 380); break;
            case 369:
                foreach (var c in "Pod tender") TypeLetter(c);
                Key(Keys.Enter);
                break;
            case 371: ProbeClick(152, 461); break;
            case 373:
                if (!selection.Includes(Slot.Drive) || campaign.State.FitDoctrines?.Single() is not { Name: "Pod tender", Tag: DesignTag.Mining })
                    throw new InvalidOperationException("Design rename, tag or part selection failed.");
                captureNext = "105-package";
                break;
            case 375: ProbeClick(458, 678); break;
            case 377: ProbeClick(290, 678); break;
            case 379:
                foreach (var c in "Engines") TypeLetter(c);
                Key(Keys.Enter);
                break;
            case 381: ProbeClick(702, 423); break;
            case 383:
                foreach (var c in "eng") TypeLetter(c);
                Key(Keys.Enter);
                break;
            case 385:
                if (campaign.State.FitDoctrines!.Count(MatchesDesign) != 1) throw new InvalidOperationException("Search failed.");
                ProbeClick(701, 315);
                break;
            case 387: ProbeClick(605, 464); break;
            case 389:
                if (Draft.Drive != Module.VectorDrive || Draft.Hold != ship.Fit.Hold) throw new InvalidOperationException("Overlay failed.");
                ProbeClick(415, 259);
                break;
            case 391: ProbeClick(440, 686); break;
            case 393: ProbeClick(436, 457); break;
            case 395:
                if (campaign.State.FitDoctrines?.Count != 3 || Draft != campaign.State.FitDoctrines[0].Fit || Draft == ship.Fit)
                    throw new InvalidOperationException($"Blueprint file did not round trip. {toast}");
                captureNext = "106-library";
                break;
            case 397:
                PrepareHandlingView();
                campaign.Of(Banner.Freehold).Credits = 5000;
                campaign.Flagship.HitPoints -= 12;
                campaign.Flagship.ModuleWear = [25, 0, 0, 0, 0, 0, 0, 0];
                campaign.Local.Port!.Stock = default;
                campaign.Local.Port.MarketStock = new(Alloy: 12);
                break;
            case 416: ProbeClick(850, 259); break;
            case 418: ProbeClick(551, 400); break;
            case 420: ProbeClick(514, 259); break;
            case 422: ProbeClick(837, 367); break;
            case 424: captureNext = "107-service"; break;
            case 426: ProbeClick(810, 430); break;
            case 428: ProbeClick(176, 655); break;
            case 430: ProbeClick(500, 655); break;
            case 432:
                if (ship.HitPoints != ship.MaximumHull || ship.ModuleWear![0] > 0 || Draft.Drive == ship.Fit.Drive)
                    throw new InvalidOperationException($"Service changed a draft or left damage. {toast}");
                ProbeClick(814, 374);
                break;
            case 434: ProbeClick(575, 373); break;
            case 436: ProbeClick(629, 677); break;
            case 438:
                if (!excluded.Contains(ship.Id)) throw new InvalidOperationException("Could not exclude hull.");
                ProbeClick(458, 679);
                break;
            case 440: ProbeClick(816, 376); break;
            case 442: ProbeClick(262, 636); break;
            case 444: ProbeClick(818, 548); break;
            case 446: captureNext = "108-supplies"; break;
            case 448: ProbeClick(753, 659); break;
            case 450:
                if (campaign.Local.Port!.Stock.Alloy != 4 || campaign.Local.Port.Build != null || excluded.Count != 0)
                    throw new InvalidOperationException($"Yard supply controls diverged. {toast}");
                break;
            case 452: ProbeClick(108, 260); break;
            case 454: ProbeClick(650, 356); break;
            case 456: ProbeClick(319, 439); break;
            case 458: ProbeClick(313, 498); break;
            case 460: ProbeClick(313, 498); break;
            case 462:
                if (Draft.Frame != new ShipFrame(Framing.Carbon, Framing.Ceramic, Framing.Alloy) || !handlingStats)
                    throw new InvalidOperationException("Frame did not reach handling preview.");
                captureNext = "109-frame";
                break;
            case 464: ProbeClick(1200, 747); break;
            case 466:
                if (handlingStats) throw new InvalidOperationException("Stats toggle failed.");
                ProbeClick(410, 260);
                break;
            case 468: ProbeClick(601, 686); break;
            case 470: ProbeClick(605, 260); break;
            case 472: ProbeClick(810, 418); break;
            case 474: ProbeClick(611, 418); break;
            case 476:
                if (draftRun.Delivered < 1 || draftRun.FuelUsed != 2 || ship.Fuel < 20)
                    throw new InvalidOperationException("Pod trial missed delivery or spent live fuel.");
                captureNext = "110-pod-trial";
                break;
            case 477: ProbeClick(350, 379); break;
            case 478: ProbeClick(350, 379); break;
            case 479:
                if (conditions.Cut != TrialCut.Pulse || draftRun.Trace != 4 || draftRun.Residue != 0)
                    throw new InvalidOperationException("Trial did not reach a pulsed trace core.");
                captureNext = "120-pulse-trial";
                break;
            case 481: ProbeClick(350, 379); break;
            case 483:
                if (conditions.Cut != TrialCut.Strip || draftRun.Residue <= 0)
                    throw new InvalidOperationException("Strip trial omitted lost tonnage.");
                captureNext = "121-strip-trial";
                break;
            case 485:
                Console.WriteLine("Ship designer passed keyboard entry, drafting, livery, library, yard, fleet and helm.");
                break;
        }
    }
}
