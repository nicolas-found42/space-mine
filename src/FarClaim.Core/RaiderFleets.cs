using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// A physical, mobile raider flotilla that occupies sectors and travels the
// charted lane graph. Unlike the abstract piracy heat roll, this hull can be
// seen on the Atlas, intercepted by an armed screen or flagship, and loots
// loaded hulls that it catches without protection.
public sealed class RaiderFleet
{
    public int Id { get; set; }
    public Banner Banner { get; set; } = Banner.Cinder;
    public SectorId Sector { get; set; }
    public SectorId Next { get; set; }
    public int TransitSeconds { get; set; }
    public int Hull { get; set; }
    public int MaximumHull { get; set; }
    public int Loot { get; set; }
    public SectorId Target { get; set; }
    public long NextMoveTick { get; set; }
    public long NextRaidTick { get; set; }
    public long SpawnedTick { get; set; }

    [JsonIgnore]
    public bool InTransit => TransitSeconds > 0;
    [JsonIgnore]
    public SectorId Position => InTransit ? Next : Sector;
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RaiderFleet>? RaiderFleets { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NextRaiderFleetId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long NextRaiderSpawnTick { get; set; }
}

public sealed partial class Campaign
{
    public const int RaiderFleetMaximum = 2;
    public const int RaiderFleetLaneSeconds = 8;
    public const int RaiderFleetCadenceSeconds = 12;
    public const int RaiderFleetStealTons = 4;

    public IReadOnlyList<RaiderFleet> RaiderFleets => State.RaiderFleets ?? (IReadOnlyList<RaiderFleet>)[];

    public RaiderFleet? RaiderFleetAt(SectorId sector) =>
        State.RaiderFleets?.FirstOrDefault(fleet => fleet.Position == sector);

    private void StepRaiderFleets(long clock)
    {
        if (State.Config?.PeacefulSandbox == true)
        {
            if (State.RaiderFleets is { Count: > 0 }) State.RaiderFleets.Clear();
            return;
        }

        var fleets = State.RaiderFleets;
        if (fleets is not null)
        {
            for (var i = fleets.Count - 1; i >= 0; i--)
            {
                var fleet = fleets[i];
                if (fleet.TransitSeconds > 0)
                {
                    fleet.TransitSeconds--;
                    if (fleet.TransitSeconds == 0)
                    {
                        fleet.Sector = fleet.Next;
                        fleet.NextMoveTick = clock + RaiderFleetCadenceSeconds;
                        Report($"{FleetName(fleet)} entered {Catalog.Sector(fleet.Sector).Name}.",
                            NoticeKind.Alert);
                    }
                    continue;
                }
                if (clock >= fleet.NextRaidTick)
                {
                    fleet.NextRaidTick = clock + RaiderFleetCadenceSeconds;
                    if (!ResolveRaiderFleetAction(fleet, clock)) fleets.RemoveAt(i);
                }
            }
            if (fleets.Count == 0) State.RaiderFleets = null;
        }

        if (clock >= State.NextRaiderSpawnTick)
            TrySpawnRaiderFleet(clock);
    }

    private static string FleetName(RaiderFleet fleet) => $"{Catalog.Faction(fleet.Banner).Name} raider flotilla";

    private float RaiderFleetCapacity()
    {
        var aggression = Math.Clamp(State.Config?.RivalAggression ?? 1f, 0f, 2f);
        if (aggression <= 0.1f) return 0;
        return aggression >= 1.5f ? RaiderFleetMaximum : 1;
    }

    private bool RaiderFleetsUnlocked(long clock) =>
        clock >= 180 && State.Config?.PeacefulSandbox != true &&
        (State.Progress.Charters >= 3 || State.CorridorCrises?.HasActive == true ||
         (State.Strategic?.RaiderHeat.Values.Any(heat => heat >= 60f) ?? false));

    private void TrySpawnRaiderFleet(long clock)
    {
        State.NextRaiderSpawnTick = clock + 60;
        if (!RaiderFleetsUnlocked(clock)) return;
        var cap = (int)RaiderFleetCapacity();
        var existing = State.RaiderFleets?.Count ?? 0;
        if (cap <= 0 || existing >= cap) return;

        // Pick a charted frontier or outer sector deterministically from the
        // seed and clock so replay and reload spawn the same flotilla.
        SectorId? site = null;
        var start = (int)((uint)(State.Seed * 31 + (int)clock * 17) % Catalog.SectorCount);
        for (var step = 0; step < Catalog.SectorCount; step++)
        {
            var id = new SectorId((start + step) % Catalog.SectorCount);
            if (!Charted(id) || IsDeadspace(id)) continue;
            if (GetSecurityTier(id) == SecurityTier.CharteredCore) continue;
            if (At(id).Port?.Owner == Banner.Freehold && At(id).Controller == Banner.Freehold) continue;
            site = id;
            break;
        }
        if (site is not { } sector) return;

        var banner = State.CorridorCrises?.ActiveKind == CorridorCrisisKind.CinderRaiderSurge ? Banner.Cinder : Banner.Cinder;
        var hull = 40 + (int)Math.Clamp(State.Config?.CrisisStrength ?? 1f, .5f, 2f) * 12;
        var fleet = new RaiderFleet
        {
            Id = ++State.NextRaiderFleetId,
            Banner = banner,
            Sector = sector,
            Next = sector,
            Hull = hull,
            MaximumHull = hull,
            NextMoveTick = clock + 10,
            NextRaidTick = clock + 4,
            SpawnedTick = clock
        };
        (State.RaiderFleets ??= []).Add(fleet);
        Report($"Raider flotilla #{fleet.Id} sighted at {Catalog.Sector(sector).Name}. Arm a screen or intercept it.",
            NoticeKind.Alert);
    }

    // Returns false when the flotilla is destroyed.
    private bool ResolveRaiderFleetAction(RaiderFleet fleet, long clock)
    {
        var sector = fleet.Sector;
        var defense = RaiderDefenseAt(sector, out var flagshipDefends);
        if (defense > 0)
        {
            var before = fleet.Hull;
            fleet.Hull -= Math.Max(4, defense / 2 + (flagshipDefends ? 12 : 0));
            DamageDefenders(sector, Math.Min(8, defense));
            Report($"{FleetName(fleet)} pressed at {Catalog.Sector(sector).Name}; screen scored {before - Math.Max(0, fleet.Hull)} hull.",
                NoticeKind.Alert);
            if (fleet.Hull <= 0)
            {
                DestroyRaiderFleet(fleet);
                return false;
            }
            fleet.NextMoveTick = clock;
            return true;
        }

        var victim = RaiderFleetVictim(sector);
        if (victim is not null)
        {
            StealFromVictim(fleet, victim);
            fleet.Loot += Math.Min(RaiderFleetStealTons, 4);
            fleet.NextMoveTick = clock;
            return true;
        }

        // No target in the sector: pick the next adjacent stop toward a
        // stocked Freehold port or exposed loaded hull.
        if (clock >= fleet.NextMoveTick)
        {
            var destination = RaiderFleetDestination(fleet, sector);
            if (destination is { } next && next != sector)
            {
                fleet.Next = next;
                fleet.TransitSeconds = RaiderFleetLaneSeconds;
                fleet.Target = next;
                Report($"{FleetName(fleet)} departed {Catalog.Sector(sector).Name} toward {Catalog.Sector(next).Name}.",
                    NoticeKind.Alert);
            }
            else
            {
                fleet.NextMoveTick = clock + 10;
            }
        }
        return true;
    }

    private int RaiderDefenseAt(SectorId sector, out bool flagshipDefends)
    {
        var defense = 0;
        if (At(sector).Port is { Integrity: > 0, Stock.Cells: > 0 } port && port.Has(Facility.Battery))
            defense += 14;
        if (GetSecurityTier(sector) == SecurityTier.CharteredCore) defense += 10;
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == State.Flagship ||
                ship.TransitSeconds != 0 || ship.Sector != sector || ship.Withdrawal is not null ||
                ship.Crew < ship.RequiredCrew) continue;
            if (ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital &&
                ship.Order.Duty is Duty.Patrol or Duty.Escort)
                defense += ship.Hull is Hull.Escort ? 14 : ship.Hull is Hull.Frigate ? 24 : 36;
        }
        var flagship = Flagship;
        flagshipDefends = flagship.Alive && !flagship.Docked && flagship.TransitSeconds == 0 &&
            flagship.Sector == sector;
        if (flagshipDefends) defense += 22;
        return defense;
    }

    private void DamageDefenders(SectorId sector, int damage)
    {
        if (damage <= 0) return;
        var defender = State.Ships
            .Where(ship => ship.Alive && ship.Banner == Banner.Freehold && ship.TransitSeconds == 0 &&
                ship.Sector == sector && ship.Crew >= ship.RequiredCrew &&
                (ship.Id == State.Flagship || ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital))
            .OrderBy(ship => ship.Id == State.Flagship ? 0 : 1).ThenBy(ship => ship.Id.Value).FirstOrDefault();
        if (defender is not null) Damage(defender, Math.Max(1, damage), defender.Position, Banner.Cinder);
    }

    private Ship? RaiderFleetVictim(SectorId sector)
    {
        if (GetSecurityTier(sector) == SecurityTier.CharteredCore) return null;
        Ship? best = null;
        var bestValue = 0;
        foreach (var ship in State.Ships)
        {
            if (!EligibleRaiderTarget(ship)) continue;
            var at = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
            if (at != sector) continue;
            if (State.Ships.Any(escort => escort.Order.Ward == ship.Id && AssessWard(escort).Condition == WardCondition.Ready))
                continue;
            var value = ValuableCargo(ship.Cargo);
            if (best is null || value > bestValue || value == bestValue && ship.Id.Value < best.Id.Value)
            {
                best = ship;
                bestValue = value;
            }
        }
        return best;
    }

    private static Material StealFirstMaterial(Ship victim)
    {
        Material[] order = [Material.Relics, Material.Alloy, Material.Cells, Material.Ore, Material.Ice, Material.Silica];
        foreach (var material in order)
            if (victim.Cargo[material] > 0) return material;
        return Material.Ore;
    }

    private void StealFromVictim(RaiderFleet fleet, Ship victim)
    {
        var material = StealFirstMaterial(victim);
        var units = Math.Min(RaiderFleetStealTons, victim.Cargo[material]);
        if (units <= 0) return;
        victim.Cargo = victim.Cargo.Add(material, -units);
        RecordEconomy(EconomyEntryKind.Destruction, fleet.Position, Banner.Freehold, EconomyAccount.Vessel,
            EconomyAccount.Consumed, material: material, units: units, ship: victim.Id);
        Damage(victim, 8, victim.Position, fleet.Banner);
        Report($"{FleetName(fleet)} raided {victim.Name} at {Catalog.Sector(fleet.Position).Name}, stealing {units} t {MaterialName(material)}.",
            NoticeKind.Alert);
    }

    private SectorId? RaiderFleetDestination(RaiderFleet fleet, SectorId from)
    {
        // Restrict raids to charted sectors outside the core security radius.
        var candidates = new List<SectorId>();
        foreach (var sector in State.Sectors)
        {
            if (!Charted(sector.Id) || IsDeadspace(sector.Id) || sector.Id == from) continue;
            if (GetSecurityTier(sector.Id) == SecurityTier.CharteredCore) continue;
            var hasTarget = State.Ships.Any(ship => EligibleRaiderTarget(ship) &&
                (ship.TransitSeconds > 0 ? ship.Next : ship.Sector) == sector.Id);
            var hasDepot = sector.Port is { Owner: Banner.Freehold, Integrity: > 0 } port && port.Stock.Total > 0;
            if (hasTarget || hasDepot) candidates.Add(sector.Id);
        }
        if (candidates.Count == 0) return null;
        SectorId? best = null;
        var bestScore = int.MaxValue;
        foreach (var candidate in candidates)
        {
            if (!FindLane(from, candidate, fleet.Banner, true, out var first, out var hops)) continue;
            var score = hops * 10 + candidate.Value;
            if (best is null || score < bestScore || score == bestScore && candidate.Value < best.Value.Value)
            {
                best = first;
                bestScore = score;
            }
        }
        return best;
    }

    private void DestroyRaiderFleet(RaiderFleet fleet)
    {
        State.Progress.Defeated++;
        State.Progress.RaidsWon++;
        var bounty = 45 + fleet.Loot * 5;
        Of(Banner.Freehold).Credits += bounty;
        RecordEconomy(EconomyEntryKind.Salvage, fleet.Position, Banner.Freehold, EconomyAccount.Natural,
            EconomyAccount.Faction, bounty);
        Report($"Raider flotilla #{fleet.Id} destroyed at {Catalog.Sector(fleet.Position).Name}; salvage bounty {bounty} cr.",
            NoticeKind.Claim);
    }
}
