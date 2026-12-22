using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

// Research note 39: quick wing orders from the cockpit. Ctrl+1-4 on the
// keyboard; hold the brake shoulder and press the D-pad on a controller.
internal sealed partial class FarClaimGame
{
    private static readonly WingOrder[] WingOrderKeys = [WingOrder.Attack, WingOrder.Cover, WingOrder.Regroup, WingOrder.Hold];

    private static bool CtrlHeld(KeyboardState keys) => keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);

    private void ReadWingOrders(KeyboardState keys)
    {
        if (!CtrlHeld(keys)) return;
        // Control plus the first four helm-reference keys, so rebinding a reference moves its wing order too.
        for (var i = 0; i < WingOrderKeys.Length; i++)
            if (bindings.Get(Bind.HelmReferences[i]) is var key && key != Keys.None && keys.IsKeyDown(key) && lastKeyboard.IsKeyUp(key))
            {
                IssueWingOrder(WingOrderKeys[i]);
                return;
            }
    }

    // D-pad up/left/down/right map to Attack/Cover/Regroup/Hold while the
    // brake shoulder is held. Returns true when the press was consumed.
    private bool ReadControllerWingOrder(Func<Buttons, bool> pressed, bool modifier)
    {
        if (!modifier || campaign.WingReadiness().Total == 0) return false;
        WingOrder? order = pressed(Buttons.DPadUp) ? WingOrder.Attack : pressed(Buttons.DPadLeft) ? WingOrder.Cover :
            pressed(Buttons.DPadDown) ? WingOrder.Regroup : pressed(Buttons.DPadRight) ? WingOrder.Hold : null;
        if (order is not { } chosen) return false;
        IssueWingOrder(chosen);
        return true;
    }

    private void IssueWingOrder(WingOrder order)
    {
        ShipId? target = null;
        if (order == WingOrder.Attack && selectedOverviewContact is { Kind: OverviewContactKind.Vessel } contact &&
            campaign.Find(new ShipId(contact.Id)) is { Alive: true } chosen && chosen.Banner != Banner.Freehold &&
            chosen.Sector == campaign.Flagship.Sector && campaign.Between(Banner.Freehold, chosen.Banner) == Relation.War)
            target = chosen.Id;
        Apply(new OrderWing(order, target));
    }

    private string WingOrderHint => controllerActive
        ? $"{FlightKey(Buttons.LeftShoulder)}+D-PAD"
        : "CTRL 1-4";

    private string WingOrderLabel()
    {
        var order = campaign.ActiveWingOrder;
        return order == WingOrder.Attack && campaign.WingAttackTarget is { } target
            ? $"WING ATTACK · {target.Name.ToUpperInvariant()}"
            : $"WING {order.ToString().ToUpperInvariant()}";
    }

    private bool WingOrderBadgeShown => !showHelm && campaign.ActiveWingOrder != WingOrder.Cover &&
        campaign.WingReadiness().Total > 0;

    // Without the helm panel the active order still shows in the wing strip,
    // and an attack target carries a ring in the world view.
    private void DrawWingOrder(Ship ship)
    {
        if (campaign.WingAttackTarget is { Alive: true } target && target.Sector == ship.Sector)
        {
            var at = Project(target.Position);
            var ring = Campaign.ShipRadius(target) * FlightZoom + 14;
            if (FlightSafe.Contains(Around(at, 4)))
            {
                draw.Circle(at, ring, Ink.Red, 2, 24);
                draw.Center("WING", new(at.X, at.Y - ring - 18), 13, Ink.Red);
            }
        }
        if (!WingOrderBadgeShown) return;
        var strip = WingStrip;
        var text = $"{WingOrderLabel()}   {WingOrderHint} ATTACK/COVER/REGROUP/HOLD";
        var width = Math.Min(strip.Width, (int)MathF.Ceiling(draw.Body.Measure(text, 14)) + 26);
        strip = new(strip.Center.X - width / 2, strip.Y, width, strip.Height);
        Fill(strip, Instrument);
        DrawTrimmed(text, strip.Left + 12, strip.Top + 7,
            strip.Width - 24, 14, Ink.Text);
    }
}
