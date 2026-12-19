// Shallow in original: omnidirectional Lerp flight with fixed turn rates, single-nearest target tunnel vision,
// fixed 0.24s lead, single-ship point-check shot hits, flat shield delay, order-biased off-screen combat with
// double-counted counter-fire, and unlimited per-tick port battery fire.
// Replaced with: directional main/RCS thrust and hull inertia; Stefan-Boltzmann-like thermal cooling coupled to
// drive load; exact quadratic ballistic intercept; multi-factor target scoring with heading commitment, role
// tactics (escort screening, hauler evasion, weapon standoff, shield-break kiting), and separation; swept
// ray-circle collision with centrality/kinetic/range scaling and momentum recoil/knockback; shield collapse
// hysteresis and ablative hull armor; simultaneous screened off-screen combat with weapon-hull matchups and
// saturating port screening (screen/(screen+42)) plus finite-salvo integrity-scaled port batteries.
// Constants (assuming ~60Hz ticks via StepTime, Radius~2300, Mass 60..600): MaxShipRadius=43u, ShieldHoldDelay=
// 105..200t, CollapseDelay=240t, ArmorRatio 4..24%, CoreFactor 0.85..1.10, KineticFactor 0.88..1.15, ScreenHalf=42.
// Observable changes: Capitals turn/accelerate slower than Rigs; AI leads accurately, kites at weapon range,
// retreats when shields break at low HP, and avoids stacking; ArcLance fires past 630u and Scattergun holds fire
// past 290u; high heat adds slight fire cooldown/dispersion; recoil/knockback nudges ships; off-screen battles
// respect escort screens without list-order bias; RecoverFlagship picks safest Exchange port and clears delays.
// Subsystem hits live in Subsystems.cs and local port-battery bolts in BatteryBolts.cs. Left out: persistent
// per-ship morale/target locks on Ship and ammo pools.
using System.Numerics;
using System.Runtime.InteropServices;

namespace FarClaim.Core;

internal sealed class ShipGrid
{
    private const int Cell = 280;
    internal const int Side = 17;
    private readonly List<Ship>?[] cells = new List<Ship>?[Side * Side];
    private readonly List<int> populated = new(Side * Side);
    internal static int CellAt(float coordinate) => Math.Clamp((int)((coordinate + Campaign.Radius) / Cell), 0, Side - 1);

    public void Clear()
    {
        foreach (var index in populated) cells[index]!.Clear();
        populated.Clear();
    }

    public void Add(Ship ship)
    {
        var index = CellAt(ship.Position.Y) * Side + CellAt(ship.Position.X);
        var cell = cells[index] ??= new(4);
        if (cell.Count == 0) populated.Add(index);
        cell.Add(ship);
    }

    public Ship? Nearest(Campaign campaign, Banner banner, Vector2 center, float range)
    {
        if (range <= 0f) return null;
        Ship? nearest = null;
        var best = range * range;
        var minX = CellAt(center.X - range);
        var maxX = CellAt(center.X + range);
        var minY = CellAt(center.Y - range);
        var maxY = CellAt(center.Y + range);
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        foreach (var candidate in CollectionsMarshal.AsSpan(cells[y * Side + x]))
        {
            if (!candidate.Alive || candidate.Docked || campaign.Between(banner, candidate.Banner) != Relation.War) continue;
            var distance = Vector2.DistanceSquared(candidate.Position, center);
            if (distance >= best) continue;
            nearest = candidate;
            best = distance;
        }
        return nearest;
    }

    internal void GatherInRange(Vector2 center, float range, List<Ship> results)
    {
        results.Clear();
        if (range <= 0f) return;
        var rangeSq = range * range;
        var minX = CellAt(center.X - range);
        var maxX = CellAt(center.X + range);
        var minY = CellAt(center.Y - range);
        var maxY = CellAt(center.Y + range);
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        foreach (var candidate in CollectionsMarshal.AsSpan(cells[y * Side + x]))
        {
            if (!candidate.Alive || candidate.Docked) continue;
            if (Vector2.DistanceSquared(candidate.Position, center) <= rangeSq)
                results.Add(candidate);
        }
    }

    internal bool TrySweepHit(
        Campaign campaign,
        Banner shotBanner,
        long ownerId,
        Vector2 from,
        Vector2 to,
        float maxTargetRadius,
        out Ship? hit,
        out Vector2 impactPoint,
        out float coreFactor)
    {
        hit = null;
        impactPoint = to;
        coreFactor = 1f;
        var delta = to - from;
        var a = delta.LengthSquared();
        var minX = CellAt(MathF.Min(from.X, to.X) - maxTargetRadius);
        var maxX = CellAt(MathF.Max(from.X, to.X) + maxTargetRadius);
        var minY = CellAt(MathF.Min(from.Y, to.Y) - maxTargetRadius);
        var maxY = CellAt(MathF.Max(from.Y, to.Y) + maxTargetRadius);
        var bestT = float.PositiveInfinity;

        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        foreach (var candidate in CollectionsMarshal.AsSpan(cells[y * Side + x]))
        {
            if (!candidate.Alive || candidate.Docked || candidate.Id.Value == ownerId) continue;
            if (shotBanner == candidate.Banner) continue;
            var radius = Campaign.ShipRadius(candidate);
            var rSq = radius * radius;
            var f = from - candidate.Position;
            var c = f.LengthSquared() - rSq;
            float t;
            if (c <= 0f)
            {
                t = 0f;
            }
            else
            {
                if (a <= 1e-6f) continue;
                var b = Vector2.Dot(f, delta);
                if (b >= 0f) continue;
                var disc = b * b - a * c;
                if (disc < 0f) continue;
                t = (-b - MathF.Sqrt(disc)) / a;
                if (t < 0f || t > 1f) continue;
            }

            if (t >= bestT || campaign.Between(shotBanner, candidate.Banner) != Relation.War) continue;
            bestT = t;
            hit = candidate;
            impactPoint = from + delta * t;
            var u = a > 1e-6f ? Math.Clamp(-Vector2.Dot(f, delta) / a, 0f, 1f) : 0f;
            var perpSq = Vector2.DistanceSquared(candidate.Position, from + delta * u);
            var centrality = MathF.Sqrt(Math.Clamp(1f - perpSq / MathF.Max(1f, rSq), 0f, 1f));
            coreFactor = 0.85f + 0.25f * centrality;
        }
        return hit is not null;
    }
}

public sealed partial class Campaign
{
    // Preserve the grid's row, column and insertion order for tie-breaking and separation.
    // Cell membership stays fixed for one pass, but later pilots see earlier pilots' moves.
    private sealed class SensorGrid
    {
        private const int Side = ShipGrid.Side;
        private static int CellAt(float value) => ShipGrid.CellAt(value);
        private readonly int[] offsets = new int[Side * Side + 1];
        private int[] slots = new int[MaximumShips];
        private Contact[] contacts = new Contact[MaximumShips];
        private int count;

        public readonly record struct Contact(Ship Ship, Vector2 Position, float Radius, float Vulnerability, bool Protector)
        {
            public static Contact Read(Campaign game, Ship ship, SectorId sector) =>
                new(ship, ship.Position, ShipRadius(ship),
                    (ship.Shield == 0 ? 1.28f : 1f) + (1f - TacticalRuntime.HullRatio(ship)) * 0.25f,
                    ship.Order.Ward is null && game.Protects(ship, sector));
        }

        public void Clear()
        {
            Array.Clear(contacts, 0, count);
            count = 0;
        }

        public void Build(Campaign game, List<Ship> active, SectorId sector)
        {
            if (active.Count > slots.Length)
            {
                Array.Resize(ref slots, active.Count);
                Array.Resize(ref contacts, active.Count);
            }
            if (count > active.Count) Array.Clear(contacts, active.Count, count - active.Count);
            count = active.Count;
            Array.Clear(offsets);
            for (var i = 0; i < count; i++)
            {
                var pos = active[i].Position;
                var cell = CellAt(pos.Y) * Side + CellAt(pos.X);
                slots[i] = cell;
                offsets[cell]++;
            }
            for (var i = 1; i < offsets.Length; i++) offsets[i] += offsets[i - 1];
            // Walk backwards so each end offset becomes the start of its cell.
            for (var i = count - 1; i >= 0; i--)
            {
                slots[i] = --offsets[slots[i]];
                Refresh(game, i, active[i], sector);
            }
        }

        public void Refresh(Campaign game, int index, Ship ship, SectorId sector) =>
            contacts[slots[index]] = Contact.Read(game, ship, sector);

        public ReadOnlySpan<Contact> Row(int y, int minX, int maxX) =>
            contacts.AsSpan(offsets[y * Side + minX]..offsets[y * Side + maxX + 1]);

        internal bool HasFriendlyInLineOfFire(Banner banner, long shooterId, Vector2 origin, Vector2 direction, float maxRange)
        {
            if (maxRange <= 1f) return false;
            var end = origin + direction * maxRange;
            const float maxRadius = 43f;
            var minX = CellAt(MathF.Min(origin.X, end.X) - maxRadius);
            var maxX = CellAt(MathF.Max(origin.X, end.X) + maxRadius);
            var minY = CellAt(MathF.Min(origin.Y, end.Y) - maxRadius);
            var maxY = CellAt(MathF.Max(origin.Y, end.Y) + maxRadius);

            for (var y = minY; y <= maxY; y++)
            foreach (ref readonly var contact in Row(y, minX, maxX))
            {
                var candidate = contact.Ship;
                if (!candidate.Alive || candidate.Docked || candidate.Banner != banner || candidate.Id.Value == shooterId) continue;
                var toCandidate = candidate.Position - origin;
                var along = Vector2.Dot(toCandidate, direction);
                if (along <= 0f || along >= maxRange) continue;
                var perpSq = toCandidate.LengthSquared() - along * along;
                var clearance = Campaign.ShipRadius(candidate) * 0.92f;
                if (perpSq < clearance * clearance) return true;
            }
            return false;
        }
    }

    private readonly TacticalRuntime tacticalRuntime = new();

    private bool Protects(Ship ship, SectorId sector) => ship.Withdrawal is null && ship.Order.IsCombat() &&
        (ship.Order.Ward is { } ward ? Find(ward) is { Alive: true, TransitSeconds: 0 } protectee && protectee.Sector == sector :
            ship.Order.Source == sector || ship.Order.Duty != Duty.Assault && ship.Order.Destination == sector);

    private bool IsProtector(Ship ship, bool contactProtector, SectorId sector) =>
        contactProtector || ship.Order.Ward is not null && Protects(ship, sector);

    private static float TacticalHeatLimit(Ship enemy, float enemyDist, TacticalRuntime.WeaponEnvelope weapon)
    {
        if (enemy.Shield == 0 && enemyDist < weapon.PreferredRange * 1.1f)
            return TacticalRuntime.KillShotHeatCeiling;
        if (enemyDist > weapon.PreferredRange * 1.25f)
            return TacticalRuntime.ConservativeHeatCeiling;
        return TacticalRuntime.StandardHeatCeiling;
    }

    // Abstract combat uses the same gun output the local Fire path applies:
    // overheating scales output, a burned-out module contributes nothing and
    // high heat stretches the firing cycle instead of leaving remote damage flat.
    internal static float Firepower(Ship ship)
    {
        var output = OverheatOutputMultiplier(ship, Slot.Gun);
        if (output <= 0f) return 0f;
        var heatLoad = MathF.Max(0f, (ship.Heat - TacticalRuntime.ThermalLagStart) /
            (100f - TacticalRuntime.ThermalLagStart));
        var cooldownScale = 1f / (1f + TacticalRuntime.MaxThermalCooldownPenalty * heatLoad);
        return (Catalog.Part(ship.Fit.Gun).Rating + Catalog.Ship(ship.Hull).GunScale) * output * cooldownScale;
    }
    internal const float MaximumShipRadius = 43;
    public static float ShipRadius(Ship ship) => ship.Hull switch
    {
        Hull.Capital => MaximumShipRadius, Hull.Frigate => 33, Hull.Hauler => 27, _ => 20
    };

    private void UpdateTactical(Sector sector, Ship flagship)
    {
        var dt = MathF.Max(0.001f, StepTime);
        active.Clear();
        var needsSensors = false;
        foreach (var ship in State.Ships)
        {
            if (ship.Fault != Subsystem.None) TickFault(ship);
            if (!ship.Alive || ship.Sector != sector.Id || ship.TransitSeconds != 0) continue;
            active.Add(ship);
            if (!needsSensors && ship.Id != flagship.Id && !ship.Docked) needsSensors = true;
        }

        // Docked crews still cool down and shots still advance when nobody is scanning.
        if (needsSensors) grid.Build(this, active, sector.Id);
        else grid.Clear();
        for (var index = 0; index < active.Count; index++)
        {
            var ship = active[index];
            if (ship.Id == flagship.Id) continue;
            if (ship.FireCooldown > 0) ship.FireCooldown--;
            if (ship.AuxiliaryCooldown > 0) ship.AuxiliaryCooldown--;
            if (ship.Docked)
            {
                Cool(ship, TacticalRuntime.DockedCoolingRate);
                ship.ActiveTicks++;
                continue;
            }

            var hullRatio = TacticalRuntime.HullRatio(ship);
            var mass = TacticalRuntime.EffectiveMass(ship);
            var maxSpeed = TacticalRuntime.MaxSpeed(ship, mass, hullRatio) * EffectiveSpeedMultiplier(ship) *
                SubsystemOutput(ship, Subsystem.Drive);
            // Blind sensors still see half as far: the hull keeps its own eyes and the sector's comms chatter.
            var sensorRange = TacticalRuntime.SensorRange(ship) * MathF.Max(.5f, SubsystemOutput(ship, Subsystem.Sensors));
            var gun = ship.Fit.Gun;
            var weapon = TacticalRuntime.GetWeaponEnvelope(gun, dt, ShipRadius(ship));

            var center = ship.Position;
            var rangeSq = sensorRange * sensorRange;
            var minX = ShipGrid.CellAt(center.X - sensorRange);
            var maxX = ShipGrid.CellAt(center.X + sensorRange);
            var minY = ShipGrid.CellAt(center.Y - sensorRange);
            var maxY = ShipGrid.CellAt(center.Y + sensorRange);
            var enemies = 0;
            foreach (var banner in Catalog.Banners)
                if (Between(ship.Banner, banner) == Relation.War) enemies |= 1 << (int)banner;

            Ship? enemy = null;
            var bestEnemyScore = float.NegativeInfinity;
            var friendlyCombatNearby = 0;
            var hostileCombatNearby = 0;
            Ship? nearestFriendlyProtector = null;
            var nearestProtectorSq = float.PositiveInfinity;
            Ship? escortWard = ship.Order.Ward is { } named && Find(named) is { Alive: true, TransitSeconds: 0 } ward &&
                ward.Sector == sector.Id && CanWard(ship, ward) ? ward : null;
            var bestWardScore = float.NegativeInfinity;
            var separation = Vector2.Zero;
            var myRadius = ShipRadius(ship);
            var nose = Unit(ship.Heading);

            var focus = ship.Banner == Banner.Freehold ? GetFocusTarget(sector.Id) : null;
            for (var y = minY; y <= maxY; y++)
            foreach (ref readonly var contact in grid.Row(y, minX, maxX))
            {
                var delta = contact.Position - center;
                var distSq = delta.LengthSquared();
                if (!(distSq <= rangeSq)) continue;
                var other = contact.Ship;
                if (other.Id == ship.Id || !other.Alive || other.Docked) continue;
                var combinedRadius = myRadius + contact.Radius;
                var avoidDist = combinedRadius * TacticalRuntime.SeparationFactor;
                if (distSq < avoidDist * avoidDist)
                {
                    var dist = MathF.Sqrt(MathF.Max(1f, distSq));
                    var pushDir = distSq > 1e-4f
                        ? -delta / dist
                        : Unit(TacticalRuntime.Hash01(ship.Id.Value, other.Id.Value, 17) * MathF.PI * 2f);
                    var urgency = 1f - dist / avoidDist;
                    var weight = other.Banner == ship.Banner ? 1.15f : 0.75f;
                    separation += pushDir * (urgency * urgency * maxSpeed * TacticalRuntime.SeparationGain * weight);
                }

                if (other.Banner == ship.Banner)
                {
                    if (IsProtector(other, contact.Protector, sector.Id))
                    {
                        friendlyCombatNearby++;
                        if (distSq < nearestProtectorSq)
                        {
                            nearestProtectorSq = distSq;
                            nearestFriendlyProtector = other;
                        }
                    }

                    if (ship.Order is { Duty: Duty.Escort, Ward: null })
                    {
                        var wardPriority = other.Id == flagship.Id ? 2.4f
                            : other.Order.Duty is Duty.Haul or Duty.Mine ? 1.8f
                            : other.Hull == Hull.Capital ? 1.2f
                            : 0f;
                        if (wardPriority > 0f)
                        {
                            var wardScore = wardPriority - MathF.Sqrt(distSq) / 900f;
                            if (wardScore > bestWardScore)
                            {
                                bestWardScore = wardScore;
                                escortWard = other;
                            }
                        }
                    }
                    continue;
                }

                if ((enemies & (1 << (int)other.Banner)) == 0) continue;
                if (IsProtector(other, contact.Protector, sector.Id)) hostileCombatNearby++;

                var score = TacticalRuntime.ScoreTarget(ship, gun, other, contact.Vulnerability, delta, distSq, nose, weapon, sector, ship.Order.Ward is null ? flagship : escortWard) *
                    DoctrineTargetPriority(ship, other) * (other.Id == focus ? 8f : 1f);
                if (score > bestEnemyScore)
                {
                    bestEnemyScore = score;
                    enemy = other;
                }
            }

            enemy = ApplyWingOrder(ship, enemy, weapon.MaxFireRange);

            if (sector.Port is not null && ship.Order.Duty != Duty.Haul)
            {
                var berthClear = BerthRadius * 1.25f + myRadius;
                var centerDistSq = ship.Position.LengthSquared();
                if (centerDistSq < berthClear * berthClear)
                {
                    var centerDist = MathF.Sqrt(MathF.Max(1f, centerDistSq));
                    var away = centerDistSq > 1e-4f ? ship.Position / centerDist : Vector2.UnitY;
                    separation += away * ((1f - centerDist / berthClear) * maxSpeed * 1.1f);
                }
            }

            var isNonCombatant = ship.Order.Duty is Duty.Haul or Duty.Mine;
            var retreating = ship.Shield == 0 && ship.ShieldDelay > 0 && hullRatio < TacticalRuntime.RetreatHullThreshold;
            var desiredVelocity = Vector2.Zero;
            var desiredHeading = ship.Heading;
            var fireAllowed = false;
            var pursuing = false;
            var fleeing = false;

            if (ship.Withdrawal is { } withdrawal)
            {
                if (withdrawal.Phase == WithdrawalPhase.Approach && Linked(ship.Sector, withdrawal.Hop))
                {
                    var toGate = Gate(ship.Sector, withdrawal.Hop) - ship.Position;
                    var distance = toGate.Length();
                    if (distance > 52)
                    {
                        desiredHeading = Angle(toGate);
                        desiredVelocity = Vector2.Normalize(toGate) * Math.Min(maxSpeed, distance * 1.15f);
                    }
                }
            }
            else if (enemy is not null)
            {
                var toEnemy = enemy.Position - ship.Position;
                var enemyDist = MathF.Max(1f, toEnemy.Length());
                var enemyDir = toEnemy / enemyDist;
                var interceptVec = TacticalRuntime.SolveIntercept(ship, enemy, weapon.MuzzleSpeed, weapon.MaxFlightTime, myRadius);
                var aimAngle = Angle(interceptVec);
                var aimError = MathF.Abs(Wrap(aimAngle - ship.Heading));

                if (isNonCombatant)
                {
                    var fleeDir = -enemyDir;
                    if (sector.Port is { } port && port.Owner == ship.Banner)
                        fleeDir += TacticalRuntime.NormalizeOrZero(-ship.Position) * 0.65f;
                    else if (nearestFriendlyProtector is not null)
                        fleeDir += TacticalRuntime.NormalizeOrZero(nearestFriendlyProtector.Position - ship.Position) * 0.7f;
                    fleeDir = TacticalRuntime.NormalizeOrZero(fleeDir);
                    desiredVelocity = fleeDir * maxSpeed;
                    var defensiveShot = enemyDist < MathF.Min(weapon.MaxFireRange, 340f) && hullRatio > 0.45f;
                    desiredHeading = defensiveShot ? aimAngle : Angle(fleeDir);
                    fireAllowed = defensiveShot;
                    fleeing = !defensiveShot;
                }
                else
                {
                    var preferredRange = weapon.PreferredRange;
                    if (retreating) preferredRange = MathF.Min(weapon.MaxFireRange * 0.96f, preferredRange * 1.48f);
                    else if (hostileCombatNearby > friendlyCombatNearby + 1) preferredRange *= 1.18f;

                    var orbitSign = ((ship.Id.Value & 1) == 0 ? 1f : -1f);
                    var tangent = new Vector2(-enemyDir.Y * orbitSign, enemyDir.X * orbitSign);
                    var rangeError = enemyDist - preferredRange;
                    var radialBlend = rangeError / (MathF.Abs(rangeError) + weapon.RangeBand);
                    var maneuverDir = enemyDir * radialBlend + tangent * (1f - 0.55f * MathF.Abs(radialBlend));

                    if (retreating && sector.Port is { } friendlyPort && friendlyPort.Owner == ship.Banner)
                        maneuverDir += TacticalRuntime.NormalizeOrZero(-ship.Position) * 0.45f;

                    maneuverDir = TacticalRuntime.NormalizeOrZero(maneuverDir);
                    desiredVelocity = maneuverDir * maxSpeed;
                    var closingFromAfar = enemyDist > weapon.MaxFireRange * 1.28f;
                    desiredHeading = closingFromAfar ? Angle(maneuverDir) : aimAngle;
                    fireAllowed = true;
                    pursuing = !retreating && enemyDist > weapon.MaxFireRange * AiBoostPursuitReach;
                }

                if (fireAllowed && MountReady(ship) && enemyDist <= weapon.MaxFireRange)
                {
                    var heatLimit = TacticalHeatLimit(enemy, enemyDist, weapon);
                    var angularTargetSize = MathF.Atan2(ShipRadius(enemy) * 1.1f, enemyDist);
                    var heatTightening = ship.Heat > 55f ? Math.Clamp(1f - (ship.Heat - 55f) * 0.012f, 0.58f, 1f) : 1f;
                    var fireTolerance = MathF.Max(0.045f, (weapon.AimTolerance + angularTargetSize * 0.55f) * heatTightening);

                    // A gimballed mount covers the residual aim error inside its cone, so the hull may open fire as
                    // soon as the lead point enters it rather than waiting for the nose to settle.
                    fireTolerance = MathF.Max(fireTolerance, Catalog.Gimbal(ship.Fit.Gun) * heatTightening);
                    if (ship.Heat < heatLimit && aimError < fireTolerance)
                    {
                        var muzzleDir = Unit(ship.Heading);
                        var spawn = ship.Position + muzzleDir * myRadius;
                        if (!grid.HasFriendlyInLineOfFire(ship.Banner, ship.Id.Value, spawn, muzzleDir, MathF.Min(enemyDist, 260f)))
                        {
                            Fire(ship, enemy);
                        }
                        else
                        {
                            var sideStep = new Vector2(-muzzleDir.Y, muzzleDir.X) * ((ship.Id.Value & 1) == 0 ? 1f : -1f);
                            separation += sideStep * (maxSpeed * 0.65f);
                        }
                    }
                }
            }
            else
            {
                var goal = WingOrderGoal(ship, flagship) ?? TacticalRuntime.OutOfCombatGoal(this, sector, ship, escortWard);
                var toGoal = goal - ship.Position;
                var goalDistSq = toGoal.LengthSquared();
                if (goalDistSq > 16f)
                {
                    var goalDist = MathF.Sqrt(goalDistSq);
                    var arrivalScale = Math.Clamp(goalDist / 90f, 0.28f, 1f);
                    desiredVelocity = (toGoal / goalDist) * (maxSpeed * arrivalScale);
                    desiredHeading = Angle(toGoal);
                }
                else if (ship.Order.Duty == Duty.Assault && sector.Port is { } hostilePort && Hostile(ship.Banner, hostilePort.Owner))
                {
                    desiredHeading = Angle(-ship.Position);
                }
            }

            if (enemy is not null && ship.Withdrawal is null) desiredVelocity = WingHoldVelocity(ship, flagship, desiredVelocity, maxSpeed);

            var rimThreshold = Radius - TacticalRuntime.RimMargin;
            var posLenSq = ship.Position.LengthSquared();
            if (posLenSq > rimThreshold * rimThreshold)
            {
                var posLen = MathF.Sqrt(posLenSq);
                var inward = -ship.Position / posLen;
                var rimPressure = Math.Clamp((posLen - rimThreshold) / TacticalRuntime.RimMargin, 0f, 1.5f);
                desiredVelocity += inward * (maxSpeed * 0.85f * rimPressure);
            }

            var boosting = AiBoost(ship, desiredVelocity, pursuing, fleeing);
            if (boosting)
            {
                maxSpeed *= BoostSpeedScale;
                desiredVelocity *= BoostSpeedScale;
            }
            desiredVelocity += separation;
            var desiredSpeedSq = desiredVelocity.LengthSquared();
            if (desiredSpeedSq > maxSpeed * maxSpeed)
                desiredVelocity *= maxSpeed / MathF.Sqrt(desiredSpeedSq);

            var turnRate = TacticalRuntime.TurnRate(ship, mass, hullRatio);
            var maxTurn = MathF.Min(MathF.PI, turnRate * dt);
            var headingDiff = Wrap(desiredHeading - ship.Heading);
            ship.Heading = Wrap(ship.Heading + Math.Clamp(headingDiff, -maxTurn, maxTurn));

            // The boosted speed cap already raises acceleration by BoostSpeedScale; the rest makes up the player's
            // 3x burst authority.
            var throttleRatio = TacticalRuntime.IntegrateFlight(ship, desiredVelocity, maxSpeed, dt,
                boosting ? BoostAuthorityScale / BoostSpeedScale : 1f);
            if (boosting) ship.DriveOutput = ship.DriveOutput with { Thrust = 1f, Boosting = true };
            var coolRate = TacticalRuntime.RadiatorCoolingRate(ship.Heat, throttleRatio);
            Cool(ship, coolRate);

            ship.Position += ship.Velocity * StepTime;
            ship.ActiveTicks++;
            Constrain(ship);
            CollideRock(ship, sector);
            grid.Refresh(this, index, ship, sector.Id);
        }

        boltGrid.Clear();
        foreach (var ship in active) boltGrid.Add(ship);
        AdvanceShots(sector);
        ResolveHullContacts();
    }

    private const int ShotLimit = 1024;
    private readonly record struct BoltProfile(int Cooldown, float Speed, int Lifetime);

    private static BoltProfile Bolts(Module gun) => gun switch
    {
        Module.ArcLance => new(34, 860, 82),
        Module.Scattergun => new(28, 670, 25),
        Module.PrismDriver => new(32, 600, 60),
        Module.StasisOrb => new(26, 470, 66),
        Module.ShieldLeech => new(29, 740, 35),
        _ => new(16, 670, 54)
    };

    private static bool MountReady(Ship ship) => ship.FireCooldown == 0 ||
        ship.Fit.Frame.AuxiliaryGun.HasValue && ship.AuxiliaryCooldown == 0;

    private void Fire(Ship ship, Ship? target = null, float? bearing = null)
    {
        // Gun overheat is a direct 1.45x output multiplier on projectile damage; a burned-out
        // gun yields 0 and suppresses the shot. Beam/drive/shield slots apply their own multipliers.
        var output = OverheatOutputMultiplier(ship, Slot.Gun);
        var mount = SubsystemOutput(ship, Subsystem.Gun);
        if (output <= 0f || mount <= 0f) return;
        var heatLoad = MathF.Max(0f, (ship.Heat - TacticalRuntime.ThermalLagStart) / (100f - TacticalRuntime.ThermalLagStart));
        var delay = 1f + TacticalRuntime.MaxThermalCooldownPenalty * heatLoad;
        if (ship.FireCooldown == 0) FireMain(ship, target, output, delay / mount, heatLoad, bearing);
        if (ship.AuxiliaryCooldown == 0 && ship.Fit.Frame.AuxiliaryGun is { } auxiliary && State.Shots.Count < ShotLimit)
        {
            ship.AuxiliaryCooldown = (int)MathF.Round(Bolts(auxiliary).Cooldown * delay / mount);
            FireAuxiliary(ship, auxiliary, ShipRadius(ship), output, target, bearing);
        }

    }

    private void FireMain(Ship ship, Ship? target, float output, float delay, float heatLoad, float? bearing)
    {
        var gun = Catalog.Part(ship.Fit.Gun);
        var hullSpec = Catalog.Ship(ship.Hull);
        var profile = Bolts(ship.Fit.Gun);
        ship.FireCooldown = (int)MathF.Round(profile.Cooldown * delay);
        ship.Heat = Math.Min(100f, ship.Heat + gun.Heat * 0.39f);

        var rounds = ship.Fit.Gun == Module.Scattergun ? 3 : 1;
        var baseDamage = Math.Max(1, (int)MathF.Round((gun.Rating + hullSpec.GunScale / rounds) * output * CompanyGunMultiplier(ship)));
        var radius = ShipRadius(ship);
        var fired = 0;
        var gimbal = GimbalOffset(ship, target, ship.Fit.Gun, bearing);

        for (var i = 0; i < rounds && State.Shots.Count < ShotLimit; i++)
        {
            var baseSpread = rounds == 3 ? (i - 1) * 0.095f : 0f;
            var bloomScale = ship.Fit.Gun == Module.ArcLance ? 0.012f : 0.026f;
            var bloom = heatLoad > 0f
                ? (TacticalRuntime.Hash01(ship.Id.Value, State.Tick, i + 1) * 2f - 1f) * bloomScale * heatLoad
                : 0f;
            var pelletSpeedScale = rounds == 3 ? (i == 1 ? 1.03f : 0.98f) : 1f;
            var jam = ship.EwarJamRemaining > 0f
                ? (TacticalRuntime.Hash01(ship.Id.Value, State.Tick, i + 71) * 2f - 1f) * 0.22f
                : 0f;
            var heading = Unit(ship.Heading + gimbal + baseSpread + bloom + jam);
            var spawn = ship.Position + heading * radius;
            State.Shots.Add(new()
            {
                Owner = ship.Id,
                Emitter = ship.Fit.Gun,
                Banner = ship.Banner,
                Position = spawn,
                Velocity = heading * (profile.Speed * pelletSpeedScale) + ship.Velocity * 0.4f,
                Damage = baseDamage,
                TicksLeft = profile.Lifetime
            });
            Emit(NoticeKind.Shot, spawn, spawn + heading * 29, ship.Banner, source: ship.Id, emitter: ship.Fit.Gun);
            fired++;
        }

        if (fired > 0)
        {
            var mass = TacticalRuntime.EffectiveMass(ship);
            var impulse = ship.Fit.Gun switch
            {
                Module.ArcLance => 1850f,
                Module.Scattergun => 780f * fired,
                _ => 920f
            };
            ship.Velocity -= Unit(ship.Heading) * MathF.Min(TacticalRuntime.MaxRecoilDeltaV, impulse / mass);
        }
    }

    private void FireAuxiliary(Ship ship, Module auxiliary, float radius, float output, Ship? target, float? bearing)
    {
        var weapon = Catalog.Part(auxiliary);
        var profile = Bolts(auxiliary);
        var rounds = auxiliary == Module.Scattergun ? 3 : 1;
        var damage = Math.Max(1, (int)MathF.Round(weapon.Rating * ShipFrame.AuxiliaryOutput * output * CompanyGunMultiplier(ship)));
        var side = ship.Fit.Frame.Layout.ServiceCell < HullLayout.Width ? -1f : 1f;
        var offset = Unit(ship.Heading + MathF.PI / 2) * (0.65f * side * radius);
        if (State.Shots.Count >= ShotLimit) return;
        var gimbal = GimbalOffset(ship, target, auxiliary, bearing);
        for (var round = 0; round < rounds && State.Shots.Count < ShotLimit; round++)
        {
            var spread = rounds == 3 ? (round - 1) * 0.095f : 0f;
            var jam = ship.EwarJamRemaining > 0f
                ? (TacticalRuntime.Hash01(ship.Id.Value, State.Tick, round + 81) * 2f - 1f) * 0.22f
                : 0f;
            var aim = Unit(ship.Heading + gimbal + spread + jam);
            var spawn = ship.Position + aim * radius + offset;
            State.Shots.Add(new()
            {
                Owner = ship.Id, Emitter = auxiliary, Banner = ship.Banner, Position = spawn,
                Velocity = aim * profile.Speed + ship.Velocity * 0.4f, Damage = damage, TicksLeft = profile.Lifetime
            });
            Emit(NoticeKind.Shot, spawn, spawn + aim * 29, ship.Banner, source: ship.Id, emitter: auxiliary, auxiliary: true);
        }
        ship.Heat = Math.Min(100f, ship.Heat + weapon.Heat * 0.39f);
    }

    // The parent retains the centre path. Both side paths start on the
    // following tick, with the same remaining lifetime and no extra damage.
    private void SplitPrism(Projectile shot)
    {
        if (shot.TicksLeft != Bolts(Module.PrismDriver).Lifetime - 12 ||
            State.Shots.Count > ShotLimit - 2 || shot.Damage < 3) return;
        var share = shot.Damage / 3;
        shot.Damage -= 2 * share;
        for (int side = -1; side <= 1; side += 2)
        {
            State.Shots.Add(new()
            {
                Owner = shot.Owner, Banner = shot.Banner, Emitter = shot.Emitter,
                Position = shot.Position, Damage = share, TicksLeft = shot.TicksLeft,
                Velocity = Unit(Angle(shot.Velocity) + side * .18f) * shot.Velocity.Length()
            });
        }
    }

    private static void Siphon(Ship? owner, Ship target, float shieldBefore)
    {
        if (owner is not { Alive: true, Docked: false } || owner.Sector != target.Sector ||
            owner.TransitSeconds > 0 || owner.Banner == target.Banner) return;
        var lost = Math.Max(0, shieldBefore - target.Shield);
        owner.Shield = Math.Min(owner.MaximumShield, owner.Shield + lost * .5f);
    }

    private void AdvanceShots(Sector sector)
    {
        ArmPointDefence();
        for (var i = State.Shots.Count - 1; i >= 0; i--)
        {
            var shot = State.Shots[i];
            if (pointDefence.Count > 0 && InterceptShot(shot, i))
            {
                State.Shots.RemoveAt(i);
                continue;
            }
            var next = shot.Position + shot.Velocity * StepTime;
            var found = boltGrid.TrySweepHit(
                    this,
                    shot.Banner,
                    shot.Owner.Value,
                    shot.Position,
                    next,
                    TacticalRuntime.MaxShipRadius,
                    out var hit,
                    out var impactPoint,
                    out var coreFactor);
            var path = next - shot.Position;
            if (path.LengthSquared() > 1e-8f)
            {
                var axis = Vector2.Normalize(path);
                var range = Vector2.Distance(shot.Position, impactPoint);
                var rock = CastRocks(sector, shot.Position, axis, range);
                if (StrikeCargo(sector, shot, axis, rock?.Distance ?? range))
                {
                    State.Shots.RemoveAt(i);
                    continue;
                }
                if (rock is { } contact)
                {
                    if (shot.Emitter == Module.StasisOrb)
                    {
                        var body = contact.Rock.Body ??= contact.Rock.Shape;
                        body.Velocity *= StasisRetention;
                        body.Spin *= StasisRetention;
                        Emit(NoticeKind.Hit, contact.Point, contact.Rock.Position, shot.Banner, contact.Rock.Material);
                        State.Shots.RemoveAt(i);
                        continue;
                    }
                    var width = shot.Emitter switch { Module.ArcLance => .095f, Module.Scattergun => 2.4f, _ => .8f };
                    ImpactRock(sector, contact, shot.Damage * .78f, width, shot.Banner);
                    State.Shots.RemoveAt(i);
                    continue;
                }
            }
            if (found && hit is not null)
            {
                State.Shots.RemoveAt(i);
                var energyFactor = shot.TicksLeft >= TacticalRuntime.FalloffTicks
                    ? 1f
                    : 0.74f + 0.26f * (shot.TicksLeft / (float)TacticalRuntime.FalloffTicks);
                var shotSpeed = MathF.Max(1f, shot.Velocity.Length());
                var shotDir = shot.Velocity / shotSpeed;
                var relVel = shot.Velocity - hit.Velocity;
                var kineticFactor = Math.Clamp(Vector2.Dot(relVel, shotDir) / shotSpeed, 0.88f, 1.15f);
                var effectiveDamage = Math.Max(1, (int)MathF.Round(shot.Damage * coreFactor * energyFactor * kineticFactor));

                var shieldFactor = hit.Shield >= effectiveDamage ? 0.48f : 1f;
                var knockback = MathF.Min(
                    TacticalRuntime.MaxImpactKnockback,
                    effectiveDamage * 110f * shieldFactor / TacticalRuntime.EffectiveMass(hit));
                if (shot.Emitter == Module.StasisOrb) hit.Velocity *= StasisRetention;
                else hit.Velocity += TacticalRuntime.NormalizeOrZero(relVel) * knockback;

                var shieldBefore = hit.Shield;
                var hullBefore = hit.HitPoints;
                Damage(hit, effectiveDamage, impactPoint, shot.Banner, IsPortFire(shot) ? null : shot.Owner,
                    type: WeaponDamageType(shot.Emitter));
                StrikeSubsystem(hit, hullBefore - hit.HitPoints);
                if (shot.Emitter == Module.ShieldLeech) Siphon(Find(shot.Owner), hit, shieldBefore);
                sector.LastBattle = State.Tick;
                if (State.Shots.Count == 0) return;
                continue;
            }

            shot.Position = next;
            if (--shot.TicksLeft <= 0 || next.LengthSquared() > (Radius + 100) * (Radius + 100))
                State.Shots.RemoveAt(i);
            else if (shot.Emitter == Module.PrismDriver) SplitPrism(shot);
        }
    }

    private void Damage(Ship ship, int amount, Vector2 impact, Banner attacker, ShipId? source = null,
        ImpactOutcome contact = ImpactOutcome.None, bool allowEscort = true, DamageType type = DamageType.Kinetic)
    {
        if (!ship.Alive || amount <= 0) return;
        if (allowEscort && IsWard(ship) && Hostile(ship.Banner, attacker)) amount -= ShareWardHit(ship, amount, attacker, source);
        var shieldMultiplier = DamageMultiplier(type, true);
        var hullMultiplier = DamageMultiplier(type, false);
        var previousShield = ship.Shield;
        var shieldDamage = Math.Max(1, (int)MathF.Round(amount * shieldMultiplier));
        var shield = Math.Min(previousShield, shieldDamage);
        ship.Shield = previousShield - shield;
        // Shield points are post-multiplier: carry only the raw remainder past a broken shield.
        var spillover = previousShield >= shieldDamage ? 0f : amount - previousShield / shieldMultiplier;

        int delay;
        if (previousShield > 0 && ship.Shield == 0)
        {
            delay = TacticalRuntime.ShieldCollapseDelay;
            if (ship.Assault is { Interrupted: false } committed)
                ship.Assault = committed with { DueAt = State.Tick + 2 * TicksPerSecond, Interrupted = true };
        }
        else if (previousShield > 0)
        {
            var fractionLost = Math.Clamp((float)shield / Math.Max(1, ship.MaximumShield), 0f, 1f);
            delay = TacticalRuntime.ShieldHoldBaseDelay + (int)MathF.Round(TacticalRuntime.ShieldHoldScaleDelay * fractionLost);
        }
        else
        {
            delay = TacticalRuntime.HullHitShieldDelay;
        }
        ship.ShieldDelay = Math.Max(ship.ShieldDelay, delay);

        var hullDamage = 0;
        if (spillover > 0)
        {
            var baseArmor = ship.Hull switch
            {
                Hull.Capital => 0.24f,
                Hull.Frigate => 0.15f,
                Hull.Hauler => 0.10f,
                _ => 0.04f
            };
            var integrity = TacticalRuntime.HullRatio(ship);
            var effectiveArmor = baseArmor * (0.35f + 0.65f * integrity);
            hullDamage = Math.Max(1, (int)MathF.Round(spillover * hullMultiplier * (1f - effectiveArmor) * CompanyHullDamageFactor(ship)));
            ship.HitPoints = Math.Max(0, ship.HitPoints - hullDamage);
            if (ship.Withdrawal is { Phase: WithdrawalPhase.Spooling, Extended: false } escaping)
                ship.Withdrawal = escaping with { ReadyAt = escaping.ReadyAt + TicksPerSecond, Extended = true };
        }

        ship.Heat = Math.Min(100f, ship.Heat + shield * 0.07f + hullDamage * 0.22f);

        if (ship.Sector == Flagship.Sector)
        {
            if (contact == ImpactOutcome.None)
                contact = previousShield > 0 && ship.Shield == 0 ? ImpactOutcome.ShieldBreak :
                    hullDamage > 0 ? ImpactOutcome.Hull : ImpactOutcome.Shield;
            Emit(NoticeKind.Hit, impact, ship.Position, shield >= amount ? ship.Banner : attacker, source: source,
                impact: contact, subject: ship.Id);
        }
        if (ship.Alive)
        {
            if (hullDamage > 0 && Hostile(ship.Banner, attacker)) DivertDamagedConvoy(ship);
            return;
        }

        if (ship.Id == State.Flagship && TowFlagshipToYard(ship)) return;
        var sector = At(ship.Sector);
        if (ship.Id == State.Flagship && TowedCargo is { } tow) tow.Towed = false;
        RecordOfficerShipLost(ship);
        ReleaseCaptain(ship.Id);
        RecordRouteLoss(ship);
        if (ship.Freight is { } freight) ReleaseFreight(ship, freight, FreightOutcome.VesselLost);
        ClosePosting(ship, PostingOutcome.Lost);
        TrackProofDischarge(ship, ship.Sector, Material.Cells, ship.Cargo.Cells, intoDepot: false);
        // The subject lets the client throw hull fragments with the lost ship's own drift.
        if (ship.Sector == Flagship.Sector) Emit(NoticeKind.Break, ship.Position, default, ship.Banner, Material.Alloy, subject: ship.Id);
        var cargoDrift = ship.Velocity * 0.35f;
        foreach (var material in Catalog.Materials)
        {
            var total = ship.Cargo[material] + ship.Packed[material];
            if (total <= 0) continue;
            var units = total / 2;
            if (units > 0)
            {
                AddDebris(sector, ship.Position + Unit(Range(6284) / 1000f) * 22,
                    cargoDrift + Unit(Range(6284) / 1000f) * 65, material, units);
                RecordEconomy(EconomyEntryKind.Destruction, sector.Id, ship.Banner, EconomyAccount.Vessel,
                    EconomyAccount.Debris, material: material, units: units, ship: ship.Id);
            }
            if (total - units > 0)
                RecordEconomy(EconomyEntryKind.Destruction, sector.Id, ship.Banner, EconomyAccount.Vessel,
                    EconomyAccount.Consumed, material: material, units: total - units, ship: ship.Id);
        }
        DropHullSalvage(ship, sector);
        var cargoAboard = ship.Payload;
        ship.Packed = default;
        ship.Cargo = default;
        ship.Shipment = null;
        if (attacker == Banner.Freehold && ship.Banner != attacker)
        {
            State.Progress.Defeated++;
            AdjustStanding(ship.Banner, StandingPerHullDestroyed, "Hull destroyed in combat");
        }
        Of(ship.Banner).Losses++;
        RecordCareerHullLoss(ship);
        if (ship.Banner == Banner.Freehold)
            Report($"{ship.Name} lost at {Catalog.Sector(sector.Id).Name}.", NoticeKind.Alert);
        if (ship.Id == State.Flagship) RecoverFlagship(ship, cargoAboard);
    }

    private ActionResult CompleteRecovery(long at)
    {
        if (State.Progress.LastRecovery is not { Acknowledged: false } recovery || recovery.At != at)
            return ActionResult.Reject("There is no matching rescue to acknowledge.");
        State.Progress.LastRecovery = recovery with { Acknowledged = true };
        return ActionResult.Accept("Rescue acknowledged. Loaner ready.");
    }

    private void RecoverFlagship(Ship ship, int cargoAboard)
    {
        var refuge = Catalog.Home;
        if (!Accessible(Banner.Freehold, refuge))
        {
            SectorId? friendly = null;
            SectorId? neutral = null;
            var bestFriendly = float.NegativeInfinity;
            var bestNeutral = float.NegativeInfinity;
            foreach (var sector in State.Sectors)
            {
                if (sector.Port is not { } port || !port.Has(Facility.Exchange)) continue;
                var integrityRatio = port.MaximumIntegrity > 0 ? (float)port.Integrity / port.MaximumIntegrity : 0f;
                var score = integrityRatio * 100f - sector.HostileSeconds * 4f + (port.Has(Facility.Battery) ? 15f : 0f);
                if (port.Owner == Banner.Freehold)
                {
                    if (score > bestFriendly)
                    {
                        bestFriendly = score;
                        friendly = sector.Id;
                    }
                }
                else if (Accessible(Banner.Freehold, sector.Id) && score > bestNeutral)
                {
                    bestNeutral = score;
                    neutral = sector.Id;
                }
            }
            refuge = friendly ?? neutral ?? refuge;
        }
        State.Progress.LastRecovery = new(State.Tick, ship.Name, ship.Sector, refuge, cargoAboard);
        ship.Sector = refuge;
        ship.Next = refuge;
        ship.TransitSeconds = 0;
        ship.Hull = Hull.Rig;
        ship.ConstructionBill = default(Load);
        ship.Fit = Catalog.Standard;
        State.RefitUndo?.RemoveAll(entry => entry.Ship == ship.Id);
        ship.ModuleWear = null;
        ship.OverheatMask = 0;
        ClearFault(ship);
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
        State.Wing = default;
        ship.TravelTicks = 0;
        ship.ToolsStowed = false;
        ship.ToolsChangeTick = 0;
        ship.ShieldDelay = 0;
        ship.FireCooldown = ship.AuxiliaryCooldown = 0;
        ship.Heading = 0f;
        ship.Position = new(0, 95);
        ship.Velocity = default;
        ship.Crew = 1;
        ship.Heat = 0;
        ship.Docked = Accessible(Banner.Freehold, refuge);
        ship.Fuel = 23;
        ship.Name = "Rescue Wren";
        ship.Order = new(Duty.Standby, refuge, refuge);
        State.Shots.Clear();
        Report($"Distress tug recovered you at {Catalog.Sector(refuge).Name}. A loaner rig is ready.", NoticeKind.Alert);
    }

    private void ResolveConflict(Sector sector, List<Ship> ships, long clock)
    {
        var local = Flagship.Sector == sector.Id;
        var warHere = false;
        var bannerPowers = tacticalRuntime.BannerPowers;
        var pendingStrikes = tacticalRuntime.PendingStrikes;
        var struckShips = tacticalRuntime.StruckShips;
        var focus = GetFocusTarget(sector.Id);
        bannerPowers.Clear();
        pendingStrikes.Clear();
        struckShips.Clear();

        for (var i = 0; i < ships.Count; i++)
        {
            var s = ships[i];
            if (!s.Alive || s.Docked || !Protects(s, sector.Id)) continue;
            var weight = Firepower(s) * (0.55f + 0.45f * TacticalRuntime.HullRatio(s));
            tacticalRuntime.AddBannerPower(s.Banner, weight);
        }

        for (var i = 0; i < ships.Count; i++)
        {
            var a = ships[i];
            if (!a.Alive || a.Docked || !Protects(a, sector.Id)) continue;
            Ship? victim = null;
            var bestScore = float.NegativeInfinity;
            for (var j = 0; j < ships.Count; j++)
            {
                var b = ships[j];
                if (!b.Alive || b.Docked || !Hostile(a.Banner, b.Banner)) continue;
                var bIsProtector = Protects(b, sector.Id);
                var bScreen = tacticalRuntime.GetBannerScreen(b.Banner);
                var screenFactor = !bIsProtector && bScreen > 0f ? 0.22f : 1f;
                var matchup = TacticalRuntime.WeaponHullMatchup(a.Fit.Gun, b.Hull);
                var vulnBonus = b.Shield == 0 ? 1.25f : 1f;
                vulnBonus += (1f - TacticalRuntime.HullRatio(b)) * 0.22f;
                var commitNoise = 0.86f + 0.28f * TacticalRuntime.Hash01(a.Id.Value, b.Id.Value, clock / 4);
                var counterAssault = a.Order.Duty == Duty.Patrol && b.Assault is { Interrupted: false } ? 1.5f : 1f;
                var focusPriority = a.Banner == Banner.Freehold && b.Id == focus ? 8f : 1f;
                var score = screenFactor * matchup * vulnBonus * commitNoise * counterAssault *
                    DoctrineTargetPriority(a, b) * focusPriority;
                if (score > bestScore)
                {
                    bestScore = score;
                    victim = b;
                }
            }

            if (victim is null) continue;
            warHere = true;
            if (local) continue;

            var cadence = a.Fit.Gun == Module.ArcLance ? 3 : 2;
            if ((clock + a.Id.Value) % cadence != 0) continue;

            var attackerRatio = TacticalRuntime.HullRatio(a);
            var weaponScale = a.Fit.Gun switch
            {
                Module.ArcLance => 1.38f,
                Module.Scattergun => 1.08f,
                _ => 1f
            };
            var matchupScale = TacticalRuntime.WeaponHullMatchup(a.Fit.Gun, victim.Hull);
            var victimProtected = !Protects(victim, sector.Id) && tacticalRuntime.GetBannerScreen(victim.Banner) > 0f;
            var screenDamping = victimProtected ? 0.62f : 1f;
            var friendlyCount = Math.Max(1, tacticalRuntime.GetBannerProtectors(a.Banner));
            var crowding = friendlyCount <= 3 ? 1f : MathF.Pow(3f / friendlyCount, 0.18f);

            var rawDamage = (Firepower(a) * 0.26f) * weaponScale * matchupScale * (0.65f + 0.35f * attackerRatio) * screenDamping * crowding;
            var damage = Math.Max(2, (int)MathF.Round(rawDamage * EffectiveAccuracyMultiplier(a) * CompanyGunMultiplier(a)));
            pendingStrikes.Add(new(victim, damage, a, a.Fit.Gun));
            if (a.Fit.Frame.AuxiliaryGun is { } auxiliary)
            {
                var weapon = Catalog.Part(auxiliary);
                var auxiliaryDamage = weapon.Rating * ShipFrame.AuxiliaryOutput * 0.26f *
                    TacticalRuntime.WeaponHullMatchup(auxiliary, victim.Hull) * screenDamping * crowding *
                    (auxiliary == Module.Scattergun ? 3 : 1) * (0.65f + 0.35f * attackerRatio) *
                    EffectiveAccuracyMultiplier(a) * CompanyGunMultiplier(a);
                pendingStrikes.Add(new(victim, Math.Max(1, (int)MathF.Round(auxiliaryDamage)), a, auxiliary));
            }

            if (!Protects(victim, sector.Id) && (clock + victim.Id.Value) % 3 == 0)
            {
                var defensive = Math.Max(1, (int)MathF.Round(Firepower(victim) * 0.11f * (0.65f + 0.35f * TacticalRuntime.HullRatio(victim))));
                pendingStrikes.Add(new(a, defensive, victim, victim.Fit.Gun));
            }
        }

        for (var i = 0; i < pendingStrikes.Count; i++)
        {
            var strike = pendingStrikes[i];
            if (!strike.Target.Alive) continue;
            struckShips.Add(strike.Target.Id.Value);
            var shieldBefore = strike.Target.Shield;
            Damage(strike.Target, strike.Damage, strike.Target.Position, strike.Attacker.Banner,
                type: WeaponDamageType(strike.Emitter));
            if (strike.Emitter == Module.ShieldLeech)
                Siphon(strike.Attacker, strike.Target, shieldBefore);
        }

        if (sector.Port is { } port)
            warHere = ResolveStationSiege(sector, port, ships, local, clock) || warHere;

        sector.HostileSeconds = warHere ? Math.Min(30, sector.HostileSeconds + 3) : Math.Max(0, sector.HostileSeconds - 1);
        if (warHere) sector.LastBattle = State.Tick;
        ReportTradeBreach(sector, ships, warHere);

        if (!local)
        {
            var ticksPerSecond = Math.Max(1, (int)MathF.Round(1f / MathF.Max(0.005f, StepTime)));
            for (var i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (!ship.Alive) continue;
                ship.Heat = MathF.Max(0f, ship.Heat - 16f);
                if (struckShips.Contains(ship.Id.Value)) continue;
                ship.ShieldDelay = Math.Max(0, ship.ShieldDelay - ticksPerSecond);
                if (!warHere && ship.ShieldDelay == 0)
                {
                    var recharge = Math.Max(4, (int)MathF.Round(ship.MaximumShield * 0.08f));
                    ship.Shield = Math.Min(ship.MaximumShield, ship.Shield + recharge);
                }
            }
        }

        if (sector.Port is not { } victoryPort || victoryPort.Owner != Banner.Freehold || !warHere) return;
        if (clock % 12 == 0 && sector.Controller == Banner.Freehold && victoryPort.Integrity > 80)
            State.Progress.RaidsWon++;
    }

    private void Capture(Sector sector, Port port, Banner winner, bool commercial = false)
    {
        sector.Controller = null;
        sector.ControlSeconds = 0;
        port.SupplySeconds = 0;
        CaptureYardProject(sector, port);
        port.FrameOrigin ??= port.Owner;
        port.Owner = winner;
        State.Strategic?.ClaimWarrants.Remove(sector.Id.Value);
        if (!commercial)
        {
            var baseIntegrity = Math.Max(34, port.MaximumIntegrity / 3);
            port.Integrity = port.MaximumIntegrity > 0 ? Math.Min(port.MaximumIntegrity, baseIntegrity) : baseIntegrity;
        }
        foreach (var ship in State.Ships)
        {
            if (ship.Shipment is { } shipment && shipment.Destination == sector.Id && shipment.Receiver != winner)
                ship.Shipment = null;
            if (ship.Freight is { } job && !FreightOpen(ship, job)) ReleaseFreight(ship, job, FreightOutcome.AccessLost);
        }
        if (winner == Banner.Freehold)
        {
            if (!commercial) State.Progress.Captures++;
            var eventText = commercial ? "Freehold acquired the port" : "Freehold colors raised";
            Report($"{eventText} at {Catalog.Sector(sector.Id).Name}. Supply the relay to make it yours.", NoticeKind.Claim);
        }
        else if (Flagship.Sector == sector.Id && Flagship.Docked && !Accessible(Banner.Freehold, sector.Id))
        {
            Flagship.Docked = false;
            Flagship.Position = Vector2.UnitY * (BerthRadius + 25);
            Flagship.Velocity = Vector2.UnitY * 45f;
            Report($"Hostile forces seized {Catalog.Sector(sector.Id).Name}; your moorings were cast off.", NoticeKind.Alert);
        }
    }

    private sealed class TacticalRuntime
    {
        public const float MaxShipRadius = 43f;
        public const float SeparationFactor = 2.15f;
        public const float SeparationGain = 1.25f;
        public const float RimMargin = 220f;
        public const float RetreatHullThreshold = 0.52f;
        public const float StandardHeatCeiling = 84f;
        public const float ConservativeHeatCeiling = 72f;
        public const float KillShotHeatCeiling = 92f;
        public const float ThermalLagStart = 70f;
        public const float MaxThermalCooldownPenalty = 0.35f;
        public const float MaxRecoilDeltaV = 26f;
        public const float MaxImpactKnockback = 38f;
        public const int FalloffTicks = 10;
        public const int ShieldHoldBaseDelay = 105;
        public const int ShieldHoldScaleDelay = 95;
        public const int HullHitShieldDelay = 215;
        public const int ShieldCollapseDelay = 240;
        public const int DockedCoolingRate = 22;
        public const float PortScreenHalfWeight = 42f;
        public const float PortSiegeRange = 870f;

        public readonly List<Ship> Nearby = new(32);
        public readonly List<BannerPower> BannerPowers = new(8);
        public readonly List<PendingStrike> PendingStrikes = new(32);
        public readonly HashSet<long> StruckShips = new();

        public struct BannerPower
        {
            public Banner Banner;
            public float ScreenPower;
            public int Protectors;
        }

        public readonly struct PendingStrike
        {
            public readonly Ship Target;
            public readonly int Damage;
            public readonly Ship Attacker;
            public readonly Module Emitter;

            public PendingStrike(Ship target, int damage, Ship attacker, Module emitter)
            {
                Target = target;
                Damage = damage;
                Attacker = attacker;
                Emitter = emitter;
            }
        }

        public readonly struct WeaponEnvelope
        {
            public readonly float MuzzleSpeed;
            public readonly float MaxFlightTime;
            public readonly float MaxFireRange;
            public readonly float PreferredRange;
            public readonly float RangeBand;
            public readonly float AimTolerance;

            public WeaponEnvelope(float muzzleSpeed, float maxFlightTime, float maxFireRange, float preferredRange, float rangeBand, float aimTolerance)
            {
                MuzzleSpeed = muzzleSpeed;
                MaxFlightTime = maxFlightTime;
                MaxFireRange = maxFireRange;
                PreferredRange = preferredRange;
                RangeBand = rangeBand;
                AimTolerance = aimTolerance;
            }
        }

        public void AddBannerPower(Banner banner, float weight)
        {
            for (var i = 0; i < BannerPowers.Count; i++)
            {
                if (BannerPowers[i].Banner != banner) continue;
                var entry = BannerPowers[i];
                entry.ScreenPower += weight;
                entry.Protectors++;
                BannerPowers[i] = entry;
                return;
            }
            BannerPowers.Add(new BannerPower { Banner = banner, ScreenPower = weight, Protectors = 1 });
        }

        public float GetBannerScreen(Banner banner)
        {
            for (var i = 0; i < BannerPowers.Count; i++)
                if (BannerPowers[i].Banner == banner) return BannerPowers[i].ScreenPower;
            return 0f;
        }

        public int GetBannerProtectors(Banner banner)
        {
            for (var i = 0; i < BannerPowers.Count; i++)
                if (BannerPowers[i].Banner == banner) return BannerPowers[i].Protectors;
            return 0;
        }

        public static float HullRatio(Ship ship) =>
            ship.MaximumHull > 0 ? Math.Clamp((float)ship.HitPoints / ship.MaximumHull, 0f, 1f) : 1f;

        public static float EffectiveMass(Ship ship) => MathF.Max(40, FlightDynamics.Mass(ship));

        public static float MaxSpeed(Ship ship, float mass, float hullRatio)
        {
            var baseSpeed = Math.Clamp(168f - mass * 0.17f, 52f, 162f);
            var hullMobility = hullRatio >= 0.5f ? 1f : 0.74f + 0.52f * hullRatio;
            var heatMobility = ship.Heat <= 75f ? 1f : 1f - (ship.Heat - 75f) * 0.006f;
            return baseSpeed * hullMobility * heatMobility;
        }

        public static float TurnRate(Ship ship, float mass, float hullRatio)
        {
            var hullBase = ship.Hull switch
            {
                Hull.Capital => 2.15f,
                Hull.Frigate => 3.55f,
                Hull.Hauler => 2.85f,
                _ => 5.25f
            };
            var massFactor = Math.Clamp(185f / (mass + 85f), 0.72f, 1.25f);
            var damageFactor = hullRatio >= 0.5f ? 1f : 0.82f + 0.36f * hullRatio;
            return hullBase * massFactor * damageFactor;
        }

        public static float SensorRange(Ship ship)
        {
            var baseRange = ship.Order.Duty switch
            {
                Duty.Assault or Duty.Patrol => 860f,
                Duty.Escort => 760f,
                _ => 480f
            };
            return ship.Hull == Hull.Capital ? baseRange + 120f : baseRange;
        }

        public static WeaponEnvelope GetWeaponEnvelope(Module gun, float dt, float shipRadius)
        {
            var profile = Bolts(gun);
            var speed = profile.Speed;
            var flightTime = profile.Lifetime * dt;
            var physicalRange = speed * flightTime + shipRadius;
            return gun switch
            {
                Module.ArcLance => new WeaponEnvelope(speed, flightTime, MathF.Min(physicalRange * 0.90f, 920f), 540f, 140f, 0.065f),
                Module.Scattergun => new WeaponEnvelope(speed, flightTime, MathF.Min(physicalRange * 0.92f, 290f), 165f, 65f, 0.165f),
                Module.PrismDriver => new WeaponEnvelope(speed, flightTime, physicalRange * .9f, 230, 90, .15f),
                Module.ShieldLeech => new WeaponEnvelope(speed, flightTime, physicalRange * .9f, 210, 82, .10f),
                _ => new WeaponEnvelope(speed, flightTime, MathF.Min(physicalRange * 0.90f, 590f), 320f, 105f, 0.105f)
            };
        }

        public static float WeaponHullMatchup(Module gun, Hull targetHull) => gun switch
        {
            Module.ArcLance => targetHull switch { Hull.Capital => 1.22f, Hull.Frigate => 1.10f, Hull.Hauler => 1.0f, _ => 0.80f },
            Module.Scattergun => targetHull switch { Hull.Capital => 0.88f, Hull.Frigate => 1.0f, _ => 1.14f },
            _ => 1f
        };

        public static float ScoreTarget(
            Ship ship,
            Module gun,
            Ship candidate,
            float vulnerability,
            Vector2 delta,
            float distSq,
            Vector2 nose,
            WeaponEnvelope weapon,
            Sector sector,
            Ship? ward)
        {
            var dist = MathF.Sqrt(MathF.Max(1f, distSq));
            var dir = delta / dist;
            var distanceScore = 1f / (1f + dist / MathF.Max(120f, weapon.PreferredRange));
            var boreAlignment = 0.78f + 0.34f * MathF.Max(0f, Vector2.Dot(nose, dir));
            var matchup = WeaponHullMatchup(gun, candidate.Hull);

            var roleBonus = 1f;
            if (ship.Order.Duty == Duty.Escort)
            {
                if (ward is { Alive: true, Docked: false } &&
                    Vector2.DistanceSquared(candidate.Position, ward.Position) < 420f * 420f)
                    roleBonus *= 1.6f;
                if (candidate.Order.Duty is Duty.Assault or Duty.Patrol) roleBonus *= 1.18f;
            }
            else if (ship.Order.Duty == Duty.Patrol && sector.Port is { } port && port.Owner == ship.Banner)
            {
                if (candidate.Position.LengthSquared() < 650f * 650f) roleBonus *= 1.25f;
                if (candidate.Assault is { Interrupted: false }) roleBonus *= 1.5f;
                else if (candidate.Order.Duty == Duty.Assault) roleBonus *= 1.20f;
            }

            var inRangeBonus = dist <= weapon.MaxFireRange ? 1.22f : 0.85f;
            return distanceScore * boreAlignment * vulnerability * matchup * roleBonus * inRangeBonus;
        }

        public static Vector2 SolveIntercept(Ship shooter, Ship target, float muzzleSpeed, float maxFlightTime, float shooterRadius)
        {
            var p = target.Position - shooter.Position;
            var v = target.Velocity - shooter.Velocity * 0.4f;
            var a = v.LengthSquared() - muzzleSpeed * muzzleSpeed;
            var b = Vector2.Dot(p, v);
            var c = p.LengthSquared();
            var t = -1f;

            if (MathF.Abs(a) < 1e-4f)
            {
                if (b < -1e-4f) t = -c / (2f * b);
            }
            else
            {
                var disc = b * b - a * c;
                if (disc >= 0f)
                {
                    var sqrtDisc = MathF.Sqrt(disc);
                    var t1 = (-b - sqrtDisc) / a;
                    var t2 = (-b + sqrtDisc) / a;
                    if (t1 > 0f && t2 > 0f) t = MathF.Min(t1, t2);
                    else if (t1 > 0f) t = t1;
                    else if (t2 > 0f) t = t2;
                }
            }

            if (t < 0f) t = MathF.Sqrt(MathF.Max(0f, c)) / MathF.Max(1f, muzzleSpeed);
            t = Math.Clamp(t - shooterRadius / MathF.Max(1f, muzzleSpeed), 0f, maxFlightTime);
            return p + v * t;
        }

        public static Vector2 OutOfCombatGoal(Campaign campaign, Sector sector, Ship ship, Ship? escortWard)
        {
            if (ship.Order.Duty == Duty.Escort && escortWard is not null)
            {
                if (campaign.State.Wing.Shape != WingShape.Loose && campaign.WingMember(ship))
                    return campaign.WingGoal(ship, escortWard);
                var flankAngle = (ship.Id.Value * 1.618f) + (ship.ActiveTicks % 60000) * 0.0025f;
                var offset = Campaign.Unit(flankAngle) * (ShipRadius(escortWard) + ShipRadius(ship) + 75f);
                return escortWard.Position + escortWard.Velocity * 0.45f + offset;
            }

            if (ship.Order.Duty == Duty.Assault && sector.Port is { } port && campaign.Hostile(ship.Banner, port.Owner))
            {
                var siegeAngle = (ship.Id.Value * 0.93f) + (ship.ActiveTicks % 60000) * 0.0032f;
                var siegeRadius = MathF.Max(BerthRadius + 150f, 360f + (Hash01(ship.Id.Value, 7, 1) - 0.5f) * 140f);
                return Campaign.Unit(siegeAngle) * siegeRadius;
            }

            var angle = (ship.Id.Value * 0.87f) + (ship.ActiveTicks % 60000) * (ship.Hull == Hull.Hauler ? 0.002f : 0.004f);
            var baseRadius = ship.Order.Duty switch { Duty.Mine => 550f, Duty.Haul => 240f, Duty.Assault => 340f, _ => 720f };
            var laneOffset = (Hash01(ship.Id.Value, 19, 3) - 0.5f) * 84f;
            return Campaign.Unit(angle) * MathF.Max(BerthRadius + 65f, baseRadius + laneOffset);
        }

        public static float IntegrateFlight(Ship ship, Vector2 desiredVelocity, float maxSpeed, float dt, float authority = 1f)
        {
            var accelFactor = ship.Hull switch
            {
                Hull.Capital => 1.60f,
                Hull.Frigate => 2.30f,
                Hull.Hauler => 1.90f,
                _ => 3.10f
            };
            var mainAccel = maxSpeed * accelFactor * authority;
            var maxFwdDv = mainAccel * dt;
            var maxRevDv = mainAccel * 0.60f * dt;
            var maxLatDv = mainAccel * 0.58f * dt;

            var dv = desiredVelocity - ship.Velocity;
            var forward = new Vector2(MathF.Cos(ship.Heading), MathF.Sin(ship.Heading));
            var right = new Vector2(-forward.Y, forward.X);
            var dvFwd = Math.Clamp(Vector2.Dot(dv, forward), -maxRevDv, maxFwdDv);
            var dvLat = Math.Clamp(Vector2.Dot(dv, right), -maxLatDv, maxLatDv);
            ship.DriveOutput = new(Math.Clamp(dvFwd / MathF.Max(1e-4f, maxFwdDv), 0f, 1f),
                Math.Clamp(-dvFwd / MathF.Max(1e-4f, maxRevDv), 0f, 1f));
            ship.Velocity += forward * dvFwd + right * dvLat;

            var speedSq = ship.Velocity.LengthSquared();
            var cap = maxSpeed * 1.05f;
            if (speedSq > cap * cap)
            {
                var speed = MathF.Sqrt(speedSq);
                var damped = maxSpeed + (speed - maxSpeed) * MathF.Exp(-2.4f * dt);
                ship.Velocity *= damped / speed;
            }

            var thrustEffort = MathF.Abs(dvFwd) / MathF.Max(1e-4f, maxFwdDv) + 0.5f * MathF.Abs(dvLat) / MathF.Max(1e-4f, maxLatDv);
            return Math.Clamp(thrustEffort, 0f, 1f);
        }

        public static int RadiatorCoolingRate(float heat, float throttleRatio)
        {
            var radiative = 14.2f + 0.065f * Math.Clamp(heat, 0f, 100f);
            var driveLoad = 2.6f * Math.Clamp(throttleRatio, 0f, 1f);
            return Math.Clamp((int)MathF.Round(radiative - driveLoad), 12, 22);
        }

        public static Vector2 NormalizeOrZero(Vector2 v)
        {
            var lenSq = v.LengthSquared();
            return lenSq > 1e-6f ? v / MathF.Sqrt(lenSq) : Vector2.Zero;
        }

        public static float Hash01(long a, long b, long c)
        {
            unchecked
            {
                var h = (ulong)a * 0x9E3779B97F4A7C15UL;
                h ^= (ulong)b * 0xBF58476D1CE4E5B9UL + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
                h ^= (ulong)c * 0x94D049BB133111EBUL + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (h & 0xFFFFFFUL) / (float)0x1000000UL;
            }
        }
    }
}
