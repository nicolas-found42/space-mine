using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // One line in the ship's stat column: units left and time away, or the shortfall and its cost.
    private void DrawFieldStores(Ship ship, int x, int y)
    {
        var stores = campaign.AssessFieldStores(ship);
        var tone = stores.Condition switch
        {
            FieldStoresCondition.Short or FieldStoresCondition.DepotDry => Ink.Amber,
            FieldStoresCondition.Exempt => Ink.Dim,
            FieldStoresCondition.Drawing => Ink.Dim,
            _ => Ink.Dim
        };
        DrawTrimmed(stores.Summary, x, y, 205, 14, tone);
    }
}
