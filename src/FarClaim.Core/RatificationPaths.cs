using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum RatificationPath { SevenClaim, Logistics, TradeAlliance, FrontierDefense }
public sealed record SelectRatificationPath(RatificationPath Path) : Command;
public readonly record struct RatificationTerms(string Name, int HoldSeconds, string Requirement, bool Qualified);

// Tick doubles as the elapsed campaign time. Score and Grade are zero and null on records filed before scoring existed.
public sealed record RatificationRecord(long Tick, RatificationPath Path, int Delivered, int FreightContracts,
    int HullLosses, int Captures, CorridorOffer? Proof, CareerMilestones? Milestones = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Score = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Grade = null);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RatificationPath RatificationPath { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RatificationRecord? RatificationRecord { get; set; }
}

public sealed partial class Campaign
{
    public RatificationTerms QuoteRatification(RatificationPath path)
    {
        var progress = State.Progress;
        return path switch
        {
            RatificationPath.Logistics => new("Logistics Hegemony", 150,
                "Deliver 250 t and operate a supplied Core Depot.", progress.Delivered >= 250 &&
                State.Sectors.Any(s => s.Port is { Owner: Banner.Freehold, IsCoreDepot: true } &&
                    s.Port.Has(Facility.Depot) && s.Controller == Banner.Freehold && HasUncontestedSupply(s.Id))),
            RatificationPath.TradeAlliance => new("Trade Alliance", 120,
                "Maintain two active Trade Treaties and meet both supply quotas.",
                State.Diplomacy.Count(t => t.A == Banner.Freehold && t.Status == Relation.Trade &&
                    t.TradeVolume >= Charter_TreatySupplyQuotaValue) >= 2),
            RatificationPath.FrontierDefense => new("Frontier Defense", 120,
                "Defend five fortified claims and capture a station or neutralize three raiders.",
                Charter_FortifiedCorridorClaims() >= 5 && (progress.Captures > 0 || progress.Defeated >= 3)),
            _ => new("Seven-Claim Charter", Charter_VictoryHoldTarget,
                "One capture, one neutralized hull, or two trade treaties.",
                progress.Defeated > 0 || progress.Treaties >= Charter_VictoryMinTreaties || progress.Captures > 0)
        };
    }

    internal static bool ValidCareerState(CampaignState state)
    {
        if (!ValidCareerMilestones(state.CareerMilestones, state.Tick) || !Enum.IsDefined(state.RatificationPath) || state.RivalPlannerTick < 0 ||
            state.RivalPlannerTick > state.Tick || state.RatificationPath != RatificationPath.SevenClaim &&
            (!state.Progress.RequiresCorridorProof || state.Progress.CampaignHolds >
                (state.RatificationPath == RatificationPath.Logistics ? 150 : 120))) return false;

        static bool ValidEndpoint(int value) => value >= 0 && value < Catalog.SectorCount;
        static bool OptionalEndpoint(int value) => value == -1 || ValidEndpoint(value);

        if (state.RatificationRecord is { } record &&
            (!state.Progress.Won || record.Path != state.RatificationPath || record.Tick < 0 || record.Tick > state.Tick ||
             record.Delivered < 0 || record.FreightContracts < 0 || record.HullLosses < 0 || record.Captures < 0 ||
             !ValidCareerMilestones(record.Milestones, record.Tick) || !ValidRatificationScore(record) ||
             record.Proof is { } proof && (!Enum.IsDefined(proof.Mode) || proof.First == proof.Second ||
                 !ValidEndpoint(proof.First.Value) || !ValidEndpoint(proof.Second.Value)))) return false;

        if (state.FirstSoloRun is { } run &&
            (run.Ship.Value < 1 || run.Ship.Value >= state.NextShip || !Valid(run.Source) || !Valid(run.Destination) ||
             !Enum.IsDefined(run.Material) || run.Units <= 0 || run.FuelHops < 0 || run.WaitingSeconds < 0 ||
             run.BookedSeconds is < 0 or > ShipmentExpirySeconds || run.FuelHops + (long)run.WaitingSeconds > run.BookedSeconds + 1L ||
             run.DeliveredAt < 0 || run.DeliveredAt > state.Tick)) return false;

        if (state.Council is { } council &&
            (!Enum.IsDefined(council.FirstLicense) || council.OriginalFreightCount < 0 ||
             council.OriginalFreightCount > state.LatestFreightId ||
             (council.FirstLicense == CouncilLicense.SurveyAuthority ? !council.SurveyAuthority : !council.BondedFreight)))
            return false;

        if (state.CharterRewards is { } rewards &&
            (rewards.Claims is null || rewards.Claims.Count > Charters.Count || (rewards.CompletedPostingMask & ~7u) != 0 ||
             rewards.FeederTons is < 0 or > Charter_FeederThreshold ||
             rewards.SquadronTons is < 0 or > Charter_ConvoyThreshold ||
             rewards.DeliveredFreightIds is null || rewards.DeliveredFreightIds.Count > state.LatestFreightId ||
             rewards.FulfilledFreightCount is { } count &&
                 (count < 0 || count > state.LatestFreightId || rewards.DeliveredFreightIds.Count != 0) ||
             rewards.Claims.Any(c => c is null || c.Award < 0 || c.Award >= Charters.Count || !Enum.IsDefined(c.Kind) ||
                 c.Tick < 0 || c.Tick > state.Tick || c.Cash < 0 || c.Kind != CharterRewardKind.Cash && c.Cash != 0 ||
                 c.Label is null || c.Label.Length > 192 || (state.Progress.Settled & (1UL << c.Award)) == 0 ||
                 c.OfficerId is { Value: <= 0 } ||
                 c.OfficerId is { } officer && state.Governance is not null &&
                     (officer.Value > state.Governance.NextOfficerId ||
                      !state.Governance.Officers.Any(o => o is not null && o.Id == officer)) ||
                 c.GrantedRole is { } grantedRole && !Enum.IsDefined(grantedRole) ||
                 c.GrantedTrait is { } grantedTrait && !Enum.IsDefined(grantedTrait) ||
                 c.HubSector is { Value: < 0 } ||
                 c.HubSector is { } hub && hub.Value >= state.Sectors.Count) ||
             rewards.Claims.Select(c => c.Award).Distinct().Count() != rewards.Claims.Count ||
             rewards.DeliveredFreightIds.Any(id => id <= 0 || id > state.LatestFreightId) ||
             rewards.DeliveredFreightIds.Distinct().Count() != rewards.DeliveredFreightIds.Count)) return false;

        if (state.CorridorCrises is not { } crisis) return true;
        return (crisis.TriggeredMask & ~14u) == 0 && (crisis.ResolvedMask & ~7u) == 0 &&
            (crisis.ResolvedMask & ~(crisis.TriggeredMask >> 1)) == 0 && Enum.IsDefined(crisis.ActiveKind) &&
            (!crisis.HasActive || !crisis.ActiveResolved && (crisis.TriggeredMask & (2u << (int)crisis.ActiveKind)) != 0) &&
            crisis.RequiredClaims is 0 or 3 or 5 or 7 &&
            crisis.StartedTick >= 0 && crisis.StartedTick <= state.Tick && crisis.DeadlineTick >= crisis.StartedTick &&
            crisis.DeadlineTick - crisis.StartedTick <= 300L * TicksPerSecond &&
            OptionalEndpoint(crisis.TargetSectorA) && OptionalEndpoint(crisis.TargetSectorB) &&
            OptionalEndpoint(crisis.JammedSector) &&
            (crisis.ContestRival is null || crisis.ContestRival != Banner.Freehold && Enum.IsDefined(crisis.ContestRival.Value)) &&
            double.IsFinite(crisis.BeaconBurnAccumulator) && crisis.BeaconBurnAccumulator is >= 0 and <= 4 &&
            crisis.BorderFriction is { Length: 4 } && crisis.BorderFriction.All(f => float.IsFinite(f) && f is >= 0 and <= 100) &&
            crisis.Status is { Length: <= 512 };
    }

    private ActionResult ExecuteRatificationPath(SelectRatificationPath command)
    {
        if (!Enum.IsDefined(command.Path)) return ActionResult.Reject("Select a valid ratification path.");
        if (State.Progress.Won || State.Progress.CampaignHolds > 0)
            return ActionResult.Reject("The ratification path is sealed while a hold or recorded victory is in force.");
        if (State.RatificationPath == command.Path)
            return ActionResult.Reject("This ratification path is already selected.");

        State.RatificationPath = command.Path;
        State.Progress.RequiresCorridorProof = true;
        ResetCorridorWitness();
        var terms = QuoteRatification(command.Path);
        return ActionResult.Accept($"{terms.Name} selected. {terms.Requirement} Sustain physical corridor proof for {terms.HoldSeconds}s.");
    }
}
