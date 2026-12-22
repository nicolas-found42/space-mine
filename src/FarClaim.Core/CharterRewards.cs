using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum CharterRewardKind { Cash, Blueprint, Officer, Probes, HubLicense }

public readonly record struct CharterRewardOffer(CharterRewardKind Kind, string Label, int Cash, string? Blocker);

public sealed class CharterRewardRecord
{
    public int Award { get; set; }
    public CharterRewardKind Kind { get; set; }
    public int Cash { get; set; }
    public long Tick { get; set; }
    public string Label { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfficerId? OfficerId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfficerRole? GrantedRole { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfficerTrait? GrantedTrait { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SectorId? HubSector { get; set; }
}

public sealed class CharterRewardState
{
    public List<CharterRewardRecord> Claims { get; set; } = [];
    public List<int> DeliveredFreightIds { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FulfilledFreightCount { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public uint CompletedPostingMask { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SquadronTons { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FeederTons { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TacticalSupport { get; set; }
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CharterRewardState? CharterRewards { get; set; }
}

public sealed partial class Campaign
{
    private static readonly CharterRewardKind[] s_charterTangibleRewards =
    [
        CharterRewardKind.Probes, CharterRewardKind.Blueprint, CharterRewardKind.HubLicense,
        CharterRewardKind.Blueprint, CharterRewardKind.Officer, CharterRewardKind.Probes,
        CharterRewardKind.Blueprint, CharterRewardKind.HubLicense, CharterRewardKind.Officer,
        CharterRewardKind.Blueprint, CharterRewardKind.HubLicense, CharterRewardKind.Officer,
        CharterRewardKind.Blueprint, CharterRewardKind.HubLicense, CharterRewardKind.Officer,
        CharterRewardKind.Blueprint, CharterRewardKind.Officer, CharterRewardKind.Probes,
        CharterRewardKind.Officer, CharterRewardKind.HubLicense, CharterRewardKind.Blueprint,
        CharterRewardKind.Officer, CharterRewardKind.HubLicense
    ];

    private static readonly string[] s_charterOfficerNames =
    [
        "Mara Voss", "Ilan Reed", "Sora Chen", "Dalia Ward", "Tomas Pike", "Nia Okoro",
        "Vale Mercer", "Rin Sato", "Cassian Holt", "Ada Quill", "Juno Bram", "Oren Tal"
    ];

    public int CompletedCareerFreight =>
        State.CharterRewards is { } rewards ? rewards.FulfilledFreightCount ?? rewards.DeliveredFreightIds.Count : 0;

    private void RecordCareerFreightDelivery(Ship ship)
    {
        if (ship.Banner != Banner.Freehold) return;
        var legacyCount = Charter_RecordFreightDeliveries();
        var rewards = State.CharterRewards ??= new();
        rewards.FulfilledFreightCount = legacyCount + 1;
        rewards.DeliveredFreightIds.Clear();
    }

    public bool CharterRewardSettled(int award) =>
        award >= 0 && award < Charters.Count && (State.Progress.Settled & (1UL << award)) != 0;

    public IReadOnlyList<CharterRewardOffer> QuoteCharterRewards(int award) => QuoteCharterRewards(award, null);

    public IReadOnlyList<SectorId> EligibleHubSectors()
    {
        var list = new List<SectorId>();
        foreach (var item in State.Sectors)
            if (item.Port is { Owner: Banner.Freehold, Specialization: HubSpecialization.None } port && port.Has(Facility.Relay))
                list.Add(item.Id);
        return list;
    }

    public IReadOnlyList<CharterRewardOffer> QuoteCharterRewards(int award, SectorId? hubSector)
    {
        if (award < 0 || award >= Charters.Count) return Array.Empty<CharterRewardOffer>();

        var earned = State.Progress.Earned & s_charterValidMask;
        var settled = State.Progress.Settled & s_charterValidMask;
        var bit = 1UL << award;
        var blocker = (settled & bit) != 0 ? "This charter award is already settled." :
            (earned & bit) == 0 ? "This charter award has not been earned yet." : null;

        if (award == Charter_RatificationIndex)
        {
            var hull = Charter_BlueprintHullFor(award);
            var hubBlocker = blocker ?? Charter_HubLicenseBlocker(hubSector);
            return
            [
                new(CharterRewardKind.Blueprint, $"Hull blueprint: {Catalog.Ship(hull).Name}", 0, blocker),
                new(CharterRewardKind.HubLicense, Charter_HubLicenseLabel(hubSector), 0, hubBlocker)
            ];
        }

        var cash = Charter_QuoteCashReward(award, earned, settled, out var cashBlocker);
        var tangible = s_charterTangibleRewards[Math.Min(award, s_charterTangibleRewards.Length - 1)];
        var tangibleBlocker = blocker ?? Charter_TangibleBlocker(award, tangible, hubSector);
        return
        [
            new(CharterRewardKind.Cash, $"Cash grant ({cash:N0} cr)", cash, blocker ?? cashBlocker),
            new(tangible, Charter_TangibleLabel(award, tangible, hubSector), 0, tangibleBlocker)
        ];
    }

    // Quick filing with a grant: settle the earliest earned award that offers this grant without a blocker.
    private ActionResult SettleEarliestCharterGrant(CharterRewardKind choice)
    {
        if (!Enum.IsDefined(choice)) return ActionResult.Reject("Select a valid charter reward.");
        AdvanceCharters();
        for (var award = 0; award < Charters.Count; award++)
        {
            if (!CharterRewardSettled(award) && (State.Progress.Earned & (1UL << award)) != 0 &&
                QuoteCharterRewards(award).Any(offer => offer.Kind == choice && offer.Blocker is null))
                return SettleCharterReward(new ChooseCharterReward(award, choice));
        }
        return ActionResult.Reject("No earned charter award offers that grant.");
    }

    private ActionResult SettleCharterReward(ChooseCharterReward cmd)
    {
        if (cmd.Award < 0 || cmd.Award >= Charters.Count)
            return ActionResult.Reject("Select a valid charter award.");
        if (!Enum.IsDefined(cmd.Choice))
            return ActionResult.Reject("Select a valid charter reward.");

        AdvanceCharters();
        var log = State.Progress;
        var bit = 1UL << cmd.Award;
        if ((log.Earned & bit) == 0)
            return ActionResult.Reject("This charter award has not been earned yet.");
        if ((log.Settled & bit) != 0)
            return ActionResult.Reject("This charter award has already been settled.");

        var offers = QuoteCharterRewards(cmd.Award, cmd.HubSector);
        CharterRewardOffer? selected = null;
        for (var i = 0; i < offers.Count; i++)
            if (offers[i].Kind == cmd.Choice) { selected = offers[i]; break; }
        if (selected is not { } offer)
            return ActionResult.Reject("That reward is not offered for this charter.");
        if (offer.Blocker is { } blocker)
            return ActionResult.Reject(blocker);
        if (cmd.ExpectedCash >= 0 && offer.Cash != cmd.ExpectedCash)
            return ActionResult.Reject("The charter reward terms changed. Review the current offer.");

        var charter = Charters[cmd.Award];
        var paid = 0;
        OfficerId? grantedOfficer = null;
        OfficerRole? grantedRole = null;
        OfficerTrait? grantedTrait = null;
        SectorId? grantedHub = null;
        string effect;
        if (cmd.Choice == CharterRewardKind.Cash)
        {
            var funding = QuoteCharterFunding();
            long total = offer.Cash;
            if (total < 0 || total > (long)funding.Reserve + funding.HomeTreasury)
                return ActionResult.Reject("The charter office's finite reserve is depleted.");
            if (total > int.MaxValue - (long)Credits)
                return ActionResult.Reject("The Freehold treasury is full.");
            var home = At(Catalog.Home);
            var treasuryPayout = Math.Max(0, total - funding.Reserve);
            if (total > 0)
            {
                home.CivilianSpend -= (int)(total - treasuryPayout);
                if (treasuryPayout > 0) home.Port!.Funds -= (int)treasuryPayout;
                Of(Banner.Freehold).Credits += (int)total;
                RecordEconomy(EconomyEntryKind.CharterReward, Catalog.Home, Banner.Freehold, EconomyAccount.Civilian,
                    EconomyAccount.Faction, (int)(total - treasuryPayout));
                if (treasuryPayout > 0)
                    RecordEconomy(EconomyEntryKind.CharterReward, Catalog.Home, Banner.Freehold, EconomyAccount.Exchange,
                        EconomyAccount.Faction, (int)treasuryPayout);
            }
            paid = (int)total;
            effect = total > 0
                ? $"{total:N0} cr{(treasuryPayout > 0 ? $" ({treasuryPayout:N0} cr from Home treasury)" : string.Empty)}"
                : "No cash grant on the final charter.";
        }
        else
        {
            effect = cmd.Choice switch
            {
                CharterRewardKind.Blueprint => ApplyCharterBlueprint(cmd.Award),
                CharterRewardKind.Officer => ApplyCharterOfficer(cmd.Award, out grantedOfficer, out grantedRole, out grantedTrait),
                CharterRewardKind.Probes => ApplyCharterProbePack(),
                CharterRewardKind.HubLicense => ApplyCharterHubLicense(cmd.Award, cmd.HubSector, out grantedHub),
                _ => "No effect."
            };
        }

        log.Settled |= bit;
        var runtime = Charter_GetSyncedRuntime(log.Earned, log.Settled, log.CampaignHolds, log.Won);
        runtime.LastObservedSettled = log.Settled;
        var rewards = State.CharterRewards ??= new();
        rewards.Claims.Add(new CharterRewardRecord
        {
            Award = cmd.Award,
            Kind = cmd.Choice,
            Cash = paid,
            Tick = State.Tick,
            Label = offer.Label,
            OfficerId = grantedOfficer,
            GrantedRole = grantedRole,
            GrantedTrait = grantedTrait,
            HubSector = grantedHub
        });
        return ActionResult.Accept($"{charter.Name} filed / {effect}");
    }

    private int Charter_QuoteCashReward(int award, ulong earned, ulong settled, out string? blocker)
    {
        var funding = QuoteCharterFunding();
        var (baseReward, dividend, _) = CharterPayout(award, earned, settled, funding.Reserve);
        var total = baseReward + dividend;
        blocker = total < 0 || total > (long)funding.Reserve + funding.HomeTreasury
            ? "The charter office's finite reserve is depleted."
            : (long)Credits + total > int.MaxValue
                ? "The Freehold treasury is full."
                : null;
        return total;
    }

    private int Charter_RecordFreightDeliveries()
    {
        var rewards = State.CharterRewards;
        if (rewards?.FulfilledFreightCount is { } fulfilled) return fulfilled;
        foreach (var ship in State.Ships)
        {
            if (ship.Banner != Banner.Freehold || ship.LastFreight is not { Outcome: FreightOutcome.Delivered } receipt) continue;
            if (rewards is null)
            {
                rewards = new();
                State.CharterRewards = rewards;
            }
            if (!rewards.DeliveredFreightIds.Contains(receipt.Id.Value))
                rewards.DeliveredFreightIds.Add(receipt.Id.Value);
        }
        return rewards?.DeliveredFreightIds.Count ?? 0;
    }

    private string? Charter_TangibleBlocker(int award, CharterRewardKind kind, SectorId? hubSector) => kind switch
    {
        CharterRewardKind.HubLicense => Charter_HubLicenseBlocker(hubSector),
        CharterRewardKind.Blueprint => Charter_BlueprintBlocker(award),
        _ => null
    };

    private string? Charter_BlueprintBlocker(int award)
    {
        var hull = Charter_BlueprintHullFor(award);
        var existing = State.Exploration?.Blueprints.Find(bp => bp.Hull == hull);
        return existing is { IsOriginal: true, MaterialEfficiency: >= 10, TimeEfficiency: >= 20 }
            ? $"{Catalog.Ship(hull).Name} blueprint is already at maximum efficiency; choose the cash grant instead."
            : null;
    }

    private string Charter_TangibleLabel(int award, CharterRewardKind kind, SectorId? hubSector) => kind switch
    {
        CharterRewardKind.Cash => "Cash grant",
        CharterRewardKind.Blueprint => $"Hull blueprint: {Catalog.Ship(Charter_BlueprintHullFor(award)).Name}",
        CharterRewardKind.Officer => Charter_OfficerAwardLabel(award),
        CharterRewardKind.Probes => "Scan probe pack (3 deep-belt sweeps)",
        CharterRewardKind.HubLicense => Charter_HubLicenseLabel(hubSector),
        _ => "Charter reward"
    };

    private Hull Charter_BlueprintHullFor(int award)
    {
        if (award == Charter_RatificationIndex) return Hull.Frigate;
        return Charters[award].Branch switch
        {
            Branch.Passage => award % 2 == 0 ? Hull.Miner : Hull.Hauler,
            Branch.Prospect => Hull.Miner,
            Branch.Transit => Hull.Hauler,
            Branch.Industry => Hull.Frigate,
            Branch.Security => Hull.Escort,
            Branch.Diplomacy => Hull.Hauler,
            _ => Hull.Miner
        };
    }

    private static OfficerRole Charter_OfficerRoleFor(int award) =>
        OfficerAssignmentRules.PreferredRole(Charter_OfficerTraitFor(award));

    private static OfficerTrait Charter_OfficerTraitFor(int award) => Charters[award].Branch switch
    {
        Branch.Passage => OfficerTrait.Quartermaster,
        Branch.Prospect => OfficerTrait.PrecisionCutter,
        Branch.Transit => OfficerTrait.ConvoyRunner,
        Branch.Industry => OfficerTrait.ChiefMetallurgist,
        Branch.Security => OfficerTrait.GunneryChief,
        Branch.Diplomacy => OfficerTrait.SiegeBreaker,
        _ => OfficerTrait.Quartermaster
    };

    /// <summary>The officer an officer reward would recruit: who they are, where they serve and what they add.</summary>
    public (string Name, OfficerTrait Trait, string Post, string Benefit) QuoteOfficerReward(int award)
    {
        var role = Charter_OfficerRoleFor(award);
        var trait = Charter_OfficerTraitFor(award);
        return (Charter_OfficerName(Charter_ProspectiveOfficerId()), trait,
            OfficerAssignmentRules.Assignment(trait, role), OfficerAssignmentRules.Benefit(trait, role));
    }

    private string Charter_OfficerAwardLabel(int award)
    {
        var role = Charter_OfficerRoleFor(award);
        var trait = Charter_OfficerTraitFor(award);
        var name = Charter_OfficerName(Charter_ProspectiveOfficerId());
        var assignment = OfficerAssignmentRules.Assignment(trait, role);
        var benefit = OfficerAssignmentRules.Benefit(trait, role);
        return $"Named officer: {name} — {role} {trait}; assign to {assignment} ({benefit}).";
    }

    private int Charter_ProspectiveOfficerId() => (State.Governance?.NextOfficerId ?? 0) + 1;

    private static string Charter_OfficerName(int serial) =>
        s_charterOfficerNames[(Math.Max(1, serial) - 1) % s_charterOfficerNames.Length];

    private bool Charter_TryFindHubLicenseSector(out SectorId sector)
    {
        sector = default;
        foreach (var item in State.Sectors)
        {
            if (item.Port is { Owner: Banner.Freehold, Specialization: HubSpecialization.None } port &&
                port.Has(Facility.Relay))
            {
                sector = item.Id;
                return true;
            }
        }
        return false;
    }

    private bool Charter_IsEligibleHub(SectorId sector) =>
        Valid(sector) && At(sector).Port is { Owner: Banner.Freehold, Specialization: HubSpecialization.None } port &&
        port.Has(Facility.Relay);

    private string? Charter_HubLicenseBlocker(SectorId? requested)
    {
        if (requested is { } sector)
            return Charter_IsEligibleHub(sector)
                ? null
                : $"{Spec(sector).Name} is not an unspecialized Freehold Relay hub.";
        return Charter_TryFindHubLicenseSector(out _)
            ? null
            : "Requires an unspecialized Freehold Relay hub at an owned port.";
    }

    private string Charter_HubLicenseLabel(SectorId? requested)
    {
        if (requested is { } explicitSector)
            return Charter_IsEligibleHub(explicitSector)
                ? $"Hub license: {Spec(explicitSector).Name} specialization"
                : $"Hub license unavailable at {Spec(explicitSector).Name}";
        if (!Charter_TryFindHubLicenseSector(out var sector)) return "Hub specialization license";
        return $"Hub license: {Spec(sector).Name} specialization";
    }

    private static HubSpecialization Charter_HubSpecFor(Branch branch) => branch switch
    {
        Branch.Passage => HubSpecialization.Logistics,
        Branch.Prospect => HubSpecialization.Sensor,
        Branch.Transit => HubSpecialization.Logistics,
        Branch.Industry => HubSpecialization.Industrial,
        Branch.Security => HubSpecialization.Bastion,
        Branch.Diplomacy => HubSpecialization.Sensor,
        _ => HubSpecialization.Industrial
    };

    private string ApplyCharterBlueprint(int award)
    {
        var hull = Charter_BlueprintHullFor(award);
        var exp = Exploration;
        var existing = exp.Blueprints.Find(bp => bp.Hull == hull);
        if (existing is null)
        {
            GrantBlueprint(hull, isOriginal: true, runs: -1);
            return $"Hull blueprint unlocked: {Catalog.Ship(hull).Name}.";
        }
        if (existing is { IsOriginal: true, MaterialEfficiency: >= 10, TimeEfficiency: >= 20 })
            return $"{Catalog.Ship(hull).Name} blueprint is already at maximum efficiency.";
        if (!existing.IsOriginal)
        {
            existing.IsOriginal = true;
            existing.RunsRemaining = -1;
            return $"{Catalog.Ship(hull).Name} blueprint converted to an original.";
        }
        existing.MaterialEfficiency = Math.Min(10, existing.MaterialEfficiency + 2);
        existing.TimeEfficiency = Math.Min(20, existing.TimeEfficiency + 4);
        return $"{Catalog.Ship(hull).Name} blueprint refined to material {existing.MaterialEfficiency} and time {existing.TimeEfficiency}.";
    }

    private string ApplyCharterOfficer(int award, out OfficerId? officerId, out OfficerRole? roleOut, out OfficerTrait? traitOut)
    {
        var gov = Governance;
        var serial = ++gov.NextOfficerId;
        var baseName = Charter_OfficerName(serial);
        var name = baseName;
        for (var suffix = 2; gov.Officers.Any(officer => string.Equals(officer.Name, name, StringComparison.Ordinal)); suffix++)
            name = $"{baseName} {suffix}";
        if (name.Length > 32) name = name[..32];
        var role = Charter_OfficerRoleFor(award);
        var trait = Charter_OfficerTraitFor(award);
        var officer = new Officer
        {
            Id = new(serial),
            Name = name,
            Role = role,
            Trait = trait,
            Level = 1,
            Loyalty = 80
        };
        InitializeOfficerProfile(officer, Banner.Freehold, Catalog.Home);
        gov.Officers.Add(officer);
        officerId = officer.Id;
        roleOut = role;
        traitOut = trait;
        return $"Named officer recruited: {role} {name} ({trait}); {OfficerAssignmentRules.Assignment(trait, role)} — " +
            $"{OfficerAssignmentRules.Benefit(trait, role)}.";
    }

    private string ApplyCharterProbePack()
    {
        var exp = Exploration;
        var added = 0;
        foreach (var sector in State.Sectors)
        {
            if (added >= 3) break;
            if (!Charted(sector.Id)) continue;
            if (exp.Anomalies.Any(anomaly => anomaly.Sector == sector.Id && !anomaly.Resolved)) continue;
            var kind = (AnomalyKind)((sector.Id.Value + State.Seed) & 3);
            exp.Anomalies.Add(new SectorAnomaly
            {
                Id = ++exp.NextAnomalyId,
                Sector = sector.Id,
                Kind = kind,
                StagesTotal = kind == AnomalyKind.PrecursorVault ? 3 : 1
            });
            var foreign = sector.Port?.Owner ?? sector.Controller;
            if (foreign is { } banner && banner != Banner.Freehold && exp.BannerIntel.Length > (int)banner)
                exp.BannerIntel[(int)banner] = Math.Min(100, exp.BannerIntel[(int)banner] + 15);
            added++;
        }
        if (added == 0)
        {
            AwardOperationalData(30);
            return "Probe pack relayed survey data: +30 Operational Data.";
        }
        return $"Scan probe pack deployed: {added} deep-belt anomaly sweep{(added == 1 ? "" : "s")}.";
    }

    private string ApplyCharterHubLicense(int award, SectorId? requested, out SectorId? applied)
    {
        applied = null;
        SectorId sector;
        if (requested is { } explicitSector)
        {
            if (!Charter_IsEligibleHub(explicitSector))
                return $"{Spec(explicitSector).Name} is not an eligible Relay hub; license not applied.";
            sector = explicitSector;
        }
        else if (!Charter_TryFindHubLicenseSector(out sector))
        {
            return "Hub license banked (no unspecialized Relay hub available).";
        }
        var port = At(sector).Port!;
        var spec = Charter_HubSpecFor(Charters[award].Branch);
        if (spec == HubSpecialization.None) spec = HubSpecialization.Industrial;
        port.Specialization = spec;
        if (spec == HubSpecialization.Bastion) port.ReinforcementArmed = true;
        applied = sector;
        return $"Hub license applied: {Spec(sector).Name} specialized as {spec} Hub.";
    }
}
