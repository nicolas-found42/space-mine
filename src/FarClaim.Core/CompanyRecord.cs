using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Persistent company record by branch. Lifetime recognition is kept separate from live capacity:
// the record cites verified settled facts, while current offers still check present assets,
// standing and obligations.
public sealed class CompanyBranchRecord
{
    public int VerifiedServices { get; set; }
    public int Quantity { get; set; }
    public long LastEvidenceTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastExample { get; set; }
    public long LastReceiptId { get; set; }
}

public sealed class CompanyRecordState
{
    public CompanyBranchRecord[] Branches { get; set; } =
        Enumerable.Range(0, 6).Select(_ => new CompanyBranchRecord()).ToArray();
    public int TotalReceipts { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<long>? RecentReceiptIds { get; set; }
}

public readonly record struct CompanyBranchSummary(Branch Branch, int VerifiedServices, int Quantity,
    long LastEvidenceTick, string? LastExample, long LastReceiptId);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CompanyRecordState? CompanyRecord { get; set; }
}

public sealed partial class Campaign
{
    public CompanyRecordState CompanyRecord => State.CompanyRecord ??= new();

    public CompanyBranchSummary CompanySummary(Branch branch)
    {
        var record = State.CompanyRecord?.Branches is { Length: 6 } branches ? branches[(int)branch] : new CompanyBranchRecord();
        return new(branch, record.VerifiedServices, record.Quantity, record.LastEvidenceTick, record.LastExample,
            record.LastReceiptId);
    }

    public IReadOnlyList<CompanyBranchSummary> CompanySummaries()
    {
        var list = new List<CompanyBranchSummary>();
        foreach (var branch in Enum.GetValues<Branch>())
            list.Add(CompanySummary(branch));
        return list;
    }

    public bool CompanyDemonstrated(Branch branch, int minimumServices = 1) =>
        CompanySummary(branch).VerifiedServices >= minimumServices;

    private static Branch? BranchForFact(SettlementFact fact) => fact.Kind switch
    {
        SettlementFactKind.FreightDelivered or SettlementFactKind.LimitFilled => Branch.Transit,
        SettlementFactKind.RefineryBatch or SettlementFactKind.YardCompleted or
            SettlementFactKind.ProjectChanged or SettlementFactKind.SalvageCompleted => Branch.Industry,
        SettlementFactKind.SurveyObserved or SettlementFactKind.DiscoveryVerified => Branch.Prospect,
        SettlementFactKind.CombatResult or SettlementFactKind.RepairCompleted or
            SettlementFactKind.EscortCompleted or SettlementFactKind.RescueCompleted => Branch.Security,
        SettlementFactKind.AgreementChanged or SettlementFactKind.AccessChanged => Branch.Diplomacy,
        SettlementFactKind.PersonnelChanged => Branch.Passage,
        _ => null
    };

    private void ConsumeSettlementFactForBranch(Branch branch, int quantity, string example, long receiptId = 0)
    {
        var record = CompanyRecord;
        if (record.Branches is not { Length: 6 }) record.Branches =
            Enumerable.Range(0, 6).Select(_ => new CompanyBranchRecord()).ToArray();
        var entry = record.Branches[(int)branch] ??= new CompanyBranchRecord();
        entry.VerifiedServices = Math.Min(int.MaxValue, entry.VerifiedServices + 1);
        entry.Quantity = (int)Math.Min(int.MaxValue, (long)entry.Quantity + Math.Max(0, quantity));
        entry.LastEvidenceTick = State.Tick;
        entry.LastExample = example.Length > 160 ? example[..160] : example;
        if (receiptId > 0)
        {
            entry.LastReceiptId = receiptId;
            record.TotalReceipts = Math.Min(int.MaxValue, record.TotalReceipts + 1);
            var ids = record.RecentReceiptIds ??= [];
            ids.Add(receiptId);
            while (ids.Count > 32) ids.RemoveAt(0);
        }
    }

    private void ConsumeSettlementFact(SettlementFact fact)
    {
        RecordDependenceFact(fact);
        ConsumeOpportunityFact(fact);
        if (BranchForFact(fact) is not { } branch) return;
        ConsumeSettlementFactForBranch(branch, fact.Quantity,
            $"{fact.Kind}: {fact.SourceId} ({fact.Quantity} t, {fact.Cost} cr)", fact.Id);
    }

    internal static bool ValidCompanyRecord(CompanyRecordState? record, CampaignState state)
    {
        if (record is null) return true;
        if (record.Branches is not { Length: 6 } || record.TotalReceipts < 0) return false;
        foreach (var branch in record.Branches)
            if (branch is null || branch.VerifiedServices < 0 || branch.Quantity < 0 ||
                branch.LastEvidenceTick < 0 || branch.LastEvidenceTick > state.Tick ||
                branch.LastExample is { Length: > 160 } || branch.LastReceiptId < 0 ||
                branch.LastReceiptId > (state.Facts?.NextFactId ?? 0))
                return false;
        if (record.RecentReceiptIds is { } ids &&
            (ids.Count > 32 || ids.Any(id => id <= 0 || id > (state.Facts?.NextFactId ?? 0)) ||
             ids.Distinct().Count() != ids.Count))
            return false;
        return true;
    }
}
