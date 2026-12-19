using System.IO;
using System.Text.Json.Serialization;
namespace FarClaim.Core;

public readonly record struct OfficerId(int Value)
{
    public int CompareTo(OfficerId other) => Value.CompareTo(other.Value);
}

public enum OfficerRole { Captain, StationChief }
public enum OfficerTrait { PrecisionCutter, ConvoyRunner, SiegeBreaker, ChiefMetallurgist, GunneryChief, Quartermaster }

public sealed record OfficerReassignmentPreview(
    OfficerId Officer,
    string Name,
    OfficerRole CurrentRole,
    OfficerTrait Trait,
    OfficerRole ProposedRole,
    ShipId? VacatedShip,
    SectorId? VacatedSector,
    string Reason,
    string Benefit,
    string Blocker);

// One shared rule for award quotes, grants, recruitment and legacy reassignment. Every trait must
// have a real consumer in the role it is paired with.
public static class OfficerAssignmentRules
{
    public static bool TraitWorksInRole(OfficerTrait trait, OfficerRole role) => trait switch
    {
        OfficerTrait.PrecisionCutter or OfficerTrait.ConvoyRunner or OfficerTrait.SiegeBreaker or OfficerTrait.GunneryChief =>
            role == OfficerRole.Captain,
        OfficerTrait.ChiefMetallurgist => role == OfficerRole.StationChief,
        OfficerTrait.Quartermaster => true,
        _ => false
    };

    public static OfficerRole PreferredRole(OfficerTrait trait) => trait switch
    {
        OfficerTrait.ChiefMetallurgist => OfficerRole.StationChief,
        OfficerTrait.Quartermaster => OfficerRole.StationChief,
        _ => OfficerRole.Captain
    };

    public static string Assignment(OfficerTrait trait, OfficerRole role) => trait switch
    {
        OfficerTrait.ChiefMetallurgist when role == OfficerRole.StationChief => "Station Chief at a supplied Freehold refinery",
        OfficerTrait.Quartermaster when role == OfficerRole.StationChief => "Station Chief at a supplied Freehold port",
        OfficerTrait.Quartermaster => "Captain of a Freehold ship",
        OfficerTrait.PrecisionCutter => "Captain of a Freehold mining ship",
        OfficerTrait.ConvoyRunner => "Captain of a Freehold freighter",
        OfficerTrait.SiegeBreaker => "Captain of a Freehold assault ship",
        OfficerTrait.GunneryChief => "Captain of a Freehold armed ship",
        _ => "Freehold post"
    };

    public static string Benefit(OfficerTrait trait, OfficerRole role, int level = 1)
    {
        var effective = Math.Clamp(level, 1, 5);
        return trait switch
        {
            OfficerTrait.ChiefMetallurgist when role == OfficerRole.StationChief =>
                $"+{Math.Round((0.18f + 0.04f * effective) * 100)}% refinery batch output while supplied",
            OfficerTrait.Quartermaster when role == OfficerRole.StationChief =>
                "+1 fuel hop per cell at this port",
            OfficerTrait.Quartermaster => "+1 fuel hop per cell when resupplying",
            OfficerTrait.PrecisionCutter => $"+{Math.Round((0.15f + 0.05f * effective) * 100)}% extraction yield",
            OfficerTrait.ConvoyRunner => $"+{Math.Round((0.10f + 0.02f * effective) * 100)}% transit speed",
            OfficerTrait.SiegeBreaker => $"+{Math.Round((0.15f + 0.04f * effective) * 100)}% boarding and siege strength",
            OfficerTrait.GunneryChief => $"+{Math.Round((0.10f + 0.02f * effective) * 100)}% gun output",
            _ => "No posted benefit"
        };
    }
}
public enum DoctrineBranch { Extraction, Logistics, Security, Diplomacy }
public enum OperatingPolicy { Balanced, QuotaOverdrive, HullConservation, HazardPay, LeanMargins }
public enum ExecutiveDirective { EmergencyOverclock, RequisitionConvoy, DeepScanSweep }
public sealed record SetFlagshipAutoRepair(bool Enabled) : Command;

public sealed partial class Officer
{
    private string name = "";
    public OfficerId Id { get; set; }
    public string Name { get => name; set => name = value ?? ""; }
    public OfficerRole Role { get; set; }
    public OfficerTrait Trait { get; set; }
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    public int Loyalty { get; set; } = 75;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CaptainDeliveryRecord QualifyingDeliveries { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CaptainDeliveryEvidence>? DeliveryHistory { get; set; }
    public ShipId? AssignedShip { get; set; }
    public SectorId? AssignedSector { get; set; }
}

public sealed class CompanyGovernance
{
    public int NextOfficerId { get; set; }
    public List<Officer> Officers { get; set; } = [];
    public int OperationalData { get; set; }
    public int RespecDebt { get; set; }
    public int[] DoctrineRanks { get; set; } = new int[4];
    public OperatingPolicy Policy { get; set; }
    public long PolicyChangedAt { get; set; }
    public int CharterAuthority { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FlagshipAutoRepair { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FlagshipAutoRepairAttemptAt { get; set; }
}

public sealed partial class Campaign
{
    public const int OfficerRecruitCost = 220;
    public const int DirectiveAuthorityCost = 20;
    public const int MaxDoctrineRank = 5;

    public CompanyGovernance Governance => State.Governance ??= new();

    public Officer? FindOfficer(OfficerId id)
    {
        if (State.Governance is null) return null;
        foreach (var o in State.Governance.Officers)
            if (o.Id == id) return o;
        return null;
    }

    public int GetDoctrineRank(DoctrineBranch branch) =>
        State.Governance is { DoctrineRanks: { Length: >= 4 } ranks } ? ranks[(int)branch] : 0;

    public Officer? CaptainOf(Ship ship) =>
        State.Governance?.Officers.Find(officer => officer.AssignedShip == ship.Id);

    private float CaptainSkill(Ship ship, OfficerTrait trait, float bonus)
    {
        var captain = CaptainOf(ship);
        return captain is { Loyalty: >= 30 } && captain.Trait == trait ? bonus + captain.Level * 0.02f : 0f;
    }

    private float CompanyGunMultiplier(Ship ship) => ship.Banner == Banner.Freehold
        ? (1f + 0.06f * GetDoctrineRank(DoctrineBranch.Security) + CaptainSkill(ship, OfficerTrait.GunneryChief, 0.1f)) *
            StoresOutputFactor(ship)
        : 1f;

    private float CompanySiegeMultiplier(Ship ship) => ship.Banner == Banner.Freehold
        ? 1f + CaptainSkill(ship, OfficerTrait.SiegeBreaker, 0.15f) : 1f;

    private int CompanyCrewCut(Ship ship) =>
        Math.Max(1, (int)MathF.Round(CrewCut(ship) * CompanyExtractionMultiplier(ship)));

    private float CompanyExtractionMultiplier(Ship ship)
    {
        if (ship.Banner != Banner.Freehold) return 1f;
        var policy = State.Governance?.Policy == OperatingPolicy.QuotaOverdrive ? 1.25f : 1f;
        var doctrine = 1f + 0.10f * GetDoctrineRank(DoctrineBranch.Extraction);
        return OfficerYieldMultiplier(ship) * doctrine * policy * StoresOutputFactor(ship);
    }

    public int FuelHopsPerCell(Ship ship, SectorId port)
    {
        if (ship.Banner != Banner.Freehold || At(port).Port is not { Owner: Banner.Freehold }) return 12;
        var captain = CaptainOf(ship);
        var chief = State.Governance?.Officers.Find(officer => officer.AssignedSector == port);
        return captain is { Trait: OfficerTrait.Quartermaster, Loyalty: >= 30 } ||
            chief is { Trait: OfficerTrait.Quartermaster, Loyalty: >= 30 } ? 13 : 12;
    }

    private int CompanyTransitTime(Ship ship, int seconds)
    {
        if (ship.Banner != Banner.Freehold) return seconds;
        var bonus = 0.08f * GetDoctrineRank(DoctrineBranch.Logistics) + CaptainSkill(ship, OfficerTrait.ConvoyRunner, 0.1f);
        var stores = ShortOfStores(ship) ? ShortStoresLaneTime : 1f;
        return Math.Max(1, (int)MathF.Round(seconds * (1f - bonus) * stores));
    }

    private float CompanyHullDamageFactor(Ship ship) => ship.Banner != Banner.Freehold ? 1f :
        State.Governance?.Policy switch
        {
            OperatingPolicy.HullConservation => 0.8f,
            OperatingPolicy.QuotaOverdrive => 1.15f,
            _ => 1f
        };

    public float OfficerYieldMultiplier(Ship ship)
    {
        if (State.Governance is null) return 1f;
        foreach (var o in State.Governance.Officers)
        {
            if (o.AssignedShip != ship.Id) continue;
            if (o.Loyalty < 30) return 0.75f;
            var bonus = o.Trait == OfficerTrait.PrecisionCutter ? 0.15f + 0.05f * o.Level : 0.05f * o.Level;
            return 1f + bonus;
        }
        return 1f;
    }

    public float OfficerRefineryMultiplier(SectorId sector)
    {
        if (State.Governance is null) return 1f;
        foreach (var o in State.Governance.Officers)
        {
            if (o.AssignedSector != sector) continue;
            if (o.Loyalty < 30) return 0.75f;
            var bonus = o.Trait == OfficerTrait.ChiefMetallurgist ? 0.18f + 0.04f * o.Level : 0.04f * o.Level;
            return 1f + bonus;
        }
        return 1f;
    }

    public void AwardOperationalData(int amount)
    {
        if (amount <= 0) return;
        var gov = Governance;
        if (gov.RespecDebt > 0)
        {
            var paid = Math.Min(gov.RespecDebt, amount);
            gov.RespecDebt -= paid;
            amount -= paid;
        }
        gov.OperationalData = (int)Math.Min(int.MaxValue, (long)gov.OperationalData + amount);
    }

    private ActionResult HireOfficer(RecruitOfficer cmd)
    {
        var trimmed = (cmd.Name ?? "").Trim();
        if (trimmed.Length == 0 || trimmed.Length > 32)
            return ActionResult.Reject("Officer name must be 1 to 32 characters.");
        if (!OfficerAssignmentRules.TraitWorksInRole(cmd.Trait, cmd.Role))
            return ActionResult.Reject(
                $"{cmd.Trait} has no effect as a {cmd.Role}. Post it as a {OfficerAssignmentRules.PreferredRole(cmd.Trait)}: " +
                $"{OfficerAssignmentRules.Assignment(cmd.Trait, OfficerAssignmentRules.PreferredRole(cmd.Trait))} — " +
                $"{OfficerAssignmentRules.Benefit(cmd.Trait, OfficerAssignmentRules.PreferredRole(cmd.Trait))}.");
        if (State.Governance?.Officers.Any(officer => string.Equals(officer.Name, trimmed, StringComparison.OrdinalIgnoreCase)) == true)
            return ActionResult.Reject("An officer already uses that name.");
        if (Credits < OfficerRecruitCost)
            return ActionResult.Reject($"Recruiting an officer requires {OfficerRecruitCost} cr.");

        Of(Banner.Freehold).Credits -= OfficerRecruitCost;
        PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, OfficerRecruitCost);
        var gov = Governance;
        var officer = new Officer
        {
            Id = new(++gov.NextOfficerId),
            Name = trimmed,
            Role = cmd.Role,
            Trait = cmd.Trait,
            Level = 1,
            Loyalty = 75
        };
        InitializeOfficerProfile(officer, Banner.Freehold, Catalog.Home);
        gov.Officers.Add(officer);
        return ActionResult.Accept($"Recruited {cmd.Role} {trimmed} ({cmd.Trait}).");
    }

    private ActionResult PostOfficer(AssignOfficer cmd)
    {
        var officer = FindOfficer(cmd.Officer);
        if (officer is null) return ActionResult.Reject("Officer not found.");

        if (cmd.Ship is null && cmd.Sector is null)
        {
            if (officer.AssignedShip is { } previousShip && Find(previousShip) is { } left)
                RecordOfficerMemory(officer, "Relieved", $"Left {left.Name} and returned to the roster.", 0, $"roster:{officer.Id.Value}:{State.Tick}");
            officer.AssignedShip = null;
            officer.AssignedSector = null;
            return ActionResult.Accept($"{officer.Name} returned to the officer roster.");
        }

        if (officer.Role == OfficerRole.Captain)
        {
            if (cmd.Ship is not { } shipId || Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
                return ActionResult.Reject("Select a living Freehold ship for a Captain.");
            var displaced = CaptainOf(ship);
            if (displaced is not null && displaced.Id != officer.Id)
                RecordOfficerMemory(displaced, "Reassignment", $"Replaced on {ship.Name} by {officer.Name}.", -2,
                    $"replace:{displaced.Id.Value}:{officer.Id.Value}:{State.Tick}");
            ReleaseCaptain(shipId);
            officer.AssignedShip = shipId;
            officer.AssignedSector = null;
            RecordOfficerMemory(officer, "Posted", $"Assigned to {ship.Name}.", 1, $"post:{officer.Id.Value}:{ship.Id.Value}:{State.Tick}");
            return ActionResult.Accept($"Captain {officer.Name} assigned to {ship.Name}.");
        }
        else
        {
            if (cmd.Sector is not { } sectorId || !Valid(sectorId) || At(sectorId).Port is not { Owner: Banner.Freehold })
                return ActionResult.Reject("Select an owned Freehold port for a Station Chief.");
            foreach (var stationed in Governance.Officers)
                if (stationed.AssignedSector == sectorId && stationed.Id != officer.Id)
                    RecordOfficerMemory(stationed, "Reassignment", $"Replaced at {Catalog.Sector(sectorId).Name} by {officer.Name}.", -2,
                        $"replace:{stationed.Id.Value}:{officer.Id.Value}:{State.Tick}");
            foreach (var stationed in Governance.Officers)
                if (stationed.AssignedSector == sectorId) stationed.AssignedSector = null;
            officer.AssignedSector = sectorId;
            officer.AssignedShip = null;
            RecordOfficerMemory(officer, "Posted", $"Assigned to {Catalog.Sector(sectorId).Name}.", 1, $"post:{officer.Id.Value}:{sectorId.Value}:{State.Tick}");
            return ActionResult.Accept($"Station Chief {officer.Name} assigned to {Catalog.Sector(sectorId).Name}.");
        }
    }

    private void ReleaseCaptain(ShipId shipId)
    {
        if (State.Governance?.Officers is not { } officers) return;
        foreach (var officer in officers)
            if (officer.AssignedShip == shipId) officer.AssignedShip = null;
    }

    private ActionResult PayOfficerBonus(RewardOfficer cmd)
    {
        var officer = FindOfficer(cmd.Officer);
        if (officer is null) return ActionResult.Reject("Officer not found.");
        if (cmd.BonusCredits < 50 || cmd.BonusCredits > 2000)
            return ActionResult.Reject("Officer bonus must be between 50 and 2,000 cr.");
        if (Credits < cmd.BonusCredits)
            return ActionResult.Reject($"Need {cmd.BonusCredits:N0} cr for officer bonus.");

        Of(Banner.Freehold).Credits -= cmd.BonusCredits;
        PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, cmd.BonusCredits);
        var gain = Math.Clamp(cmd.BonusCredits / 10, 5, 50);
        ChangeOfficerLoyalty(officer, gain, "Bonus paid", $"bonus:{officer.Id.Value}:{State.Tick}");
        return ActionResult.Accept($"Paid {cmd.BonusCredits:N0} cr bonus to {officer.Name} (loyalty {officer.Loyalty}/100).");
    }

    // Explicit, free compatibility reassignment for a legacy mismatch. Keeps identity, level,
    // loyalty and all career evidence; clears any post the old role could hold and previews it.
    public OfficerReassignmentPreview PreviewOfficerReassignment(OfficerId id)
    {
        var officer = FindOfficer(id);
        if (officer is null)
            return new(id, "", OfficerRole.Captain, OfficerTrait.Quartermaster, OfficerRole.Captain, null, null,
                "", "", "Officer not found.");
        if (OfficerAssignmentRules.TraitWorksInRole(officer.Trait, officer.Role))
            return new(officer.Id, officer.Name, officer.Role, officer.Trait, officer.Role,
                officer.AssignedShip, officer.AssignedSector,
                "Specialty matches the current role.", OfficerAssignmentRules.Benefit(officer.Trait, officer.Role, officer.Level),
                "This officer already works in a compatible role.");
        var proposed = OfficerAssignmentRules.PreferredRole(officer.Trait);
        var vacated = officer.AssignedSector is { } sector ? Catalog.Sector(sector).Name :
            officer.AssignedShip is { } ship ? Find(ship)?.Name ?? $"ship {ship.Value}" : "none";
        return new(officer.Id, officer.Name, officer.Role, officer.Trait, proposed,
            officer.AssignedShip, officer.AssignedSector,
            $"{officer.Trait} currently has no effect as a {officer.Role}; ${vacated} is vacated.",
            $"{OfficerAssignmentRules.Assignment(officer.Trait, proposed)}: {OfficerAssignmentRules.Benefit(officer.Trait, proposed, officer.Level)}",
            "");
    }

    private ActionResult ReassignOfficerForCompatibility(OfficerId id)
    {
        var preview = PreviewOfficerReassignment(id);
        if (preview.Blocker is { Length: > 0 } blocker) return ActionResult.Reject(blocker);
        if (FindOfficer(id) is not { } officer) return ActionResult.Reject("Officer not found.");
        var vacated = preview.VacatedSector is { } sector ? Catalog.Sector(sector).Name :
            preview.VacatedShip is { } ship ? Find(ship)?.Name ?? $"ship {ship.Value}" : "the roster";
        officer.Role = preview.ProposedRole;
        officer.AssignedShip = null;
        officer.AssignedSector = null;
        return ActionResult.Accept(
            $"Reassigned {officer.Name} as {officer.Role} ({officer.Trait}); {vacated} vacated. " +
            $"ID, level, loyalty and records retained. {preview.Benefit}.");
    }

    private ActionResult AdvanceDoctrine(UnlockDoctrineRank cmd)
    {
        var gov = Governance;
        if (gov.RespecDebt > 0)
            return ActionResult.Reject($"Clear {gov.RespecDebt} Operational Data respec debt before unlocking new doctrines.");
        var idx = (int)cmd.Branch;
        var rank = gov.DoctrineRanks[idx];
        if (rank >= MaxDoctrineRank)
            return ActionResult.Reject($"{cmd.Branch} doctrine is already at maximum rank {MaxDoctrineRank}.");
        var cost = 100 * (rank + 1);
        if (gov.OperationalData < cost)
            return ActionResult.Reject($"{cmd.Branch} rank {rank + 1} needs {cost} Operational Data (have {gov.OperationalData}).");

        gov.OperationalData -= cost;
        gov.DoctrineRanks[idx] = rank + 1;
        return ActionResult.Accept($"Unlocked {cmd.Branch} Doctrine Rank {rank + 1}.");
    }

    private ActionResult ExecuteDoctrineRespec()
    {
        var gov = Governance;
        var refunded = 0;
        for (var i = 0; i < gov.DoctrineRanks.Length; i++)
        {
            for (var r = 1; r <= gov.DoctrineRanks[i]; r++)
                refunded += 100 * r;
            gov.DoctrineRanks[i] = 0;
        }
        if (refunded == 0)
            return ActionResult.Reject("No unlocked doctrine ranks to respec.");

        var debt = refunded / 2;
        AwardOperationalData(refunded);
        gov.RespecDebt += debt;
        return ActionResult.Accept($"Doctrines reset: refunded {refunded} Data with {debt} XP-debt.");
    }

    private ActionResult ChangeOperatingPolicy(SetOperatingPolicy cmd)
    {
        var gov = Governance;
        if (gov.Policy == cmd.Policy)
            return ActionResult.Reject($"Operating policy is already {cmd.Policy}.");
        var elapsed = State.Tick - gov.PolicyChangedAt;
        if ((gov.PolicyChangedAt > 0 || gov.Policy != OperatingPolicy.Balanced) && elapsed < 30L * TicksPerSecond)
            return ActionResult.Reject("Operating policy change is on 30s cooldown.");

        gov.Policy = cmd.Policy;
        gov.PolicyChangedAt = State.Tick;
        return ActionResult.Accept($"Company operating policy set to {cmd.Policy}.");
    }

    private ActionResult ExecuteDirective(IssueDirective cmd)
    {
        var gov = Governance;
        if (gov.CharterAuthority < DirectiveAuthorityCost)
            return ActionResult.Reject($"Directive requires {DirectiveAuthorityCost} Charter Authority (have {gov.CharterAuthority}).");
        if (!Valid(cmd.Target))
            return ActionResult.Reject("Select a valid target sector.");

        switch (cmd.Directive)
        {
            case ExecutiveDirective.EmergencyOverclock:
                if (At(cmd.Target).Port is not { Owner: Banner.Freehold, Build: { Phase: YardPhase.Building } project } port)
                    return ActionResult.Reject("Target sector has no active Freehold shipyard build to overclock.");
                if (AssessYard(cmd.Target).Condition != YardCondition.Working)
                    return ActionResult.Reject("A stopped yard cannot be overclocked.");
                var extraInputs = new Load(Alloy: 2, Cells: 1);
                if (!port.Stock.Covers(extraInputs))
                    return ActionResult.Reject("Emergency Overclock needs 2 Alloy and 1 Cells of extra inputs.");
                port.Stock -= extraInputs;
                RecordStockFlow(port, Material.Alloy, StockPool.Depot, -extraInputs.Alloy);
                RecordStockFlow(port, Material.Cells, StockPool.Depot, -extraInputs.Cells);
                gov.CharterAuthority -= DirectiveAuthorityCost;
                port.Build = project with { Work = Math.Min(project.WorkTarget, project.Work + 40) };
                foreach (var o in gov.Officers)
                    if (o.AssignedSector == cmd.Target)
                        ChangeOfficerLoyalty(o, -5, "Emergency overclock", $"overclock:{o.Id.Value}:{State.Tick}");
                return ActionResult.Accept($"Emergency Overclock boosted {Catalog.Sector(cmd.Target).Name} shipyard by +40 work.");

            case ExecutiveDirective.RequisitionConvoy:
                return StartRequisitionConvoy(cmd.Target);

            case ExecutiveDirective.DeepScanSweep:
                if (!DeepScanObservationReady(cmd.Target, out var scanBlocker))
                    return ActionResult.Reject(scanBlocker ?? "Observation unavailable.");
                gov.CharterAuthority -= DirectiveAuthorityCost;
                var sec = At(cmd.Target);
                foreach (var rock in sec.Rocks) rock.Scanned = true;
                State.Progress.SurveyMask = State.Progress.SurveyMask.With(cmd.Target.Value);
                return ActionResult.Accept($"Deep-Scan Sweep revealed all seams in {Catalog.Sector(cmd.Target).Name}.");

            default:
                return ActionResult.Reject("Unknown executive directive.");
        }
    }

    private ActionResult ToggleFlagshipAutoRepair(bool enabled)
    {
        Governance.FlagshipAutoRepair = enabled;
        Governance.FlagshipAutoRepairAttemptAt = null;
        return ActionResult.Accept(enabled ? "Flagship will pay for repairs when docked at a service yard." :
            "Flagship repair remains under manual control.");
    }

    private void StepFlagshipAutoRepair(CompanyGovernance governance)
    {
        var ship = Flagship;
        if (!governance.FlagshipAutoRepair || !ship.Docked || !CanServiceAtYard(ship) ||
            governance.FlagshipAutoRepairAttemptAt is { } attempt && State.Tick - attempt < 5 * TicksPerSecond ||
            ship.HitPoints >= ship.MaximumHull && ModuleOverhaulCost(ship) <= 0) return;

        governance.FlagshipAutoRepairAttemptAt = State.Tick;
        var result = RepairVessel(ship);
        Report(result.Message, result.Ok ? NoticeKind.Info : NoticeKind.Alert);
    }

    private static void ValidateGovernance(CampaignState state)
    {
        if (state.Governance is not { } gov) return;
        if (gov.DoctrineRanks is not { Length: 4 } || gov.DoctrineRanks.Any(rank => rank is < 0 or > MaxDoctrineRank) ||
            gov.OperationalData < 0 || gov.RespecDebt < 0 || gov.CharterAuthority is < 0 or > 200 ||
            !Enum.IsDefined(gov.Policy) || gov.PolicyChangedAt < 0 || gov.PolicyChangedAt > state.Tick ||
            gov.FlagshipAutoRepairAttemptAt is { } attempt && (attempt < 0 || attempt > state.Tick) ||
            gov.NextOfficerId < 0 || gov.Officers is null)
            throw new InvalidDataException("Invalid company governance state.");

        var ids = new HashSet<OfficerId>();
        foreach (var officer in gov.Officers)
        {
            if (officer is null || officer.Id.Value <= 0 || officer.Id.Value > gov.NextOfficerId || !ids.Add(officer.Id) ||
                string.IsNullOrWhiteSpace(officer.Name) || !Enum.IsDefined(officer.Role) || !Enum.IsDefined(officer.Trait) ||
                officer.Level is < 1 or > 5 || officer.Loyalty is < 0 or > 100 || officer.Xp < 0 ||
                officer.QualifyingDeliveries is { Mining: < 0 } or { Freight: < 0 } or { Salvage: < 0 } or
                    { Military: < 0 } or { Engineering: < 0 } or { Survey: < 0 } ||
                officer.DeliveryHistory is { } history && (history.Count > 12 ||
                    history.Any(delivery => delivery is null || delivery.Units < CaptainCertificationMinimumTons ||
                        !Enum.IsDefined(delivery.Certificate) || !Valid(delivery.Destination) ||
                        delivery.Ship.Value <= 0 || delivery.Ship.Value >= state.NextShip || delivery.Tick < 0 || delivery.Tick > state.Tick)) ||
                officer.AssignedShip is not null && officer.Role != OfficerRole.Captain ||
                officer.AssignedSector is { } sector && (officer.Role != OfficerRole.StationChief ||
                    sector.Value < 0 || sector.Value >= state.Sectors.Count) ||
                !ValidOfficerCareer(officer, state))
                throw new InvalidDataException("Invalid officer roster.");
        }
    }

    internal void StepGovernance()
    {
        var gov = Governance;
        StepFlagshipAutoRepair(gov);
        var second = State.Tick / TicksPerSecond;
        if (second % 5 != 0) return;

        // Generate Charter Authority from supplied Freehold relays.
        var relays = 0;
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold, SupplySeconds: > 0 } p && p.Has(Facility.Relay))
                relays++;
        gov.CharterAuthority = Math.Min(200, gov.CharterAuthority + Math.Max(1, relays) + GetDoctrineRank(DoctrineBranch.Diplomacy));

        // Policy loyalty drift and officer XP gain.
        foreach (var o in gov.Officers)
        {
            if (gov.Policy == OperatingPolicy.HazardPay)
                ChangeOfficerLoyalty(o, 2, "Hazard Pay policy", $"policy:hazard:{o.Id.Value}:{State.Tick / (30 * TicksPerSecond)}");
            else if (gov.Policy == OperatingPolicy.LeanMargins)
                ChangeOfficerLoyalty(o, -2, "Lean Margins policy", $"policy:lean:{o.Id.Value}:{State.Tick / (30 * TicksPerSecond)}");

            if (o.AssignedShip is { } id && Find(id) is not { Alive: true, Banner: Banner.Freehold }) o.AssignedShip = null;
            if (o.AssignedSector is { } sector && At(sector).Port is not { Owner: Banner.Freehold }) o.AssignedSector = null;
        }
        StepOfficerMentoring();
        StepSquadronLeads();
    }
}
