using System.Linq;
using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly string[] OperationsTabs = ["FREIGHT", "DISCOVERY", "INDUSTRY", "DIPLOMACY", "PEOPLE", "FRONTIER"];
    private bool operationsOpen;
    private int operationsTab;
    private string operationsNotice = "Select an operation. Every action shows its quote or refusal here.";

    private void RunOperation(Func<ActionResult> action)
    {
        var result = action();
        operationsNotice = result.Message;
        if (result.Ok)
        {
            campaignDirty = true;
            saveRevision++;
            audio.Play(NoticeKind.Info, worldTime, muted);
        }
        Toast(result.Message, result.Ok);
    }

    private void DrawOperationsDesk()
    {
        Surface(new(38, 218, 1367, 625), Ink.Amber);
        var tabs = OperationsTabs;
        for (var i = 0; i < tabs.Length; i++)
        {
            var index = i;
            Control(new(54 + i * 223, 232, 215, 38), tabs[i], () => operationsTab = index, true,
                operationsTab == i, ControlStyle.Tab, Mark.Charter);
        }
        draw.Rect(54, 282, 1334, 1, Ink.Line);
        Label("COMPANY OPERATIONS", 56, 296, Ink.Amber);
        DrawTrimmed(operationsNotice, 56, 316, 1320, 13, Ink.Dim);
        draw.Rect(54, 342, 1334, 1, Ink.Line);
        switch (operationsTab)
        {
            case 0: DrawOperationsFreight(); break;
            case 1: DrawOperationsDiscovery(); break;
            case 2: DrawOperationsIndustry(); break;
            case 3: DrawOperationsDiplomacy(); break;
            case 4: DrawOperationsPeople(); break;
            default: DrawOperationsFrontier(); break;
        }
        Control(new(56, 782, 240, 42), "BACK TO CHARTERS", () => operationsOpen = false, glyph: Mark.None);
        DrawTrimmed("Actions apply immediately. Check the result below COMPANY OPERATIONS.", 310, 795, 1078, 15, Ink.Dim);
    }

    private void DrawOperationsFreight()
    {
        // The simulation reconciles recovered shortages every five seconds. Use the
        // current quote in between, without closing a job or changing a funding hold.
        var active = campaign.OpenOpportunities();
        var accepted = active.Where(o => o.Status == OpportunityStatus.Accepted).ToArray();
        var cancel = accepted.FirstOrDefault();
        SupplyOpportunity? open = null;
        OpportunityQuote quote = default;
        foreach (var candidate in active)
        {
            if (campaign.State.Tick >= candidate.DeadlineTick) continue;
            var offer = campaign.QuoteOpportunityResponse(candidate.Id, maxUnits: 5);
            if (offer.RemainingNeed <= 0 || offer.UnitsAvailable <= 0) continue;
            if (open is not null && offer.Blocker is not null) continue;
            open = candidate;
            quote = offer;
            if (offer.Blocker is null) break;
        }
        var lot = quote.UnitsAvailable;
        var available = open is not null && quote.Blocker is null;
        if (open is null)
            DrawTrimmed("No open supply requests. Check back when a relay needs cells.", 56, 358, 640, 13, Ink.Dim);
        else
        {
            DrawTrimmed($"{Catalog.Sector(open.Sector).Name} · {quote.RemainingNeed} t short", 56, 348, 640, 14, Ink.Text);
            DrawTrimmed($"{lot} t {open.Material} at {quote.RewardPerUnit} cr/t · hold {quote.TotalReward} cr",
                56, 373, 640, 13, available ? Ink.Mint : Ink.Dim);
        }
        Control(new(720, 350, 300, 38), "ACCEPT OPEN OBLIGATION",
            () => { if (open is not null && available) RunOperation(() => campaign.Execute(new AcceptOpportunity(open.Id, lot, quote.Revision))); },
            available, disabledReason: open is null ? "NO OPEN OBLIGATION" : quote.Blocker, glyph: Mark.Charter);
        Control(new(1034, 350, 300, 38), "CANCEL ACCEPTED OBLIGATION",
            () => { if (cancel is not null) RunOperation(() => campaign.Execute(new CancelOpportunity(cancel.Id))); },
            cancel is not null, disabledReason: "NO ACCEPTED OBLIGATION", glyph: Mark.Lock);
        DrawTrimmed(cancel is null ? "No accepted funding holds."
            : $"Accepted: {accepted.Length} · held {accepted.Sum(o => o.HeldCredits)} cr · Cancel releases #{cancel.Id} at {Catalog.Sector(cancel.Sector).Name}",
            56, 404, 1260, 13, Ink.Dim);

        var neighbor = campaign.Network.Neighbors(Catalog.Home).ToArray()
            .FirstOrDefault(id => campaign.At(id).Port is { Owner: Banner.Freehold, Integrity: > 0 },
                campaign.Network.Neighbors(Catalog.Home)[0]);
        var agreement = campaign.Agreements.FirstOrDefault();
        Control(new(56, 438, 310, 38), "SIGN 2-PERIOD CELLS AGREEMENT",
            () => RunOperation(() => campaign.Execute(new SignAgreement(Catalog.Home, neighbor, Material.Cells, 2, 20, 2, 30, 10))),
            campaign.Credits > 0, disabledReason: campaign.Credits <= 0 ? "NEED CREDITS TO SIGN" : null,
            glyph: Mark.Exchange);
        Control(new(382, 438, 300, 38), "PUBLISH CELLS REPORT",
            () => RunOperation(() => campaign.Execute(new PublishObservationReport(Catalog.Home, Material.Cells, false))), glyph: Mark.Scanner);
        var carrier = UninsuredCarrier;
        var contract = carrier?.Freight;
        var policy = carrier == null ? default : campaign.QuoteInsurance(carrier.Id, 200, InsuranceCause.HullLoss);
        Control(new(698, 438, 310, 38), "BIND HAULER POLICY", () => RunOperation(() =>
        {
            if (carrier == null || contract == null || carrier.Freight?.Id != contract.Id ||
                campaign.QuoteInsurance(carrier.Id, 200, InsuranceCause.HullLoss) != policy)
                return ActionResult.Reject("Freight or price changed. Review the policy again.");
            return campaign.Execute(new BindInsurance(carrier.Id, 200, InsuranceCause.HullLoss));
        }), carrier != null && policy.Blocker == null, glyph: Mark.Fleet,
            disabledReason: carrier != null ? policy.Blocker : WorkingCarrier == null ? "SIGN A FREIGHT CONTRACT FIRST" : "ACTIVE SHIPMENT ALREADY INSURED");
        Control(new(1024, 438, 310, 38), "ACT ON LATEST REPORT",
            () => RunOperation(() =>
            {
                var report = campaign.State.TradeReports?.LastOrDefault();
                if (report is null) return ActionResult.Reject("No trade report published.");
                var buyer = report.PermittedBuyers.Select(b => (Banner)b).FirstOrDefault();
                return campaign.Execute(new ActOnReport(report.Id, buyer));
            }), glyph: Mark.Diplomacy);
        DrawTrimmed(agreement is null ? "No repeat agreement." : $"Agreement {agreement.Id}: {agreement.Material} {agreement.Units}t every {agreement.PeriodTicks / Campaign.TicksPerSecond}s · booked {agreement.PeriodsBooked}/{agreement.PeriodsTotal}" +
            $"{(agreement.Breached ? " · BREACHED" : "")}", 56, 492, 1260, 14, agreement?.Breached == true ? Ink.Red : Ink.Dim);
        var report = campaign.State.TradeReports?.LastOrDefault();
        DrawTrimmed(report == null ? "No observation reports published." :
            $"Latest report · {Catalog.Sector(report.Sector).Name} · {MaterialLabel(report.Material)} · {(campaign.State.Tick - report.Tick) / Campaign.TicksPerSecond}s ago · confidence {report.Confidence}%",
            56, 520, 1260, 13, Ink.Dim);
        DrawTrimmed(campaign.State.InsurancePolicies is { Count: > 0 } policies ? $"Insurance reserves {campaign.State.InsuranceReserve} cr · policies {policies.Count} · last #{policies[^1].Id} · {(policies[^1].Active ? "active" : policies[^1].Note)}" : "No insurance policies bound.",
            56, 548, 1260, 13, Ink.Dim);
        Section("ARRANGE DELIVERY", 56, 598, Ink.Amber, Mark.Haul);
        DrawTrimmed($"A two-period agreement funds 2 t of cells to {Catalog.Sector(neighbor).Name} every 30s · 40 cr per period.",
            56, 632, 1270, 16, Ink.Text);
        DrawTrimmed("Signing does not assign a ship. Send a crew with a matching Haul order in Fleet. Check its delivery receipt.",
            56, 663, 1270, 16, Ink.Text);
        var cover = carrier != null
            ? $"{carrier.Name} · Hull loss · {policy.Premium} cr premium · {policy.Deductible} cr deductible · Up to {policy.MaximumCover} cr covered"
            : WorkingCarrier is { Freight: { } job } insured
                ? $"{insured.Name} · Insured to {Catalog.Sector(job.Terms.Destination).Name} · Check the deadline in the freight office."
                : "Insurance needs a signed freight contract. Choose a carrier in the freight office and review the deadline.";
        DrawTrimmed(cover, 56, 694, 1270, 16, Ink.Text);
        Control(new(56, 728, 300, 38), "OPEN FREIGHT OFFICE", () =>
        {
            operationsOpen = false;
            OpenFreightOffice(WorkingCarrier);
        }, glyph: Mark.Exchange);
        Control(new(380, 728, 300, 38), "REVIEW FLEET", () =>
        {
            operationsOpen = false;
            Navigate(Deck.Fleet);
            if (CellCarrier(neighbor) is { } hauler) SelectShip(hauler);
        }, glyph: Mark.Fleet);
    }

    private void DrawOperationsDiscovery()
    {
        var site = campaign.DiscoverySites.FirstOrDefault(s => s.Status is DiscoveryStatus.Reported or DiscoveryStatus.Verified or DiscoveryStatus.Reserved);
        var quote = site is null ? default : campaign.QuoteSite(site.Id);
        DrawTrimmed(site is null ? "No open discovery site. Launch a scan probe from the Atlas to create a lead."
            : $"SITE {site.Id} · {site.Kind} at {Catalog.Sector(site.Sector).Name} · {site.Status} · {site.Remaining} units · {quote.Outcomes}",
            56, 358, 860, 14, site is null ? Ink.Dim : Ink.Mint);
        Control(new(946, 350, 200, 38), "VERIFY SITE",
            () => { if (site is not null) RunOperation(() => campaign.Execute(new VerifySite(site.Id))); }, site?.Status == DiscoveryStatus.Reported,
            disabledReason: site is null ? "NO SITE" : "ALREADY VERIFIED", glyph: Mark.Scanner);
        Control(new(1160, 350, 190, 38), "LAUNCH PROBE",
            () => RunOperation(() => campaign.Execute(new LaunchScanProbe(campaign.Flagship.Sector))), glyph: Mark.Atlas);
        Control(new(56, 420, 250, 38), "CLAIM SAFE OUTCOME",
            () => { if (site is not null) RunOperation(() => campaign.Execute(new ChooseSite(site.Id, SafeSiteAction(campaign, site)))); },
            site?.Status == DiscoveryStatus.Verified, disabledReason: "VERIFY A SITE FIRST", glyph: Mark.Charter);
        Control(new(322, 420, 210, 38), "WORK SITE",
            () => { if (site is not null) RunOperation(() => campaign.Execute(new WorkSite(site.Id))); },
            site?.Status == DiscoveryStatus.Reserved, disabledReason: "NO RESERVED SITE", glyph: Mark.Mine);
        Control(new(548, 420, 210, 38), "ABANDON SITE",
            () => { if (site is not null) RunOperation(() => campaign.Execute(new AbandonSite(site.Id))); },
            site is not null && site.Status is not (DiscoveryStatus.Exhausted or DiscoveryStatus.Transferred or DiscoveryStatus.Abandoned),
            disabledReason: "NO OPEN SITE", glyph: Mark.Lock);
        Control(new(774, 420, 280, 38), "START EXTRACTION RESEARCH",
            () => RunOperation(() => campaign.Execute(new StartTechnology(TechnologyField.Extraction, Hull.Rig, Catalog.Home))),
            glyph: Mark.Station);
        Control(new(1070, 420, 280, 38), "RELOCATE FIRST ARTIFACT",
            () => RunOperation(() =>
            {
                if (campaign.State.ArtifactPlacements is { Count: > 0 } placed)
                    return campaign.Execute(new RelocateArtifact(placed[0].Relic, ArtifactHostKind.Ship));
                var relic = Enum.GetValues<RelicKind>().FirstOrDefault(r => campaign.OwnsRelic(r));
                if (!campaign.OwnsRelic(relic)) return ActionResult.Reject("No recovered artifact is owned.");
                return campaign.Execute(new RelocateArtifact(relic, ArtifactHostKind.Port, Catalog.Home));
            }), glyph: Mark.Relics);
        var relic = Enum.GetValues<RelicKind>().FirstOrDefault(r => campaign.OwnsRelic(r));
        DrawTrimmed(campaign.DiscoverySites.Count > 0 ? $"Sites {campaign.DiscoverySites.Count} · reported {campaign.DiscoverySites.Count(s => s.Status == DiscoveryStatus.Reported)} · reserved {campaign.DiscoverySites.Count(s => s.Status == DiscoveryStatus.Reserved)}" : "No sites discovered.",
            56, 478, 1260, 13, Ink.Dim);
        var activeResearch = campaign.State.TechnologyProjects?.FirstOrDefault(t => t.Active);
        var technology = activeResearch != null
            ? $"{activeResearch.Field} at {Catalog.Sector(activeResearch.Lab).Name} · " +
                (campaign.Supplied(activeResearch.Lab)
                    ? $"{Math.Max(0, activeResearch.ReadyTick - campaign.State.Tick + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond}s to prototype"
                    : "Restore supply to finish research")
            : campaign.State.UnlockedTechnologies is { Count: > 0 } tech
                ? $"Unlocked technology · {string.Join(", ", tech)}" : "No technology unlocked yet.";
        DrawTrimmed(technology, 56, 506, 1260, 13, Ink.Dim);
        DrawTrimmed(campaign.OwnsRelic(relic) ? $"Artifact custody: {relic} · {(campaign.ArtifactHost(relic) is { } host ? host.Host.ToString() : "carried")} · triumph cooldown {Math.Max(0, campaign.Exploration.RelicTriumphCooldownUntil - campaign.State.Tick) / Campaign.TicksPerSecond}s" : "No collectible artifact owned.",
            56, 534, 1260, 13, Ink.Dim);
        var captive = campaign.Governance.Officers.FirstOrDefault(o => o.Captive);
        Control(new(56, 578, 330, 38), "PICK UP CAPTIVE OFFICER",
            () => { if (captive is not null) RunOperation(() => campaign.Execute(new RecoverLostOfficer(captive.Id, OfficerRecovery.Pickup))); },
            captive is not null, disabledReason: "NO CAPTIVE OFFICER", glyph: Mark.Fleet);
        DrawTrimmed(captive is null ? "Roster has no captive officer." : $"{captive.Name} last observed at {captive.LostSector?.ToString() ?? "unknown"}; rescue window open.",
            404, 588, 900, 13, Ink.Dim);
    }

    private static SiteAction SafeSiteAction(Campaign campaign, DiscoverySite site)
    {
        var options = campaign.QuoteSite(site.Id).Outcomes;
        if (site.Kind == DiscoveryKind.NavigationBeacon) return SiteAction.Survey;
        if (site.Kind == DiscoveryKind.IceField) return SiteAction.Outpost;
        if (site.Kind == DiscoveryKind.DerelictHulk) return SiteAction.Strip;
        if (site.Kind == DiscoveryKind.VolatileVein) return SiteAction.Careful;
        if (site.Kind == DiscoveryKind.PrecursorVault) return SiteAction.Share;
        if (site.Kind == DiscoveryKind.SignalCache) return SiteAction.Decode;
        if (site.Kind == DiscoveryKind.AbandonedStation) return SiteAction.Dismantle;
        return options.Contains("Recover", StringComparison.Ordinal) ? SiteAction.Recover : SiteAction.Scout;
    }

    private void DrawOperationsIndustry()
    {
        var summary = campaign.SettlementOf(Catalog.Home);
        DrawTrimmed($"HOME SETTLEMENT · population {summary.Population} · jobs {summary.Jobs} · employed {summary.Employed} · skilled {summary.Skilled} · cover {summary.EssentialCover}% · prosperity {summary.Prosperity}% · {summary.ShortageCause}",
            56, 358, 1320, 13, Ink.Mint);
        Control(new(56, 404, 240, 38), "TRAIN SKILLED WORKER",
            () => RunOperation(() => campaign.Execute(new TrainSettlementWorker(Catalog.Home))), glyph: Mark.Station);
        Control(new(312, 404, 230, 38), "RECRUIT 1 WORKER",
            () => RunOperation(() => campaign.Execute(new RecruitSettlementWorkers(Catalog.Home, 1))), glyph: Mark.Fleet);
        Control(new(558, 404, 260, 38), "ORDER CELLS CIVILIAN SUPPLY",
            () => RunOperation(() => campaign.PhaseFourCivilianOrder(Catalog.Home, Material.Cells, 2)), glyph: Mark.Exchange);
        Control(new(834, 404, 260, 38), "MAINTAIN INDUSTRY",
            () => RunOperation(() => campaign.PhaseFourMaintainIndustry(Catalog.Home)), glyph: Mark.Check);
        Control(new(1110, 404, 250, 38), "REPAIR INDUSTRY",
            () => RunOperation(() => campaign.PhaseFourRepairIndustry(Catalog.Home)), glyph: Mark.Check);
        var risk = campaign.PhaseFourIncidentRiskAt(Catalog.Home);
        DrawTrimmed($"INDUSTRIAL RISK · {risk.RiskPercent}% · {risk.Kind} · warning {risk.Warning} · {risk.Factors}",
            56, 462, 1320, 14, risk.RiskPercent > 40 ? Ink.Amber : Ink.Dim);
        var foreignQuote = campaign.QuoteForeignCommission(Catalog.Home, Hull.Rig, Banner.Vesper);
        Control(new(56, 512, 340, 38), "ORDER VESPER RIG COMMISSION",
            () => RunOperation(() => campaign.Execute(new OrderCommission(Catalog.Home, Hull.Rig, Banner.Vesper))),
            foreignQuote.Blocker is null, disabledReason: foreignQuote.Blocker, glyph: Mark.Yard);
        var commission = campaign.State.ForeignCommissions?.LastOrDefault();
        DrawTrimmed(commission is null ? "No foreign commission ordered." :
            $"Commission {commission.Id}: {commission.Hull} for {commission.Buyer} · escrow {commission.HeldCredits} cr · {(commission.Delivered ? "delivered" : commission.Cancelled ? "cancelled" : "in yard")}",
            56, 570, 1320, 13, Ink.Dim);
        var license = campaign.QuoteTechnologyLicense(Banner.Meridian, LicenseAsset.Hull, Hull.Hauler, default, 2, 120);
        DrawTrimmed($"Meridian fabrication license quote: {license.Fee} cr · {license.DurationSeconds}s · {license.Blocker ?? "available"} · use the license commands to order production.",
            56, 604, 1320, 13, Ink.Dim);
        var joint = campaign.State.PhaseFourJointProjects?.LastOrDefault();
        Control(new(56, 652, 340, 38), "CREATE HOME RELAY JOINT PROJECT",
            () => RunOperation(() => campaign.PhaseFourCreateJointProject(Catalog.Home, Facility.Relay, Banner.Freehold)), glyph: Mark.Industry);
        DrawTrimmed(joint is null ? "No joint infrastructure project." : $"Joint project {joint.Id}: {joint.Facility} at {Catalog.Sector(joint.Sector).Name} · controller {joint.Controller} · contributions {joint.Contributors.Count} · {joint.Status}",
            410, 662, 950, 13, Ink.Dim);
        DrawTrimmed($"Waste ledger entries {campaign.State.PhaseFourWaste?.Count ?? 0} · quarantined {campaign.PhaseFourIsQuarantined(Catalog.Home)}",
            56, 720, 1000, 13, Ink.Dim);
    }

    private void DrawOperationsDiplomacy()
    {
        var terms = campaign.QuoteStanding(Banner.Meridian);
        DrawTrimmed($"MERIDIAN · standing {campaign.StandingWith(Banner.Meridian)} · pref {terms.SupplierPreferencePercent}% · bond {terms.CollateralPerUnit}/t · transit {terms.TransitDiscountPercent}% · {terms.PreviousIncident}",
            56, 358, 1320, 13, Ink.Mint);
        DrawTrimmed($"Next opportunity: {terms.NextOpportunity} · recovery: {campaign.StandingRecoveryAction(Banner.Meridian)}",
            56, 382, 1320, 12, Ink.Dim);
        Control(new(56, 420, 320, 38), "SIGN MERIDIAN CELLS EMBARGO",
            () => RunOperation(() => campaign.Execute(new SignTreaty(Banner.Meridian, TreatyKind.Embargo, Material.Cells, 0, 40))), glyph: Mark.Diplomacy);
        Control(new(392, 420, 280, 38), "PAY MERIDIAN RESTITUTION 15",
            () => RunOperation(() => campaign.Execute(new PayRestitution(Banner.Meridian, 15))), glyph: Mark.Exchange);
        var treaty = campaign.State.Treaties?.LastOrDefault();
        Control(new(688, 420, 280, 38), "MEDIATE LATEST TREATY",
            () => { if (treaty is not null) RunOperation(() => campaign.PhaseFourMediateTreaty(treaty.Id, Banner.Vesper)); },
            treaty is not null, disabledReason: "NO TREATY", glyph: Mark.Diplomacy);
        Control(new(984, 420, 340, 38), "CONFIGURE PURCHASES DELEGATION",
            () => RunOperation(() => campaign.Execute(new ConfigureDelegation(DelegationScope.Purchases, 200, 100, false, true))), glyph: Mark.Charter);
        DrawTrimmed(treaty is null ? "No treaty registered." : $"Treaty {treaty.Id}: {treaty.Kind} with {treaty.Counterparty} · quota {treaty.Delivered}/{treaty.Quota} · fee {treaty.Fee} cr · {(treaty.Active ? "active" : "closed")}",
            56, 476, 1320, 13, treatiesColor(treaty));
        var dependence = campaign.PhaseFourDependenceReport(Banner.Meridian, Material.Cells);
        DrawTrimmed($"Meridian Cells dependence: {dependence.ConfidencePercent}% confidence · share {dependence.SharePercent}% · {dependence.Reason}",
            56, 504, 1320, 13, Ink.Dim);
        var identity = campaign.PhaseFourIdentity();
        DrawTrimmed($"Company identity: trust {identity.Trust} · influence {identity.Influence} · reliability {identity.ReliabilityPercent}% · branch tiers {string.Join("/", identity.CredentialTier)}",
            56, 532, 1320, 13, Ink.Dim);
        Control(new(56, 574, 320, 38), "CHOOSE VESPER SPONSOR",
            () => RunOperation(() => campaign.PhaseFourChooseSponsor(Banner.Vesper)), glyph: Mark.Charter);
        Control(new(392, 574, 320, 38), "UPGRADE TRANSIT CREDENTIAL",
            () => RunOperation(() => campaign.PhaseFourUpgradeBranchCredential(Branch.Transit)), glyph: Mark.Charter);
        Control(new(728, 574, 320, 38), "DECLARE EXCLUSIVE OBLIGATION",
            () => RunOperation(() => campaign.PhaseFourDeclareExclusiveObligation(Branch.Transit, "Priority convoy pledge", Banner.Vesper, 120)), glyph: Mark.Charter);
        DrawTrimmed(campaign.State.PhaseFourObligations is { Count: > 0 } obligations
            ? $"Exclusive obligations: {obligations.Count} · approved {obligations.Count(o => o.Approved)} · pending {obligations.Count(o => !o.Approved && !o.Fulfilled)}"
            : "No exclusive political obligations.", 56, 636, 1320, 13, Ink.Dim);
        DrawTrimmed(campaign.State.PhaseFourExceptions is { Count: > 0 } exceptions ? $"Exception queue: {exceptions.Count(e => !e.Resolved)} awaiting decision" : "Exception queue empty.",
            56, 664, 1320, 13, Ink.Dim);
        var x = 56;
        foreach (var pair in campaign.State.Diplomacy)
        {
            if (pair.A != Banner.Freehold) continue;
            var partner = pair.B;
            var termsForTrade = campaign.QuotePosture(partner, Relation.Trade);
            var label = pair.Status == Relation.Trade ? "TRADING" : $"REVIEW TRADE · {termsForTrade.Fee} CR";
            Control(new(x, 710, 425, 40), $"{Catalog.Faction(partner).ShortName} · {label}",
                () => ReviewTrade(partner), pair.Status != Relation.Trade, glyph: Mark.Diplomacy,
                disabledReason: termsForTrade.Blocker);
            x += 445;
        }
    }

    private static Color treatiesColor(TreatyRecord? treaty) =>
        treaty is null ? Ink.Dim : treaty.Breached ? Ink.Red : treaty.Active ? Ink.Mint : Ink.Dim;

    private void DrawOperationsPeople()
    {
        var capacity = campaign.PhaseFiveEvacuationCapacity(Catalog.Home);
        DrawTrimmed($"EVACUATION · origin {Catalog.Sector(Catalog.Home).Name} · capacity {capacity} · housing {campaign.PhaseFiveHousingCapacity(Catalog.Home)}",
            56, 358, 1320, 13, Ink.Mint);
        Control(new(56, 402, 280, 38), "REPORT 20 DISPLACED PEOPLE",
            () => RunOperation(() => campaign.PhaseFiveReportDisplacement(new PhaseFiveReportDisplacement(Catalog.Home, 20))), glyph: Mark.Station);
        Control(new(352, 402, 320, 38), "RESERVE 10 EVACUEES TO NEIGHBOR",
            () => RunOperation(() => campaign.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, Catalog.Neighbors(Catalog.Home)[0], 10))), glyph: Mark.Fleet);
        Control(new(688, 402, 260, 38), "DEPART FIRST EVACUATION",
            () => { if (campaign.PhaseFive.Evacuations is { Count: > 0 } plans) RunOperation(() => campaign.PhaseFiveDepartEvacuation(new PhaseFiveDepartEvacuation(plans[0].Id))); },
            glyph: Mark.Transit);
        Control(new(964, 402, 300, 38), "PLAN RECONSTRUCTION IN PLACE",
            () => RunOperation(() => campaign.PhaseFivePlanReconstruction(new PhaseFivePlanReconstruction(Catalog.Home, PhaseFiveReconstructionMode.InPlace, Banner.Freehold, 150))), glyph: Mark.Industry);
        var plan = campaign.PhaseFive.Evacuations?.LastOrDefault();
        DrawTrimmed(plan is null ? "No evacuation plan reserved." :
            $"Plan {plan.Id}: {plan.Passengers} passengers · {plan.Status} from {Catalog.Sector(plan.Origin).Name} to {Catalog.Sector(plan.Destination).Name} · arrived {plan.ArrivedCount} · assigned {plan.AssignedCount}",
            56, 456, 1320, 13, Ink.Dim);
        var rec = campaign.PhaseFive.Reconstructions?.LastOrDefault();
        DrawTrimmed(rec is null ? "No reconstruction schedule funded." :
            $"Reconstruction {rec.Id}: {rec.Mode} at {Catalog.Sector(rec.Sector).Name} · contractor {rec.Contractor} · work {rec.CompletedWork}/{rec.TotalWork} · funded {rec.FundedCredits} cr · {(rec.Complete ? "complete" : "active")}",
            56, 484, 1320, 13, Ink.Dim);
    }

    private void DrawOperationsFrontier()
    {
        var incident = campaign.PhaseFive.Incidents?.FirstOrDefault(i => i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active);
        DrawTrimmed(incident is null ? "No active frontier incident. Start a shortage or storm warning below."
            : $"INCIDENT {incident.Id} · {incident.Kind} at {Catalog.Sector(incident.Epicenter).Name} · {incident.Status} · approach {incident.Approach} · budget {incident.Budget} cr · {incident.CommittedWork} work",
            56, 358, 1320, 13, incident is null ? Ink.Dim : Ink.Amber);
        Control(new(56, 400, 260, 36), "START SHORTAGE INCIDENT",
            () => RunOperation(() => campaign.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.CommodityShortage, Catalog.Home))), glyph: Mark.Warning);
        Control(new(332, 400, 240, 36), "SET APPROACH: CONTAIN",
            () => { if (incident is not null) RunOperation(() => campaign.PhaseFiveSetIncidentApproach(new PhaseFiveSetIncidentApproach(incident.Id, SituationApproach.Contain))); },
            incident is not null, disabledReason: "NO INCIDENT", glyph: Mark.Charter);
        Control(new(588, 400, 260, 36), "WARN FLUX FRONT AT HOME",
            () => RunOperation(() => campaign.PhaseFiveWarnFluxFront(new PhaseFiveWarnFluxFront(Catalog.Home))), glyph: Mark.Warning);
        Control(new(864, 400, 250, 36), "PURGE INCIDENT SECTOR",
            () => { if (incident is not null) RunOperation(() => campaign.PhaseFivePurgeIncidentSector(new PhaseFivePurgeIncidentSector(incident.Id, incident.Epicenter))); },
            incident is not null, disabledReason: "NO INCIDENT", glyph: Mark.Scanner);

        var reserve = campaign.PhaseFive.Strippers?.FirstOrDefault();
        Control(new(56, 468, 280, 36), "SURVEY DEEP CORE STRIPPER",
            () => RunOperation(() => campaign.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Catalog.Home))), glyph: Mark.Mine);
        Control(new(352, 468, 230, 36), "STRIPPER CAREFUL MODE",
            () => RunOperation(() => campaign.PhaseFiveSetStripperMode(new PhaseFiveSetStripperMode(Catalog.Home, PhaseFiveStripperMode.Careful))), glyph: Mark.Check);
        Control(new(598, 468, 220, 36), "SERVICE STRIPPER",
            () => RunOperation(() => campaign.PhaseFiveServiceStripper(new PhaseFiveServiceStripper(Catalog.Home))), glyph: Mark.Check);
        Control(new(834, 468, 230, 36), "UNLOAD STRIPPER BUFFER",
            () => RunOperation(() => campaign.PhaseFiveUnloadStripper(new PhaseFiveUnloadStripper(Catalog.Home))), glyph: Mark.Transit);
        DrawTrimmed(reserve is null ? "No Deep Core Stripper reserve synced." :
            $"Reserve {reserve.Grade} grade · {reserve.RemainingTons}/{reserve.InitialTons} t · mode {reserve.Mode} · buffer {reserve.OutputBuffer}/{reserve.BufferCapacity} · crew {reserve.OperatingCrew} · {reserve.Warning ?? "surveyed"}",
            56, 520, 1320, 13, Ink.Dim);

        var job = campaign.PhaseFive.DrydockJobs?.LastOrDefault();
        Control(new(56, 566, 330, 36), "RESERVE DRYDOCK RIG FABRICATION",
            () => RunOperation(() => campaign.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home, PhaseFiveDrydockJobType.PartFabrication))), glyph: Mark.Yard);
        Control(new(402, 566, 300, 36), "RESERVE CIVILIAN BUILD",
            () => RunOperation(() => campaign.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home, PhaseFiveDrydockJobType.CivilianBuild))), glyph: Mark.Yard);
        DrawTrimmed(job is null ? "No Grand Drydock job reserved." :
            $"Drydock job {job.Id}: {job.JobType} {job.Hull} · {job.Status} · escrow {job.EscrowCredits} cr · inputs reserved {job.InputsReserved.Total} t",
            56, 618, 1320, 13, Ink.Dim);

        var gate = campaign.State.Endgame?.Megastructures.FirstOrDefault(m => m.Kind == MegastructureKind.JumpGatePair && m.Complete);
        DrawTrimmed(gate is null ? "No completed gate pair. Establish one on Atlas to operate gates."
            : $"Gate pair at {Catalog.Sector(gate.Sector).Name} · firm crossings and access terms are managed by the gate operations commands.",
            56, 664, 1320, 13, Ink.Dim);
        var project = campaign.State.PhaseFive?.VictoryProjects?.LastOrDefault();
        var ambition = campaign.State.Ambitions?.LastOrDefault();
        Control(new(56, 710, 340, 36), "SELECT OPEN-SECTOR AMBITION",
            () => RunOperation(() => campaign.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.RestoredRegion, 100))), glyph: Mark.Charter);
        DrawTrimmed(project is not null ? $"{project.Name} · {project.Progress}/{project.Required} · {(project.Complete ? "complete" : project.Blocker ?? "active")}" :
            ambition is null ? "No post-ratification ambition selected." : $"Ambition {ambition.Kind}: {ambition.Progress}/{ambition.Required} {(ambition.Complete ? "complete" : "active")}",
            414, 720, 900, 13, Ink.Dim);
    }
}
