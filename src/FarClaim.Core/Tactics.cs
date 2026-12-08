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
        if (cmd.Target is { } targetId && Find(targetId) is not { Alive: true })
            return ActionResult.Reject("Focus target is no longer active.");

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
            ? target : null;

    private ActionResult ToggleTacticalPause(bool paused)
    {
        State.TacticalPaused = paused;
        return ActionResult.Accept(paused ? "Tactical pause engaged." : "Tactical pause released.");
    }

    internal void StepCombinedArms()
    {
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive) continue;
            if (ship.EwarSlowRemaining > 0f) ship.EwarSlowRemaining = Math.Max(0f, ship.EwarSlowRemaining - 1f);
            if (ship.EwarJamRemaining > 0f) ship.EwarJamRemaining = Math.Max(0f, ship.EwarJamRemaining - 1f);
            if (ship.Docked || ship.TransitSeconds > 0) continue;
            if (ship.Role == FleetRole.Standard && ship.Drones == DroneMode.None) continue;

            if (ship.Role == FleetRole.EwarWebber)
            {
                var target = FindPriorityHostileInSector(ship);
                if (target is not null)
                    target.EwarSlowRemaining = 3f;
            }
            else if (ship.Role == FleetRole.EwarJammer)
            {
                var target = FindPriorityHostileInSector(ship);
                if (target is not null)
                    target.EwarJamRemaining = 3f;
            }
            else if (ship.Role == FleetRole.RepairTender)
            {
                var ally = FindDamagedAllyInSector(ship);
                if (ally is not null)
                {
                    ally.Shield = Math.Min(ally.MaximumShield, ally.Shield + 18f);
                    ally.HitPoints = Math.Min(ally.MaximumHull, ally.HitPoints + 10f);
                }
            }

            if (ship.Drones == DroneMode.Repair && ship.HitPoints < ship.MaximumHull)
            {
                ship.HitPoints = Math.Min(ship.MaximumHull, ship.HitPoints + 5f);
            }
            else if (ship.Drones == DroneMode.Defense)
            {
                var target = FindPriorityHostileInSector(ship);
                if (target is not null)
                {
                    var dmg = 8f;
                    var shieldAbsorb = Math.Min(target.Shield, dmg);
                    target.Shield -= shieldAbsorb;
                    target.HitPoints = Math.Max(0f, target.HitPoints - (dmg - shieldAbsorb));
                }
            }
            else if (ship.Drones == DroneMode.Mining && ship.Order.Duty == Duty.Mine && ship.Cargo.Total < ship.Capacity)
            {
                var mat = Catalog.Sector(ship.Sector).Ore;
                ship.Cargo = ship.Cargo.Add(mat, 1);
            }
        }
    }

    private Ship? FindPriorityHostileInSector(Ship actor)
    {
        if (actor.Banner == Banner.Freehold && GetFocusTarget(actor.Sector) is { } focusId &&
            Find(focusId) is { Alive: true, Docked: false } focused && focused.Sector == actor.Sector &&
            Hostile(actor.Banner, focused.Banner))
            return focused;

        Ship? best = null;
        var bestScore = float.MinValue;
        foreach (var candidate in State.Ships)
        {
            if (!candidate.Alive || candidate.Docked || candidate.TransitSeconds > 0 || candidate.Sector != actor.Sector) continue;
            if (!Hostile(actor.Banner, candidate.Banner)) continue;
            var score = actor.Doctrine switch
            {
                TargetingDoctrine.ScreenEscorts => candidate.Hull is Hull.Escort or Hull.Rig ? 100f : 20f,
                TargetingDoctrine.HuntRaiders => candidate.Order.IsCombat() ? 90f : 10f,
                TargetingDoctrine.ProtectHaulers => candidate.Order.Duty == Duty.Assault ? 120f : 50f,
                _ => 50f
            } - (candidate.HitPoints / Math.Max(1f, candidate.MaximumHull)) * 25f;
            if (score > bestScore) { bestScore = score; best = candidate; }
        }
        return best;
    }

    private Ship? FindDamagedAllyInSector(Ship tender)
    {
        if (tender.Order.Ward is { } wardId && Find(wardId) is { Alive: true, Docked: false } ward &&
            ward.Sector == tender.Sector && (ward.HitPoints < ward.MaximumHull || ward.Shield < ward.MaximumShield))
            return ward;

        Ship? mostDamaged = null;
        var lowestRatio = 1f;
        foreach (var candidate in State.Ships)
        {
            if (!candidate.Alive || candidate.Docked || candidate.Sector != tender.Sector || candidate.Banner != tender.Banner || candidate.Id == tender.Id)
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
