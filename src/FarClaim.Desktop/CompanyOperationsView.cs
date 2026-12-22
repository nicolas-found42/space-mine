using System.Linq;
using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly string[] OperationsTabs = ["FREIGHT", "DISCOVERY", "INDUSTRY", "DIPLOMACY", "PEOPLE", "FRONTIER"];
    private bool operationsOpen;
    private int operationsTab;
    private string operationsNotice = "Actions apply immediately. The result appears here.";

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

    private readonly record struct Operation(string Label, Action Run, string? Blocker = null, string? Caption = null);

    private int operationsY, operationsPitch;

    private void DrawOperationsDesk()
    {
        Surface(new(38, 218, 1367, 625));
        for (var i = 0; i < OperationsTabs.Length; i++)
        {
            var index = i;
            Control(new(59 + i * 140, 230, 132, 38), OperationsTabs[i], () => operationsTab = index, true,
                operationsTab == i, ControlStyle.Tab);
        }
        draw.Rect(59, 276, 1325, 1, Ink.Line);
        operationsY = 278;
        switch (operationsTab)
        {
            case 0: DrawOperationsFreight(); break;
            case 1: DrawOperationsDiscovery(); break;
            case 2: DrawOperationsIndustry(); break;
            case 3: DrawOperationsDiplomacy(); break;
            case 4: DrawOperationsPeople(); break;
            default: DrawOperationsFrontier(); break;
        }
        DrawTrimmed(operationsNotice, 59, 808, 1325, 15, Ink.Text);
    }

    // One subject per row: what it is, where it stands, and the actions that change it.
    private void OperationRow(string title, string detail, Color? tone = null, params ReadOnlySpan<Operation> actions)
    {
        var y = operationsY;
        var middle = y + operationsPitch / 2;
        var x = 1384;
        for (var i = actions.Length - 1; i >= 0; i--)
        {
            var action = actions[i];
            var caption = action.Caption ?? action.Label;
            var width = Math.Max(150, (int)MathF.Ceiling(draw.Body.Measure(caption, 16)) + 34);
            x -= width;
            Control(new(x, middle - 18, width, 36), action.Label, action.Run, action.Blocker is null, visible: caption,
                disabledReason: action.Blocker, accessibleText: action.Label);
            x -= 10;
        }
        draw.Text(title, 59, middle - 22, 17, Ink.Text);
        DrawTrimmed(DisplayStatus(detail), 59, middle + 2, x - 79, 15, tone ?? Ink.Dim);
        draw.Rect(59, y + operationsPitch - 1, 1325, 1, Ink.Line);
        operationsY += operationsPitch;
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
        operationsPitch = 72;
        OperationRow("Supply request", open is null ? "No open supply requests. Check back when a relay needs cells."
            : $"{campaign.Spec(open.Sector).Name} is {quote.RemainingNeed} t short · {lot} t {open.Material} at {quote.RewardPerUnit} cr/t · holds {quote.TotalReward} cr", null,
            new Operation("ACCEPT OPEN OBLIGATION",
                () => { if (open is not null && quote.Blocker is null) RunOperation(() => campaign.Execute(new AcceptOpportunity(open.Id, lot, quote.Revision))); },
                open is null ? "NO OPEN OBLIGATION" : quote.Blocker));
        OperationRow("Accepted obligations", cancel is null ? "No accepted funding holds."
            : $"Accepted: {accepted.Length} · {accepted.Sum(o => o.HeldCredits)} cr held · cancelling releases #{cancel.Id} at {campaign.Spec(cancel.Sector).Name}", null,
            new Operation("CANCEL ACCEPTED OBLIGATION",
                () => { if (cancel is not null) RunOperation(() => campaign.Execute(new CancelOpportunity(cancel.Id))); },
                cancel is null ? "NO ACCEPTED OBLIGATION" : null));

        var neighbor = campaign.Network.Neighbors(Catalog.Home).ToArray()
            .FirstOrDefault(id => campaign.At(id).Port is { Owner: Banner.Freehold, Integrity: > 0 },
                campaign.Network.Neighbors(Catalog.Home)[0]);
        var agreement = campaign.Agreements.FirstOrDefault();
        OperationRow("Repeat agreement", agreement is null
            ? $"Funds 2 t of cells to {campaign.Spec(neighbor).Name} every 30s, twice, at 40 cr each. Assign a hauler in Fleet to deliver them."
            : $"{agreement.Material} · {agreement.Units} t every {agreement.PeriodTicks / Campaign.TicksPerSecond}s · {agreement.PeriodsBooked} of {agreement.PeriodsTotal} booked{(agreement.Breached ? " · breached" : "")}",
            agreement?.Breached == true ? Ink.Red : null,
            new Operation("REVIEW FLEET", () =>
            {
                operationsOpen = false;
                Navigate(Deck.Fleet);
                if (CellCarrier(neighbor) is { } hauler) SelectShip(hauler);
            }),
            new Operation("SIGN 2-PERIOD CELLS AGREEMENT",
                () => RunOperation(() => campaign.Execute(new SignAgreement(Catalog.Home, neighbor, Material.Cells, 2, 20, 2, 30, 10))),
                campaign.Credits <= 0 ? "NEED CREDITS TO SIGN" : null, "Sign agreement"));

        var report = campaign.State.TradeReports?.LastOrDefault();
        OperationRow("Trade reports", report == null ? "No observation reports published." :
            $"{campaign.Spec(report.Sector).Name} · {MaterialLabel(report.Material)} · {(campaign.State.Tick - report.Tick) / Campaign.TicksPerSecond}s ago · {report.Confidence}% confidence", null,
            new Operation("PUBLISH CELLS REPORT",
                () => RunOperation(() => campaign.Execute(new PublishObservationReport(Catalog.Home, Material.Cells, false)))),
            new Operation("ACT ON LATEST REPORT", () => RunOperation(() =>
            {
                var latest = campaign.State.TradeReports?.LastOrDefault();
                if (latest is null) return ActionResult.Reject("No trade report published.");
                var buyer = latest.PermittedBuyers.Select(b => (Banner)b).FirstOrDefault();
                return campaign.Execute(new ActOnReport(latest.Id, buyer));
            }), report is null ? "NO TRADE REPORT PUBLISHED" : null));

        var carrier = UninsuredCarrier;
        var contract = carrier?.Freight;
        var policy = carrier == null ? default : campaign.QuoteInsurance(carrier.Id, 200, InsuranceCause.HullLoss);
        var cover = carrier != null
            ? $"{carrier.Name} · hull loss · {policy.Premium} cr premium · {policy.Deductible} cr deductible · covers up to {policy.MaximumCover} cr"
            : WorkingCarrier is { Freight: { } job } insured
                ? $"{insured.Name} is insured to {campaign.Spec(job.Terms.Destination).Name}."
                : "Needs a signed freight contract. Choose a carrier in the freight office first.";
        OperationRow("Hauler insurance", cover, null,
            new Operation("OPEN FREIGHT OFFICE", () =>
            {
                operationsOpen = false;
                OpenFreightOffice(WorkingCarrier);
            }),
            new Operation("BIND HAULER POLICY", () => RunOperation(() =>
            {
                if (carrier == null || contract == null || carrier.Freight?.Id != contract.Id ||
                    campaign.QuoteInsurance(carrier.Id, 200, InsuranceCause.HullLoss) != policy)
                    return ActionResult.Reject("Freight or price changed. Review the policy again.");
                return campaign.Execute(new BindInsurance(carrier.Id, 200, InsuranceCause.HullLoss));
            }), carrier != null ? policy.Blocker : WorkingCarrier == null ? "SIGN A FREIGHT CONTRACT FIRST" : "ACTIVE SHIPMENT ALREADY INSURED"));
        if (campaign.State.InsurancePolicies is { Count: > 0 } policies)
            OperationRow("Policies", $"{policies.Count} bound · {campaign.State.InsuranceReserve} cr in reserve · #{policies[^1].Id} {(policies[^1].Active ? "active" : policies[^1].Note)}");
    }

    private void DrawOperationsDiscovery()
    {
        operationsPitch = 72;
        var site = campaign.DiscoverySites.FirstOrDefault(s => s.Status is DiscoveryStatus.Reported or DiscoveryStatus.Verified or DiscoveryStatus.Reserved);
        var quote = site is null ? default : campaign.QuoteSite(site.Id);
        OperationRow("Discovery site", site is null ? "No open site. Launch a scan probe to find one."
            : $"{HumanName(site.Kind)} at {campaign.Spec(site.Sector).Name} · {site.Status} · {Counted(site.Remaining, "unit")}", null,
            new Operation("LAUNCH PROBE", () => RunOperation(() => campaign.Execute(new LaunchScanProbe(campaign.Flagship.Sector)))),
            new Operation("VERIFY SITE",
                () => { if (site is not null) RunOperation(() => campaign.Execute(new VerifySite(site.Id))); },
                site is null ? "NO SITE" : site.Status != DiscoveryStatus.Reported ? "ALREADY VERIFIED" : null));
        OperationRow("Site work", site is null
            ? campaign.DiscoverySites.Count > 0
                ? $"{Counted(campaign.DiscoverySites.Count, "site")} on record, none open." : "Verify a site before you claim or work it."
            : quote.Outcomes, null,
            new Operation("CLAIM SAFE OUTCOME",
                () => { if (site is not null) RunOperation(() => campaign.Execute(new ChooseSite(site.Id, SafeSiteAction(campaign, site)))); },
                site?.Status == DiscoveryStatus.Verified ? null : "VERIFY A SITE FIRST"),
            new Operation("WORK SITE",
                () => { if (site is not null) RunOperation(() => campaign.Execute(new WorkSite(site.Id))); },
                site?.Status == DiscoveryStatus.Reserved ? null : "NO RESERVED SITE"),
            new Operation("ABANDON SITE",
                () => { if (site is not null) RunOperation(() => campaign.Execute(new AbandonSite(site.Id))); },
                site is null ? "NO OPEN SITE" : null));
        var activeResearch = campaign.State.TechnologyProjects?.FirstOrDefault(t => t.Active);
        OperationRow("Research", activeResearch != null
            ? $"{activeResearch.Field} at {campaign.Spec(activeResearch.Lab).Name} · " +
                (campaign.Supplied(activeResearch.Lab)
                    ? $"{Math.Max(0, activeResearch.ReadyTick - campaign.State.Tick + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond}s to prototype"
                    : "restore supply to finish")
            : campaign.State.UnlockedTechnologies is { Count: > 0 } tech
                ? $"Unlocked: {string.Join(", ", tech)}" : "No technology unlocked yet.", null,
            new Operation("START EXTRACTION RESEARCH",
                () => RunOperation(() => campaign.Execute(new StartTechnology(TechnologyField.Extraction, Hull.Rig, Catalog.Home)))));
        var relic = Enum.GetValues<RelicKind>().FirstOrDefault(r => campaign.OwnsRelic(r));
        OperationRow("Artifact", campaign.OwnsRelic(relic)
            ? $"{HumanName(relic)} · {(campaign.ArtifactHost(relic) is { } host ? $"held by {host.Host.ToString().ToLowerInvariant()}" : "carried")} · next triumph in {Math.Max(0, campaign.Exploration.RelicTriumphCooldownUntil - campaign.State.Tick) / Campaign.TicksPerSecond}s"
            : "No artifact recovered.", null,
            new Operation("RELOCATE FIRST ARTIFACT", () => RunOperation(() =>
            {
                if (campaign.State.ArtifactPlacements is { Count: > 0 } placed)
                    return campaign.Execute(new RelocateArtifact(placed[0].Relic, ArtifactHostKind.Ship));
                return campaign.Execute(new RelocateArtifact(relic, ArtifactHostKind.Port, Catalog.Home));
            }), campaign.OwnsRelic(relic) || campaign.State.ArtifactPlacements is { Count: > 0 } ? null : "NO ARTIFACT RECOVERED", "Relocate artifact"));
        var captive = campaign.Governance.Officers.FirstOrDefault(o => o.Captive);
        OperationRow("Captive officers", captive is null ? "No officer is held captive."
            : $"{captive.Name} was last seen at {(captive.LostSector is { } lost ? campaign.Spec(lost).Name : "an unknown sector")}. The rescue window is open.",
            captive is null ? null : Ink.Amber,
            new Operation("PICK UP CAPTIVE OFFICER",
                () => { if (captive is not null) RunOperation(() => campaign.Execute(new RecoverLostOfficer(captive.Id, OfficerRecovery.Pickup))); },
                captive is null ? "NO CAPTIVE OFFICER" : null, "Pick up officer"));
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
        operationsPitch = 64;
        var home = campaign.Spec(Catalog.Home).Name;
        var summary = campaign.SettlementOf(Catalog.Home);
        OperationRow($"{home} workforce", $"{summary.Population} people · {summary.Employed} of {summary.Jobs} jobs filled · {summary.Skilled} skilled", null,
            new Operation("TRAIN SKILLED WORKER", () => RunOperation(() => campaign.Execute(new TrainSettlementWorker(Catalog.Home)))),
            new Operation("RECRUIT 1 WORKER", () => RunOperation(() => campaign.Execute(new RecruitSettlementWorkers(Catalog.Home, 1))), null, "Recruit worker"));
        OperationRow("Civilian supply", $"{summary.EssentialCover}% of essentials covered · {summary.Prosperity}% prosperity · {summary.ShortageCause}", null,
            new Operation("ORDER CELLS CIVILIAN SUPPLY", () => RunOperation(() => campaign.PhaseFourCivilianOrder(Catalog.Home, Material.Cells, 2)), null, "Order cells"));
        var risk = campaign.PhaseFourIncidentRiskAt(Catalog.Home);
        OperationRow("Industrial risk", $"{risk.RiskPercent}% · {risk.Kind} · {risk.Factors}", risk.RiskPercent > 40 ? Ink.Amber : null,
            new Operation("MAINTAIN INDUSTRY", () => RunOperation(() => campaign.PhaseFourMaintainIndustry(Catalog.Home)), null, "Maintain"),
            new Operation("REPAIR INDUSTRY", () => RunOperation(() => campaign.PhaseFourRepairIndustry(Catalog.Home)), null, "Repair"));
        var foreignQuote = campaign.QuoteForeignCommission(Catalog.Home, Hull.Rig, Banner.Vesper);
        var commission = campaign.State.ForeignCommissions?.LastOrDefault();
        OperationRow("Foreign commission", commission is null ? "No foreign commission ordered." :
            $"{commission.Hull} for {commission.Buyer} · {commission.HeldCredits} cr in escrow · {(commission.Delivered ? "delivered" : commission.Cancelled ? "cancelled" : "in yard")}", null,
            new Operation("ORDER VESPER RIG COMMISSION",
                () => RunOperation(() => campaign.Execute(new OrderCommission(Catalog.Home, Hull.Rig, Banner.Vesper))), foreignQuote.Blocker, "Order Vesper rig"));
        var joint = campaign.State.PhaseFourJointProjects?.LastOrDefault();
        OperationRow("Joint project", joint is null ? "No joint infrastructure project." :
            $"{joint.Facility} at {campaign.Spec(joint.Sector).Name} · run by {joint.Controller} · {joint.Contributors.Count} contributors · {joint.Status}", null,
            new Operation("CREATE HOME RELAY JOINT PROJECT",
                () => RunOperation(() => campaign.PhaseFourCreateJointProject(Catalog.Home, Facility.Relay, Banner.Freehold)), null, "Start home relay"));
        var license = campaign.QuoteTechnologyLicense(Banner.Meridian, LicenseAsset.Hull, Hull.Hauler, default, 2, 120);
        OperationRow("Meridian fabrication license", $"{license.Fee} cr for {license.DurationSeconds}s · {license.Blocker ?? "available"}");
        OperationRow("Waste", $"{campaign.State.PhaseFourWaste?.Count ?? 0} ledger entries · {(campaign.PhaseFourIsQuarantined(Catalog.Home) ? $"{home} is quarantined" : "no quarantine")}",
            campaign.PhaseFourIsQuarantined(Catalog.Home) ? Ink.Red : null);
    }

    private void DrawOperationsDiplomacy()
    {
        operationsPitch = 64;
        var terms = campaign.QuoteStanding(Banner.Meridian);
        OperationRow("Meridian standing", $"{campaign.StandingWith(Banner.Meridian)} standing · {terms.SupplierPreferencePercent}% supplier preference · {terms.TransitDiscountPercent}% transit discount · {campaign.StandingRecoveryAction(Banner.Meridian)}", null,
            new Operation("PAY MERIDIAN RESTITUTION 15",
                () => RunOperation(() => campaign.Execute(new PayRestitution(Banner.Meridian, 15))), null, "Pay 15 cr restitution"));
        var treaty = campaign.State.Treaties?.LastOrDefault();
        OperationRow("Treaties", treaty is null ? "No treaty registered." :
            $"{treaty.Kind} with {treaty.Counterparty} · {treaty.Delivered} of {treaty.Quota} delivered · {treaty.Fee} cr fee · {(treaty.Active ? "active" : "closed")}",
            treaty?.Breached == true ? Ink.Red : null,
            new Operation("SIGN MERIDIAN CELLS EMBARGO",
                () => RunOperation(() => campaign.Execute(new SignTreaty(Banner.Meridian, TreatyKind.Embargo, Material.Cells, 0, 40))), null, "Sign cells embargo"),
            new Operation("MEDIATE LATEST TREATY",
                () => { if (treaty is not null) RunOperation(() => campaign.PhaseFourMediateTreaty(treaty.Id, Banner.Vesper)); },
                treaty is null ? "NO TREATY" : null, "Mediate"));
        var dependence = campaign.PhaseFourDependenceReport(Banner.Meridian, Material.Cells);
        OperationRow("Dependence on Meridian cells", $"{dependence.SharePercent}% share · {dependence.ConfidencePercent}% confidence · {dependence.Reason}");
        OperationRow("Delegation", campaign.State.PhaseFourExceptions is { Count: > 0 } exceptions
            ? $"{exceptions.Count(e => !e.Resolved)} exceptions await your decision." : "No exceptions await your decision.", null,
            new Operation("CONFIGURE PURCHASES DELEGATION",
                () => RunOperation(() => campaign.Execute(new ConfigureDelegation(DelegationScope.Purchases, 200, 100, false, true))), null, "Delegate purchases"));
        var identity = campaign.PhaseFourIdentity();
        OperationRow("Company identity", $"{identity.Trust} trust · {identity.Influence} influence · {identity.ReliabilityPercent}% reliability", null,
            new Operation("UPGRADE TRANSIT CREDENTIAL",
                () => RunOperation(() => campaign.PhaseFourUpgradeBranchCredential(Branch.Transit))));
        OperationRow("Obligations", campaign.State.PhaseFourObligations is { Count: > 0 } obligations
            ? $"{obligations.Count(o => o.Approved)} approved · {obligations.Count(o => !o.Approved && !o.Fulfilled)} pending"
            : "No exclusive political obligations.", null,
            new Operation("CHOOSE VESPER SPONSOR", () => RunOperation(() => campaign.PhaseFourChooseSponsor(Banner.Vesper))),
            new Operation("DECLARE EXCLUSIVE OBLIGATION",
                () => RunOperation(() => campaign.PhaseFourDeclareExclusiveObligation(Branch.Transit, "Priority convoy pledge", Banner.Vesper, 120))));
        Label("TRADE RELATIONS", 59, operationsY + 14, Ink.Text);
        var x = 59;
        foreach (var pair in campaign.State.Diplomacy)
        {
            if (pair.A != Banner.Freehold) continue;
            var partner = pair.B;
            var termsForTrade = campaign.QuotePosture(partner, Relation.Trade);
            var label = pair.Status == Relation.Trade ? "TRADING" : $"REVIEW TRADE · {termsForTrade.Fee} CR";
            Control(new(x, operationsY + 42, 433, 36), $"{Catalog.Faction(partner).ShortName} · {label}",
                () => ReviewTrade(partner), pair.Status != Relation.Trade,
                disabledReason: termsForTrade.Blocker);
            x += 446;
        }
    }

    private void DrawOperationsPeople()
    {
        operationsPitch = 72;
        var evacuations = campaign.PhaseFive.Evacuations;
        OperationRow("Displaced people", $"{campaign.Spec(Catalog.Home).Name} houses {campaign.PhaseFiveHousingCapacity(Catalog.Home)} and can evacuate {campaign.PhaseFiveEvacuationCapacity(Catalog.Home)}.", null,
            new Operation("REPORT 20 DISPLACED PEOPLE",
                () => RunOperation(() => campaign.PhaseFiveReportDisplacement(new PhaseFiveReportDisplacement(Catalog.Home, 20))), null, "Report 20 displaced"));
        var plan = evacuations?.LastOrDefault();
        OperationRow("Evacuation", plan is null ? "No evacuation planned." :
            $"{plan.Passengers} passengers from {campaign.Spec(plan.Origin).Name} to {campaign.Spec(plan.Destination).Name} · {plan.Status} · {plan.ArrivedCount} arrived", null,
            new Operation("RESERVE 10 EVACUEES TO NEIGHBOR",
                () => RunOperation(() => campaign.PhaseFiveReserveEvacuation(new PhaseFiveReserveEvacuation(Catalog.Home, campaign.Network.Neighbors(Catalog.Home)[0], 10))), null, "Reserve 10 berths"),
            new Operation("DEPART FIRST EVACUATION",
                () => { if (evacuations is { Count: > 0 } plans) RunOperation(() => campaign.PhaseFiveDepartEvacuation(new PhaseFiveDepartEvacuation(plans[0].Id))); },
                evacuations is { Count: > 0 } ? null : "RESERVE AN EVACUATION FIRST", "Depart"));
        var rec = campaign.PhaseFive.Reconstructions?.LastOrDefault();
        OperationRow("Reconstruction", rec is null ? "No reconstruction funded. Rebuilding in place costs 150 cr." :
            $"{HumanName(rec.Mode)} at {campaign.Spec(rec.Sector).Name} by {rec.Contractor} · {rec.CompletedWork} of {rec.TotalWork} work · {rec.FundedCredits} cr · {(rec.Complete ? "complete" : "active")}", null,
            new Operation("PLAN RECONSTRUCTION IN PLACE",
                () => RunOperation(() => campaign.PhaseFivePlanReconstruction(new PhaseFivePlanReconstruction(Catalog.Home, PhaseFiveReconstructionMode.InPlace, Banner.Freehold, 150)))));
    }

    private void DrawOperationsFrontier()
    {
        operationsPitch = 72;
        var incident = campaign.PhaseFive.Incidents?.FirstOrDefault(i => i.Status is PhaseFiveIncidentStatus.Warning or PhaseFiveIncidentStatus.Active);
        OperationRow("Frontier incident", incident is null ? "No active incident."
            : $"{HumanName(incident.Kind)} at {campaign.Spec(incident.Epicenter).Name} · {incident.Status} · {incident.Approach} · {incident.Budget} cr budget · {incident.CommittedWork} work",
            incident is null ? null : Ink.Amber,
            new Operation("START SHORTAGE INCIDENT",
                () => RunOperation(() => campaign.PhaseFiveStartIncident(new PhaseFiveStartIncident(CrisisKind.CommodityShortage, Catalog.Home))), null, "Start shortage"),
            new Operation("SET APPROACH: CONTAIN",
                () => { if (incident is not null) RunOperation(() => campaign.PhaseFiveSetIncidentApproach(new PhaseFiveSetIncidentApproach(incident.Id, SituationApproach.Contain))); },
                incident is null ? "NO INCIDENT" : null, "Contain"),
            new Operation("PURGE INCIDENT SECTOR",
                () => { if (incident is not null) RunOperation(() => campaign.PhaseFivePurgeIncidentSector(new PhaseFivePurgeIncidentSector(incident.Id, incident.Epicenter))); },
                incident is null ? "NO INCIDENT" : null, "Purge sector"));
        OperationRow("Flux front", $"Warn {campaign.Spec(Catalog.Home).Name} before a front arrives.", null,
            new Operation("WARN FLUX FRONT AT HOME",
                () => RunOperation(() => campaign.PhaseFiveWarnFluxFront(new PhaseFiveWarnFluxFront(Catalog.Home))), null, "Issue warning"));
        var reserve = campaign.PhaseFive.Strippers?.FirstOrDefault();
        OperationRow("Deep-core stripper", reserve is null ? "No reserve surveyed." :
            $"Grade {reserve.Grade} · {reserve.RemainingTons} of {reserve.InitialTons} t left · {reserve.Mode} · {reserve.OutputBuffer}/{reserve.BufferCapacity} t buffer · {reserve.Warning ?? "surveyed"}", null,
            new Operation("SURVEY DEEP CORE STRIPPER",
                () => RunOperation(() => campaign.PhaseFiveSurveyStripper(new PhaseFiveSurveyStripper(Catalog.Home))), null, "Survey"),
            new Operation("STRIPPER CAREFUL MODE",
                () => RunOperation(() => campaign.PhaseFiveSetStripperMode(new PhaseFiveSetStripperMode(Catalog.Home, PhaseFiveStripperMode.Careful))), null, "Careful mode"),
            new Operation("SERVICE STRIPPER",
                () => RunOperation(() => campaign.PhaseFiveServiceStripper(new PhaseFiveServiceStripper(Catalog.Home))), null, "Service"),
            new Operation("UNLOAD STRIPPER BUFFER",
                () => RunOperation(() => campaign.PhaseFiveUnloadStripper(new PhaseFiveUnloadStripper(Catalog.Home))), null, "Unload buffer"));
        var job = campaign.PhaseFive.DrydockJobs?.LastOrDefault();
        OperationRow("Grand drydock", job is null ? "No drydock job reserved." :
            $"{HumanName(job.JobType)} {job.Hull} · {job.Status} · {job.EscrowCredits} cr in escrow · {job.InputsReserved.Total} t reserved", null,
            new Operation("RESERVE DRYDOCK RIG FABRICATION",
                () => RunOperation(() => campaign.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home, PhaseFiveDrydockJobType.PartFabrication))), null, "Fabricate rig parts"),
            new Operation("RESERVE CIVILIAN BUILD",
                () => RunOperation(() => campaign.PhaseFiveReserveDrydockJob(new PhaseFiveReserveDrydockJob(Catalog.Home, PhaseFiveDrydockJobType.CivilianBuild))), null, "Civilian build"));
        var gate = campaign.State.Endgame?.Megastructures.FirstOrDefault(m => m.Kind == MegastructureKind.JumpGatePair && m.Complete);
        OperationRow("Jump gates", gate is null ? "No completed gate pair. Build one from the Atlas."
            : $"Gate pair open at {campaign.Spec(gate.Sector).Name}.");
        var project = campaign.State.PhaseFive?.VictoryProjects?.LastOrDefault();
        var ambition = campaign.State.Ambitions?.LastOrDefault();
        OperationRow("Ambition", project is not null ? $"{project.Name} · {project.Progress} of {project.Required} · {(project.Complete ? "complete" : project.Blocker ?? "active")}" :
            ambition is null ? "No ambition chosen. Choose one after ratification." : $"{HumanName(ambition.Kind)} · {ambition.Progress} of {ambition.Required} · {(ambition.Complete ? "complete" : "active")}", null,
            new Operation("SELECT OPEN-SECTOR AMBITION",
                () => RunOperation(() => campaign.PhaseFiveSelectVictoryProject(new PhaseFiveSelectVictoryProject(AmbitionKind.RestoredRegion, 100))), null, "Restore a region"));
    }
}
