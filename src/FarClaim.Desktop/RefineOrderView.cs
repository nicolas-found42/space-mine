using FarClaim.Core;

namespace FarClaim.Desktop;

// Research note 19: a repeating haul draft can carry ore or ice to an owned
// refinery and bring the crew's own alloy or cells back to the origin depot.
internal sealed partial class FarClaimGame
{
    private bool refineReturn;

    private bool DraftRefines => refineReturn && orderDuty == Duty.Haul && DraftModeForDuty == OrderMode.Recurring &&
        Campaign.RefineProduct(orderMaterial) is not null;

    private void DrawRefineReturn()
    {
        var blocker = refineReturn ? null : campaign.RefineRouteBlocker(Banner.Freehold,
            new(Duty.Haul, orderStart, orderEnd, orderMaterial, Refine: true));
        var product = Campaign.RefineProduct(orderMaterial) is { } made ? Campaign.MaterialName(made).ToUpperInvariant() : "PRODUCT";
        Control(new(1201, 729, 132, 28), refineReturn ? "REFINE / RETURN PRODUCT" : "REFINE / ONE WAY",
            () =>
            {
                refineReturn = !refineReturn;
                if (!refineReturn) return;
                sellFleetCargo = false;
                deliveryStockTarget = 0;
            }, blocker is null, refineReturn, glyph: Mark.Refinery,
            visible: refineReturn ? "REFINE RETURN" : "ONE WAY",
            disabledReason: blocker?.TrimEnd('.').ToUpperInvariant(),
            accessibleText: refineReturn
                ? $"Refine and return: the crew carries {orderMaterial.ToString().ToLowerInvariant()} to the refinery and brings its own {product.ToLowerInvariant()} back"
                : "One way: the crew delivers the cargo and returns empty");
    }
}
