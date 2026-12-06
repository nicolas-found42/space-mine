using System.Numerics;

namespace FarClaim.Core;

internal sealed class ShipGrid
{
    private const int Cell = 280;
    private const int Side = 17;
    private readonly List<Ship>[] cells = Enumerable.Range(0, Side * Side).Select(_ => new List<Ship>(4)).ToArray();
    private readonly List<int> populated = new(Side * Side);
    private static int CellAt(float coordinate) => Math.Clamp((int)((coordinate + Campaign.Radius) / Cell), 0, Side - 1);

    public void Clear()
    {
        foreach (var index in populated) cells[index].Clear();
        populated.Clear();
    }

    public void Add(Ship ship)
    {
        var index = CellAt(ship.Position.Y) * Side + CellAt(ship.Position.X);
        if (cells[index].Count == 0) populated.Add(index);
        cells[index].Add(ship);
    }

    public Ship? Nearest(Campaign campaign, Banner banner, Vector2 center, float range)
    {
        Ship? nearest = null;
        var best = range * range;
        var minX = CellAt(center.X - range);
        var maxX = CellAt(center.X + range);
        var minY = CellAt(center.Y - range);
        var maxY = CellAt(center.Y + range);
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        foreach (var candidate in cells[y * Side + x])
        {
            if (!candidate.Alive || candidate.Docked || campaign.Between(banner, candidate.Banner) != Relation.War) continue;
            var distance = Vector2.DistanceSquared(candidate.Position, center);
            if (distance >= best) continue;
            nearest = candidate;
            best = distance;
        }
        return nearest;
    }

    public Ship? FirstImpact(Campaign campaign, Banner banner, Vector2 from, Vector2 to, out Vector2 impact)
    {
        Ship? hit = null;
        var first = 1f;
        var path = to - from;
        var lengthSquared = path.LengthSquared();
        var padding = Campaign.MaximumShipRadius;
        var minX = CellAt(MathF.Min(from.X, to.X) - padding);
        var maxX = CellAt(MathF.Max(from.X, to.X) + padding);
        var minY = CellAt(MathF.Min(from.Y, to.Y) - padding);
        var maxY = CellAt(MathF.Max(from.Y, to.Y) + padding);
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        foreach (var candidate in cells[y * Side + x])
        {
            if (!candidate.Alive || candidate.Docked || campaign.Between(banner, candidate.Banner) != Relation.War) continue;
            var offset = from - candidate.Position;
            var radius = Campaign.ShipRadius(candidate);
            var outside = offset.LengthSquared() - radius * radius;
            var entry = 0f;
            if (outside > 0)
            {
                var along = Vector2.Dot(offset, path);
                var discriminant = along * along - lengthSquared * outside;
                if (along >= 0 || discriminant < 0 || lengthSquared == 0) continue;
                entry = (-along - MathF.Sqrt(discriminant)) / lengthSquared;
            }
            if (entry > first || (entry == first && hit is not null && candidate.Id.Value >= hit.Id.Value)) continue;
            first = entry;
            hit = candidate;
        }
        impact = from + path * first;
        return hit;
    }
}

public sealed partial class Campaign
{
    private bool Protects(Ship ship, SectorId sector) => ship.Order.Duty is Duty.Patrol or Duty.Assault or Duty.Escort &&
        (ship.Order.Source == sector || ship.Order.Duty != Duty.Assault && ship.Order.Destination == sector);
    private static int Firepower(Ship ship) => Catalog.Part(ship.Fit.Gun).Rating + Catalog.Ship(ship.Hull).GunScale;
    internal const float MaximumShipRadius = 43;
    public static float ShipRadius(Ship ship) => ship.Hull switch
    {
        Hull.Capital => MaximumShipRadius, Hull.Frigate => 33, Hull.Hauler => 27, _ => 20
    };

    private void UpdateTactical(Sector sector, Ship flagship)
    {
        active.Clear();
        grid.Clear();
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Sector != sector.Id || ship.TransitSeconds != 0) continue;
            active.Add(ship);
            grid.Add(ship);
        }
        foreach (var ship in active)
        {
            if (ship.Id == flagship.Id) continue;
            if (ship.FireCooldown > 0) ship.FireCooldown--;
            Cool(ship, ship.Docked ? 38 : 16);
            if (ship.Docked) continue;
            var enemy = grid.Nearest(this, ship.Banner, ship.Position, ship.Order.Duty is Duty.Assault or Duty.Patrol ? 780 : 400);
            var angle = (ship.Id.Value * 0.87f) + (ship.ActiveTicks % 60000) * (ship.Hull == Hull.Hauler ? 0.002f : 0.004f);
            var radius = ship.Order.Duty switch { Duty.Mine => 550, Duty.Haul => 240, Duty.Assault => 340, _ => 720 };
            var goal = Unit(angle) * radius;
            if (enemy is not null)
            {
                var delta = enemy.Position - ship.Position;
                if (delta.LengthSquared() > 155 * 155) goal = enemy.Position;
                else goal = ship.Position + Unit(Angle(delta) + 1.2f) * 150;
                var aim = Angle(delta + enemy.Velocity * 0.24f);
                ship.Heading = Wrap(ship.Heading + Math.Clamp(Wrap(aim - ship.Heading), -0.09f, 0.09f));
                var distance = delta.LengthSquared();
                if (ship.Heat < 82 && ship.FireCooldown == 0 && distance < 630 * 630 && Math.Abs(Wrap(aim - ship.Heading)) < 0.16f)
                    Fire(ship);
            }
            else
            {
                var course = Angle(goal - ship.Position);
                ship.Heading = Wrap(ship.Heading + Math.Clamp(Wrap(course - ship.Heading), -0.075f, 0.075f));
            }
            var direction = goal - ship.Position;
            var velocity = direction.LengthSquared() > 4 ? Vector2.Normalize(direction) * (165 - Catalog.Mass(ship.Hull, ship.Fit) * 0.18f) : default;
            ship.Velocity = Vector2.Lerp(ship.Velocity, velocity, StepTime * 2.45f);
            ship.Position += ship.Velocity * StepTime;
            ship.ActiveTicks++;
            Constrain(ship);
        }
        boltGrid.Clear();
        foreach (var ship in active) boltGrid.Add(ship);
        AdvanceShots(sector);
    }

    private void Fire(Ship ship)
    {
        var gun = Catalog.Part(ship.Fit.Gun);
        ship.FireCooldown = ship.Fit.Gun switch { Module.ArcLance => 34, Module.Scattergun => 28, _ => 16 };
        ship.Heat = Math.Min(100, ship.Heat + gun.Heat * 0.39f);
        var rounds = ship.Fit.Gun == Module.Scattergun ? 3 : 1;
        for (var i = 0; i < rounds && State.Shots.Count < 1024; i++)
        {
            var spread = rounds == 3 ? (i - 1) * 0.105f : 0;
            var heading = Unit(ship.Heading + spread);
            var speed = ship.Fit.Gun == Module.ArcLance ? 860 : 670;
            var spawn = ship.Position + heading * ShipRadius(ship);
            State.Shots.Add(new()
            {
                Owner = ship.Id, Banner = ship.Banner, Position = spawn,
                Velocity = heading * speed + ship.Velocity * 0.4f,
                Damage = gun.Rating + Catalog.Ship(ship.Hull).GunScale / rounds,
                TicksLeft = ship.Fit.Gun == Module.ArcLance ? 82 : rounds == 3 ? 25 : 54
            });
            Emit(NoticeKind.Shot, spawn, spawn + heading * 29, ship.Banner, source: ship.Id);
        }
    }

    private void AdvanceShots(Sector sector)
    {
        for (var i = State.Shots.Count - 1; i >= 0; i--)
        {
            var shot = State.Shots[i];
            var next = shot.Position + shot.Velocity * StepTime;
            var hit = boltGrid.FirstImpact(this, shot.Banner, shot.Position, next, out var impact);
            if (hit is not null)
            {
                State.Shots.RemoveAt(i);
                Damage(hit, shot.Damage, impact, shot.Banner, shot.Owner);
                sector.LastBattle = State.Tick;
                if (State.Shots.Count == 0) return;
                continue;
            }
            shot.Position = next;
            if (--shot.TicksLeft <= 0 || next.LengthSquared() > (Radius + 100) * (Radius + 100))
                State.Shots.RemoveAt(i);
        }
    }

    private void Damage(Ship ship, int amount, Vector2 impact, Banner attacker, ShipId? source = null)
    {
        if (!ship.Alive) return;
        var shield = Math.Min(ship.Shield, amount);
        ship.Shield -= shield;
        ship.HitPoints = Math.Max(0, ship.HitPoints - (amount - shield));
        ship.ShieldDelay = 200;
        if (ship.Sector == Flagship.Sector)
            Emit(NoticeKind.Hit, impact, ship.Position, shield >= amount ? ship.Banner : attacker, source: source);
        if (ship.Alive) return;
        var sector = At(ship.Sector);
        if (ship.Sector == Flagship.Sector) Emit(NoticeKind.Break, ship.Position, default, ship.Banner, Material.Alloy);
        foreach (var material in Catalog.Materials)
        {
            var units = ship.Cargo[material] / 2;
            if (units > 0)
                AddDebris(sector, ship.Position + Unit(Range(6284) / 1000f) * 22, Unit(Range(6284) / 1000f) * 65,
                    material, units);
        }
        AddDebris(sector, ship.Position, default, Material.Alloy, 2 + (int)ship.Hull);
        ship.Cargo = default;
        ship.Shipment = null;
        if (attacker == Banner.Freehold && ship.Banner != attacker) State.Progress.Defeated++;
        Of(ship.Banner).Losses++;
        if (ship.Banner == Banner.Freehold)
            Report($"{ship.Name} lost at {Catalog.Sector(sector.Id).Name}.", NoticeKind.Alert);
        if (ship.Id == State.Flagship) RecoverFlagship(ship);
    }

    private void RecoverFlagship(Ship ship)
    {
        var refuge = Catalog.Home;
        if (!Accessible(Banner.Freehold, refuge))
        {
            SectorId? friendly = null;
            SectorId? neutral = null;
            foreach (var sector in State.Sectors)
            {
                if (sector.Port is not { } port || !port.Has(Facility.Exchange)) continue;
                if (port.Owner == Banner.Freehold) friendly ??= sector.Id;
                else if (Accessible(Banner.Freehold, sector.Id)) neutral ??= sector.Id;
            }
            refuge = friendly ?? neutral ?? refuge;
        }
        ship.Sector = refuge;
        ship.Next = refuge;
        ship.TransitSeconds = 0;
        ship.Hull = Hull.Rig;
        ship.Fit = Catalog.Standard;
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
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
        foreach (var a in ships)
        {
            if (!a.Alive || a.Docked || !Protects(a, sector.Id)) continue;
            Ship? victim = null;
            foreach (var b in ships)
            {
                if (b.Alive && !b.Docked && Hostile(a.Banner, b.Banner))
                {
                    victim = b;
                    break;
                }
            }
            if (victim is null) continue;
            warHere = true;
            if (!local && (clock + a.Id.Value) % 2 == 0)
            {
                Damage(victim, Math.Max(3, Firepower(a) / 4), victim.Position, a.Banner);
                if (victim.Alive && Protects(victim, sector.Id))
                    Damage(a, Math.Max(2, Firepower(victim) / 7), a.Position, victim.Banner);
            }
        }
        if (sector.Port is { } port)
        {
            foreach (var attacker in ships)
            {
                if (!attacker.Alive || !Protects(attacker, sector.Id) ||
                    attacker.Order.Duty != Duty.Assault || !Hostile(attacker.Banner, port.Owner)) continue;
                warHere = true;
                if (local && attacker.Position.LengthSquared() > 870 * 870) continue;
                var defense = port.Has(Facility.Battery) && port.Stock.Cells > 0;
                var screening = 0;
                foreach (var ship in ships)
                    if (ship.Alive && ship.Banner == port.Owner && Protects(ship, sector.Id)) screening++;
                port.Integrity -= Math.Max(2, Firepower(attacker) / (defense ? 8 : 4) - screening * 4);
                if (defense && clock % 3 == 0)
                {
                    port.Stock = port.Stock.Add(Material.Cells, -1);
                    Damage(attacker, 22, attacker.Position, port.Owner);
                }
                if (port.Integrity > 0) continue;
                if (!attacker.Alive)
                {
                    port.Integrity = 1;
                    continue;
                }
                Capture(sector, port, attacker.Banner);
                break;
            }
        }
        sector.HostileSeconds = warHere ? Math.Min(30, sector.HostileSeconds + 3) : Math.Max(0, sector.HostileSeconds - 1);
        if (warHere) sector.LastBattle = State.Tick;
        if (!local)
            foreach (var ship in ships)
                if (ship.Alive && !warHere)
                    ship.Shield = Math.Min(ship.MaximumShield, ship.Shield + 4);
        if (sector.Port is not { } victoryPort || victoryPort.Owner != Banner.Freehold || !warHere) return;
        if (clock % 12 == 0 && sector.Controller == Banner.Freehold && victoryPort.Integrity > 80)
            State.Progress.RaidsWon++;
    }

    private void Capture(Sector sector, Port port, Banner winner)
    {
        sector.Controller = null;
        sector.ControlSeconds = 0;
        port.SupplySeconds = 0;
        port.Owner = winner;
        port.Integrity = Math.Max(34, port.MaximumIntegrity / 3);
        foreach (var ship in State.Ships)
            if (ship.Shipment is { } shipment && shipment.Destination == sector.Id && shipment.Receiver != winner)
                ship.Shipment = null;
        if (winner == Banner.Freehold)
        {
            State.Progress.Captures++;
            Report($"Freehold colors raised at {Catalog.Sector(sector.Id).Name}. Supply the relay to make it yours.", NoticeKind.Claim);
        }
        else if (Flagship.Sector == sector.Id && Flagship.Docked && !Accessible(Banner.Freehold, sector.Id))
        {
            Flagship.Docked = false;
            Flagship.Position = Vector2.UnitY * (BerthRadius + 25);
        }
    }
}
