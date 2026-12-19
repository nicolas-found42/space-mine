using FarClaim.Core;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

// Helm-probe frames 52-53: stage a live skirmish and assert the combat cues from research note 39 reach the
// flight view. Frame 52 stages and steps the simulation; the draw after it sets the Presented flags that
// frame 53 checks.
internal sealed partial class FarClaimGame
{
    private ShipId probeCombatHunter;

    private void CombatProbe(int frame)
    {
        void Hold(int ticks)
        {
            navCooldown = 0;
            for (var i = 0; i < ticks; i++)
                ReadInput(Campaign.StepTime, new KeyboardState(), default, true);
        }

        switch (frame)
        {
            case 52:
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                var ship = campaign.Flagship;
                campaign.Local.Rocks.Clear();
                campaign.State.Ships.RemoveAll(other => other.Id != ship.Id && other.Sector == ship.Sector);
                ship.Docked = false;
                ship.Position = new(0, 700);
                ship.Velocity = default;
                ship.Heading = MathF.PI;
                camera = X(ship.Position);
                zoom = desiredZoom = 1;
                if (!campaign.Execute(new SetRelation(Banner.Cinder, Relation.War)).Ok)
                    throw new InvalidOperationException("The combat probe could not declare war.");
                var fit = Catalog.DefaultFit(Hull.Escort) with { Shield = Module.Bulwark };
                var hunter = new Ship
                {
                    Id = new(campaign.State.NextShip++), Name = "Probe hunter", Banner = Banner.Cinder, Hull = Hull.Escort,
                    Sector = ship.Sector, Next = ship.Sector, Fit = fit, Position = ship.Position - new Numerics(500, 0),
                    HitPoints = Catalog.Ship(Hull.Escort).HullPoints, Shield = Catalog.Part(Module.Bulwark).Rating,
                    Crew = Catalog.Ship(Hull.Escort).Crew, Order = new(Duty.Patrol, ship.Sector, ship.Sector)
                };
                campaign.State.Ships.Add(hunter);
                probeCombatHunter = hunter.Id;
                Hold(10);
                if (!hunter.DriveOutput.Boosting)
                    throw new InvalidOperationException("A hostile escort far outside its gun reach did not boost to close.");
                // A hostile bolt from astern meets the flagship's flak rig.
                ship.Fit = ship.Fit with { Rigs = new(RigKit.PointDefence, RigKit.Empty) };
                campaign.State.Shots.Add(new()
                {
                    Owner = hunter.Id, Emitter = Module.Coilgun, Banner = Banner.Cinder, Position = ship.Position + new Numerics(260, 0),
                    Velocity = new(-670, 0), Damage = 4, TicksLeft = 40
                });
                for (var tick = 0; tick < 20 && campaign.Flak.Count == 0; tick++) Hold(1);
                if (campaign.Flak.Count == 0)
                    throw new InvalidOperationException("The flagship's point-defence rig did not engage a closing hostile bolt.");
                // Hold the hunter still and bring the nose onto it so the presentation check does not depend on its weave.
                hunter.Velocity = default;
                ship.Heading = Campaign.Angle(hunter.Position - ship.Position) + .03f;
                if (campaign.AssessGimbal(ship) is not { } held || held.Target != hunter.Id)
                    throw new InvalidOperationException("The flagship's gun did not lock the hostile ahead inside its gimbal cone.");
                // A gun mount knocked offline for five seconds, as a heavy hit leaves it.
                ship.Fault = Subsystem.Gun;
                ship.FaultTicks = 5 * Campaign.TicksPerSecond;
                captureNext = "148-combat-skirmish";
                break;
            case 53:
                if (!hostileBoostPresented)
                    throw new InvalidOperationException("The flight view did not draw the hostile boost plume.");
                if (!gimbalLeadPresented)
                    throw new InvalidOperationException("The cockpit did not draw the gimbal cone and lead pip for a locked hostile.");
                if (!flakPresented)
                    throw new InvalidOperationException("The flight view did not draw the point-defence burst.");
                if (presentedFault != "GUN OFFLINE 5S" || !faultAtSight || leadDirection == null)
                    throw new InvalidOperationException($"The cockpit fault readout showed '{presentedFault}' for a gun offline 5 s.");
                Console.WriteLine("Combat probe: a hostile escort boosted to close and its plume reached the flight view; " +
                    "the gimbal cone and lead pip marked the locked hull; the flak rig engaged a bolt on screen; " +
                    "the cockpit read out the offline gun mount.");
                break;
        }
    }
}
