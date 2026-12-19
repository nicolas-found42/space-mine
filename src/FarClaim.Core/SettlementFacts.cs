using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum SettlementFactKind
{
    FreightDelivered,
    LimitFilled,
    RefineryBatch,
    YardCompleted,
    EscortCompleted,
    RescueCompleted,
    CombatResult,
    RepairCompleted,
    SalvageCompleted,
    SurveyObserved,
    DiscoveryVerified,
    AccessChanged,
    OwnershipChanged,
    ClaimChanged,
    CrisisTransition,
    AgreementChanged,
    PersonnelChanged,
    ProjectChanged,
    SettlementChanged,
    FreightClosed
}

// One verified, settled outcome emitted by the authoritative success path. Readers cite this
// record instead of repeating a transfer, payment or grant. Keys are stable identities used to
// reject duplicate emissions for the same obligation or event.
public sealed class SettlementFact
{
    private string sourceId = "";
    private string actor = "";
    private string receiver = "";
    private string? key;
    private string? detail;

    public long Id { get; set; }
    public long LocalSequence { get; set; }
    public byte Phase { get; set; }
    public SettlementFactKind Kind { get; set; }
    public string SourceId { get => sourceId; set => sourceId = value ?? ""; }
    public string Actor { get => actor; set => actor = value ?? ""; }
    public string Receiver { get => receiver; set => receiver = value ?? ""; }
    public Banner Beneficiary { get; set; }
    public ShipId? Ship { get; set; }
    public OfficerId? Officer { get; set; }
    public SectorId? Origin { get; set; }
    public SectorId? Destination { get; set; }
    public Material? Material { get; set; }
    public int Quantity { get; set; }
    public int Cost { get; set; }
    public long Tick { get; set; }
    public string? Key { get => key; set => key = value; }
    public string? Detail { get => detail; set => detail = value; }
}

public sealed class SettlementFactState
{
    private List<SettlementFact> recent = [];
    private List<string> recentKeys = [];
    private Dictionary<string, long> lastSequence = new(StringComparer.Ordinal);

    public long NextFactId { get; set; }
    public List<SettlementFact> Recent { get => recent; set => recent = value ?? []; }
    public List<string> RecentKeys { get => recentKeys; set => recentKeys = value ?? []; }
    public Dictionary<string, long> LastSequence { get => lastSequence; set => lastSequence = value ?? new(StringComparer.Ordinal); }
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SettlementFactState? Facts { get; set; }
}

public sealed partial class Campaign
{
    public const int MaximumRecentFacts = 192;

    private SettlementFactState FactState => State.Facts ??= new();

    public IReadOnlyList<SettlementFact> RecentFacts =>
        State.Facts is { } facts ? facts.Recent : Array.Empty<SettlementFact>();

    public bool HasFactKey(string key) =>
        State.Facts is { } facts && facts.RecentKeys.Contains(key, StringComparer.Ordinal);

    public SettlementFact? FindFact(long id)
    {
        if (State.Facts is not { } facts) return null;
        foreach (var fact in facts.Recent)
            if (fact.Id == id) return fact;
        return null;
    }

    private static byte FactPhase(SettlementFactKind kind) => kind switch
    {
        SettlementFactKind.RefineryBatch => 1,
        SettlementFactKind.FreightDelivered => 2,
        SettlementFactKind.LimitFilled => 2,
        SettlementFactKind.YardCompleted => 3,
        SettlementFactKind.ProjectChanged => 3,
        SettlementFactKind.ClaimChanged => 4,
        SettlementFactKind.OwnershipChanged => 4,
        SettlementFactKind.AccessChanged => 4,
        SettlementFactKind.EscortCompleted or SettlementFactKind.CombatResult or SettlementFactKind.RescueCompleted => 5,
        SettlementFactKind.SurveyObserved or SettlementFactKind.DiscoveryVerified => 6,
        SettlementFactKind.CrisisTransition => 7,
        SettlementFactKind.AgreementChanged or SettlementFactKind.PersonnelChanged => 8,
        SettlementFactKind.RepairCompleted or SettlementFactKind.SalvageCompleted => 9,
        _ => 9
    };

    private SettlementFact? EmitFact(
        SettlementFactKind kind,
        string sourceId,
        string key,
        string actor = "",
        string receiver = "",
        Banner beneficiary = Banner.Freehold,
        int quantity = 0,
        int cost = 0,
        ShipId? ship = null,
        OfficerId? officer = null,
        SectorId? origin = null,
        SectorId? destination = null,
        Material? material = null,
        string? detail = null)
    {
        if (string.IsNullOrWhiteSpace(sourceId) || string.IsNullOrWhiteSpace(key)) return null;
        var facts = FactState;
        if (facts.RecentKeys.Contains(key, StringComparer.Ordinal))
        {
            if (observer is not null)
                Observe("fact", "duplicate", sourceId, actor, receiver, key, $"tick={State.Tick}", "rejected");
            return null;
        }

        var sequence = facts.LastSequence.TryGetValue(sourceId, out var previous) ? previous + 1 : 1;
        facts.LastSequence[sourceId] = sequence;
        var fact = new SettlementFact
        {
            Id = ++facts.NextFactId,
            LocalSequence = sequence,
            Phase = FactPhase(kind),
            Kind = kind,
            SourceId = sourceId,
            Actor = actor,
            Receiver = receiver,
            Beneficiary = beneficiary,
            Ship = ship,
            Officer = officer,
            Origin = origin,
            Destination = destination,
            Material = material,
            Quantity = quantity,
            Cost = cost,
            Tick = State.Tick,
            Key = key,
            Detail = detail
        };
        facts.Recent.Add(fact);
        facts.RecentKeys.Add(key);
        ConsumeSettlementFact(fact);
        while (facts.Recent.Count > MaximumRecentFacts) facts.Recent.RemoveAt(0);
        while (facts.RecentKeys.Count > MaximumRecentFacts) facts.RecentKeys.RemoveAt(0);
        while (facts.LastSequence.Count > MaximumRecentFacts * 2)
        {
            var oldest = facts.LastSequence.OrderBy(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).First();
            facts.LastSequence.Remove(oldest.Key);
        }
        if (observer is not null)
            Observe("fact", kind.ToString(), sourceId, actor, receiver, key,
                $"tick={State.Tick}", $"id={fact.Id};qty={quantity};cost={cost}");
        return fact;
    }

    private static bool ValidSettlementFacts(SettlementFactState? facts, CampaignState state)
    {
        if (facts is null) return true;
        if (facts.NextFactId < 0 || facts.Recent is null || facts.RecentKeys is null || facts.LastSequence is null ||
            facts.Recent.Count > MaximumRecentFacts || facts.RecentKeys.Count > MaximumRecentFacts ||
            facts.LastSequence.Count > MaximumRecentFacts * 2)
            return false;
        var ids = new HashSet<long>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var lastTick = long.MinValue;
        foreach (var fact in facts.Recent)
        {
            if (fact is null || fact.Id <= 0 || fact.Id > facts.NextFactId || !ids.Add(fact.Id) ||
                fact.LocalSequence <= 0 || fact.Tick < 0 || fact.Tick > state.Tick || fact.Tick < lastTick ||
                string.IsNullOrWhiteSpace(fact.SourceId) || string.IsNullOrWhiteSpace(fact.Key) ||
                !keys.Add(fact.Key) || !Enum.IsDefined(fact.Kind) || !Enum.IsDefined(fact.Beneficiary) ||
                fact.Quantity < 0 || fact.Cost < 0 || fact.SourceId.Length > 96 ||
                fact.Actor.Length > 64 || fact.Receiver.Length > 64 || fact.Key.Length > 160 ||
                fact.Detail is { Length: > 256 } ||
                (fact.Ship is { Value: <= 0 } ship && ship.Value >= state.NextShip) ||
                fact.Officer is { Value: <= 0 } ||
                (fact.Origin is { } origin && !Valid(origin)) ||
                (fact.Destination is { } destination && !Valid(destination)) ||
                (fact.Material is { } material && !Enum.IsDefined(material)))
                return false;
            lastTick = fact.Tick;
        }
        if (facts.RecentKeys.Any(key => string.IsNullOrWhiteSpace(key) || key.Length > 160) ||
            facts.RecentKeys.Count != facts.RecentKeys.Distinct(StringComparer.Ordinal).Count())
            return false;
        if (facts.RecentKeys.Count != facts.Recent.Count)
            return false;
        foreach (var key in facts.RecentKeys)
            if (!keys.Contains(key)) return false;
        foreach (var (source, sequence) in facts.LastSequence)
            if (string.IsNullOrWhiteSpace(source) || source.Length > 96 || sequence <= 0)
                return false;
        return true;
    }
}
