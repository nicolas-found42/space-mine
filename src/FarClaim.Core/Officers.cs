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
}

public sealed partial class Campaign
{
    public const int OfficerRecruitCost = 220;
    public const int DirectiveAuthorityCost = 20;
    private const int MaxDoctrineRank = 5;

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
        gov.OperationalData += amount;
    }

    private ActionResult HireOfficer(RecruitOfficer cmd)
    {
        var trimmed = (cmd.Name ?? "").Trim();
        if (trimmed.Length == 0 || trimmed.Length > 32)
            return ActionResult.Reject("Officer name must be 1 to 32 characters.");
        if (Credits < OfficerRecruitCost)
            return ActionResult.Reject($"Recruiting an officer requires {OfficerRecruitCost} cr.");

        Of(Banner.Freehold).Credits -= OfficerRecruitCost;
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

        if (officer.Role == OfficerRole.Captain)
        {
            if (cmd.Ship is not { } shipId || Find(shipId) is not { Alive: true, Banner: Banner.Freehold } ship)
                return ActionResult.Reject("Select a living Freehold ship for a Captain.");
            officer.AssignedShip = shipId;
            officer.AssignedSector = null;
            return ActionResult.Accept($"Captain {officer.Name} assigned to {ship.Name}.");
        }
        else
        {
            if (cmd.Sector is not { } sectorId || !Valid(sectorId) || At(sectorId).Port is not { Owner: Banner.Freehold })
                return ActionResult.Reject("Select an owned Freehold port for a Station Chief.");
            officer.AssignedSector = sectorId;
            officer.AssignedShip = null;
            return ActionResult.Accept($"Station Chief {officer.Name} assigned to {Catalog.Sector(sectorId).Name}.");
        }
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
        gov.OperationalData += refunded;
        gov.RespecDebt += debt;
        return ActionResult.Accept($"Doctrines reset: refunded {refunded} Data with {debt} XP-debt.");
    }

    private ActionResult ChangeOperatingPolicy(SetOperatingPolicy cmd)
    {
        var gov = Governance;
        if (gov.Policy == cmd.Policy)
            return ActionResult.Reject($"Operating policy is already {cmd.Policy}.");
        var elapsed = State.Tick - gov.PolicyChangedAt;
        if (gov.PolicyChangedAt > 0 && elapsed < 30L * TicksPerSecond)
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
                gov.CharterAuthority -= DirectiveAuthorityCost;
                depot.Stock = depot.Stock + new Load(Alloy: 12, Cells: 6);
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

    internal void StepGovernance()
    {
        if (State.Governance is null) return;
        var gov = State.Governance;
        var second = State.Tick / TicksPerSecond;
        if (second % 5 != 0) return;

        // Generate Charter Authority from supplied Freehold relays.
        var relays = 0;
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold, SupplySeconds: > 0 } p && p.Has(Facility.Relay))
                relays++;
        gov.CharterAuthority = Math.Min(200, gov.CharterAuthority + Math.Max(1, relays));

        // Policy loyalty drift and officer XP gain.
        foreach (var o in gov.Officers)
        {
            if (gov.Policy == OperatingPolicy.HazardPay)
                o.Loyalty = Math.Min(100, o.Loyalty + 2);
            else if (gov.Policy == OperatingPolicy.LeanMargins)
                o.Loyalty = Math.Max(0, o.Loyalty - 2);

            if (o.AssignedShip is not null || o.AssignedSector is not null)
            {
                o.Xp += 5;
                if (o.Level < 5 && o.Xp >= o.Level * 50)
                    o.Level++;
            }
        }
    }
}
