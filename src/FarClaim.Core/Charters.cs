using System;
using System.Collections.Generic;
using System.Numerics;

namespace FarClaim.Core;

public enum Branch { Passage, Prospect, Transit, Industry, Security, Diplomacy }

public sealed record Charter(string Name, Branch Branch, int Reward, string Requirement, int Prerequisite = -1)
{
    public bool HasPrerequisite() => Prerequisite >= 0;

    public bool IsMonetary() => Reward > 0;

    public bool IsPrerequisiteSatisfied(ulong earnedMask) =>
        Prerequisite < 0 || (Prerequisite < 64 && (earnedMask & (1UL << Prerequisite)) != 0);
}

public readonly record struct CorridorAssessment(int Connected, int Supplied, int Contested, int Claims,
    int Crewed, int Delivered, int Hold, bool Won, string Status);
public readonly record struct CharterFunding(int Reserve, int HomeTreasury);

public sealed partial class Campaign
{
    public const int FirstSaleTons = 12;
    private const int Charter_VictoryHoldTarget = 180;
    private const int Charter_VictoryMinClaims = 7;
    private const int Charter_VictoryMinFleet = 5;
    private const int Charter_VictoryMinDelivered = 100;
    private const int Charter_VictoryMinTreaties = 2;
    public const int RatificationAward = 22;
    private const int Charter_RatificationIndex = RatificationAward;
    private const long Charter_CivicReserveFloor = 250;
    private const double Charter_LiquidityHalfSaturation = 600.0;
    private const double Charter_MaxStandardDividendRate = 0.15;
    private const double Charter_MaxBranchDividendRate = 0.25;
    private const double Charter_MaxResilientStability = 3.0;
    private const double Charter_MaxFragileStability = 1.0;
    private const int Charter_BranchCount = 6;
    private const int Charter_DiagnosticCooldownTicks = 10;

    private static readonly ulong s_charterValidMask;
    private static readonly ulong[] s_charterBranchMasks;
    private static readonly int[] s_charterBranchCounts;

    public static IReadOnlyList<Charter> Charters { get; } =
    [
        new("First echo", Branch.Passage, 40, "Reveal a rock with the survey pulse."),
        new("Weight in the hold", Branch.Passage, 75, "Collect 8 tons of cut material.", 0),
        new("Cash at the Wake", Branch.Passage, 110, $"Sell {FirstSaleTons} tons at an exchange.", 1),
        new("The rig is yours", Branch.Passage, 115, "Install one component in a shipyard.", 2),
        new("An extra watch", Branch.Passage, 135, "Commission a hull and sign two crew.", 3),
        new("New bearings", Branch.Prospect, 220, "Launch a scan probe and survey seams in three sectors.", 0),
        new("Material memory", Branch.Prospect, 280, "Assay 12 t, sell 8 t of relics, complete an Assay Tender tour, or invoke a Relic Triumph.", 5),
        new("Long-range prospector", Branch.Prospect, 430, "Install a Moon Drill, collect 90 tons and visit five sectors.", 5),
        new("Hand off the line", Branch.Transit, 210, "Complete three funded freight contracts.", 4),
        new("Reliable freight", Branch.Transit, 320, "Complete a funded freight delivery, sustain target stock through several consumption cycles, or complete a loaded Packet Carrier tour.", 8),
        new("A running book", Branch.Transit, 420, "Earn 500 credits in automated trade margin.", 9),
        new("Convoy office", Branch.Transit, 580, "Move 250 t by fleet or 120 t through a crewed hauling squadron.", 9),
        new("First furnace", Branch.Industry, 240, "Build a refinery and smelt six tons of alloy or cells.", 4),
        new("Warehouse network", Branch.Industry, 340, "Designate a Core Depot or specialize a Hub and have its influence observed in a batch, feeder, observation or defense.", 12),
        new("Slipways", Branch.Industry, 470, "Commission 4 hulls with completed yard work, then show a Level II port or 24 t of Core Depot feeder deliveries.", 12),
        new("The keel laid down", Branch.Industry, 700, "Commission a Frigate or Capital at a slipway.", 14),
        new("Under your colors", Branch.Security, 300, "Claim a sector with a relay and have an assigned officer contribute a verified result, or reach Security Doctrine rank II.", 4),
        new("Escort season", Branch.Security, 380, "Repair a hull, commission an escort, then resolve a crisis or support a fleet engagement.", 16),
        new("A breach held", Branch.Security, 460, "Capture a hostile station or neutralize three raider hulls.", 16),
        new("Mutual charter", Branch.Diplomacy, 300, "Ratify a bilateral Trade Treaty.", 4),
        new("Borders of the Wake", Branch.Diplomacy, 500, "Hold four claims and fulfill a Trade supply quota.", 19),
        new("Freehold corridor", Branch.Security, 740, "Hold five fortified supplied sectors with five crewed hulls.", 16),
        new("The Far Claim", Branch.Security, 0, "Ratify a seven-sector corridor with a physical supply proof.")
    ];

    static Campaign()
    {
        var count = Math.Min(Charters.Count, 64);
        s_charterValidMask = count == 64 ? ulong.MaxValue : (1UL << count) - 1UL;
        s_charterBranchMasks = new ulong[Charter_BranchCount];
        s_charterBranchCounts = new int[Charter_BranchCount];

        for (var i = 0; i < count; i++)
        {
            var branchIndex = (int)Charters[i].Branch;
            if ((uint)branchIndex >= Charter_BranchCount) continue;
            s_charterBranchMasks[branchIndex] |= 1UL << i;
            s_charterBranchCounts[branchIndex]++;
        }
    }

    private void AdvanceCharters()
    {
        var logs = State.Progress;
        var runtime = Charter_GetSyncedRuntime(logs.Earned, logs.Settled, logs.CampaignHolds, logs.Won);
        var fleet = Charter_SampleFleet();
        var claims = Charter_CountSuppliedClaims();
        var relations = Charter_CountTradeRelations();

        var surveyedSectors = logs.SurveyMask.Count;
        var visitedSectors = logs.VisitedMask.Count;

        Span<bool> observed =
        [
            logs.Surveyed > 0,
            logs.Collected >= 8,
            logs.Sold >= FirstSaleTons,
            logs.Refit > 0,
            logs.Commissioned > 0 && logs.CrewHired >= 2,
            surveyedSectors >= 3 && Charter_HasProbeOperation(),
            logs.RelicsSold >= 8 || logs.Assayed >= 12 || HasCompletedCrewPosting(PostingDuty.AssayTender) ||
                State.Exploration is { RelicTriumphCooldownUntil: > 0 },
            logs.Collected >= 90 && visitedSectors >= 5 && Charter_HasMoonDrill(),
            Charter_CompletedFreightContracts() >= 3,
            Charter_HasVerifiedFreightDelivery() || Charter_SustainedTargetStock() || HasCompletedCrewPosting(PostingDuty.PacketCarrier),
            logs.TradeProfit >= 500,
            logs.Delivered >= 250 || CompletedSquadronTons >= Charter_ConvoyThreshold,
            (logs.FacilityMask & (1 << (int)Facility.Refinery)) != 0 && logs.Smelted >= 6,
            Charter_HasCoreDepotOrEffectiveHub(),
            logs.Commissioned >= 4 && CompanyDemonstrated(Branch.Industry) &&
                (Charter_HasLevelTwoPort() || CompletedFeederTons >= Charter_FeederThreshold),
            logs.LargestHull >= (int)Hull.Frigate && Charter_HasLevelTwoSlipway(),
            logs.Charters >= 1 && (Charter_HasOfficerContribution() || GetDoctrineRank(DoctrineBranch.Security) >= 2),
            logs.LargestHull >= (int)Hull.Escort && logs.Repairs >= 1 &&
                (Charter_CorridorCrisisHandled() || State.CharterRewards?.TacticalSupport == true),
            logs.Captures > 0 || logs.Defeated >= 3 || logs.RaidsWon > 0,
            relations >= 1,
            claims >= 4 && Charter_TreatySupplyQuotaMet(),
            claims >= 5 && fleet.Crewed >= 5 && Charter_FortifiedCorridorClaims() >= 5,
            logs.Won
        ];

        var charterCount = Math.Min(Charters.Count, observed.Length);

        // Fixed-point loop guarantees chained prerequisites settle within the same tick regardless of declaration order.
        var progressed = true;
        var passes = 0;
        while (progressed && passes < charterCount)
        {
            progressed = false;
            passes++;
            for (var i = 0; i < charterCount; i++)
            {
                var bit = 1UL << i;
                if (!observed[i] || (logs.Earned & bit) != 0) continue;

                var charter = Charters[i];
                if (!charter.IsPrerequisiteSatisfied(logs.Earned)) continue;

                logs.Earned |= bit;
                runtime.DeferredNoticeMask &= ~bit;
                progressed = true;

                if (charter.IsMonetary())
                    Report($"Charter earned: {charter.Name} [{charter.Branch}] ({charter.Reward} cr ready to file).", NoticeKind.Claim);
                else
                    Report($"Charter earned: {charter.Name} [{charter.Branch}].", NoticeKind.Claim);
            }
        }

        // Surface a one-time notice when a player meets a charter's criteria before completing its prerequisite.
        for (var i = 0; i < charterCount; i++)
        {
            var bit = 1UL << i;
            if (!observed[i] || (logs.Earned & bit) != 0 || (runtime.DeferredNoticeMask & bit) != 0) continue;

            var charter = Charters[i];
            if (charter.Prerequisite < 0 || charter.Prerequisite >= charterCount) continue;

            runtime.DeferredNoticeMask |= bit;
            Report(
                $"Charter pending prerequisite: '{charter.Name}' awaits '{Charters[charter.Prerequisite].Name}'.",
                NoticeKind.Claim);
        }

        // Announce newly completed branches once per mastery state.
        var earnedValid = logs.Earned & s_charterValidMask;
        for (var b = 0; b < Charter_BranchCount; b++)
        {
            var branchMask = s_charterBranchMasks[b];
            if (branchMask == 0 || (earnedValid & branchMask) != branchMask) continue;

            var branchBit = 1u << b;
            if ((runtime.AnnouncedBranchMask & branchBit) != 0) continue;

            runtime.AnnouncedBranchMask |= branchBit;
            Report(
                $"Branch completed: {(Branch)b} ({s_charterBranchCounts[b]}/{s_charterBranchCounts[b]} charters earned).",
                NoticeKind.Claim);
        }

        runtime.LastObservedEarned = logs.Earned;
        runtime.LastObservedSettled = logs.Settled;
    }

    public CharterFunding QuoteCharterFunding()
    {
        var home = At(Catalog.Home);
        var backing = home.Port is { Owner: Banner.Freehold } ? Math.Max(0, FreeFunds(Catalog.Home) - (int)Charter_CivicReserveFloor) : 0;
        return new(home.CivilianSpend, backing);
    }

    public bool CanFileRatification => State.Progress.Won && (State.Progress.Settled & (1UL << Charter_RatificationIndex)) == 0;

    private ActionResult SettleCharter(bool finalOnly = false)
    {
        if (finalOnly && !CanFileRatification)
            return ActionResult.Reject("Ratification is not pending in the registry.");
        AdvanceCharters();

        var log = State.Progress;
        var validEarned = log.Earned & s_charterValidMask;
        var validSettled = log.Settled & s_charterValidMask;
        var available = validEarned & ~validSettled;
        if (finalOnly) available &= 1UL << Charter_RatificationIndex;

        if (available == 0)
        {
            if (validEarned == s_charterValidMask && validSettled == s_charterValidMask)
                return ActionResult.Reject("All Freehold charters have been filed and settled.");
            return ActionResult.Reject("No earned charter awards to redeem.");
        }

        var funding = QuoteCharterFunding();
        if (funding.Reserve < 0)
            return ActionResult.Reject("The charter office's reserve ledger is unavailable.");

        var reserveCredits = (long)funding.Reserve;

        // Select the earliest affordable charter so an expensive earned award never deadlocks smaller payouts.
        var selectedIndex = -1;
        var cheapestIndex = -1;
        var cheapestCost = long.MaxValue;
        var scan = available;

        while (scan != 0)
        {
            var idx = BitOperations.TrailingZeroCount(scan);
            scan &= scan - 1;
            if ((uint)idx >= (uint)Charters.Count) continue;

            var cost = (long)Math.Max(0, Charters[idx].Reward);
            if (cost < cheapestCost)
            {
                cheapestCost = cost;
                cheapestIndex = idx;
            }

            if (selectedIndex < 0 && cost <= reserveCredits)
                selectedIndex = idx;
        }

        var availableCredits = reserveCredits + funding.HomeTreasury;
        if (selectedIndex < 0 && cheapestIndex >= 0 && cheapestCost <= availableCredits)
            selectedIndex = cheapestIndex;

        if (selectedIndex < 0)
        {
            if (cheapestIndex >= 0)
            {
                var cheapest = Charters[cheapestIndex];
                var shortfall = cheapestCost - availableCredits;
                return ActionResult.Reject(
                    $"Charter funding has {availableCredits:N0} cr available. '{cheapest.Name}' needs {cheapestCost:N0} cr, short {shortfall:N0} cr.");
            }
            return ActionResult.Reject("The charter office's finite reserve is depleted.");
        }

        // Quick filing settles through the reward office so it records the same claim as choosing cash there.
        // Ratification offers no cash and keeps the registry-only settlement below.
        if (!finalOnly && selectedIndex != Charter_RatificationIndex)
            return SettleCharterReward(new ChooseCharterReward(selectedIndex, CharterRewardKind.Cash));

        var charter = Charters[selectedIndex];
        var (baseReward, dividend, completesBranch) = CharterPayout(selectedIndex, validEarned, validSettled, reserveCredits);
        var selectedBit = 1UL << selectedIndex;
        var totalPayout = baseReward + dividend;
        if (totalPayout < 0 || totalPayout > availableCredits)
            return ActionResult.Reject("The charter office's finite reserve is depleted.");
        if (totalPayout > int.MaxValue - (long)Credits)
            return ActionResult.Reject("The Freehold treasury is full.");

        // Honor civilian funding first. The owned port can cover base rewards with uncommitted money when needed.
        var home = At(Catalog.Home);
        var treasuryPayout = Math.Max(0, totalPayout - funding.Reserve);
        if (totalPayout > 0)
        {
            home.CivilianSpend -= totalPayout - treasuryPayout;
            if (treasuryPayout > 0) home.Port!.Funds -= treasuryPayout;
            Of(Banner.Freehold).Credits += totalPayout;
            RecordEconomy(EconomyEntryKind.CharterReward, Catalog.Home, Banner.Freehold, EconomyAccount.Civilian,
                EconomyAccount.Faction, totalPayout - treasuryPayout);
            if (treasuryPayout > 0)
                RecordEconomy(EconomyEntryKind.CharterReward, Catalog.Home, Banner.Freehold, EconomyAccount.Exchange,
                    EconomyAccount.Faction, treasuryPayout);
        }

        log.Settled |= selectedBit;

        var runtime = Charter_GetSyncedRuntime(log.Earned, log.Settled, log.CampaignHolds, log.Won);
        runtime.LastObservedSettled = log.Settled;

        if (baseReward == 0)
            return ActionResult.Accept($"{charter.Name} ratified in the registry.");

        if (treasuryPayout > 0)
            return ActionResult.Accept($"{charter.Name} filed / {totalPayout:N0} cr ({treasuryPayout:N0} cr from Home treasury).");

        if (dividend > 0 && completesBranch)
            return ActionResult.Accept(
                $"{charter.Name} filed / {totalPayout} cr ({baseReward} base + {dividend} civic bonus; {charter.Branch} branch settled).");

        if (dividend > 0)
            return ActionResult.Accept(
                $"{charter.Name} filed / {totalPayout} cr ({baseReward} base + {dividend} standing dividend).");

        if (completesBranch)
            return ActionResult.Accept(
                $"{charter.Name} filed / {baseReward} cr ({charter.Branch} branch settled).");

        return ActionResult.Accept($"{charter.Name} filed / {baseReward} cr.");
    }

    private (int Base, int Dividend, bool CompletesBranch) CharterPayout(
        int selectedIndex, ulong validEarned, ulong validSettled, long reserveCredits)
    {
        var charter = Charters[selectedIndex];
        var baseReward = Math.Max(0, charter.Reward);
        var selectedBit = 1UL << selectedIndex;
        var postSettledMask = validSettled | selectedBit;
        var available = validEarned & ~validSettled;
        var branchIndex = (int)charter.Branch;
        var completesBranch = (uint)branchIndex < Charter_BranchCount &&
            s_charterBranchMasks[branchIndex] != 0 &&
            (postSettledMask & s_charterBranchMasks[branchIndex]) == s_charterBranchMasks[branchIndex];

        var dividend = 0;
        if (baseReward > 0)
        {
            var pendingOtherCost = 0L;
            var remaining = available & ~selectedBit;
            while (remaining != 0)
            {
                var idx = BitOperations.TrailingZeroCount(remaining);
                remaining &= remaining - 1;
                if ((uint)idx < (uint)Charters.Count)
                    pendingOtherCost += Math.Max(0, Charters[idx].Reward);
            }

            // Solvency buffer ensures optional dividends never starve future base charter redemptions.
            var solvencyFloor = Charter_CivicReserveFloor + (pendingOtherCost / 2L);
            var freeSurplus = reserveCredits - baseReward - solvencyFloor;

            if (freeSurplus > 0)
            {
                var standing = Charter_ComputeCivicStanding(validEarned, postSettledMask);
                var liquidity = freeSurplus / (freeSurplus + Charter_LiquidityHalfSaturation);
                var effectiveRate = completesBranch
                    ? Charter_MaxBranchDividendRate * (0.35 + 0.65 * standing) * liquidity
                    : Charter_MaxStandardDividendRate * standing * liquidity;

                var rawDividend = (long)Math.Floor((baseReward * effectiveRate) + 0.5);
                var maxCap = (long)Math.Ceiling(baseReward * (completesBranch ? Charter_MaxBranchDividendRate : Charter_MaxStandardDividendRate));
                var boundedDividend = Math.Clamp(rawDividend, 0L, Math.Min(freeSurplus, maxCap));
                if (baseReward + boundedDividend > int.MaxValue)
                    boundedDividend = int.MaxValue - baseReward;

                dividend = (int)boundedDividend;
            }
        }

        return (baseReward, dividend, completesBranch);
    }

    public int ConnectedClaims()
    {
        var topology = Charter_AnalyzeTopology(computeResilience: false);
        return topology.LargestUncontestedComponent;
    }

    public CorridorAssessment AssessCorridor()
    {
        var progress = State.Progress;
        var topology = Charter_AnalyzeTopology(computeResilience: false);
        var fleet = Charter_SampleFleet();
        var hasLogistics = progress.Delivered >= Charter_VictoryMinDelivered;
        var terms = QuoteRatification(State.RatificationPath);
        var hasStanding = terms.Qualified;
        var status = progress.Won ? "The Far Claim is ratified" :
            progress.CampaignHolds >= terms.HoldSeconds && !CorridorCertified() ? "Hold complete. Fulfill the physical proof." :
            !hasStanding && State.RatificationPath != RatificationPath.SevenClaim ? terms.Requirement :
            Charter_DiagnoseVictoryGap(topology, fleet, progress.Delivered, progress.Treaties, hasLogistics, hasStanding, out _);
        return new(topology.LargestUncontestedComponent, topology.TotalSuppliedClaims, topology.ContestedSuppliedClaims,
            topology.TotalFreeholdSectors, fleet.Crewed, progress.Delivered, progress.CampaignHolds, progress.Won, status);
    }

    private void EvaluateVictory()
    {
        var log = State.Progress;
        if (log.Won || State.Revocation is not null) return;

        if (log.CampaignHolds < 0) log.CampaignHolds = 0;

        var runtime = Charter_GetSyncedRuntime(log.Earned, log.Settled, log.CampaignHolds, log.Won);
        runtime.EvaluationTick++;

        var topology = Charter_AnalyzeTopology(computeResilience: true);
        var fleet = Charter_SampleFleet();
        var relations = Charter_CountTradeRelations();

        var hasLogistics = log.Delivered >= Charter_VictoryMinDelivered;
        var terms = QuoteRatification(State.RatificationPath);
        var hasStanding = terms.Qualified;
        var held = topology.LargestUncontestedComponent >= Charter_VictoryMinClaims &&
            fleet.Crewed >= Charter_VictoryMinFleet &&
            hasLogistics &&
            hasStanding;

        if (held)
        {
            runtime.ErosionStreak = 0;
            runtime.LastDisruptionCode = 0;

            // Surplus claims, redundant lane loops, extra crewed hulls, and treaties build ratification shock inertia.
            var resilience = Charter_ComputeRatificationResilience(topology, fleet, relations);
            var stabilityCap = topology.CoreRedundancyEdges > 0 || topology.LargestUncontestedComponent > Charter_VictoryMinClaims
                ? Charter_MaxResilientStability
                : Charter_MaxFragileStability;
            runtime.StabilityBuffer = Math.Min(stabilityCap, runtime.StabilityBuffer + 0.12 + 0.18 * resilience);

            log.CampaignHolds = Math.Min(terms.HoldSeconds, log.CampaignHolds + 1);
            runtime.ExpectedCampaignHolds = log.CampaignHolds;

            if (log.CampaignHolds >= terms.HoldSeconds)
            {
                if ((State.RatificationPath != RatificationPath.SevenClaim && !log.RequiresCorridorProof) || !CorridorCertified()) return;
                log.Won = true;
                State.RatificationRecord = ScoreRatification(new(State.Tick, State.RatificationPath, log.Delivered, CompletedCareerFreight,
                    Of(Banner.Freehold).Losses, log.Captures, log.CorridorProof?.Offer, State.CareerMilestones));
                runtime.LastObservedWon = true;
                AdvanceCharters();
                Report($"The Far Claim is ratified under the {terms.Name}. Seven linked sectors answer to the Freehold.", NoticeKind.Claim);
                return;
            }

            Charter_ReportHoldMilestone(runtime, log.CampaignHolds, terms.HoldSeconds, topology);
            return;
        }

        var diagnosis = Charter_DiagnoseVictoryGap(topology, fleet, log.Delivered, log.Treaties, hasLogistics, hasStanding, out var disruptionCode);
        if (!hasStanding && State.RatificationPath != RatificationPath.SevenClaim)
            diagnosis = terms.Requirement;

        if (log.CampaignHolds > 0)
        {
            var marginalBreach = hasLogistics && hasStanding && (
                (topology.LargestSuppliedComponent >= Charter_VictoryMinClaims &&
                 topology.LargestUncontestedComponent >= Charter_VictoryMinClaims - 2 &&
                 fleet.Crewed >= Charter_VictoryMinFleet) ||
                (topology.LargestUncontestedComponent == Charter_VictoryMinClaims - 1 &&
                 fleet.Crewed >= Charter_VictoryMinFleet) ||
                (topology.LargestUncontestedComponent >= Charter_VictoryMinClaims &&
                 fleet.Crewed == Charter_VictoryMinFleet - 1));

            var moderateBreach = topology.LargestSuppliedComponent >= Charter_VictoryMinClaims - 2 &&
                fleet.Crewed >= Charter_VictoryMinFleet - 2;

            if (marginalBreach && runtime.StabilityBuffer >= 1.0)
            {
                runtime.StabilityBuffer = Math.Max(0.0, runtime.StabilityBuffer - 1.0);
                runtime.ExpectedCampaignHolds = log.CampaignHolds;
                if (runtime.LastDisruptionCode != disruptionCode)
                {
                    runtime.LastDisruptionCode = disruptionCode;
                    Report(
                        $"Ratification under strain ({log.CampaignHolds}/{terms.HoldSeconds}): {diagnosis} — stability buffer holding.",
                        NoticeKind.Claim);
                }
                return;
            }

            runtime.ErosionStreak++;
            int decay;
            if (marginalBreach)
            {
                runtime.StabilityBuffer = 0.0;
                decay = 1;
            }
            else if (moderateBreach)
            {
                runtime.StabilityBuffer = 0.0;
                decay = Math.Min(4, 2 + (runtime.ErosionStreak / 2));
            }
            else
            {
                runtime.StabilityBuffer = 0.0;
                decay = topology.LargestSuppliedComponent < 4
                    ? log.CampaignHolds
                    : Math.Max(5, (log.CampaignHolds + 2) / 3);
            }

            log.CampaignHolds = Math.Max(0, log.CampaignHolds - decay);
            runtime.ExpectedCampaignHolds = log.CampaignHolds;

            // Re-arm passed milestone notices with a 3-tick hysteresis deadband so brief dips do not flicker alerts.
            Charter_ReconcileMilestoneHysteresis(runtime, log.CampaignHolds, terms.HoldSeconds);

            if (log.CampaignHolds == 0)
            {
                ResetCorridorWitness();
                runtime.MilestoneMask = 0;
                runtime.LastDisruptionCode = disruptionCode;
                runtime.LastDiagnosticTick = runtime.EvaluationTick;
                Report($"Far Claim ratification collapsed: {diagnosis}.", NoticeKind.Claim);
            }
            else if (runtime.LastDisruptionCode != disruptionCode || runtime.ErosionStreak == 1 || runtime.ErosionStreak % 5 == 0)
            {
                runtime.LastDisruptionCode = disruptionCode;
                Report(
                    $"Ratification slipping ({log.CampaignHolds}/{terms.HoldSeconds}): {diagnosis}.",
                    NoticeKind.Claim);
            }

            return;
        }

        runtime.StabilityBuffer = Math.Max(0.0, runtime.StabilityBuffer - 0.5);
        runtime.ErosionStreak = 0;
        runtime.ExpectedCampaignHolds = 0;

        // When the player already holds enough supplied sectors to be on the doorstep of ratification, explain the blocker.
        if (topology.TotalSuppliedClaims >= Charter_VictoryMinClaims &&
            (runtime.LastDisruptionCode != disruptionCode ||
             runtime.EvaluationTick - runtime.LastDiagnosticTick >= Charter_DiagnosticCooldownTicks))
        {
            runtime.LastDisruptionCode = disruptionCode;
            runtime.LastDiagnosticTick = runtime.EvaluationTick;
            Report($"Far Claim ratification awaits: {diagnosis}.", NoticeKind.Claim);
        }
    }

    private RatificationHistory Charter_GetSyncedRuntime(ulong earned, ulong settled, int holds, bool won)
    {
        var runtime = State.Progress.Ratification;

        var stateDiscontinuity = !runtime.Initialized ||
            (runtime.LastObservedEarned & ~earned) != 0 ||
            (runtime.LastObservedSettled & ~settled) != 0 ||
            (runtime.LastObservedWon && !won) ||
            (runtime.ExpectedCampaignHolds >= 0 && Math.Abs(holds - runtime.ExpectedCampaignHolds) > 1);

        if (stateDiscontinuity)
        {
            runtime.Initialized = true;
            runtime.LastObservedEarned = earned;
            runtime.LastObservedSettled = settled;
            runtime.LastObservedWon = won;
            runtime.ExpectedCampaignHolds = Math.Max(0, holds);
            runtime.DeferredNoticeMask = 0;
            runtime.ErosionStreak = 0;
            runtime.LastDisruptionCode = 0;
            runtime.LastDiagnosticTick = 0;
            runtime.EvaluationTick = 0;
            runtime.StabilityBuffer = Math.Min(1.5, Math.Max(0, holds) * 0.1);

            var validEarned = earned & s_charterValidMask;
            uint announced = 0;
            for (var b = 0; b < Charter_BranchCount; b++)
            {
                var mask = s_charterBranchMasks[b];
                if (mask != 0 && (validEarned & mask) == mask)
                    announced |= 1u << b;
            }
            runtime.AnnouncedBranchMask = announced;

            uint milestones = 0;
            if (holds >= 1) milestones |= 1u << 0;
            var target = QuoteRatification(State.RatificationPath).HoldSeconds;
            if (holds >= target / 3) milestones |= 1u << 1;
            if (holds >= target * 2 / 3) milestones |= 1u << 2;
            if (holds >= target * 5 / 6) milestones |= 1u << 3;
            runtime.MilestoneMask = milestones;
        }

        return runtime;
    }

    private Charter_FleetSnapshot Charter_SampleFleet()
    {
        var alive = 0;
        var crewed = 0;
        var readinessSum = 0.0;

        foreach (var ship in State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold) continue;
            alive++;

            if (ship.Crew >= ship.RequiredCrew)
            {
                crewed++;
                readinessSum += 1.0;
                continue;
            }

            var req = (double)ship.RequiredCrew;
            var cur = (double)ship.Crew;
            if (double.IsFinite(req) && double.IsFinite(cur) && req > 0.0 && cur > 0.0)
                readinessSum += Math.Clamp(cur / req, 0.0, 1.0);
        }

        var avgReadiness = alive > 0 ? readinessSum / alive : 0.0;
        return new Charter_FleetSnapshot(alive, crewed, avgReadiness);
    }

    private int Charter_CountSuppliedClaims()
    {
        var claims = 0;
        foreach (var sector in State.Sectors)
            if (sector.Controller == Banner.Freehold && Supplied(sector.Id))
                claims++;
        return claims;
    }

    private int Charter_CountTradeRelations()
    {
        var relations = 0;
        foreach (var pair in State.Diplomacy)
            if (pair.A == Banner.Freehold && pair.Status == Relation.Trade)
                relations++;
        return relations;
    }

    private const int Charter_TreatySupplyQuotaValue = 2500;

    private bool Charter_HasProbeOperation() =>
        State.Exploration is { } exploration &&
        (exploration.Anomalies is { Count: > 0 } || exploration.Relics is { Count: > 0 } ||
         exploration.BannerIntel?.Any(static value => value > 0) == true);

    private bool Charter_HasMoonDrill() =>
        State.Strategic is { MoonDrillSectors.Count: > 0 };

    private bool Charter_HasVerifiedFreightDelivery() =>
        State.Facts is { } facts && facts.Recent.Any(f => f.Kind == SettlementFactKind.FreightDelivered && f.Quantity > 0);

    private bool Charter_SustainedTargetStock()
    {
        if (State.Facts is not { } facts ||
            !facts.Recent.Any(f => f.Kind == SettlementFactKind.FreightDelivered && f.Quantity > 0))
            return false;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Relay)) continue;
            foreach (var material in Catalog.Materials)
            {
                var consumedCycles = 0;
                var delivered = 0;
                foreach (var sample in port.Processing.StockHistory)
                {
                    if (sample.DepotConsumed[material] <= 0) continue;
                    consumedCycles++;
                    delivered += sample.DepotDelivered[material];
                }
                if (consumedCycles >= 3 && delivered > 0) return true;
            }
        }
        return false;
    }

    private bool Charter_HasCoreDepotOrEffectiveHub()
    {
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold } port &&
                (port.IsCoreDepot && port.Has(Facility.Depot) ||
                 port.Specialization != HubSpecialization.None && port.HubEvidence > 0))
                return true;
        return false;
    }

    private bool Charter_HasOfficerContribution()
    {
        if (State.Governance?.Officers is not { } officers) return false;
        return officers.Any(officer => officer is not null && officer.Service is { } service && service.Total > 0);
    }

    private int Charter_CompletedFreightContracts()
    {
        var tracked = Charter_RecordFreightDeliveries();
        if (tracked >= 3) return tracked;
        var current = 0;
        HashSet<int>? seen = null;
        foreach (var ship in State.Ships)
        {
            if (ship.LastFreight is not { Outcome: FreightOutcome.Delivered } receipt) continue;
            seen ??= [];
            if (seen.Add(receipt.Id.Value)) current++;
        }
        return Math.Max(tracked, current);
    }

    private bool Charter_HasCoreDepotOrHubSpecialization()
    {
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold } port &&
                (port.IsCoreDepot && port.Has(Facility.Depot) || port.Specialization != HubSpecialization.None))
                return true;
        return false;
    }

    private bool Charter_HasLevelTwoPort()
    {
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold, Level: >= 2 } port)
                return true;
        return false;
    }

    private bool Charter_HasLevelTwoSlipway()
    {
        foreach (var sector in State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold, Level: >= 2 } port && port.Has(Facility.Shipyard))
                return true;
        return false;
    }

    private bool Charter_HasAssignedNamedOfficer()
    {
        if (State.Governance?.Officers is not { } officers) return false;
        foreach (var officer in officers)
            if (officer is { AssignedShip: not null } or { AssignedSector: not null })
                return true;
        return false;
    }

    private bool Charter_CorridorCrisisHandled() =>
        State.CorridorCrises is { ResolvedMask: not 0 };

    private int Charter_FortifiedCorridorClaims()
    {
        var fortified = 0;
        foreach (var sector in State.Sectors)
        {
            if (sector.Controller != Banner.Freehold || !Supplied(sector.Id) || sector.Port is not { Owner: Banner.Freehold } port)
                continue;
            var armedPresence = false;
            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Sector != sector.Id) continue;
                if (ship.Hull is Hull.Escort or Hull.Frigate or Hull.Capital) { armedPresence = true; break; }
            }
            if (port.Has(Facility.Battery) || port.Specialization != HubSpecialization.None || port.Level >= 2 ||
                port.ReinforcementArmed || armedPresence)
                fortified++;
        }
        return fortified;
    }

    private bool Charter_TreatySupplyQuotaMet()
    {
        if (State.Progress.Delivered < 18) return false;
        foreach (var pair in State.Diplomacy)
        {
            if (pair.A != Banner.Freehold || pair.Status != Relation.Trade) continue;
            if (pair.TradeVolume >= Charter_TreatySupplyQuotaValue) return true;
        }
        return false;
    }

    private double Charter_ComputeCivicStanding(ulong earnedMask, ulong settledMask)
    {
        var topology = Charter_AnalyzeTopology(computeResilience: true);
        var fleet = Charter_SampleFleet();
        var relations = Charter_CountTradeRelations();

        // Territorial health blends uncontested core scale, supply integrity, and lane redundancy.
        var coreProgress = Math.Clamp(topology.LargestUncontestedComponent / (double)Charter_VictoryMinClaims, 0.0, 1.0);
        var supplyIntegrity = topology.TotalFreeholdSectors > 0
            ? (double)topology.TotalSuppliedClaims / topology.TotalFreeholdSectors
            : 0.0;
        var redundancyBonus = topology.CoreRedundancyEdges > 0
            ? topology.CoreRedundancyEdges / (topology.CoreRedundancyEdges + 2.0)
            : 0.0;
        var territoryScore = (0.55 * coreProgress) + (0.25 * supplyIntegrity) + (0.20 * redundancyBonus);

        // Fleet readiness uses Michaelis-Menten saturation so additional crewed hulls yield smooth diminishing returns.
        var fleetScale = fleet.Crewed / (fleet.Crewed + 3.0);
        var fleetScore = (0.65 * fleetScale) + (0.35 * fleet.AverageReadiness);

        // Diplomatic posture saturates smoothly with each active trade relation.
        var diplomacyScore = 1.0 - Math.Exp(-0.65 * relations);

        // Charter & branch mastery blends total completion with settled branch breadth.
        var totalCharters = Math.Max(1, Math.Min(Charters.Count, 64));
        var earnedFraction = BitOperations.PopCount(earnedMask) / (double)totalCharters;
        var settledBranches = 0;
        for (var b = 0; b < Charter_BranchCount; b++)
        {
            var mask = s_charterBranchMasks[b];
            if (mask != 0 && (settledMask & mask) == mask)
                settledBranches++;
        }
        var branchFraction = settledBranches / (double)Charter_BranchCount;
        var masteryScore = (0.55 * earnedFraction) + (0.45 * branchFraction);

        return Math.Clamp(
            (0.30 * territoryScore) + (0.25 * fleetScore) + (0.20 * diplomacyScore) + (0.25 * masteryScore),
            0.0,
            1.0);
    }

    private static double Charter_ComputeRatificationResilience(
        Charter_TopologySnapshot topology,
        Charter_FleetSnapshot fleet,
        int tradeRelations)
    {
        var surplusClaims = Math.Max(0, topology.LargestUncontestedComponent - Charter_VictoryMinClaims);
        var claimFactor = surplusClaims / (surplusClaims + 2.0);
        var loopFactor = topology.CoreRedundancyEdges / (topology.CoreRedundancyEdges + 2.0);
        var chokepointPenalty = topology.LargestUncontestedComponent > 2
            ? Math.Clamp(topology.CoreChokepoints / (double)(topology.LargestUncontestedComponent - 2), 0.0, 1.0)
            : 0.0;
        var surplusFleet = Math.Max(0, fleet.Crewed - Charter_VictoryMinFleet);
        var fleetFactor = surplusFleet / (surplusFleet + 3.0);
        var treatyFactor = 1.0 - Math.Exp(-0.5 * tradeRelations);

        return Math.Clamp(
            (0.30 * claimFactor) +
            (0.30 * loopFactor) +
            (0.20 * fleetFactor) +
            (0.20 * treatyFactor) -
            (0.20 * chokepointPenalty),
            0.0,
            1.0);
    }

    private Charter_TopologySnapshot Charter_AnalyzeTopology(bool computeResilience)
    {
        var totalSectors = 0;
        var totalFreehold = 0;
        var totalSupplied = 0;
        var contestedSupplied = 0;
        var uncontestedMask = default(SectorMask);
        var suppliedMask = default(SectorMask);

        foreach (var sector in State.Sectors)
        {
            totalSectors++;
            if (sector.Controller != Banner.Freehold) continue;
            totalFreehold++;

            if (!Supplied(sector.Id)) continue;
            totalSupplied++;

            var uncontested = HasUncontestedSupply(sector.Id);
            if (!uncontested) contestedSupplied++;

            var id = sector.Id.Value;
            if ((uint)id >= 128u) continue;
            suppliedMask = suppliedMask.With(id);
            if (uncontested) uncontestedMask = uncontestedMask.With(id);
        }

        if (suppliedMask.IsZero)
        {
            return new Charter_TopologySnapshot(
                totalSectors,
                totalFreehold,
                totalSupplied,
                contestedSupplied,
                0,
                0,
                0,
                0);
        }

        // Stack-allocated 128-sector bit-adjacency matrix enables O(V + E) BFS, unique edge counting, and cut-vertex detection.
        Span<SectorMask> adj = stackalloc SectorMask[Catalog.SectorCount];
        adj.Clear();

        foreach (var lane in Network.Lanes)
        {
            var a = lane.A.Value;
            var b = lane.B.Value;
            if ((uint)a >= 128u || (uint)b >= 128u || a == b ||
                (uint)a >= (uint)adj.Length || (uint)b >= (uint)adj.Length) continue;
            if (!suppliedMask.Contains(a) || !suppliedMask.Contains(b)) continue;

            adj[a] = adj[a].With(b);
            adj[b] = adj[b].With(a);
        }

        var largestUncontestedMask = Charter_FindLargestComponentMask(uncontestedMask, adj, out var largestUncontestedSize);
        var largestSuppliedSize = suppliedMask == uncontestedMask
            ? largestUncontestedSize
            : Charter_FindLargestComponentSize(suppliedMask, adj);

        var redundancyEdges = 0;
        var chokepoints = 0;

        if (computeResilience && largestUncontestedSize >= 3)
        {
            var degreeSum = 0;
            var scan = largestUncontestedMask;
            while (!scan.IsZero)
            {
                var node = scan.LowestIndex;
                scan = scan.Without(node);
                degreeSum += (adj[node] & largestUncontestedMask).Count;
            }

            var uniqueEdges = degreeSum / 2;
            redundancyEdges = Math.Max(0, uniqueEdges - (largestUncontestedSize - 1));

            chokepoints = Charter_CountCutVertices(largestUncontestedMask, adj);
        }

        return new Charter_TopologySnapshot(
            totalSectors,
            totalFreehold,
            totalSupplied,
            contestedSupplied,
            largestUncontestedSize,
            largestSuppliedSize,
            redundancyEdges,
            chokepoints);
    }

    private static SectorMask Charter_FindLargestComponentMask(SectorMask mask, ReadOnlySpan<SectorMask> adj, out int bestSize)
    {
        bestSize = 0;
        var bestMask = default(SectorMask);
        var remaining = mask;

        while (!remaining.IsZero)
        {
            var seed = SectorMask.Bit(remaining.LowestIndex);
            var component = Charter_TraverseComponent(seed, remaining, adj);
            var size = component.Count;
            if (size > bestSize)
            {
                bestSize = size;
                bestMask = component;
            }
            remaining &= ~component;
        }

        return bestMask;
    }

    private static int Charter_FindLargestComponentSize(SectorMask mask, ReadOnlySpan<SectorMask> adj)
    {
        Charter_FindLargestComponentMask(mask, adj, out var bestSize);
        return bestSize;
    }

    private static int Charter_CountCutVertices(SectorMask mask, ReadOnlySpan<SectorMask> adj)
    {
        Span<int> disc = stackalloc int[Catalog.SectorCount];
        Span<int> low = stackalloc int[Catalog.SectorCount];
        Span<int> parent = stackalloc int[Catalog.SectorCount];
        Span<int> stack = stackalloc int[Catalog.SectorCount];
        Span<SectorMask> remaining = stackalloc SectorMask[Catalog.SectorCount];
        Span<bool> cut = stackalloc bool[Catalog.SectorCount];
        disc.Fill(-1);
        parent.Fill(-1);
        cut.Clear();
        var root = mask.LowestIndex;
        var time = 0;
        var rootChildren = 0;
        var top = 0;
        stack[top++] = root;
        disc[root] = low[root] = time++;
        remaining[root] = adj[root] & mask;
        while (top > 0)
        {
            var u = stack[top - 1];
            var neighbors = remaining[u];
            if (!neighbors.IsZero)
            {
                var v = neighbors.LowestIndex;
                remaining[u] = neighbors.Without(v);
                if (disc[v] < 0)
                {
                    parent[v] = u;
                    if (u == root) rootChildren++;
                    disc[v] = low[v] = time++;
                    remaining[v] = adj[v] & mask;
                    stack[top++] = v;
                }
                else if (v != parent[u] && disc[v] < low[u]) low[u] = disc[v];
                continue;
            }
            top--;
            if (top > 0)
            {
                var p = stack[top - 1];
                if (low[u] < low[p]) low[p] = low[u];
                if (p != root && low[u] >= disc[p]) cut[p] = true;
            }
        }
        var count = 0;
        var scan = mask;
        while (!scan.IsZero)
        {
            var node = scan.LowestIndex;
            scan = scan.Without(node);
            if (cut[node]) count++;
        }
        if (rootChildren > 1) count++;
        return count;
    }

    private static SectorMask Charter_TraverseComponent(SectorMask seed, SectorMask allowedMask, ReadOnlySpan<SectorMask> adj)
    {
        var visited = seed;
        var frontier = seed;

        while (!frontier.IsZero)
        {
            var nextFrontier = default(SectorMask);
            var cursor = frontier;
            while (!cursor.IsZero)
            {
                var node = cursor.LowestIndex;
                cursor = cursor.Without(node);
                nextFrontier |= adj[node] & allowedMask & ~visited;
            }
            visited |= nextFrontier;
            frontier = nextFrontier;
        }

        return visited;
    }

    private int Charter_ComputeLargeConnectedClaims(bool includeContested)
    {
        var idToIndex = new Dictionary<int, int>();
        foreach (var sector in State.Sectors)
        {
            if (sector.Controller != Banner.Freehold || !Supplied(sector.Id)) continue;
            if (!includeContested)
            {
                if (IsCorridorContested(sector.Id)) continue;
            }

            var id = sector.Id.Value;
            if (id < 0 || idToIndex.ContainsKey(id)) continue;
            idToIndex[id] = idToIndex.Count;
        }

        var count = idToIndex.Count;
        if (count <= 1) return count;

        Span<int> parent = count <= 256 ? stackalloc int[count] : new int[count];
        Span<int> size = count <= 256 ? stackalloc int[count] : new int[count];
        for (var i = 0; i < count; i++)
        {
            parent[i] = i;
            size[i] = 1;
        }

        var best = 1;
        foreach (var lane in Network.Lanes)
        {
            if (!idToIndex.TryGetValue(lane.A.Value, out var ia) ||
                !idToIndex.TryGetValue(lane.B.Value, out var ib))
                continue;

            var ra = Charter_FindRoot(parent, ia);
            var rb = Charter_FindRoot(parent, ib);
            if (ra == rb) continue;

            if (size[ra] < size[rb]) (ra, rb) = (rb, ra);
            parent[rb] = ra;
            size[ra] += size[rb];
            if (size[ra] > best) best = size[ra];
        }

        return best;
    }

    private static int Charter_FindRoot(Span<int> parent, int node)
    {
        var root = node;
        while (parent[root] != root)
            root = parent[root];

        while (parent[node] != root)
        {
            var next = parent[node];
            parent[node] = root;
            node = next;
        }

        return root;
    }

    private void Charter_ReportHoldMilestone(RatificationHistory runtime, int holds, int target, Charter_TopologySnapshot topology)
    {
        if (holds >= 1 && (runtime.MilestoneMask & (1u << 0)) == 0)
        {
            runtime.MilestoneMask |= 1u << 0;
            var posture = topology.CoreRedundancyEdges > 0
                ? "resilient multi-lane network"
                : "single-lane corridor — guard chokepoints";
            Report(
                $"Ratification opened ({holds}/{target}): seven connected supplied sectors answer to the Freehold ({posture}).",
                NoticeKind.Claim);
        }
        else if (holds >= target / 3 && (runtime.MilestoneMask & (1u << 1)) == 0)
        {
            runtime.MilestoneMask |= 1u << 1;
            Report($"Far Claim ratification holds steady ({holds}/{target}).", NoticeKind.Claim);
        }
        else if (holds >= target * 2 / 3 && (runtime.MilestoneMask & (1u << 2)) == 0)
        {
            runtime.MilestoneMask |= 1u << 2;
            Report($"Far Claim ratification enters the final third ({holds}/{target}).", NoticeKind.Claim);
        }
        else if (holds >= target * 5 / 6 && (runtime.MilestoneMask & (1u << 3)) == 0)
        {
            runtime.MilestoneMask |= 1u << 3;
            Report($"Far Claim ratification imminent ({holds}/{target}): hold the corridor.", NoticeKind.Claim);
        }
    }

    private static void Charter_ReconcileMilestoneHysteresis(RatificationHistory runtime, int holds, int target)
    {
        if (holds < target / 3 - 18) runtime.MilestoneMask &= ~(1u << 1);
        if (holds < target * 2 / 3 - 18) runtime.MilestoneMask &= ~(1u << 2);
        if (holds < target * 5 / 6 - 18) runtime.MilestoneMask &= ~(1u << 3);
    }

    private static string Charter_DiagnoseVictoryGap(
        Charter_TopologySnapshot topology,
        Charter_FleetSnapshot fleet,
        double delivered,
        int treaties,
        bool hasLogistics,
        bool hasStanding,
        out int disruptionCode)
    {
        if (topology.LargestUncontestedComponent < Charter_VictoryMinClaims)
        {
            if (topology.LargestSuppliedComponent >= Charter_VictoryMinClaims && topology.ContestedSuppliedClaims > 0)
            {
                disruptionCode = 1;
                return topology.ContestedSuppliedClaims == 1
                    ? "1 supplied sector under hostile contest"
                    : $"{topology.ContestedSuppliedClaims} supplied sectors under hostile contest";
            }

            if (topology.TotalSuppliedClaims >= Charter_VictoryMinClaims)
            {
                disruptionCode = 2;
                return $"link supplied claims into one contiguous corridor ({topology.LargestUncontestedComponent}/{Charter_VictoryMinClaims} connected)";
            }

            if (topology.TotalFreeholdSectors >= Charter_VictoryMinClaims && topology.TotalSuppliedClaims < Charter_VictoryMinClaims)
            {
                disruptionCode = 3;
                var unsupplied = topology.TotalFreeholdSectors - topology.TotalSuppliedClaims;
                return $"restore supply lines ({topology.TotalSuppliedClaims}/{Charter_VictoryMinClaims} supplied; {unsupplied} cut off)";
            }

            disruptionCode = 4;
            return $"hold {Charter_VictoryMinClaims} connected supplied sectors ({topology.LargestUncontestedComponent}/{Charter_VictoryMinClaims})";
        }

        if (fleet.Crewed < Charter_VictoryMinFleet)
        {
            disruptionCode = 5;
            return $"maintain {Charter_VictoryMinFleet} crewed Freehold hulls ({fleet.Crewed}/{Charter_VictoryMinFleet})";
        }

        if (!hasLogistics)
        {
            disruptionCode = 6;
            var deliveredWhole = double.IsFinite(delivered) ? (long)Math.Max(0.0, Math.Floor(delivered)) : 0L;
            return $"deliver {Charter_VictoryMinDelivered} t via fleet orders ({deliveredWhole}/{Charter_VictoryMinDelivered} t)";
        }

        if (!hasStanding)
        {
            disruptionCode = 7;
            return $"establish military or diplomatic standing (1 defeat/capture or {Charter_VictoryMinTreaties} treaties; {treaties}/{Charter_VictoryMinTreaties})";
        }

        disruptionCode = 0;
        return "criteria pending";
    }

    private readonly struct Charter_FleetSnapshot
    {
        public readonly int Alive;
        public readonly int Crewed;
        public readonly double AverageReadiness;

        public Charter_FleetSnapshot(int alive, int crewed, double averageReadiness)
        {
            Alive = alive;
            Crewed = crewed;
            AverageReadiness = averageReadiness;
        }
    }

    private readonly struct Charter_TopologySnapshot
    {
        public readonly int TotalSectors;
        public readonly int TotalFreeholdSectors;
        public readonly int TotalSuppliedClaims;
        public readonly int ContestedSuppliedClaims;
        public readonly int LargestUncontestedComponent;
        public readonly int LargestSuppliedComponent;
        public readonly int CoreRedundancyEdges;
        public readonly int CoreChokepoints;

        public Charter_TopologySnapshot(
            int totalSectors,
            int totalFreeholdSectors,
            int totalSuppliedClaims,
            int contestedSuppliedClaims,
            int largestUncontestedComponent,
            int largestSuppliedComponent,
            int coreRedundancyEdges,
            int coreChokepoints)
        {
            TotalSectors = totalSectors;
            TotalFreeholdSectors = totalFreeholdSectors;
            TotalSuppliedClaims = totalSuppliedClaims;
            ContestedSuppliedClaims = contestedSuppliedClaims;
            LargestUncontestedComponent = largestUncontestedComponent;
            LargestSuppliedComponent = largestSuppliedComponent;
            CoreRedundancyEdges = coreRedundancyEdges;
            CoreChokepoints = coreChokepoints;
        }
    }

}
