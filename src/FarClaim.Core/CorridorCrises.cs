using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum CorridorCrisisKind { MeridianTariffSqueeze, CinderRaiderSurge, RatificationStressTest }
public enum CorridorCrisisResponse { TacticalSteel, IndustrialLeverage }
public readonly record struct CorridorCrisisSummary(CorridorCrisisKind Kind, int RequiredClaims, int SecondsLeft,
    bool Resolved, string Status);

public sealed class CorridorCrisisState
{
    public uint TriggeredMask { get; set; }
    public uint ResolvedMask { get; set; }
    public CorridorCrisisKind ActiveKind { get; set; }
    public int RequiredClaims { get; set; }
    public bool HasActive { get; set; }
    public bool ActiveResolved { get; set; }
    public long StartedTick { get; set; }
    public long DeadlineTick { get; set; }
    public int TargetSectorA { get; set; } = -1;
    public int TargetSectorB { get; set; } = -1;
    public int JammedSector { get; set; } = -1;
    public Banner? ContestRival { get; set; }
    public double BeaconBurnAccumulator { get; set; }
    public float[] BorderFriction { get; set; } = new float[4];
    public string Status { get; set; } = "";
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CorridorCrisisState? CorridorCrises { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long RivalPlannerTick { get; set; }
}

public sealed partial class Campaign
{
    public const int CeasefireFee = 150;
    public const int CeasefireTruceSeconds = 60;
    private const int MeridianCargoDuty = 12;
    private const int CrisisQuotaCells = 8;
    private const int CrisisQuotaAlloy = 4;

    public CorridorCrisisSummary? ActiveCorridorCrisis
    {
        get
        {
            if (State.CorridorCrises is not { } state || state.TriggeredMask == 0) return null;
            var bit = 1u << (int)state.ActiveKind;
            var resolved = (state.ResolvedMask & bit) != 0 || state.ActiveResolved;
            var seconds = resolved ? 0 : (int)Math.Max(0L, (state.DeadlineTick - State.Tick + TicksPerSecond - 1) / TicksPerSecond);
            var status = string.IsNullOrWhiteSpace(state.Status)
                ? resolved ? "Resolved." : "Corridor crisis active."
                : state.Status;
            return new(state.ActiveKind, state.RequiredClaims, seconds, resolved, status);
        }
    }

    private void StepCorridorCrises()
    {
        var clock = State.Tick / TicksPerSecond;
        if (State.RivalPlannerTick != State.Tick)
            RunRivals(clock);

        if (State.Config?.CrisisEnabled == false || State.Config?.PeacefulSandbox == true) return;

        var claims = Charter_CountSuppliedClaims();
        if (claims < 7)
        {
            var connected = ConnectedClaims();
            if (connected > claims) claims = connected;
        }
        if (claims >= 3) Charter_TryTriggerCrisis(CorridorCrisisKind.MeridianTariffSqueeze, 1, 3);
        if (claims >= 5) Charter_TryTriggerCrisis(CorridorCrisisKind.CinderRaiderSurge, 2, 5);
        if (claims >= 7 && (State.Progress.CampaignHolds > 0 || State.Progress.Won))
            Charter_TryTriggerCrisis(CorridorCrisisKind.RatificationStressTest, 3, 7);

        if (State.CorridorCrises is not { } state) return;
        Charter_UpdateBorderFriction(state);

        if (state.HasActive && !state.ActiveResolved)
        {
            if (State.Progress.Won && state.ActiveKind == CorridorCrisisKind.RatificationStressTest)
                Charter_ResolveCrisisState(state, "The Far Claim is ratified under pressure.", survived: true);
            else if (State.Tick >= state.DeadlineTick)
                Charter_ResolveCrisisState(state, "The corridor weathered the crisis.", survived: true);
            else
                Charter_ApplyCrisisEffects(state);
        }
    }

    private void Charter_TryTriggerCrisis(CorridorCrisisKind kind, int tier, int requiredClaims)
    {
        var bit = 1u << tier;
        var state = State.CorridorCrises;
        if (state is not null && (state.TriggeredMask & bit) != 0) return;
        state ??= State.CorridorCrises = new();

        if (state.HasActive && !state.ActiveResolved && state.ActiveKind != kind)
        {
            Report($"Corridor crisis {state.ActiveKind} subsides as {kind} escalates.", NoticeKind.Info);
        }

        state.TriggeredMask |= bit;
        state.ActiveKind = kind;
        state.RequiredClaims = requiredClaims;
        state.HasActive = true;
        state.ActiveResolved = (state.ResolvedMask & bit) != 0;
        state.StartedTick = State.Tick;
        state.DeadlineTick = State.Tick + (long)(Charter_CrisisDurationSeconds(kind) * (State.Config?.CrisisStrength ?? 1f) * TicksPerSecond);
        state.TargetSectorA = -1;
        state.TargetSectorB = -1;
        state.JammedSector = -1;
        state.ContestRival = null;
        state.BeaconBurnAccumulator = 0;
        if (state.BorderFriction.Length != 4) state.BorderFriction = new float[4];

        switch (kind)
        {
            case CorridorCrisisKind.MeridianTariffSqueeze:
            {
                state.ContestRival = Banner.Meridian;
                Charter_FindHighestThroughputLane(out var from, out var destination);
                if (FindLane(from, destination, Banner.Freehold, true, out var next, out _))
                    destination = next;
                state.TargetSectorA = from.Value;
                state.TargetSectorB = destination.Value;
                var lane = $"{Catalog.Sector(from).Name}–{Catalog.Sector(destination).Name}";
                state.Status = $"Meridian customs charges {MeridianCargoDuty} cr per loaded crossing of {lane}. Screen either end or negotiate a concession.";
                Report($"CORRIDOR CRISIS: Meridian customs meters cargo on {lane}.", NoticeKind.Alert);
                break;
            }

            case CorridorCrisisKind.CinderRaiderSurge:
            {
                state.ContestRival = Banner.Cinder;
                Charter_FindHighestThroughputLane(out var from, out var to);
                state.TargetSectorA = from.Value;
                state.TargetSectorB = to.Value;
                var jam = Charter_FindFrontierRelayTarget();
                state.JammedSector = jam;
                var jamName = jam >= 0 ? Catalog.Sector(new SectorId(jam)).Name : "frontier relay";
                state.Status = $"Cinder raiding wings target the {Catalog.Sector(from).Name}–{Catalog.Sector(to).Name} hauling lane and jam {jamName}. Intercept with escorts and batteries (Tactical Steel) or pay for screening (Industrial Leverage).";
                Report($"CORRIDOR CRISIS: Cinder Raider Surge — raiders target the {Catalog.Sector(from).Name}–{Catalog.Sector(to).Name} lane and jam {jamName}.", NoticeKind.Alert);
                break;
            }

            case CorridorCrisisKind.RatificationStressTest:
            {
                var rival = Charter_MostRivalrousBanner();
                state.ContestRival = rival;
                state.JammedSector = Charter_FindFrontierRelayTarget();
                var rivalName = Catalog.Faction(rival).Name;
                var target = state.JammedSector >= 0 ? Catalog.Sector(new(state.JammedSector)).Name : "the frontier";
                state.Status = $"Relays discharge 50% faster. {rivalName} jams {target} for 3 seconds every minute after a 30-second warning unless screened.";
                Report($"CORRIDOR CRISIS: Ratification Stress Test — {state.Status}", NoticeKind.Alert);
                break;
            }
        }
    }

    private static int Charter_CrisisDurationSeconds(CorridorCrisisKind kind) => kind switch
    {
        CorridorCrisisKind.MeridianTariffSqueeze => 120,
        CorridorCrisisKind.CinderRaiderSurge => 120,
        _ => 300
    };

    private void Charter_ApplyCrisisEffects(CorridorCrisisState state)
    {
        if (state.ActiveKind is CorridorCrisisKind.CinderRaiderSurge or CorridorCrisisKind.RatificationStressTest)
            Charter_EnsureJammedRelay(state);

        if (state.ActiveKind == CorridorCrisisKind.CinderRaiderSurge && state.JammedSector >= 0 &&
            State.Tick - state.StartedTick >= 40 * TicksPerSecond && State.Endgame is null or { Crisis: CrisisKind.None })
            IgniteFrontierCrisis(CrisisKind.RogueSwarm, new(state.JammedSector));
    }

    public bool IsCorridorContested(SectorId id)
    {
        if (!Valid(id)) return false;
        if (At(id).HostileSeconds > 0) return true;
        if (State.Config?.CrisisEnabled == false || State.Config?.PeacefulSandbox == true ||
            State.CorridorCrises is not { HasActive: true, ActiveResolved: false } state || id.Value != state.JammedSector ||
            State.Tick >= state.DeadlineTick || State.Progress.Won) return false;
        var elapsed = (State.Tick - state.StartedTick) / TicksPerSecond - 30;
        var jammed = state.ActiveKind == CorridorCrisisKind.CinderRaiderSurge ||
            state.ActiveKind == CorridorCrisisKind.RatificationStressTest && elapsed >= 0 && elapsed % 60 < 3;
        return jammed && !Charter_SectorTacticalPresence(id);
    }

    public bool RelayStressActive(SectorId id) =>
        State.Config?.CrisisEnabled != false && State.Config?.PeacefulSandbox != true &&
        State.Progress is { Won: false, CampaignHolds: > 0 } &&
        State.CorridorCrises is { HasActive: true, ActiveResolved: false, ActiveKind: CorridorCrisisKind.RatificationStressTest } state &&
        State.Tick < state.DeadlineTick && At(id).Port?.Owner == Banner.Freehold;

    public int MeridianTransitDuty(SectorId origin, SectorId destination)
    {
        if (State.Config?.CrisisEnabled == false || State.Config?.PeacefulSandbox == true ||
            State.CorridorCrises is not { HasActive: true, ActiveResolved: false, ActiveKind: CorridorCrisisKind.MeridianTariffSqueeze } state ||
            State.Tick >= state.DeadlineTick || !((state.TargetSectorA == origin.Value && state.TargetSectorB == destination.Value) ||
            (state.TargetSectorB == origin.Value && state.TargetSectorA == destination.Value))) return 0;
        return Charter_HasTreatyQuotaWith(Banner.Meridian) || Charter_SectorTacticalPresence(origin) ||
            Charter_SectorTacticalPresence(destination) ? 0 : Math.Min(
                Math.Max(1, (int)Math.Round(MeridianCargoDuty *
                    (1.0 - QuoteStanding(Banner.Meridian).TransitDiscountPercent / 100.0))),
                int.MaxValue - Of(Banner.Meridian).Credits);
    }

    private void CollectMeridianTransitDuty(int duty, SectorId? at = null)
    {
        if (duty <= 0) return;
        Of(Banner.Freehold).Credits -= duty;
        Of(Banner.Meridian).Credits += duty;
        RecordEconomy(EconomyEntryKind.FactionActivity, at ?? Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Faction, duty);
    }

    private int Charter_EnsureJammedRelay(CorridorCrisisState state)
    {
        if (state.JammedSector >= 0)
        {
            var id = new SectorId(state.JammedSector);
            if (Valid(id) && At(id).Port is { Owner: Banner.Freehold, Integrity: > 0 } p && p.Has(Facility.Relay)) return state.JammedSector;
        }
        var replacement = Charter_FindFrontierRelayTarget();
        if (replacement != state.JammedSector && replacement >= 0)
        {
            var target = Catalog.Sector(new SectorId(replacement)).Name;
            state.Status = state.ActiveKind == CorridorCrisisKind.RatificationStressTest
                ? $"Relays discharge 50% faster. The rival pressure now targets {target}."
                : $"Cinder jammers now target {target}. Screen the relay or negotiate a concession.";
            Report(state.Status, NoticeKind.Alert);
        }
        state.JammedSector = replacement;
        return replacement;
    }

    private void Charter_ResolveCrisisState(CorridorCrisisState state, string status, bool survived)
    {
        var bit = 1u << (int)state.ActiveKind;
        state.ResolvedMask |= bit;
        state.ActiveResolved = true;
        state.HasActive = false;
        state.DeadlineTick = State.Tick;
        state.Status = status;
        state.BeaconBurnAccumulator = 0;
        RecordCareerBottleneck(state);

        Report($"Corridor crisis {(survived ? "weathered" : "resolved")}: {state.ActiveKind} — {status}", NoticeKind.Claim);
    }

    public int QuoteCorridorCrisisCost(CorridorCrisisResponse response)
    {
        if (response != CorridorCrisisResponse.IndustrialLeverage) return 0;
        if (State.CorridorCrises is not { HasActive: true } state || state.ActiveResolved) return 0;
        return Charter_PlanCrisisConcession(state, null).Cost;
    }

    private ActionResult ResolveCorridorCrisis(RespondToCrisis cmd)
    {
        if (!Enum.IsDefined(cmd.Response))
            return ActionResult.Reject("Select a valid corridor crisis response.");
        if (State.CorridorCrises is not { HasActive: true } state || state.ActiveResolved)
            return ActionResult.Reject("No active corridor crisis to answer.");

        if (cmd.Sector is { } requested && !Valid(requested))
            return ActionResult.Reject("Select a valid sector for this crisis response.");

        if (cmd.Response == CorridorCrisisResponse.TacticalSteel)
        {
            if (!Charter_HasTacticalCrisisCounter(state, cmd.Sector, out var holdingSector))
                return ActionResult.Reject("Deploy a crewed escort, frigate, capital, prism/stasis hull, or armed battery to contest this crisis.");
            var message = $"Tactical Steel prevails — {Catalog.Sector(holdingSector).Name} screened the corridor.";
            Charter_ResolveCrisisState(state, message, survived: false);
            return ActionResult.Accept(message);
        }

        var plan = Charter_PlanCrisisConcession(state, cmd.Sector);
        if (plan.Blocker is { } blocker)
            return ActionResult.Reject(blocker);
        if (cmd.AcceptedCost is { } accepted && accepted != plan.Cost)
            return ActionResult.Reject("The crisis concession terms changed. Review the current cost.");
        if (plan.Cost > 0 && Credits < plan.Cost)
            return ActionResult.Reject($"Industrial Leverage needs {plan.Cost:N0} cr (have {Credits:N0} cr).");
        if (plan.Cost > int.MaxValue - Of(Charter_CrisisRival(state)).Credits)
            return ActionResult.Reject("The rival treasury cannot receive the concession. Review a physical or tactical response.");

        if (plan.Cost > 0)
        {
            var rival = Charter_CrisisRival(state);
            Of(Banner.Freehold).Credits -= plan.Cost;
            Of(rival).Credits += plan.Cost;
            RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, Banner.Freehold, EconomyAccount.Faction,
                EconomyAccount.Faction, plan.Cost);
        }
        else if (plan.Cells > 0 || plan.Alloy > 0)
        {
            if (!Valid(new SectorId(plan.Sector)) || At(new SectorId(plan.Sector)).Port is not { Owner: Banner.Freehold } quotaPort)
                return ActionResult.Reject("The pledged supply hub is no longer available.");
            var cost = new Load(Cells: plan.Cells, Alloy: plan.Alloy);
            if (!quotaPort.Stock.Covers(cost))
                return ActionResult.Reject("The pledged hub no longer holds the supply quota.");
            quotaPort.Stock -= cost;
            RecordStockFlow(quotaPort, Material.Cells, StockPool.Depot, -plan.Cells);
            RecordStockFlow(quotaPort, Material.Alloy, StockPool.Depot, -plan.Alloy);
            RecordEconomy(EconomyEntryKind.FactionActivity, new SectorId(plan.Sector), Banner.Freehold,
                EconomyAccount.Depot, EconomyAccount.Consumed, material: Material.Cells, units: plan.Cells);
            RecordEconomy(EconomyEntryKind.FactionActivity, new SectorId(plan.Sector), Banner.Freehold,
                EconomyAccount.Depot, EconomyAccount.Consumed, material: Material.Alloy, units: plan.Alloy);
        }

        var resolution = plan.Description;
        Charter_ResolveCrisisState(state, resolution, survived: false);
        return ActionResult.Accept(resolution);
    }

    internal CrisisConcessionPlan? CrisisTerms(SectorId at) =>
        State.CorridorCrises is { HasActive: true, ActiveResolved: false } active
            ? Charter_PlanCrisisConcession(active, at) : null;

    internal readonly record struct CrisisConcessionPlan(int Cost, int Sector, int Cells, int Alloy, string Description,
        string? Blocker);

    private CrisisConcessionPlan Charter_PlanCrisisConcession(CorridorCrisisState state, SectorId? preferredSector)
    {
        var rival = Charter_CrisisRival(state);
        if (Charter_HasTreatyQuotaWith(rival))
            return new(0, -1, 0, 0, $"Industrial Leverage: the bilateral trade treaty with {Catalog.Faction(rival).Name} covers the corridor quota.", null);
        if (state.ActiveKind == CorridorCrisisKind.CinderRaiderSurge && Charter_HasMercenaryScreening())
            return new(0, -1, 0, 0, "Industrial Leverage: Meridian mercenary screening under the trade treaty covers the Cinder raider lane.", null);

        if (Charter_TryFindOversupplyQuotaHub(preferredSector, out var hub))
            return new(0, hub.Value, CrisisQuotaCells, CrisisQuotaAlloy,
                $"Industrial Leverage: {Catalog.Sector(hub).Name} releases an over-supplied {CrisisQuotaCells} Cell / {CrisisQuotaAlloy} Alloy quota to settle the crisis.", null);

        var cost = state.ActiveKind switch
        {
            CorridorCrisisKind.MeridianTariffSqueeze => 150,
            CorridorCrisisKind.CinderRaiderSurge => 180,
            _ => 260
        };
        return new(cost, -1, 0, 0,
            $"Industrial Leverage: paid {cost:N0} cr concession to {Catalog.Faction(rival).Name}.", null);
    }

    private bool Charter_TryFindOversupplyQuotaHub(SectorId? preferred, out SectorId sector)
    {
        sector = default;
        if (preferred is { } choice && Valid(choice) && Charter_HasOversupplyQuotaAt(choice))
        {
            sector = choice;
            return true;
        }
        foreach (var candidate in State.Sectors)
        {
            if (Charter_HasOversupplyQuotaAt(candidate.Id))
            {
                sector = candidate.Id;
                return true;
            }
        }
        return false;
    }

    private bool Charter_HasOversupplyQuotaAt(SectorId id)
    {
        if (!Valid(id) || At(id).Port is not { Owner: Banner.Freehold } port) return false;
        return port.Stock.Cells >= CrisisQuotaCells && port.Stock.Alloy >= CrisisQuotaAlloy;
    }

    private bool Charter_HasMercenaryScreening()
    {
        foreach (var pair in State.Diplomacy)
            if (pair.A == Banner.Freehold && pair.B == Banner.Meridian && pair.Status == Relation.Trade &&
                pair.TradeVolume >= Charter_TreatySupplyQuotaValue / 2)
                return true;
        return false;
    }

    private bool Charter_HasTreatyQuotaWith(Banner banner)
    {
        foreach (var pair in State.Diplomacy)
        {
            if (pair.A != Banner.Freehold || pair.Status != Relation.Trade) continue;
            if (pair.B == banner && pair.TradeVolume >= Charter_TreatySupplyQuotaValue) return true;
        }
        return false;
    }

    private Banner Charter_CrisisRival(CorridorCrisisState state)
    {
        if (state.ContestRival is { } stored && stored != Banner.Freehold && Enum.IsDefined(stored)) return stored;
        if (state.ActiveKind == CorridorCrisisKind.MeridianTariffSqueeze) return Banner.Meridian;
        if (state.ActiveKind == CorridorCrisisKind.CinderRaiderSurge) return Banner.Cinder;
        return Charter_MostRivalrousBanner();
    }

    public SectorId? QuoteTacticalCrisisSector() => State.CorridorCrises is { HasActive: true } state &&
        Charter_HasTacticalCrisisCounter(state, null, out var sector) ? sector : null;

    private bool Charter_HasTacticalCrisisCounter(CorridorCrisisState state, SectorId? requested, out SectorId holdingSector)
    {
        holdingSector = requested ?? default;
        if (requested is { } target)
        {
            if ((target.Value == state.TargetSectorA || target.Value == state.TargetSectorB ||
                target.Value == state.JammedSector) && Charter_SectorTacticalPresence(target))
            {
                holdingSector = target;
                return true;
            }
            return false;
        }

        if (state.JammedSector >= 0 && Charter_SectorTacticalPresence(new SectorId(state.JammedSector)))
        {
            holdingSector = new SectorId(state.JammedSector);
            return true;
        }
        if (state.TargetSectorA >= 0 && Charter_SectorTacticalPresence(new SectorId(state.TargetSectorA)))
        {
            holdingSector = new SectorId(state.TargetSectorA);
            return true;
        }
        if (state.TargetSectorB >= 0 && Charter_SectorTacticalPresence(new SectorId(state.TargetSectorB)))
        {
            holdingSector = new SectorId(state.TargetSectorB);
            return true;
        }
        return false;
    }

    private bool Charter_SectorTacticalPresence(SectorId sector)
    {
        if (!Valid(sector)) return false;
        var local = At(sector);
        if (local.Port is { Owner: Banner.Freehold, Integrity: > 0 } port && port.Has(Facility.Battery))
            return true;
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Sector != sector || ship.TransitSeconds != 0) continue;
            if (ship.Crew < ship.RequiredCrew) continue;
            if (ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital ||
                ship.Fit.Gun is Module.PrismDriver or Module.StasisOrb)
                return true;
        }
        return false;
    }

    private bool Charter_FindHighestThroughputLane(out SectorId from, out SectorId to)
    {
        var weights = new Dictionary<(int, int), int>();
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold) continue;
            if (ship.Freight is { } job)
            {
                AddLaneWeight(weights, job.Terms.Supplier, job.Terms.Destination, Math.Max(1, job.Terms.Units));
                continue;
            }
            if (ship.Shipment is { } shipment)
            {
                AddLaneWeight(weights, shipment.Origin, shipment.Destination, Math.Max(1, shipment.Units));
                continue;
            }
            if (ship.Order.Duty == Duty.Haul && ship.Order.Source != ship.Order.Destination)
                AddLaneWeight(weights, ship.Order.Source, ship.Order.Destination, Math.Max(1, ship.TonsDelivered > 0 ? ship.TonsDelivered : 1));
        }

        var bestWeight = -1;
        (int A, int B) best = (-1, -1);
        foreach (var entry in weights)
        {
            if (entry.Value > bestWeight || entry.Value == bestWeight && (entry.Key.Item1 < best.A || entry.Key.Item1 == best.A && entry.Key.Item2 < best.B))
            {
                bestWeight = entry.Value;
                best = entry.Key;
            }
        }
        if (best.A >= 0 && Valid(new SectorId(best.A)) && Valid(new SectorId(best.B)))
        {
            from = new SectorId(best.A);
            to = new SectorId(best.B);
            return true;
        }

        foreach (var lane in Network.Lanes)
        {
            if (At(lane.A).Controller == Banner.Freehold && At(lane.B).Controller == Banner.Freehold)
            {
                from = lane.A;
                to = lane.B;
                return true;
            }
        }
        foreach (var lane in Network.Lanes)
        {
            if (At(lane.A).Controller == Banner.Freehold || At(lane.B).Controller == Banner.Freehold ||
                At(lane.A).Port?.Owner == Banner.Freehold || At(lane.B).Port?.Owner == Banner.Freehold)
            {
                from = lane.A;
                to = lane.B;
                return true;
            }
        }
        from = Catalog.Home;
        to = Catalog.Home;
        return false;
    }

    private static void AddLaneWeight(Dictionary<(int, int), int> weights, SectorId from, SectorId to, int tons)
    {
        if (!Valid(from) || !Valid(to) || from == to) return;
        var a = Math.Min(from.Value, to.Value);
        var b = Math.Max(from.Value, to.Value);
        weights[(a, b)] = weights.TryGetValue((a, b), out var current) ? current + tons : tons;
    }

    private int Charter_FindFrontierRelayTarget()
    {
        var best = -1;
        var bestHops = int.MinValue;
        var bestSupply = int.MaxValue;
        foreach (var sector in State.Sectors)
        {
            if (sector.Controller != Banner.Freehold) continue;
            if (sector.Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Relay) || port.Integrity <= 0) continue;
            if (sector.Id == Catalog.Home) continue;
            var hops = Network.HopDistance(Catalog.Home, sector.Id);
            if (hops > bestHops || hops == bestHops && port.SupplySeconds < bestSupply ||
                hops == bestHops && port.SupplySeconds == bestSupply && sector.Id.Value < best)
            {
                bestHops = hops;
                bestSupply = port.SupplySeconds;
                best = sector.Id.Value;
            }
        }
        return best;
    }

    private Banner Charter_MostRivalrousBanner()
    {
        var best = Banner.Meridian;
        var bestFriction = float.NegativeInfinity;
        foreach (var banner in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
        {
            var friction = BorderFriction(banner);
            if (Between(Banner.Freehold, banner) == Relation.War) friction += 1.5f;
            if (friction > bestFriction)
            {
                bestFriction = friction;
                best = banner;
            }
        }
        return best;
    }

    public float BorderFriction(Banner banner)
    {
        if (banner == Banner.Freehold || !Enum.IsDefined(banner)) return 0f;
        var friction = Charter_ComputeBorderFriction(banner);
        if (State.CorridorCrises is { } state && state.BorderFriction.Length > (int)banner)
            friction = Math.Max(friction, state.BorderFriction[(int)banner]);
        return Math.Clamp(friction, 0f, 100f);
    }

    private float Charter_ComputeBorderFriction(Banner banner)
    {
        var friction = 0f;

        var adjacent = 0;
        foreach (var sector in State.Sectors)
        {
            if (sector.Controller != banner && sector.Port?.Owner != banner) continue;
            foreach (var neighbor in Network.Neighbors(sector.Id))
            {
                if (!Valid(neighbor)) continue;
                var other = At(neighbor);
                if (other.Controller == Banner.Freehold || other.Port?.Owner == Banner.Freehold) adjacent++;
            }
        }
        friction += Math.Min(6, adjacent) * 0.8f;

        var undercut = 0;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: var owner } port || owner != banner || !port.Has(Facility.Exchange)) continue;
            if (Charter_HasFreeholdSupplyRunTo(sector.Id)) undercut++;
        }
        friction += Math.Min(4, undercut) * 0.6f;

        var armed = 0;
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold) continue;
            if (ship.Hull is not (Hull.Escort or Hull.Frigate or Hull.Capital) &&
                ship.Fit.Gun is not (Module.PrismDriver or Module.StasisOrb)) continue;
            var sector = At(ship.Sector);
            if (sector.Controller == banner || sector.Port?.Owner == banner) armed++;
        }
        friction += Math.Min(5, armed) * 1.1f;

        if (Between(Banner.Freehold, banner) == Relation.War) friction += 2f;
        return Math.Clamp(friction, 0f, 100f);
    }

    private bool Charter_HasFreeholdSupplyRunTo(SectorId destination)
    {
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold) continue;
            if (ship.Order.Duty == Duty.Haul && ship.Order.Destination == destination &&
                ship.Order.Material is Material.Alloy or Material.Cells)
                return true;
            if (ship.Freight is { } job && job.Terms.Destination == destination &&
                job.Terms.Material is Material.Alloy or Material.Cells)
                return true;
            if (ship.Shipment is { Sale: true, Destination: var target } shipment && target == destination &&
                shipment.Material is Material.Alloy or Material.Cells)
                return true;
        }
        return false;
    }

    private void Charter_UpdateBorderFriction(CorridorCrisisState state)
    {
        if (state.BorderFriction.Length != 4) state.BorderFriction = new float[4];
        foreach (var banner in new[] { Banner.Meridian, Banner.Cinder, Banner.Vesper })
        {
            var current = Charter_ComputeBorderFriction(banner);
            var prior = state.BorderFriction[(int)banner];
            var decayed = prior > 0f ? Math.Max(0f, prior - 0.02f) : 0f;
            state.BorderFriction[(int)banner] = Math.Clamp(Math.Max(current, decayed), 0f, 100f);
        }
    }
}
