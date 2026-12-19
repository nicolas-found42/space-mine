using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum OrderView { Summary, Plan, Roster, Service }
    private OrderView orderView;
    private readonly HashSet<ShipId> excluded = [];
    private int rosterPage;
    private Slot serviceSlot;

    private static string DescribeWorkshopBuild(YardProject project)
    {
        var milestone = project.Phase switch
        {
            YardPhase.AwaitingFunding => "Awaiting funds and materials",
            YardPhase.ReadyToLaunch => "Ready to launch",
            _ when project.Work * 3 < project.WorkTarget * 2 => "Assembling hull",
            _ => "Outfitting and testing"
        };
        return $"{Catalog.Ship(project.Hull).Name} in berth · {milestone} · {project.Work}/{project.WorkTarget} work";
    }

    private void BackToOrders() =>
        Button(new(737, 355, 227, 39), "BACK TO ORDERS", () => orderView = OrderView.Summary);

    private void DrawSupplyPlan(string? problem)
    {
        var hull = mockup.Hull;
        var yard = selectedSector;
        var port = campaign.At(yard).Port;
        if (port == null) { BackToOrders(); return; }
        var plan = campaign.QuoteSupply(yard, hull, copies, Draft);
        var price = Campaign.DesignPrice(hull, Draft) * copies;
        draw.Head($"Batch supplies   /   {copies} hulls", 62, 355, 29, Ink.Text);
        BackToOrders();
        Label("MATERIAL", 62, 419, Ink.Amber);
        Label("NEED", 314, 419, Ink.Amber);
        Label("DEPOT", 454, 419, Ink.Amber);
        Label("SHORT", 594, 419, Ink.Amber);
        Label("EXCHANGE", 760, 419, Ink.Amber);
        void Row(Material material, int y)
        {
            Label(MaterialLabel(material), 62, y, Ink.Text);
            Label($"{plan.Required[material]} t", 314, y);
            Label($"{port.Stock[material]} t", 454, y);
            Label($"{plan.Missing[material]} t", 594, y, plan.Missing[material] > 0 ? Ink.Amber : Ink.Mint);
            Label($"{port.MarketStock[material]} t", 760, y);
        }
        Row(Material.Alloy, 456);
        Row(Material.Cells, 493);
        draw.Rect(62, 526, 900, 1, Ink.Line);
        Label($"Hull orders   {price:N0} cr   /   build budget short by {Math.Max(0, price + plan.Price - campaign.Credits):N0} cr including quoted inputs", 62, 547);
        Label("Buy into depot only. Inputs remain available to other projects.", 62, 585);
        DrawTrimmed(problem ?? plan.Blocker ?? "The exchange can cover this shortage.", 62, 651, 557, 15,
            problem == null && plan.Blocker == null ? Ink.Mint : Ink.Amber);
        Button(new(635, 638, 329, 42), $"BUY SHORTAGE · {plan.Price:N0} CR",
            () => Apply(new SupplyYard(yard, hull, copies, plan.Missing, plan.Price) { Design = Draft }), plan.Blocker == null && problem == null,
            disabledReason: problem ?? plan.Blocker);
    }

    private void DrawRoster(ShipId[] fleet)
    {
        draw.Head("Select hulls for group refit", 62, 355, 29, Ink.Text);
        BackToOrders();
        rosterPage = Math.Clamp(rosterPage, 0, Math.Max(0, (fleet.Length - 1) / 10));
        for (var i = 0; i < 10 && rosterPage * 10 + i < fleet.Length; i++)
        {
            var id = fleet[rosterPage * 10 + i];
            var ship = campaign.Find(id)!;
            var selected = !excluded.Contains(id);
            var cost = Campaign.DesignDelta(ship.Fit, Draft).NetCost;
            Button(new(62 + i % 2 * 455, 412 + i / 2 * 45, 445, 39),
                $"{(selected ? "+" : "-")} FC-{id.Value:000}  {Trim(ship.Name, 172, 15)}  {PriceLabel(cost)}",
                () => { if (!excluded.Add(id)) excluded.Remove(id); }, true, selected);
        }
        Button(new(62, 661, 161, 39), "PREVIOUS", () => rosterPage--, rosterPage > 0,
            disabledReason: rosterPage > 0 ? null : "FIRST HULL PAGE");
        Button(new(235, 661, 161, 39), "NEXT", () => rosterPage++, (rosterPage + 1) * 10 < fleet.Length,
            disabledReason: (rosterPage + 1) * 10 < fleet.Length ? null : "LAST HULL PAGE");
        Button(new(408, 661, 161, 39), "ALL", excluded.Clear);
        Button(new(581, 661, 161, 39), "NONE", () => excluded.UnionWith(fleet));
        Label($"{fleet.Count(id => !excluded.Contains(id))} SELECTED", 785, 674, Ink.Amber);
    }

    private void DrawService(Ship ship)
    {
        var id = ship.Id;
        var quote = campaign.QuoteRepair(ship);
        var here = ship.Sector == selectedSector && campaign.CanServiceAtYard(ship);
        draw.Head($"Service FC-{id.Value:000}   /   installed hull", 62, 355, 29, Ink.Text);
        BackToOrders();
        Label($"Integrity   {ship.HitPoints:0.0} / {ship.MaximumHull}   ·   {quote.Alloy} t depot alloy", 62, 427, Ink.Text);
        Button(new(665, 410, 299, 40), $"REPAIR HULL · {quote.Price} CR",
            () => Apply(new Repair(id, quote.Price, quote.Alloy)), here && quote.Blocker == null,
            disabledReason: !here ? "RETURN TO THIS YARD FOR SERVICE" : quote.Blocker);
        Label(!here ? "Return to this yard for service." : quote.Blocker ?? "Repair preserves the draft.", 62, 469, Ink.Amber);
        draw.Rect(62, 508, 900, 1, Ink.Line);
        var wear = ship.ModuleWear?.Max() ?? 0;
        Label($"Peak module wear   {wear:0.0}%   ·   {ship.RepairPaste} repair packs", 62, 539, Ink.Text);
        Label("One pack clears 50 points from each module or fully restores one.", 62, 577);
        var slotWear = Campaign.GetModuleWear(ship, serviceSlot);
        Button(new(629, 525, 335, 40), $"{serviceSlot} · {slotWear:0.0}% WEAR", () => serviceSlot = NextEnum(serviceSlot));
        Button(new(62, 635, 280, 41), $"BUY PACK · {Campaign.RepairPastePrice} CR", () => Apply(new BuyRepairPaste(id, 1)),
            here && campaign.Credits >= Campaign.RepairPastePrice,
            disabledReason: !here ? "RETURN TO THIS YARD FOR SERVICE" :
                campaign.Credits < Campaign.RepairPastePrice ? $"NEED {Campaign.RepairPastePrice} CR" : null);
        Button(new(355, 635, 260, 41), "PATCH ALL", () => Apply(new ApplyRepairPaste(id)), ship.RepairPaste > 0 && wear > 0,
            disabledReason: ship.RepairPaste <= 0 ? "NO REPAIR PACKS" : wear <= 0 ? "NO MODULE WEAR TO PATCH" : null);
        Button(new(629, 635, 335, 41), $"RESTORE {serviceSlot.ToString().ToUpperInvariant()}", () =>
            Apply(new ApplyRepairPaste(id, serviceSlot)), ship.RepairPaste > 0 && slotWear > 0,
            disabledReason: ship.RepairPaste <= 0 ? "NO REPAIR PACKS" : slotWear <= 0 ? "THIS MODULE HAS NO WEAR" : null);
    }
}
