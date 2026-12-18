using System.Linq;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    internal bool HasPhaseFourState => State.PhaseFourLabor is not null || State.PhaseFourDemandOrders is not null ||
        State.PhaseFourTransportOffers is not null || State.PhaseFourStationHistory is not null ||
        State.PhaseFourDependence is not null || State.PhaseFourTreaties is not null ||
        State.PhaseFourJointProjects is not null || State.PhaseFourLicenses is not null ||
        State.PhaseFourCommissionDelays is not null || State.PhaseFourIndustry is not null ||
        State.PhaseFourIncidents is not null || State.PhaseFourWaste is not null ||
        State.PhaseFourCompany is not null || State.PhaseFourExceptions is not null ||
        State.PhaseFourObligations is not null || State.PhaseFourDecisions is not null ||
        State.PhaseFourIgnoredWork is not null || State.PhaseFourDependenceReactions is not null;

    public ActionResult ExecutePhaseCompletion(Command command)
    {
        ActionResult? result = command switch
        {
            PhaseFiveStartIncident c => PhaseFiveStartIncident(c),
            PhaseFiveSetIncidentApproach c => PhaseFiveSetIncidentApproach(c),
            PhaseFiveCommitIncidentBudget c => PhaseFiveCommitIncidentBudget(c),
            PhaseFivePurgeIncidentSector c => PhaseFivePurgeIncidentSector(c),
            PhaseFiveRecoverIncidentLosses c => PhaseFiveRecoverIncidentLosses(c),
            PhaseFiveWarnFluxFront c => PhaseFiveWarnFluxFront(c),
            PhaseFiveReportShortage c => PhaseFiveReportShortage(c),
            PhaseFiveReportLaborGrievance c => PhaseFiveReportLaborGrievance(c),
            PhaseFiveReportDisplacement c => PhaseFiveReportDisplacement(c),
            PhaseFiveEmergencyAction c => PhaseFiveEmergencyAction(c),
            PhaseFiveRegisterFuelLot c => PhaseFiveRegisterFuelLot(c),
            PhaseFiveContaminateFuelLot c => PhaseFiveContaminateFuelLot(c),
            PhaseFiveTraceFuelLot c => PhaseFiveTraceFuelLot(c),
            PhaseFiveAddReserve c => PhaseFiveAddReserve(c),
            PhaseFiveRecordIndustrialRisk c => PhaseFiveRecordIndustrialRisk(c),
            PhaseFiveReserveEvacuation c => PhaseFiveReserveEvacuation(c),
            PhaseFiveDepartEvacuation c => PhaseFiveDepartEvacuation(c),
            PhaseFiveInterruptEvacuation c => PhaseFiveInterruptEvacuation(c),
            PhaseFiveRescueEvacuee c => PhaseFiveRescueEvacuee(c),
            PhaseFiveAssignEvacuees c => PhaseFiveAssignEvacuees(c),
            PhaseFiveRequestReturn c => PhaseFiveRequestReturn(c),
            PhaseFiveCompleteResettlement c => PhaseFiveCompleteResettlement(c),
            PhaseFivePlanReconstruction c => PhaseFivePlanReconstruction(c),
            PhaseFiveBookGateCrossing c => PhaseFiveBookGateCrossing(c),
            PhaseFiveCommitGateCrossing c => PhaseFiveCommitGateCrossing(c),
            PhaseFiveCancelGateBooking c => PhaseFiveCancelGateBooking(c),
            PhaseFiveGateDamage c => PhaseFiveGateDamage(c),
            PhaseFiveGateDrain c => PhaseFiveGateDrain(c),
            PhaseFiveGateBlockade c => PhaseFiveGateBlockade(c),
            PhaseFiveGateRepair c => PhaseFiveGateRepair(c),
            PhaseFiveSetGateAccess c => PhaseFiveSetGateAccess(c),
            PhaseFiveSurveyStripper c => PhaseFiveSurveyStripper(c),
            PhaseFiveSetStripperMode c => PhaseFiveSetStripperMode(c),
            PhaseFiveSetStripperCrew c => PhaseFiveSetStripperCrew(c),
            PhaseFiveServiceStripper c => PhaseFiveServiceStripper(c),
            PhaseFiveUnloadStripper c => PhaseFiveUnloadStripper(c),
            PhaseFiveStripperRivalMove c => PhaseFiveStripperRivalMove(c),
            PhaseFiveReserveDrydockJob c => PhaseFiveReserveDrydockJob(c),
            PhaseFiveLicenseDesign c => PhaseFiveLicenseDesign(c),
            PhaseFiveCancelDrydockJob c => PhaseFiveCancelDrydockJob(c),
            PhaseFiveSelectVictoryProject c => PhaseFiveSelectVictoryProject(c),
            PhaseFiveRivalMove c => PhaseFiveRivalMove(c),
            PhaseFiveRespondRivalOffer c => PhaseFiveRespondRivalOffer(c),
            PhaseFiveArbitrateDispute c => PhaseFiveArbitrateDispute(c),
            _ => (ActionResult?)null
        };
        if (result is { } ok) return ok;
        var p2 = ExecutePhaseTwoCommand(command);
        if (!p2.Message.Contains("Unknown phase 2 instruction", StringComparison.Ordinal)) return p2;
        return ExecutePhaseThree(command);
    }
}
