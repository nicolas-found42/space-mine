namespace FarClaim.Core;

// Fleet and wing orders share one dispatch arm and one save check so the
// orders added for research notes 01, 04, 06, 09, 18, 19, 21, 38 and 39 stay
// out of the large shared command switches.
public abstract record FleetOrderCommand : Command;

public sealed partial class Campaign
{
    private ActionResult ExecuteFleetOrder(FleetOrderCommand command) =>
        command.ValidateShape() is { Ok: false } shape ? shape : command switch
    {
        OrderWing wing => IssueWingOrder(wing),
        HuntRaiderFleet hunt => IssueRaiderHunt(hunt),
        CloneSquadron clone => CloneSquadronTemplate(clone),
        SetFlagshipTow tow => ToggleFlagshipTow(tow),
        _ => ActionResult.Reject("Unknown fleet order.")
    };

    private void StepFleetOrders()
    {
        StepWingOrder();
        StepRaiderHunts();
        StepRefineClaims();
    }

    private static void ValidateFleetOrders(CampaignState state)
    {
        ValidateWingOrder(state);
        ValidateRaiderHunts(state);
        ValidateEscortPostings(state);
        ValidateMiningPicks(state);
        ValidateRefineOrders(state);
        ValidateRouteRecords(state);
    }
}
