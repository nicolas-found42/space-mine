namespace FarClaim.Core;

public enum TargetingDoctrine { Balanced, ScreenEscorts, FocusBatteries, ProtectHaulers, HuntRaiders }
public enum FleetRole { Standard, EwarWebber, EwarJammer, RepairTender, DroneCarrier }
public enum DroneMode { None, Mining, Defense, Repair }

public sealed partial class Campaign
{
    public const float EwarSlowSpeedMultiplier = 0.60f;
    public const float EwarJamAccuracyMultiplier = 0.65f;

    public static float EffectiveSpeedMultiplier(Ship ship) =>
        ship.EwarSlowRemaining > 0f ? EwarSlowSpeedMultiplier : 1f;

    public static float EffectiveAccuracyMultiplier(Ship ship) =>
        ship.EwarJamRemaining > 0f ? EwarJamAccuracyMultiplier : 1f;

    private ActionResult ConfigureShipTactics(SetShipDoctrine cmd)
    {
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship)
            return ActionResult.Reject("Select a living Freehold ship.");
        ship.Doctrine = cmd.Doctrine;
        ship.Role = cmd.Role;
        ship.Drones = cmd.Drones;
        return ActionResult.Accept($"{ship.Name} set to {cmd.Role} / {cmd.Doctrine} (drones: {cmd.Drones}).");
    }

    private ActionResult DesignateFocusTarget(SetFocusTarget cmd)
    {
        if (!Valid(cmd.Sector))
            return ActionResult.Reject("Select a valid sector.");
        if (cmd.Target is { } targetId && (Find(targetId) is not { Alive: true, Docked: false, TransitSeconds: 0 } target ||
            target.Sector != cmd.Sector || !Hostile(Banner.Freehold, target.Banner)))
            return ActionResult.Reject("Select an active hostile in this sector.");

        State.SectorFocusTargets ??= [];
        if (cmd.Target is null)
        {
            State.SectorFocusTargets.Remove(cmd.Sector.Value);
            return ActionResult.Accept($"Cleared focus-fire target in {Catalog.Sector(cmd.Sector).Name}.");
        }
        State.SectorFocusTargets[cmd.Sector.Value] = cmd.Target.Value;
        return ActionResult.Accept($"Focus-fire designated in {Catalog.Sector(cmd.Sector).Name} on {Find(cmd.Target.Value)!.Name}.");
    }

    public ShipId? GetFocusTarget(SectorId sector) =>
        State.SectorFocusTargets is not null && State.SectorFocusTargets.TryGetValue(sector.Value, out var target)
            && Find(target) is { Alive: true, Docked: false, TransitSeconds: 0 } ship &&
            ship.Sector == sector && Hostile(Banner.Freehold, ship.Banner) ? target : null;

    private ActionResult ToggleTacticalPause(bool paused)
    {
        State.TacticalPaused = paused;
        return ActionResult.Accept(paused ? "Tactical pause engaged." : "Tactical pause released.");
    }

    private const float SupportRange = 640f;

    private bool CanSupport(Ship actor, Ship target) =>
        target.Alive && !target.Docked && target.TransitSeconds == 0 && target.Sector == actor.Sector &&
        (Flagship.Sector != actor.Sector ||
            System.Numerics.Vector2.DistanceSquared(actor.Position, target.Position) <=
                (actor.Role == FleetRole.DroneCarrier ? 1.5f : 1f) * SupportRange * SupportRange);

    private static float DoctrineTargetPriority(Ship actor, Ship target) => actor.Doctrine switch
    {
        TargetingDoctrine.ScreenEscorts when target.Hull == Hull.Escort || target.Order.Duty == Duty.Escort => 1.8f,
        TargetingDoctrine.FocusBatteries when target.Order.Duty == Duty.Assault || target.Hull is Hull.Frigate or Hull.Capital => 1.8f,
        TargetingDoctrine.ProtectHaulers when target.Order.Duty is Duty.Assault or Duty.Patrol => 1.7f,
        TargetingDoctrine.HuntRaiders when target.Order.IsCombat() => 1.6f,
        _ => 1f
    };

    internal void StepCombinedArms()
    {
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive) continue;
            if (ship.EwarSlowRemaining > 0f) ship.EwarSlowRemaining = Math.Max(0f, ship.EwarSlowRemaining - 1f);
            if (ship.EwarJamRemaining > 0f) ship.EwarJamRemaining = Math.Max(0f, ship.EwarJamRemaining - 1f);
        }

        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Docked || ship.TransitSeconds > 0 || ship.Withdrawal is not null ||
                ship.Id != State.Flagship && ship.Crew < ship.RequiredCrew) continue;
            if (ship.Role == FleetRole.Standard && ship.Drones == DroneMode.None) continue;

            if (ship.Role == FleetRole.EwarWebber)
            {
                var target = FindPriorityHostileInSector(ship);
                if (target is not null)
                {
                    target.EwarSlowRemaining = 3f;
                    RecordCharterTacticalSupport(ship);
                }
            }
            else if (ship.Role == FleetRole.EwarJammer)
            {
                var target = FindPriorityHostileInSector(ship);
                if (target is not null)
                {
                    target.EwarJamRemaining = 3f;
                    RecordCharterTacticalSupport(ship);
                }
            }
            else if (ship.Role == FleetRole.RepairTender)
            {
                var ally = FindDamagedAllyInSector(ship);
                if (ally is not null)
                {
                    ally.Shield = Math.Min(ally.MaximumShield, ally.Shield + 18f);
                    ally.HitPoints = Math.Min(ally.MaximumHull, ally.HitPoints + 10f);
                    if (FindPriorityHostileInSector(ship) is not null) RecordCharterTacticalSupport(ship);
                }
            }

            if (ship.Drones == DroneMode.Repair && ship.HitPoints < ship.MaximumHull)
            {
                ship.HitPoints = Math.Min(ship.MaximumHull, ship.HitPoints + (ship.Role == FleetRole.DroneCarrier ? 8f : 5f));
            }
            else if (ship.Drones == DroneMode.Defense)
            {
                var target = FindPriorityHostileInSector(ship);
                if (target is not null)
                {
                    Damage(target, ship.Role == FleetRole.DroneCarrier ? 12 : 8, target.Position, ship.Banner, source: ship.Id, type: DamageType.Kinetic);
                    RecordCharterTacticalSupport(ship);
                }
            }
            else if (ship.Drones == DroneMode.Mining && ship.Order.Duty == Duty.Mine && ship.Cargo.Total < ship.Capacity)
            {
                var site = ship.ProspectingSector ?? ship.Order.Source;
                if (site != ship.Sector || MiningTarget(site, ship) is not { Units: > 0 } rock ||
                    Flagship.Sector == site && System.Numerics.Vector2.DistanceSquared(ship.Position, rock.Position) > SupportRange * SupportRange)
                    continue;
                ship.Cargo = ship.Cargo.Add(rock.Material, 1);
                Extract(At(site), rock, 1, ship.Position);
            }
        }
    }

    private Ship? FindPriorityHostileInSector(Ship actor)
    {
        if (actor.Banner == Banner.Freehold && GetFocusTarget(actor.Sector) is { } focusId &&
            Find(focusId) is { } focused && CanSupport(actor, focused))
            return focused;

        Ship? best = null;
        var bestScore = float.MinValue;
        foreach (var candidate in State.Ships)
        {
            if (!CanSupport(actor, candidate) || !Hostile(actor.Banner, candidate.Banner)) continue;
            var score = DoctrineTargetPriority(actor, candidate) *
                (75f - (candidate.HitPoints / Math.Max(1f, candidate.MaximumHull)) * 25f);
            if (score > bestScore || score == bestScore && best is not null && candidate.Id.Value < best.Id.Value)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    private Ship? FindDamagedAllyInSector(Ship tender)
    {
        if (tender.Order.Ward is { } wardId && Find(wardId) is { } ward && ward.Banner == tender.Banner && CanSupport(tender, ward) && (ward.HitPoints < ward.MaximumHull || ward.Shield < ward.MaximumShield))
            return ward;

        Ship? mostDamaged = null;
        var lowestRatio = 1f;
        foreach (var candidate in State.Ships)
        {
            if (!CanSupport(tender, candidate) || candidate.Banner != tender.Banner || candidate.Id == tender.Id)
                continue;
            var ratio = (candidate.HitPoints + candidate.Shield) / Math.Max(1f, candidate.MaximumHull + candidate.MaximumShield);
            if (ratio < lowestRatio)
            {
                lowestRatio = ratio;
                mostDamaged = candidate;
            }
        }
        return mostDamaged;
    }
}
