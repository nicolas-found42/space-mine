using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Frames 52 and 53 of the helm probe: the ratification ending opens by itself, then each exit works.
    private void ProbeCampaignEnding(int frame, Action<string> click)
    {
        switch (frame)
        {
            case 52:
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                campaign.State.Progress.Won = true;
                campaign.State.Tick = 2 * 3600 * Campaign.TicksPerSecond + 754 * Campaign.TicksPerSecond;
                campaign.State.RatificationRecord = new(campaign.State.Tick, campaign.State.RatificationPath, 412, 9, 1, 2, null,
                    Score: 742, Grade: Campaign.RatificationGrade(742));
                RunTicks(Campaign.StepTime, default);
                if (deck != Deck.Ending || campaign.PendingEnding is null)
                    throw new InvalidOperationException("Ratification did not open the ending screen.");
                captureNext = "170-campaign-ending";
                break;
            case 53:
                if (hotspots.Count(item => item.Label is "CONTINUE PLAYING [ENTER]" or "RETURN TO TITLE") != 2)
                    throw new InvalidOperationException("The ending did not offer both Continue Playing and Return to Title.");
                click("RETURN TO TITLE");
                if (deck != Deck.Setup || campaign.PendingEnding is not null || !campaign.State.EndingAcknowledged)
                    throw new InvalidOperationException("Return to Title did not close the ending and open the expedition chart.");
                campaign.State.EndingAcknowledged = false;
                Navigate(Deck.Cockpit);
                RunTicks(Campaign.StepTime, default);
                if (deck != Deck.Ending) throw new InvalidOperationException("An unseen ending did not reopen.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                ReadInput(0, default, default, true);
                if (deck != Deck.Charter || campaign.PendingEnding is not null)
                    throw new InvalidOperationException("Enter did not continue the campaign from the ending.");
                RunTicks(Campaign.StepTime, default);
                if (deck == Deck.Ending) throw new InvalidOperationException("A closed ending reopened.");
                branch = Branch.Security;
                campaign.State.Progress.Earned |= 1UL << Campaign.RatificationAward;
                campaign.State.Progress.Settled |= 1UL << Campaign.RatificationAward;
                captureNext = "171-career-postcard";
                Console.WriteLine("Ratification opened the ending; Return to Title and Continue Playing both closed it once.");
                break;
        }
    }

    // Frames after the fleet autonomy probe: charter revocation and the economy controls. The last frame exits.
    private void CampaignArcProbe(int frame, Action<string> click)
    {
        switch (frame)
        {
            case 73:
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                campaign.State.HeldSuppliedClaim = true;
                campaign.Of(Banner.Freehold).Credits = 30;
                foreach (var sector in campaign.State.Sectors)
                    if (sector.Port is { } port) port.Facilities &= ~Facilities.Relay;
                for (var tick = 0; tick < 3 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.RevocationSecondsLeft is not (> 290 and <= 300))
                    throw new InvalidOperationException("Insolvency without claims did not open a charter review.");
                toastSeconds = 0;
                captureNext = "172-charter-review-warning";
                break;
            case 74:
                if (hotspots.All(item => !item.Label.StartsWith("CHARTER REVIEW ", StringComparison.Ordinal)))
                    throw new InvalidOperationException("The cockpit did not show the charter review countdown.");
                if (hotspots.Single(item => item.Label == "QUICK-CUT RADIAL").Rect.Intersects(CharterAction))
                    throw new InvalidOperationException("The charter action intercepted a cutter control.");
                Navigate(Deck.Charter);
                captureNext = "172a-charter-office-under-review";
                break;
            case 75:
                campaign.State.Tick = (Campaign.RevocationGraceSeconds + 10) * Campaign.TicksPerSecond;
                campaign.State.InsolventSince = campaign.State.Tick - (Campaign.RevocationGraceSeconds - 1) * Campaign.TicksPerSecond;
                for (var tick = 0; tick < 2 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.State.Revocation is null || deck != Deck.Ending)
                    throw new InvalidOperationException("Revocation did not open the ending.");
                campaign.State.Config ??= new CampaignConfig { Seed = campaign.State.Seed };
                campaign.State.Config.Ironman = true;
                captureNext = "173-ironman-revocation";
                break;
            case 76:
                if (hotspots.Any(item => item.Label == "FLY ON [ENTER]") || hotspots.All(item => item.Label != "RETURN TO TITLE [ENTER]"))
                    throw new InvalidOperationException("The Ironman revocation offered a way back into the campaign.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Escape), default, true);
                if (deck != Deck.Ending || campaign.PendingEnding is null)
                    throw new InvalidOperationException("Escape left a final Ironman revocation.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Setup || campaign.PendingEnding is null || campaign.State.EndingAcknowledged)
                    throw new InvalidOperationException("Return to Title closed a final Ironman revocation.");
                campaign.State.Config!.Ironman = false;
                Navigate(Deck.Cockpit);
                RunTicks(Campaign.StepTime, default);
                break;
            case 77:
                if (deck != Deck.Ending || hotspots.All(item => item.Label != "FLY ON [ENTER]"))
                    throw new InvalidOperationException("A standard revocation did not offer to fly on.");
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Enter), default, true);
                if (deck != Deck.Cockpit || campaign.PendingEnding is not null)
                    throw new InvalidOperationException("Fly On did not close a standard revocation.");
                Console.WriteLine("Charter review counted down in the cockpit; Ironman revocation stayed final; standard revocation flew on.");
                break;
            case 78:
                campaign = Campaign.Legacy();
                campaign.Flagship.Docked = true;
                campaign.Of(Banner.Freehold).Losses = 1;
                campaign.Of(Banner.Freehold).Credits = 8;
                for (var tick = 0; tick < 2 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.State.Relief is not { Phase: ReliefPhase.Posted, Refuge: var refuge } || refuge != Catalog.Home)
                    throw new InvalidOperationException("A ruined Freehold was not offered a relief haul at its refuge.");
                selectedSector = Catalog.Home;
                freightBoard = false;
                toastSeconds = 0;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
                break;
            case 79:
                if (hotspots.Find(item => item.Label == "FREIGHT CONTRACTS") is not { Enabled: true })
                    throw new InvalidOperationException("The exchange did not point to the relief haul.");
                click("FREIGHT CONTRACTS");
                captureNext = "174-relief-haul";
                break;
            case 80:
                click("ACCEPT RELIEF HAUL");
                if (campaign.State.Relief is not { Phase: ReliefPhase.Loaded })
                    throw new InvalidOperationException("The freight office did not load the relief crates.");
                Console.WriteLine("Relief haul surfaced at the refuge exchange and loaded from the freight office.");
                setup.RelaxedDeadlines = false;
                Navigate(Deck.Setup);
                break;
            case 81:
                if (hotspots.Find(item => item.Label == "RELAXED DEADLINES") is not { } relaxed)
                    throw new InvalidOperationException("The setup chart did not offer relaxed deadlines.");
                relaxed.Activate();
                if (!setup.RelaxedDeadlines || !PreviewConfig().RelaxedDeadlines)
                    throw new InvalidOperationException("The relaxed deadline toggle did not reach the launch chart.");
                captureNext = "175-setup-relaxed-deadlines";
                break;
            case 82:
                setup.RelaxedDeadlines = false;
                Console.WriteLine("Setup chart toggled relaxed deadlines into the launch config.");
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                campaign.State.Diplomacy.Single(pair => pair.A == Banner.Freehold && pair.B == Banner.Vesper).Standing = 24;
                selectedSector = campaign.State.Sectors.First(sector => sector.Port?.Owner == Banner.Vesper).Id;
                Navigate(Deck.Atlas);
                OpenEmbassy(selectedSector, Banner.Vesper);
                toastSeconds = 0;
                break;
            case 83:
                if (postureDraft is not { Embassy: true, Banner: Banner.Vesper })
                    throw new InvalidOperationException("The Atlas did not open the Vesper embassy.");
                if (hotspots.Find(item => item.Label == $"LAUNCH INTEL PROBE · {campaign.ScanProbePrice} CR") is null)
                    throw new InvalidOperationException("The embassy probe button did not quote credits with no sensor kit.");
                captureNext = "176-embassy-standing";
                break;
            case 84:
                var refinery = campaign.At(Catalog.Home).Port!;
                refinery.Facilities |= Facilities.Refinery;
                refinery.Specialization = HubSpecialization.Industrial;
                refinery.Stock = refinery.Stock with { Silica = 30, Cells = 30 };
                for (var tick = 0; tick < 31 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (refinery.Processing.SensorKits != 1)
                    throw new InvalidOperationException("The Home refinery did not assemble a sensor kit.");
                selectedSector = Catalog.Home;
                service = ServicePage.Facilities;
                toastSeconds = 0;
                Navigate(Deck.Station);
                break;
            case 85:
                captureNext = "177-refinery-sensor-kits";
                break;
            case 86:
                selectedSector = campaign.State.Sectors.First(sector => sector.Port?.Owner == Banner.Vesper).Id;
                Navigate(Deck.Atlas);
                OpenEmbassy(selectedSector, Banner.Vesper);
                break;
            case 87:
                if (hotspots.Find(item => item.Label == "LAUNCH INTEL PROBE · 1 SENSOR KIT") is not { Enabled: true } launch)
                    throw new InvalidOperationException("The embassy probe button did not offer the stocked sensor kit: " + string.Join(" | ", hotspots.Select(item => item.Label)) + $" deck={deck} kits={campaign.SensorKitsStocked}");
                var credits = campaign.Credits;
                launch.Activate();
                if (campaign.Credits != credits || campaign.SensorKitsStocked != 0)
                    throw new InvalidOperationException("Launching the probe did not spend the sensor kit instead of credits.");
                Console.WriteLine("Home refinery assembled a sensor kit and the embassy probe spent it instead of credits.");
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                var tollPort = campaign.State.Sectors.First(sector => sector.Port is { Owner: Banner.Meridian } port &&
                    port.Has(Facility.Refinery)).Id;
                var hauler = campaign.Flagship;
                hauler.Sector = hauler.Next = tollPort;
                hauler.Position = System.Numerics.Vector2.UnitY * 105;
                hauler.Velocity = System.Numerics.Vector2.Zero;
                if (!campaign.Execute(new Dock()).Ok) throw new InvalidOperationException("The flagship could not dock at the toll refinery.");
                hauler.Cargo = new(Ore: 20);
                campaign.Of(Banner.Freehold).Credits = 500;
                selectedSector = tollPort;
                service = ServicePage.Facilities;
                toastSeconds = 0;
                Navigate(Deck.Station);
                break;
            case 88:
                if (hotspots.Find(item => item.Label == "TOLL 20 T · 30 CR") is not { Enabled: true } toll)
                    throw new InvalidOperationException("The foreign refinery row did not offer a toll for the flagship's ore.");
                captureNext = "178-toll-refining-offer";
                break;
            case 89:
                hotspots.Find(item => item.Label == "TOLL 20 T · 30 CR")!.Activate();
                if (campaign.State.TollBatch is not { Alloy: 10 } || campaign.Credits != 470)
                    throw new InvalidOperationException("The toll button did not start a paid batch.");
                toastSeconds = 0;
                break;
            case 90:
                captureNext = "179-toll-batch-running";
                Console.WriteLine("Toll refining took the flagship's ore and fee at a Meridian refinery.");
                break;
            case 91:
                selectedSector = Catalog.Home;
                service = ServicePage.Shipyard;
                Navigate(Deck.Station);
                if (campaign.QuoteCrewHire(Catalog.Home, 6) is not { Count: 6, Rested: 8, Pool: 8 })
                    throw new InvalidOperationException("The Home yard did not quote a rested crew pool.");
                break;
            case 92:
                captureNext = "180-yard-crew-quote";
                break;
            case 93:
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                campaign.Of(Banner.Freehold).Credits = 3000;
                var outfitted = campaign.Flagship;
                outfitted.Sector = outfitted.Next = Catalog.Home;
                outfitted.Position = System.Numerics.Vector2.UnitY * 105;
                outfitted.Velocity = System.Numerics.Vector2.Zero;
                if (!outfitted.Docked && !campaign.Execute(new Dock()).Ok)
                    throw new InvalidOperationException("The flagship could not dock at the Home yard.");
                foreach (var part in new[] { Module.Torch, Module.VectorDrive })
                    if (!campaign.Execute(new Equip(outfitted.Id, part)).Ok)
                        throw new InvalidOperationException($"The Home yard did not fit {part}.");
                if (campaign.SpareCount(Catalog.Home, Module.Torch) != 1)
                    throw new InvalidOperationException("The removed torch did not reach the Home spare pool.");
                selectedSector = Catalog.Home;
                service = ServicePage.Fittings;
                slot = Slot.Drive;
                fullTradeIn = false;
                toastSeconds = 0;
                Navigate(Deck.Station);
                break;
            case 94:
                var torchOffer = campaign.QuoteRefit(campaign.Flagship, Module.Torch);
                if (torchOffer is not { FromSpares: true, NetCost: 0 })
                    throw new InvalidOperationException($"The torch row did not quote the yard spare: {torchOffer}.");
                captureNext = "181-yard-spare-parts";
                Console.WriteLine("The Home yard stored a removed torch and quoted it back from spares at no charge.");
                break;
            case 95:
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                var belt = campaign.At(Catalog.Home);
                foreach (var rock in belt.Rocks)
                {
                    rock.Units = 1;
                    rock.TraceRemaining = 0;
                    rock.Priority = false;
                }
                for (var index = 0; belt.Rocks.Count < 38; index++)
                    belt.Rocks.Add(new Rock { Id = new(campaign.State.NextRock++), Position = new(-900 - index * 30, -600 + index * 25),
                        Radius = 14, Grade = 1, Material = Material.Ore, Units = 1 });
                belt.DepletedSeconds = Campaign.SeamRenewalSeconds - 1;
                for (var tick = 0; tick < 2 * Campaign.TicksPerSecond; tick++) RunTicks(Campaign.StepTime, default);
                if (campaign.State.EconomyLedger?.Any(entry => entry.Kind == EconomyEntryKind.SeamRenewal) != true)
                    throw new InvalidOperationException("The stripped Home belt did not renew a seam.");
                selectedSector = Catalog.Home;
                service = ServicePage.Exchange;
                exchangeLedgerOpen = true;
                toastSeconds = 0;
                Navigate(Deck.Station);
                captureNext = "182-seam-renewal-ledger";
                Console.WriteLine("A long-stripped Home belt renewed a seam and the exchange ledger lists it.");
                break;
            default:
                Exit();
                break;
        }
    }
}
