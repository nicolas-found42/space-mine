using System.IO;
using System.Text.Json.Serialization;
namespace FarClaim.Core;

public readonly record struct OfficerId(int Value)
{
    public int CompareTo(OfficerId other) => Value.CompareTo(other.Value);
}

public enum OfficerRole { Captain, StationChief }
public enum OfficerTrait { PrecisionCutter, ConvoyRunner, SiegeBreaker, ChiefMetallurgist, GunneryChief, Quartermaster }
public enum DoctrineBranch { Extraction, Logistics, Security, Diplomacy }
public enum OperatingPolicy { Balanced, QuotaOverdrive, HullConservation, HazardPay, LeanMargins }
public enum ExecutiveDirective { EmergencyOverclock, RequisitionConvoy, DeepScanSweep }
public sealed record SetFlagshipAutoRepair(bool Enabled) : Command;

public sealed class Officer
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
        gov.Officers.Add(officer);
        return ActionResult.Accept($"Recruited {cmd.Role} {trimmed} ({cmd.Trait}).");
    }

    private ActionResult PostOfficer(AssignOfficer cmd)
    {
        var officer = FindOfficer(cmd.Officer);
        if (officer is null) return ActionResult.Reject("Officer not found.");

        if (cmd.Ship is null && cmd.Sector is null)
        {
            officer.AssignedShip = null;
            officer.AssignedSector = null;
            return ActionResult.Accept($"{officer.Name} returned to the officer roster.");
        }

        if (officer.Role == OfficerRole.Captain)
        {
            if (cmd.Ship is not { } shipId || Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
                return ActionResult.Reject("Select a living Freehold ship for a Captain.");
            ReleaseCaptain(shipId);
            officer.AssignedShip = shipId;
            officer.AssignedSector = null;
            return ActionResult.Accept($"Captain {officer.Name} assigned to {ship.Name}.");
        }
        else
        {
            if (cmd.Sector is not { } sectorId || !Valid(sectorId) || At(sectorId).Port is not { Owner: Banner.Freehold })
                return ActionResult.Reject("Select an owned Freehold port for a Station Chief.");
            foreach (var stationed in Governance.Officers)
                if (stationed.AssignedSector == sectorId) stationed.AssignedSector = null;
            officer.AssignedSector = sectorId;
            officer.AssignedShip = null;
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
        officer.Loyalty = Math.Min(100, officer.Loyalty + gain);
        return ActionResult.Accept($"Paid {cmd.BonusCredits:N0} cr bonus to {officer.Name} (loyalty {officer.Loyalty}/100).");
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
                gov.CharterAuthority -= DirectiveAuthorityCost;
                port.Build = project with { Work = Math.Min(project.WorkTarget, project.Work + 40) };
                foreach (var o in gov.Officers)
                    if (o.AssignedSector == cmd.Target) o.Loyalty = Math.Max(0, o.Loyalty - 5);
                return ActionResult.Accept($"Emergency Overclock boosted {Catalog.Sector(cmd.Target).Name} shipyard by +40 work.");

            case ExecutiveDirective.RequisitionConvoy:
                if (At(cmd.Target).Port is not { Owner: Banner.Freehold } depot)
                    return ActionResult.Reject("Target sector must have an owned Freehold port.");
                var supplies = new Load(Alloy: 12, Cells: 6);
                if (depot.Occupied + ReservedCapacity(cmd.Target, false) + ReservedCapacity(cmd.Target, true) + supplies.Total > depot.Capacity ||
                    depot.Stock.Total + ReservedCapacity(cmd.Target, false) + supplies.Total > depot.WarehouseCapacity)
                    return ActionResult.Reject("Clear depot space for 12 Alloy and 6 Cells.");
                gov.CharterAuthority -= DirectiveAuthorityCost;
                depot.Stock += supplies;
                RecordStockFlow(depot, Material.Alloy, StockPool.Depot, supplies.Alloy);
                RecordStockFlow(depot, Material.Cells, StockPool.Depot, supplies.Cells);
                return ActionResult.Accept($"Requisition Convoy delivered 12 Alloy and 6 Cells to {Catalog.Sector(cmd.Target).Name}.");

            case ExecutiveDirective.DeepScanSweep:
                gov.CharterAuthority -= DirectiveAuthorityCost;
                var sec = At(cmd.Target);
                foreach (var rock in sec.Rocks) rock.Scanned = true;
                State.Progress.SurveyMask |= 1 << cmd.Target.Value;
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
                officer.QualifyingDeliveries is { Mining: < 0 } or { Freight: < 0 } or { Salvage: < 0 } ||
                officer.DeliveryHistory is { } history && (history.Count > 12 ||
                    history.Any(delivery => delivery is null || delivery.Units < CaptainCertificationMinimumTons ||
                        !Enum.IsDefined(delivery.Certificate) || !Valid(delivery.Destination) ||
                        delivery.Ship.Value <= 0 || delivery.Ship.Value >= state.NextShip || delivery.Tick < 0 || delivery.Tick > state.Tick)) ||
                officer.AssignedShip is not null && officer.Role != OfficerRole.Captain ||
                officer.AssignedSector is { } sector && (officer.Role != OfficerRole.StationChief ||
                    sector.Value < 0 || sector.Value >= state.Sectors.Count))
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
                o.Loyalty = Math.Min(100, o.Loyalty + 2);
            else if (gov.Policy == OperatingPolicy.LeanMargins)
                o.Loyalty = Math.Max(0, o.Loyalty - 2);

            if (o.AssignedShip is { } id && Find(id) is not { Alive: true, Banner: Banner.Freehold }) o.AssignedShip = null;
            if (o.AssignedSector is { } sector && At(sector).Port is not { Owner: Banner.Freehold }) o.AssignedSector = null;
            if (o.AssignedShip is not null || o.AssignedSector is not null)
            {
                o.Xp = (int)Math.Min(int.MaxValue, (long)o.Xp + 5);
                if (o.Level < 5 && o.Xp >= o.Level * 50)
                    o.Level++;
            }
        }
    }
}
