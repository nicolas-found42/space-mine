using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Power priority for capacitor brownouts (research note 19). The fittings page lists the ship's powered modules in
// shutdown order, and the cockpit warns while the capacitor drains and while modules are dark.
internal sealed partial class FarClaimGame
{
    private bool powerPriorityOpen;

    private void DrawPowerPriorityToggle()
    {
        Control(new(640, 369, 142, 27), "POWER ORDER", () =>
        {
            powerPriorityOpen = !powerPriorityOpen;
            fittingKitsOpen = false;
        }, selected: powerPriorityOpen, style: ControlStyle.Tab, glyph: Mark.Core);
    }

    private void DrawPowerPriority(Ship ship)
    {
        draw.Head("Power priority", 1034, 245, 34, Ink.Text);
        Control(new(1035, 288, 346, 32), "BACK TO HULL PLATE", () => powerPriorityOpen = false, glyph: Mark.Core);
        var balance = Campaign.AssessPower(ship);
        var tint = balance.Browned ? Ink.Red : balance.Demand > balance.Supply ? Ink.Amber : Cyan;
        Metric(new(1035, 334, 164, 52), "DEMAND / SUPPLY", $"{balance.Demand}/{balance.Supply}", tint,
            balance.Demand / (float)Math.Max(1, balance.Supply));
        Metric(new(1217, 334, 164, 52), "CAPACITOR", $"{balance.Capacitor:0%}", balance.Capacitor < .35f ? Ink.Amber : Cyan,
            balance.Capacitor);
        var order = Campaign.PowerOrder(ship);
        var editable = ship is { Alive: true, Banner: Banner.Freehold };
        for (var rank = 0; rank < order.Count; rank++)
        {
            var slot = order[rank];
            var y = 400 + rank * 50;
            var shed = Campaign.PowerShed(ship, slot);
            var demand = Campaign.PowerDemand(ship, slot);
            var row = new Rectangle(1035, y, 346, 44);
            CutFill(row, 5, Ink.Mix(Instrument, shed ? Ink.Red : Cyan, shed ? .2f : .06f));
            draw.Head($"{rank + 1}", 1045, y + 7, 25, shed ? Ink.Red : Ink.Text);
            DrawMark(SlotMarks[(int)slot], new(1080, y + 22), 8, shed ? Ink.Red : Cyan);
            draw.Text(slot.ToString().ToUpperInvariant(), 1095, y + 5, 14, Ink.Text);
            var module = slot == Slot.Gun && ship.Fit.Frame.AuxiliaryGun is not null ? "MAIN + AUXILIARY"
                : ship.Fit.At(slot) is { } part ? Catalog.Part(part).Name.ToUpperInvariant() : "NOT FITTED";
            DrawTrimmed(shed ? "SHUT DOWN · BROWNOUT" : $"{demand} P · {module}", 1095, y + 25, 136, 11, shed ? Ink.Red : Ink.Dim);
            var current = slot;
            var place = rank + 1;
            Control(new(1239, y + 4, 66, 36), $"RAISE {slot.ToString().ToUpperInvariant()}",
                () => Apply(new SetPowerPriority(ship.Id, current, place - 1)), editable && rank > 0, visible: "UP",
                disabledReason: !editable ? "ONLY YOUR OWN SHIP CAN REORDER POWER" :
                    rank <= 0 ? "ALREADY HIGHEST POWER PRIORITY" : null);
            Control(new(1311, y + 4, 66, 36), $"LOWER {slot.ToString().ToUpperInvariant()}",
                () => Apply(new SetPowerPriority(ship.Id, current, place + 1)), editable && rank < order.Count - 1, visible: "DOWN",
                disabledReason: !editable ? "ONLY YOUR OWN SHIP CAN REORDER POWER" :
                    rank >= order.Count - 1 ? "ALREADY LOWEST POWER PRIORITY" : null);
        }
        DrawWrapped("When demand passes the core, the lowest rows shut down first.",
            1035, 704, 346, 13, Ink.Dim);
    }

    // Cockpit warning under the shield gauge, beside the heat gauge's thrust warning. Returns whether it drew.
    private bool DrawPowerWarning(Ship ship)
    {
        if (ship.Docked) return false;
        var warning = new Rectangle(503, 841, 209, 23);
        if (ship.Brownout != 0)
        {
            CutFill(warning, 5, Ink.Red);
            DrawMark(Mark.Warning, new(517, 852), 7, Ink.Background);
            draw.Text(Trim($"BROWNOUT  {Campaign.ShedNames(ship.Brownout).ToUpperInvariant()}", 172, 14), 534, 845, 14, Ink.Background);
            return true;
        }
        else if (ship.CapacitorDrain > 0f && Campaign.AssessPower(ship).Deficit > 0)
        {
            CutFill(warning, 5, Ink.Amber);
            DrawMark(Mark.Core, new(517, 852), 7, Ink.Background);
            draw.Text($"CAPACITOR  {1f - ship.CapacitorDrain:0%}", 534, 845, 14, Ink.Background);
            return true;
        }
        return false;
    }
}
