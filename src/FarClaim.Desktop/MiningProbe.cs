using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private int strippedHand;
    // Two remnants of a split outcrop with a 37 u channel, a blind bore and a narrow slot.
    private void StageCutOpenings()
    {
        campaign = Campaign.Legacy();
        effects.Clear();
        toastSeconds = 0;
        SelectShip(campaign.Flagship);
        Navigate(Deck.Cockpit);
        flightClock.Reset();
        laneLocked = false;
        var pilot = campaign.Flagship;
        pilot.Position = new(380, 120);
        pilot.Heading = 0;
        pilot.Velocity = default;
        camera = X(new System.Numerics.Vector2(640, 120));
        zoom = desiredZoom = .95f;
        campaign.Local.Rocks.Clear();
        campaign.Local.Flotsam.Clear();
        campaign.State.NextRock = Math.Max(campaign.State.NextRock, 6);
        RockBody Intact(int id) => RockBody.Whole(new Rock { Id = new(id), Radius = 92 });
        uint[] Band(uint[] rows, int top, int width, int right, bool keepAbove, bool keepBelow) =>
            [.. rows.Select((bits, y) => y < top ? keepAbove ? bits : 0u : y >= top + width ? keepBelow ? bits : 0u :
                bits & ~((right >= 31 ? uint.MaxValue : (1u << (right + 1)) - 1)))];
        void Place(int id, int source, uint[] rows, System.Numerics.Vector2 site)
        {
            var parent = Intact(source);
            var body = new RockBody { Rows = rows, Pitch = parent.Pitch, Source = source };
            campaign.Local.Rocks.Add(new Rock
            {
                Id = new(id), Position = site + (body.Center - parent.Center) * parent.Pitch, Units = 20, Grade = 2,
                Scanned = true, Body = body, Radius = (int)MathF.Round(parent.Pitch * MathF.Sqrt(body.Count / MathF.PI))
            });
        }
        var split = Intact(1);
        var row = (int)split.Center.Y - 2;
        Place(2, 1, Band(split.Rows, row, 5, 31, true, false), new(640, 120));
        Place(3, 1, Band(split.Rows, row, 5, 31, false, true), new(640, 120));
        var bored = Intact(4);
        Place(4, 4, Band(bored.Rows, (int)bored.Center.Y - 2, 5, (int)bored.Center.X, true, true), new(560, -150));
        var slotted = Intact(5);
        Place(5, 5, Band(slotted.Rows, (int)slotted.Center.Y - 1, 3, (int)slotted.Center.X, true, true), new(840, -120));
    }

    private void MiningProbe(int frame)
    {
        void Hold(int ticks, params Keys[] keys)
        {
            navCooldown = 0;
            for (var i = 0; i < ticks; i++)
                ReadInput(1d / Campaign.TicksPerSecond, new KeyboardState(keys), default, true);
        }

        void Demonstrate(Module beam, Module gun, string name)
        {
            campaign = Campaign.Legacy();
            effects.Clear();
            var pilot = campaign.Flagship;
            SelectShip(pilot);
            Navigate(Deck.Cockpit);
            flightClock.Reset();
            laneLocked = false;
            pilot.Fit = pilot.Fit with { Beam = beam, Gun = gun, Core = Module.FluxCore };
            pilot.Position = new(560, 0);
            // Turn onto the seam after firing so the bolt and beam stay distinct.
            pilot.Heading = -.32f;
            camera = X(pilot.Position);
            zoom = desiredZoom = 1.35f;
            campaign.Local.Rocks.Clear();
            campaign.Local.Rocks.Add(new Rock
            {
                Id = new(1), Position = new(808, 0), Units = 44, Radius = 38, Grade = 3, TraceRemaining = 4
            });
            Hold(1, Keys.Q);
            Hold(1, Keys.F);
            Hold(8, Keys.D);
            Hold(10, Keys.R);
            var count = gun == Module.PrismDriver ? 3 : 1;
            if (campaign.State.Shots.Count != count || campaign.Local.Rocks[0].Body?.Scars.Count is not > 0)
                throw new InvalidOperationException($"Cockpit failed to activate {gun} and {beam}.");
            toastSeconds = 0;
            captureNext = name;
        }

        switch (frame)
        {
            case 1:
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
                var rock = campaign.Local.Rocks[0];
                rock.Position = new(750, 0);
                rock.TraceRemaining = 2;
                campaign.Local.Rocks.RemoveRange(1, campaign.Local.Rocks.Count - 1);
                Hold(1, Keys.Q);
                Hold(120, Keys.X, Keys.Space);
                break;
            case 5:
                if (campaign.AimedRock() is not { NotchTicks: > 0 })
                    throw new InvalidOperationException("Steady pulse failed to seat on a scanned face.");
                captureNext = "111-core";
                break;
            case 7:
                Hold(160, Keys.X, Keys.Space);
                if (campaign.State.Progress.CoresSplit != 1 || campaign.State.Progress.HandMined != 12)
                    throw new InvalidOperationException("The helm missed the core split.");
                {
                    // The split pieces drift apart, so line up on the larger remnant and strip until a pass vents waste.
                    var pilot = campaign.Flagship;
                    var (berth, bearing, hold, loose) = (pilot.Position, pilot.Heading, pilot.Cargo, campaign.Local.Flotsam.Count);
                    var remnant = campaign.Local.Rocks.MaxBy(r => r.Units) ?? throw new InvalidOperationException("The core split left nothing to strip.");
                    var offset = pilot.Position - remnant.Position;
                    var standoff = remnant.Radius + 46;
                    pilot.Position = remnant.Position + (offset.LengthSquared() > 1 ? System.Numerics.Vector2.Normalize(offset) : new(-1, 0)) * standoff;
                    pilot.Velocity = default;
                    pilot.Heading = MathF.Atan2(remnant.Position.Y - pilot.Position.Y, remnant.Position.X - pilot.Position.X);
                    var vented = campaign.State.Progress.Residue;
                    for (var pass = 0; pass < 12 && campaign.State.Progress.Residue == vented; pass++) Hold(25, Keys.T);
                    strippedHand = campaign.State.Progress.HandMined;
                    // Put the helm, hold and loose chips back so the operations deck opens on the tap as before.
                    (pilot.Position, pilot.Heading, pilot.Velocity, pilot.Cargo) = (berth, bearing, default, hold);
                    if (campaign.Local.Flotsam.Count > loose) campaign.Local.Flotsam.RemoveRange(loose, campaign.Local.Flotsam.Count - loose);
                    if (campaign.State.Progress.Residue == vented)
                        throw new InvalidOperationException("Strip key failed to vent waste from the remnant.");
                }
                break;
            case 10:
                Console.WriteLine("Survey, steady pulse and strip keys recovered a trace core and vented strip waste.");
                campaign.Of(Banner.Freehold).Credits = 1200;
                Hold(1, Keys.V);
                break;
            case 13:
                if (deck != Deck.Command || commandTab != CommandTab.Mining)
                    throw new InvalidOperationException("V missed mining operations.");
                ProbeClick(686, 480);
                break;
            case 16: ProbeClick(686, 690); break;
            case 19:
                var lift = campaign.Local.Lift ?? throw new InvalidOperationException($"Missing lift. {toast}");
                toastSeconds = 0;
                while (campaign.State.Tick < lift.Ready) { campaign.Step(); campaign.ClearSignals(); }
                captureNext = "112-lift";
                break;
            case 22: ProbeClick(694, 748); break;
            case 25: ProbeClick(231, 559); break;
            case 28:
                if (campaign.Local.Lift != null || !campaign.Local.Rocks.Any(r => r.Priority && r.Lunar))
                    throw new InvalidOperationException($"Could not mark a lifted face. {toast}");
                captureNext = "113-belt";
                break;
            case 31:
                Console.WriteLine("Mining controls installed a drill, lifted a cluster and placed a crew probe.");
                ProbeClick(1150, 770);
                break;
            case 34:
                if (campaign.Local.Deposit is not { } tap)
                    throw new InvalidOperationException($"Survey control failed. {toast}");
                if (tap.Nest) ProbeClick(1140, 714);
                break;
            case 37: ProbeClick(1040, 688); break;
            case 40:
                for (var i = 0; i < 9 * Campaign.TicksPerSecond; i++) { campaign.Step(); campaign.ClearSignals(); }
                if (campaign.Local.Deposit?.Stored != 4) throw new InvalidOperationException($"Tap did not fill. {toast}");
                toastSeconds = 0;
                captureNext = "114-tap";
                break;
            case 43: ProbeClick(1140, 767); break;
            case 46:
                if (campaign.Local.Deposit?.Stored != 0) throw new InvalidOperationException("Failed to drain the tap.");
                Console.WriteLine("Bore controls started a careful cycle and drained its four tons.");
                campaign.Flagship.Cargo = new(Ore: 8, Ice: 2);
                campaign.Flagship.Fuel = 14;
                ProbeClick(1290, 448);
                break;
            case 49: ProbeClick(1150, 578); break;
            case 52:
                if (campaign.Flagship.Packed.Ore != 4) throw new InvalidOperationException($"Press missed the rail. {toast}");
                captureNext = "115-sealed";
                break;
            case 55: ProbeClick(1310, 578); break;
            case 58: ProbeClick(1100, 770); break;
            case 61:
                if (campaign.Flagship.Fuel != 16 || campaign.Flagship.Cargo != new Load(Ore: 8))
                    throw new InvalidOperationException("Press and fuel recovery lost cargo.");
                captureNext = "116-press";
                break;
            case 64: ProbeClick(1160, 449); break;
            case 67: captureNext = "117-mine-log"; break;
            case 70:
                Console.WriteLine("Field press sealed, restored and converted the selected ice to fuel.");
                Navigate(Deck.Cockpit);
                toastSeconds = 0;
                var ice = campaign.Local.Rocks[0];
                ice.Scanned = true;
                ice.Material = Material.Ice;
                ice.Position = new(600, 200);
                ice.Units = 12;
                campaign.Flagship.Position = campaign.VaporCenter(ice);
                camera = X(campaign.Flagship.Position);
                Hold(90, Keys.H);
                break;
            case 73:
                if (campaign.Flagship.Cargo.Ice != 1) throw new InvalidOperationException("Scoop missed the ice cloud.");
                captureNext = "118-vapor";
                break;
            case 76:
                Console.WriteLine("H skimmed one ton from a rotating ice cloud.");
                var marked = campaign.Local.Rocks.Single(r => r.Priority);
                campaign.Flagship.Fit = campaign.Flagship.Fit with { CargoGear = new() { Bay = LaunchBay.Collector } };
                campaign.Flagship.Position = marked.Position + new System.Numerics.Vector2(260, 0);
                camera = X(campaign.Flagship.Position);
                Hold(1, Keys.Y);
                if (campaign.State.Tender?.Target != marked.Id) throw new InvalidOperationException($"Drone missed probe. {toast}");
                Hold(90);
                captureNext = "119-collector";
                break;
            case 79:
                Hold(300);
                if (campaign.State.Progress.DroneMined != 4 || campaign.State.Tender != null)
                    throw new InvalidOperationException("Cutter failed to return.");
                Console.WriteLine("Y dispatched the collector and cut four tons from the marked seam.");
                Hold(1, Keys.V);
                break;
            case 80:
                if (millPage != MillPage.Press) throw new InvalidOperationException("Loose fuel ice did not open the press.");
                ProbeClick(1160, 449);
                break;
            case 81:
                var log = campaign.State.Progress;
                if (millPage != MillPage.Log || log.HandMined != strippedHand || log.Condensed != 1 || log.DroneMined != 4)
                    throw new InvalidOperationException($"Pilot log mixed extraction methods: hand {log.HandMined}, condensed {log.Condensed}, drone {log.DroneMined}, page {millPage}.");
                toastSeconds = 0;
                captureNext = "123-methods";
                break;
            case 82:
                Navigate(Deck.Cockpit);
                campaign = Campaign.Legacy();
                campaign.Flagship.Cargo = new(Ore: 12);
                campaign.Flagship.Position = new(0, 105);
                if (!Apply(new PressOre(Material.Ore)).Ok) throw new InvalidOperationException("Unable to seal ore.");
                SelectShip(campaign.Flagship);
                Hold(1, Keys.E);
                break;
            case 84:
                if (deck != Deck.Station || service != ServicePage.Exchange || campaign.Flagship.Packed.Ore != 4)
                    throw new InvalidOperationException("A sealed load missed the Exchange.");
                captureNext = "122-unpack";
                break;
            case 87: ProbeClick(388, 265); break;
            case 90:
                if (campaign.Flagship.Cargo.Ore != 12 || campaign.Flagship.Packed.Total != 0 || commodity != Material.Ore)
                    throw new InvalidOperationException("Exchange could not unpack the sealed pallet.");
                var sellAll = hotspots.Single(item => item.Label == "SELL HOLD").Rect.Center;
                ProbeClick(sellAll.X, sellAll.Y);
                break;
            case 93:
                if (campaign.State.Progress.Sold != 12) throw new InvalidOperationException("Sale missed unpacked ore.");
                Console.WriteLine("Exchange unpacked a sealed pallet before a 12 t sale.");
                break;
            case 95: Demonstrate(Module.ForkCutter, Module.PrismDriver, "specialist-fork-prism"); break;
            case 98: Demonstrate(Module.VeinSieve, Module.StasisOrb, "specialist-sieve-stasis"); break;
            case 101: Demonstrate(Module.HaulBeam, Module.ShieldLeech, "specialist-haul-leech"); break;
            case 102: StageCutOpenings(); break;
            case 103: captureNext = "124-rock-openings"; break;
            case 104:
                if (!drawnOpenings.Contains((new RockId(2), OpeningKind.Passage)) || !drawnOpenings.Contains((new RockId(4), OpeningKind.Recess)) ||
                    !drawnOpenings.Contains((new RockId(5), OpeningKind.Tight)))
                    throw new InvalidOperationException($"Cut openings were not judged on the helm: {string.Join(", ", drawnOpenings)}.");
                Console.WriteLine("The helm marked a flyable gap between remnants, a recess that admits the hull and a slot too tight for it.");
                break;
            case 106: CaptureBiomeSilhouettes("125-biome-silhouettes"); break;
            case 108:
                StageCutOpenings();
                camera = X(new System.Numerics.Vector2(640, 120));
                zoom = desiredZoom = 2.6f;
                break;
            case 110: captureNext = "126-cut-contour"; break;
            case 111: VerifyCutContours(); break;
            case 113: StageBuildSite(); break;
            case 115: captureNext = "127-yard-build-site"; break;
            case 116: VerifyBuildSite(); break;
            case 118: captureNext = "128-yard-build-site-half"; break;
            case 119:
                if (drawnBuildSite is not { Progress: .5f } half || half.Pods.Any(pod => pod.Delivered != pod.Required))
                    throw new InvalidOperationException($"The funded build site did not show half its frame with full pods: {drawnBuildSite}.");
                Console.WriteLine("The yard build site showed 10/20 alloy, empty cell and silica pods, then full pods and half the cradle once funded.");
                break;
            case 121:
                // The named vistas depend on the original Copper Reach neighbours.
                campaign = Campaign.Legacy();
                CaptureVista(new(3), "129-copper-reach-landmarks");
                break;
            case 122:
                captureLayer = CaptureLayer.Scene;
                VerifyLandmarks();
                break;
            case 123: CaptureVista(new(0), "130-needles-wake-landmarks"); break;
            case 124: captureLayer = CaptureLayer.Scene; break;
            case 126:
                StageDistantHulls();
                zoom = desiredZoom = HullGlyphZoom(17.3f); // inside the band, so the art stays
                break;
            case 128:
                VerifyHullGlyphs(0, "Entering the band from above");
                zoom = desiredZoom = HullGlyphZoom(13.5f); // below the handoff
                break;
            case 130:
                VerifyHullGlyphs(4, "Below 16 px");
                captureNext = "131-distant-banner-glyphs";
                break;
            case 131: zoom = desiredZoom = HullGlyphZoom(17.3f); break;
            case 133:
                VerifyHullGlyphs(4, "Back inside the band");
                zoom = desiredZoom = HullGlyphZoom(20); // above the exit
                break;
            case 135:
                VerifyHullGlyphs(0, "Above 19 px");
                Console.WriteLine("Distant hulls kept their art at 17.3 px, handed off to banner glyphs at 13.5 px, held the glyphs back at 17.3 px and returned to art at 20 px.");
                break;
            case 137:
                StageCutOpenings();
                campaign.Flagship.Position = new(420, 120);
                campaign.Flagship.Heading = 0;
                camera = X(new System.Numerics.Vector2(470, 120));
                zoom = desiredZoom = 2.1f;
                break;
            case 139:
            case 141:
            case 143:
            case 145:
                {
                    var turn = (frame - 139) / 2;
                    VerifyWorkLamps(campaign.Flagship.Heading);
                    if (turn == 0) captureNext = "132-wren-work-lamps";
                    if (turn == 2) captureNext = "133-wren-work-lamps-turned";
                    campaign.Flagship.Heading = (turn + 1) * MathF.PI / 2 + (turn == 1 ? .4f : 0);
                    if (turn == 3) Console.WriteLine("The Wren's work lamps stayed on their rail sockets and cast ahead through four headings.");
                    break;
                }
        }
    }
}
