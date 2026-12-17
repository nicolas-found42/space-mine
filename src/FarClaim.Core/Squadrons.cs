using System.Text.Json.Serialization;

namespace FarClaim.Core;

public readonly record struct SquadronId(int Value)
{
    public int CompareTo(SquadronId other) => Value.CompareTo(other.Value);
}

public sealed class SquadronTemplate
{
    private string name = "";
    private Dictionary<Hull, int> targetHulls = [];
    private List<ShipId> members = [];

    public SquadronId Id { get; set; }
    public Insignia Crest { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Hull, Fitting>? Replacements { get; set; }
    public string Name { get => name; set => name = value ?? ""; }
    public SectorId HomeYard { get; set; }
    public Order StandingOrder { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfficerId? LeadOfficer { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TrainReserve { get; set; }
    public Dictionary<Hull, int> TargetHulls { get => targetHulls; set => targetHulls = value ?? []; }
    public List<ShipId> Members { get => members; set => members = value ?? []; }
}

public readonly record struct OutlinerSquadron(SquadronId Id, string Name, int ActiveMembers, int TargetCount, int Queued, Duty Duty);
public readonly record struct OutlinerShip(ShipId Id, string Name, Hull Hull, SectorId Sector, Duty Duty, string Status, bool NeedsAttention);
public readonly record struct OutlinerRelay(SectorId Sector, string Name, int SupplySeconds, bool Critical, int IntegrityPercent);
public sealed record OutlinerSnapshot(
    IReadOnlyList<OutlinerSquadron> Squadrons,
    IReadOnlyList<OutlinerShip> Ships,
    IReadOnlyList<OutlinerRelay> Relays,
    IReadOnlyList<string> Alerts,
    bool AutoResumeWithdrawals);

public sealed partial class Campaign
{
    public SquadronTemplate? FindSquadron(SquadronId id)
    {
        if (State.Squadrons is null) return null;
        foreach (var squad in State.Squadrons)
            if (squad.Id == id) return squad;
        return null;
    }

    public int SquadronQueuedCount(SquadronId id, Hull? hull = null)
    {
        var count = 0;
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold, Build: { Buyer: Banner.Freehold, Squadron: { } squadId } build } &&
                squadId == id && (hull is null || build.Hull == hull.Value))
                count += 1 + build.ExtraCopies;
        return count;
    }

    public OutlinerSnapshot GetOutlinerSnapshot()
    {
        var squadrons = new List<OutlinerSquadron>();
        if (State.Squadrons is { Count: > 0 } list)
        {
            foreach (var squad in list)
            {
                var alive = 0;
                foreach (var memberId in squad.Members)
                    if (Find(memberId) is { Alive: true, Banner: Banner.Freehold }) alive++;
                var target = 0;
                foreach (var kv in squad.TargetHulls)
                    if (kv.Value > 0) target += kv.Value;
                squadrons.Add(new(squad.Id, squad.Name, alive, target, SquadronQueuedCount(squad.Id), squad.StandingOrder.Duty));
            }
        }

        var ships = new List<OutlinerShip>();
        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == State.Flagship) continue;
            var attention = ship.Withdrawal is not null || ship.Fuel == 0 || ship.HitPoints < ship.MaximumHull * 0.5f ||
                ship.Crew < ship.RequiredCrew || ship.CrewUnpaid || ship.Voyage == Voyage.Waiting && ship.Order.StockTarget == 0 && !ExpectedAutonomyWait(ship);
            ships.Add(new(ship.Id, ship.Name, ship.Hull, ship.Sector, ship.Order.Duty, ship.Status, attention));
        }

        var relays = new List<OutlinerRelay>();
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Relay)) continue;
            var pct = port.MaximumIntegrity > 0 ? Math.Clamp((int)MathF.Round(port.Integrity * 100f / port.MaximumIntegrity), 0, 100) : 0;
            relays.Add(new(sector.Id, Catalog.Sector(sector.Id).Name, port.SupplySeconds, HasCriticalRelayReserve(sector.Id), pct));
        }

        var alerts = new List<string>();
        foreach (var notice in State.Log)
        {
            if (notice.Kind == NoticeKind.Alert && State.Tick - notice.Tick <= 20 * TicksPerSecond)
                alerts.Add(notice.Text);
            if (alerts.Count >= 4) break;
        }

        return new(squadrons, ships, relays, alerts, State.AutoResumeWithdrawals);
    }

    private ActionResult CreateSquadronTemplate(CreateSquadron cmd)
    {
        var trimmed = (cmd.Name ?? "").Trim();
        if (trimmed.Length == 0 || trimmed.Length > 32)
            return ActionResult.Reject("Squadron name must be 1 to 32 characters.");
        if (!Valid(cmd.HomeYard) || At(cmd.HomeYard).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Shipyard))
            return ActionResult.Reject("Select an owned shipyard as the squadron home yard.");
        if (!Valid(cmd.StandingOrder.Source) || !Valid(cmd.StandingOrder.Destination) ||
            cmd.StandingOrder.Duty == Duty.Found || RefineShapeBlocker(cmd.StandingOrder) is not null ||
            cmd.StandingOrder is { Duty: Duty.Haul } haul && haul.Source == haul.Destination ||
            cmd.StandingOrder.StockTarget is < 0 or > 250 ||
            cmd.StandingOrder.StockTarget > 0 && cmd.StandingOrder.Duty != Duty.Haul)
            return ActionResult.Reject("Select a valid reusable standing order for the squadron.");
        if (cmd.TargetCount < 1 || cmd.TargetCount > 12)
            return ActionResult.Reject("Target hull count must be between 1 and 12.");

        State.Squadrons ??= [];
        var id = new SquadronId(++State.NextSquadronId);
        var squad = new SquadronTemplate
        {
            Id = id,
            Name = trimmed,
            HomeYard = cmd.HomeYard,
            StandingOrder = cmd.StandingOrder,
            TargetHulls = new Dictionary<Hull, int> { [cmd.TargetHull] = cmd.TargetCount }
        };
        State.Squadrons.Add(squad);
        return ActionResult.Accept($"Squadron '{trimmed}' created ({cmd.TargetCount}x {Catalog.Ship(cmd.TargetHull).Name}).");
    }

    private ActionResult AssignSquadronLead(AssignSquadronLead cmd)
    {
        if (FindSquadron(cmd.Squadron) is not { } squad) return ActionResult.Reject("Squadron not found.");
        if (FindOfficer(cmd.Officer) is not { } officer || officer.Role != OfficerRole.Captain)
            return ActionResult.Reject("Select a Captain to lead the squadron.");
        if (officer.Level < OfficerMentorMinimumLevel)
            return ActionResult.Reject($"{officer.Name} needs level {OfficerMentorMinimumLevel} before leading a wing.");
        if (officer.AssignedShip is not { } shipId || !squad.Members.Contains(shipId) ||
            Find(shipId) is not { Alive: true, Banner: Banner.Freehold })
            return ActionResult.Reject("The lead Captain must be posted to a living squadron ship.");
        if (Campaign.CertificateFor(squad.StandingOrder.Duty) is { } need && !CustomerHasCertificateSafe(officer, need))
            return ActionResult.Reject($"{officer.Name} needs a {CertificateLabel(need)} certification for this squadron duty.");
        squad.LeadOfficer = officer.Id;
        squad.TrainReserve = cmd.TrainReserve;
        RecordOfficerMemory(officer, "Wing lead", $"Leads squadron {squad.Name}.", 2,
            $"lead:{officer.Id.Value}:{squad.Id.Value}:{State.Tick}");
        return ActionResult.Accept(cmd.TrainReserve
            ? $"{officer.Name} leads '{squad.Name}' and trains its reserve crews."
            : $"{officer.Name} leads squadron '{squad.Name}'.");
    }

    private static bool CustomerHasCertificateSafe(Officer officer, CaptainCertificate need) =>
        officer is { Role: OfficerRole.Captain } && CertifiedFor(officer, need);

    private void StepSquadronLeads()
    {
        if (State.Squadrons is not { Count: > 0 } squadrons) return;
        foreach (var squad in squadrons)
        {
            if (squad.LeadOfficer is not { } leadId) continue;
            var officer = FindOfficer(leadId);
            if (officer is { Role: OfficerRole.Captain, AssignedShip: { } ship } &&
                squad.Members.Contains(ship) && Find(ship) is { Alive: true, Banner: Banner.Freehold })
            {
                if (squad.TrainReserve)
                    CreditOfficerTaskCore(officer, OfficerTask.Training,
                        $"reserve:{squad.Id.Value}:{State.Tick / (10 * TicksPerSecond)}", 1,
                        $"Trained reserve crews for {squad.Name}");
                continue;
            }
            squad.LeadOfficer = null;
            if (officer is not null)
                RecordOfficerMemory(officer, "Lead lost", $"No longer leads squadron {squad.Name}.", -1,
                    $"lead-loss:{officer.Id.Value}:{squad.Id.Value}:{State.Tick}");
            Report($"Squadron '{squad.Name}' lost its lead officer and needs an eligible replacement.", NoticeKind.Alert);
        }
    }

    private ActionResult AssignShipToSquadron(AssignToSquadron cmd)
    {
        var squad = FindSquadron(cmd.Squadron);
        if (squad is null) return ActionResult.Reject("Squadron not found.");
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship || ship.Id == State.Flagship)
            return ActionResult.Reject("Select a living Freehold crew ship.");

        if (ship.Order != squad.StandingOrder)
        {
            var ordered = OrderShip(ship.Id, squad.StandingOrder);
            if (!ordered.Ok) return ordered;
        }
        if (State.Squadrons is not null)
            foreach (var other in State.Squadrons)
                other.Members.Remove(ship.Id);

        if (!squad.Members.Contains(ship.Id))
            squad.Members.Add(ship.Id);
        return ActionResult.Accept($"{ship.Name} assigned to squadron '{squad.Name}'.");
    }

    private ActionResult ReinforceSquadronTemplate(ReinforceSquadron cmd)
    {
        var squad = FindSquadron(cmd.Squadron);
        if (squad is null) return ActionResult.Reject("Squadron not found.");

        squad.Members.RemoveAll(id => Find(id) is not { Alive: true, Banner: Banner.Freehold });

        var queued = 0;
        var needed = 0;
        foreach (var (hull, target) in squad.TargetHulls)
        {
            if (target <= 0) continue;
            var have = 0;
            foreach (var memberId in squad.Members)
                if (Find(memberId) is { Alive: true } m && m.Hull == hull) have++;
            var inYard = SquadronQueuedCount(squad.Id, hull);
            var deficit = Math.Max(0, target - have - inYard);
            needed += deficit;
            for (var i = 0; i < deficit; i++)
            {
                var yard = FindIdleOwnedYardForHull(squad.HomeYard, hull);
                if (yard is null) break;
                Fitting? pattern = squad.Replacements?.TryGetValue(hull, out var plan) == true ? plan : null;
                var result = QueueYardHull(Banner.Freehold, hull, yard.Value, squad.Id, pattern);
                if (!result.Ok) break;
                queued++;
            }
        }

        if (needed == 0)
            return ActionResult.Reject($"Squadron '{squad.Name}' is already at full strength.");
        if (queued == 0)
            return ActionResult.Reject($"No idle owned shipyard can build missing hulls for '{squad.Name}'.");
        return ActionResult.Accept($"Queued {queued} reinforcement hull(s) for squadron '{squad.Name}'.");
    }

    private SectorId? FindIdleOwnedYardForHull(SectorId preferred, Hull hull)
    {
        SectorId? best = null;
        var bestHops = int.MaxValue;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, Build: null, Integrity: > 0 } port || !port.Has(Facility.Shipyard)) continue;
            if (hull == Hull.Frigate && port.Level < 2 || hull == Hull.Capital && port.Level < 3) continue;
            if (sector.Id == preferred) return preferred;
            if (FindLane(preferred, sector.Id, Banner.Freehold, false, out _, out var hops) && hops < bestHops)
            {
                best = sector.Id;
                bestHops = hops;
            }
        }
        return best;
    }

    private void OnSquadronHullLaunched(SquadronId squadronId, Ship ship)
    {
        var squad = FindSquadron(squadronId);
        if (squad is null || ship.Banner != Banner.Freehold) return;
        if (!squad.Members.Contains(ship.Id))
            squad.Members.Add(ship.Id);
        var missingCrew = Math.Max(0, ship.RequiredCrew - ship.Crew);
        if (missingCrew > 0)
            Hire(ship.Id, missingCrew);
        if (ship.Crew >= ship.RequiredCrew)
        {
            var order = squad.StandingOrder;
            if (order.Ward is { } ward && (!CanEscort(ship) || !CanWard(ship, Find(ward))))
                order = order with { Ward = null };
            if (ship.Order == order || OrderShip(ship.Id, order).Ok)
                ship.Status = $"Reinforcing {squad.Name}";
        }
    }

    private ActionResult ToggleAutoResumeWithdrawals(bool enabled)
    {
        State.AutoResumeWithdrawals = enabled;
        return ActionResult.Accept(enabled
            ? "Withdrawn Freehold ships will auto-repair and resume standing orders."
            : "Withdrawn Freehold ships will wait at the yard for manual resume.");
    }
}
