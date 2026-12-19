using FarClaim.Core;

namespace FarClaim.Desktop;

// Helm-capture probe steps for ship and combat systems (research notes 18, 19 and 32). Runs after the save history
// probe.
internal sealed partial class FarClaimGame
{
    private void ShipSystemsProbe(int step, Action<string> click)
    {
        switch (step)
        {
            case 0:
                // A docked flagship one point inside its brazier core, on the Fittings page.
                campaign = Campaign.Legacy();
                campaign.Local.Rocks.Clear();
                var tight = campaign.Flagship;
                tight.Fit = tight.Fit with
                {
                    Drive = Module.Torch, Beam = Module.DeepBeam, Core = Module.HotCore, Scanner = Module.SurveyArray,
                    Shield = Module.Bulwark, Gun = Module.ArcLance, Plant = null
                };
                SelectShip(tight);
                selectedSector = tight.Sector;
                service = ServicePage.Fittings;
                slot = Slot.Drive;
                fittingKitsOpen = powerPriorityOpen = false;
                toastSeconds = 0;
                Navigate(Deck.Station);
                break;
            case 1:
                click("POWER ORDER");
                break;
            case 2:
                if (!powerPriorityOpen || hotspots.Any(item => item.Label == "RAISE DRIVE" && item.Enabled) ||
                    !hotspots.Any(item => item.Label == "LOWER DRIVE" && item.Enabled) ||
                    hotspots.Any(item => item.Label == "LOWER PLANT" && item.Enabled))
                    throw new InvalidOperationException("POWER ORDER did not list the powered modules with movable ranks.");
                click("RAISE BEAM");
                break;
            case 3:
                if (Campaign.PowerOrder(campaign.Flagship) is not [Slot.Drive, Slot.Shield, Slot.Gun, Slot.Beam, Slot.Scanner, Slot.Plant])
                    throw new InvalidOperationException("RAISE BEAM did not move the cutter above the scanner.");
                captureNext = "190-power-priority";
                break;
            case 4:
                // Undock, overheat the cutter and let the capacitor run dry: the scanner, now lowest, shuts down.
                Console.WriteLine("Power priority passed: Fittings listed six powered modules and RAISE BEAM re-ranked the cutter.");
                var pilot = campaign.Flagship;
                Navigate(Deck.Cockpit);
                pilot.Docked = false;
                pilot.Position = new(900, 0);
                pilot.Velocity = default;
                camera = X(pilot.Position);
                if (!campaign.Execute(new ToggleOverheat(pilot.Id, Slot.Beam)).Ok)
                    throw new InvalidOperationException("The cutter could not be overheated.");
                for (var tick = 0; tick < 120; tick++) campaign.Step();
                break;
            case 5:
                if (campaign.Flagship is not { Brownout: 0, CapacitorDrain: > 0f and < 1f })
                    throw new InvalidOperationException("The capacitor did not start bridging the overheated cutter.");
                captureNext = "191-capacitor-draining";
                break;
            case 6:
                for (var tick = 0; tick < 240; tick++) campaign.Step();
                break;
            case 7:
                if (campaign.Flagship.Brownout != 1 << (int)Slot.Scanner)
                    throw new InvalidOperationException($"The brownout shut down {Campaign.ShedNames(campaign.Flagship.Brownout)}, not the scanner.");
                captureNext = "192-brownout";
                break;
            case 8:
                Console.WriteLine("Brownout passed: the cockpit warned while the capacitor drained, then the lowest-ranked scanner shut down.");
                campaign = Campaign.Legacy();
                campaign.Local.Rocks.Clear();
                campaign.Execute(new SetRelation(Banner.Cinder, Relation.War));
                var boarder = campaign.Flagship;
                boarder.Hull = Hull.Escort;
                boarder.Fit = Catalog.DefaultFit(boarder.Hull);
                boarder.Crew = 2;
                boarder.Docked = false;
                var prize = campaign.State.Ships.First(s => s.Banner == Banner.Cinder && s.Hull == Hull.Rig);
                prize.Sector = boarder.Sector;
                prize.Position = boarder.Position + new System.Numerics.Vector2(110, 0);
                prize.Fault = Subsystem.Drive;
                prize.FaultTicks = 300;
                prize.Name = "KESTREL";
                SelectShip(boarder);
                Navigate(Deck.Cockpit);
                toastSeconds = 0;
                captureNext = "193-boarding";
                break;
            case 9:
                click("BOARD KESTREL · 1 CREW");
                if (campaign.State.Boarding == null) throw new InvalidOperationException("Boarding control failed.");
                Console.WriteLine("Ship systems probes passed, including the cockpit boarding order.");
                break;
        }
    }
}
