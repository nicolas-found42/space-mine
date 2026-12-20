namespace FarClaim.Core;

public sealed record RivalWarWarning(long DueAt, float Pressure);
public sealed record RaiderWarning(ShipId Target, long DueAt);

public sealed partial class StrategicDiplomacyState
{
    public int NextFoundingProject { get; set; }
    public List<FrontierFounding> FoundingProjects { get; set; } = [];
    // Sorted so a save written after a remove and re-add matches one written after a reload.
    public SortedDictionary<Banner, FoundingReadiness> FoundingDecisions { get; set; } = [];
    public Dictionary<Banner, RivalWarWarning> WarWarnings { get; set; } = [];
    public Dictionary<int, RaiderWarning> RaiderWarnings { get; set; } = [];
    public Dictionary<int, long> RaiderCooldowns { get; set; } = [];

    internal bool HasValidFrontierState(long tick)
    {
        var relay = Catalog.Station(Facility.Relay);
        return HasValidClaimWarrants(tick) && HasValidBorderOperations(tick) && NextFoundingProject >= 0 && FoundingProjects is { Count: <= 3 } &&
            FoundingProjects.All(p => p is not null && Rival(p.Banner) && p.Id > 0 && p.Id <= NextFoundingProject &&
                p.Site.Value >= 0 && p.Site.Value < Catalog.SectorCount && p.Yard.Value >= 0 && p.Yard.Value < Catalog.SectorCount &&
                p.Site != p.Yard && (!p.ReturningKit || p.Phase == FoundingPhase.Cancelled) && p.BuildReadyAt >= 0 && p.Founder.Value > 0 && Enum.IsDefined(p.Phase) && p.ChangedAt >= 0 && p.ChangedAt <= tick &&
                p.HeldCredits == (p.Phase == FoundingPhase.Reserved ? relay.Price : 0) &&
                p.Kit == relay.Cost + new Load(Cells: 3) && (p.SpentCredits == 0 && p.SpentMaterials == default ||
                    p.SpentCredits == relay.Price && p.SpentMaterials == relay.Cost)) &&
            FoundingProjects.Select(p => p.Banner).Distinct().Count() == FoundingProjects.Count &&
            FoundingProjects.Select(p => p.Id).Distinct().Count() == FoundingProjects.Count &&
            FoundingDecisions is not null && FoundingDecisions.All(pair =>
                Rival(pair.Key) && pair.Value.Project is null && pair.Value.RetryAt >= 0) &&
            WarWarnings is not null && WarWarnings.All(pair => Rival(pair.Key) && pair.Value is not null &&
                pair.Value.DueAt >= 0 && float.IsFinite(pair.Value.Pressure) && pair.Value.Pressure is >= 0 and <= 100) &&
            RaiderWarnings is not null && RaiderWarnings.All(pair => pair.Key >= 0 && pair.Key < Catalog.SectorCount &&
                pair.Value is not null && pair.Value.DueAt >= 0 && pair.Value.Target.Value > 0) &&
            RaiderCooldowns is not null && RaiderCooldowns.All(pair => pair.Key >= 0 && pair.Key < Catalog.SectorCount && pair.Value >= 0);
    }

    private static bool Rival(Banner banner) => banner != Banner.Freehold && Enum.IsDefined(banner);
}

public readonly record struct RivalDossier(int Intel, IntelTier Tier, int Exhaustion, int TributePercent,
    int? ActiveHulls, int? Treasury, int? WarWarningSeconds, FoundingReadiness? Founding);

public readonly record struct LaneRaidRisk(float Heat, int? WarningSeconds, ShipId? Target);

public sealed partial class Campaign
{
    // Rival intel needed before a dossier reports frontier founding plans.
    public const int FoundingIntel = 60;

    public RivalDossier RivalIntelligence(Banner banner)
    {
        if (!Enum.IsDefined(banner) || banner == Banner.Freehold) return default;
        var score = GetBannerIntel(banner);
        var tier = GetIntelTier(banner);
        var strategy = State.Strategic;
        return new(score, tier, strategy?.WarExhaustion[(int)banner] ?? 0,
            strategy?.VassalTributePercent.GetValueOrDefault((int)banner) ?? 0,
            score >= 40 ? State.Ships.Count(ship => ship.Alive && ship.Banner == banner) : null,
            score >= 80 ? Of(banner).Credits : null,
            strategy?.WarWarnings.TryGetValue(banner, out var warning) == true ? SecondsUntil(warning.DueAt) : null,
            score >= FoundingIntel ? AssessFounding(banner) : null);
    }

    public LaneRaidRisk AssessLaneRaid(SectorId sector)
    {
        var heat = GetSectorRaiderHeat(sector);
        return State.Strategic?.RaiderWarnings.TryGetValue(sector.Value, out var warning) == true
            ? new(heat, SecondsUntil(warning.DueAt), warning.Target) : new(heat, null, null);
    }

    private int SecondsUntil(long tick) => (int)Math.Clamp(
        Math.Ceiling((tick - State.Tick) / (double)TicksPerSecond), 0, int.MaxValue);

    private void ReviewRivalWar(Banner banner, long clock)
    {
        if (clock < 180 || State.Config?.PeacefulSandbox == true) return;
        var aggression = Math.Clamp(State.Config?.RivalAggression ?? 1f, 0f, 2f) * Catalog.DoctrineProfile(banner).CombatAggression;
        var strategy = Strategic;
        var pair = FindFreeholdRelation(banner);
        var pressure = BorderFriction(banner) * aggression * (Of(banner).Profile?.Focus switch
        {
            FactionFocus.Military => 1.35f,
            FactionFocus.Diplomacy => .55f,
            FactionFocus.Trading => .8f,
            _ => 1f
        });
        var armed = State.Ships.Any(ship => ship is { Alive: true, CrewUnpaid: false, Withdrawal: null } &&
            ship.Banner == banner && ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital);
        var intrusion = State.Ships.Any(ship => ship.Alive && ship.Banner == Banner.Freehold && ship.TransitSeconds == 0 &&
            ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital && At(ship.Sector).Port?.Owner == banner);
        var eligible = pair is { Status: not Relation.War, TradeVolume: < 2500 } && aggression > 0 &&
            Of(banner).Credits >= 600 && pressure >= 4.5f && intrusion && armed &&
            strategy.TruceUntilTick[(int)banner] <= State.Tick && !strategy.VassalTributePercent.ContainsKey((int)banner);
        if (!eligible || pair is null)
        {
            strategy.WarWarnings.Remove(banner);
            return;
        }

        if (!strategy.WarWarnings.TryGetValue(banner, out var warning))
        {
            strategy.WarWarnings[banner] = new(State.Tick + 40L * TicksPerSecond, pressure);
            Report($"{Catalog.Faction(banner).Name} demands that armed Freehold ships leave its ports.", NoticeKind.Alert);
            return;
        }
        if (warning.DueAt > State.Tick) return;

        strategy.WarWarnings.Remove(banner);
        pair.Status = Relation.War;
        pair.ChangedAt = State.Tick;
        pair.TradeVolume = 0;
        AdjustStanding(banner, StandingPerWar, "War declared");
        foreach (var ship in State.Ships) ExpireFreight(ship);
        if (Flagship.Docked && !Accessible(Banner.Freehold, Flagship.Sector))
        {
            Flagship.Docked = false;
            Flagship.Position = System.Numerics.Vector2.UnitY * (BerthRadius + 20);
        }
        Report($"{Catalog.Faction(banner).Name} declared war on Freehold.", NoticeKind.Alert);
    }

    private void StepWarExhaustion(StrategicDiplomacyState strategy)
    {
        foreach (var banner in Catalog.Banners)
        {
            if (banner == Banner.Freehold) continue;
            var index = (int)banner;
            if (!Hostile(Banner.Freehold, banner))
            {
                strategy.WarExhaustion[index] = Math.Max(0, strategy.WarExhaustion[index] - 2);
                continue;
            }
            var pressured = State.Sectors.Count(sector => sector.HostileSeconds > 0 && sector.Port?.Owner == banner);
            strategy.WarExhaustion[index] = Math.Min(100, strategy.WarExhaustion[index] + 1 + 2 * pressured);
        }
    }

    private readonly Ship?[] exposedHaulers = new Ship?[Catalog.SectorCount];

    private void StepLaneRaiders(StrategicDiplomacyState strategy)
    {
        if (State.Config?.PeacefulSandbox == true)
        {
            strategy.RaiderWarnings.Clear();
            return;
        }

        Array.Clear(exposedHaulers);
        foreach (var ship in State.Ships)
        {
            if (!EligibleRaiderTarget(ship)) continue;
            var approach = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
            var current = exposedHaulers[approach.Value];
            var value = ValuableCargo(ship.Cargo);
            var currentValue = current is null ? 0 : ValuableCargo(current.Cargo);
            if (current is null || value > currentValue || value == currentValue && ship.Id.Value < current.Id.Value)
                exposedHaulers[approach.Value] = ship;
        }

        var aggression = Math.Clamp(State.Config?.RivalAggression ?? 1f, 0f, 2f);
        foreach (var sector in State.Sectors)
        {
            var key = sector.Id.Value;
            var heat = strategy.RaiderHeat.GetValueOrDefault(key);
            var target = exposedHaulers[key];
            if (target is null && heat == 0f && !strategy.RaiderWarnings.ContainsKey(key)) continue;
            var battery = sector.Port is { Integrity: > 0, Stock.Cells: > 0 } port && port.Has(Facility.Battery);
            var screened = Screened(Banner.Freehold, sector.Id) || sectorFleets[key].Any(ship => ship is
                { Alive: true, Banner: Banner.Freehold, TransitSeconds: 0, Withdrawal: null, CrewUnpaid: false,
                    Order.Duty: Duty.Patrol } && ship.Sector == sector.Id && ship.Crew >= ship.RequiredCrew);
            var security = GetSecurityTier(sector.Id);
            var cargoValue = target is null ? 0 : ValuableCargo(target.Cargo);
            var protection = (battery ? 8f : 0f) + (screened ? 10f : 0f) +
                (security == SecurityTier.CharteredCore ? 5f : 0f);
            var next = Math.Clamp(heat + (target is null ? -3f : aggression * Math.Min(6f, cargoValue * .06f)) -
                protection, 0f, 100f);
            if (next > 0f || heat > 0f) strategy.RaiderHeat[key] = next;

            if (strategy.RaiderWarnings.TryGetValue(key, out var warning))
            {
                var victim = Find(warning.Target);
                if (screened || battery || victim is null || !EligibleRaiderTarget(victim) || HasProtectedPassage(victim, sector.Id) ||
                    (victim.TransitSeconds > 0 ? victim.Next : victim.Sector) != sector.Id ||
                    State.Ships.Any(escort => escort.Order.Ward == victim.Id && AssessWard(escort).Condition == WardCondition.Ready))
                    strategy.RaiderWarnings.Remove(key);
                else if (warning.DueAt <= State.Tick)
                {
                    strategy.RaiderWarnings.Remove(key);
                    strategy.RaiderCooldowns[key] = State.Tick + 45L * TicksPerSecond;
                    strategy.RaiderHeat[key] = Math.Max(0f, next - 50f);
                    Damage(victim, 10, victim.Position, Banner.Cinder);
                    Report($"Raiders struck {victim.Name} on approach to {Spec(sector.Id).Name}.", NoticeKind.Alert);
                }
            }
            else if (target is not null && !HasProtectedPassage(target, sector.Id) && !screened && !battery && aggression > 0f && next >= 70f &&
                strategy.RaiderCooldowns.GetValueOrDefault(key) <= State.Tick)
            {
                strategy.RaiderWarnings[key] = new(target.Id, State.Tick + 8L * TicksPerSecond);
                Report($"Raiders tracking {target.Name} near {Spec(sector.Id).Name}; deploy a lane screen.", NoticeKind.Alert);
            }
        }
    }

    private static bool EligibleRaiderTarget(Ship ship) => ship is
        { Alive: true, Banner: Banner.Freehold, Docked: false, Withdrawal: null } &&
        (ship.Order.Duty == Duty.Haul || ship.Freight is { Phase: FreightPhase.Loaded }) &&
        ValuableCargo(ship.Cargo) >= 20;

    private static int ValuableCargo(Load cargo) =>
        cargo.Ore + cargo.Silica + cargo.Ice + cargo.Alloy * 3 + cargo.Cells * 3 + cargo.Relics * 9;
}
