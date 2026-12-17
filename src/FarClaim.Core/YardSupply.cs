namespace FarClaim.Core;

public sealed record SupplyYard(SectorId Yard, Hull Hull, int Copies, Load ExpectedShortage, int ExpectedPrice) : Command
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Fitting? Design { get; init; }
}
public readonly record struct YardSupply(Load Required, Load Missing, int Price, string? Blocker);

public sealed partial class Campaign
{
    public YardSupply QuoteSupply(SectorId yard, Hull hull, int copies, Fitting? design = null) =>
        PriceSupply(yard, hull, copies, design, out _, out _);

    private YardSupply PriceSupply(SectorId yard, Hull hull, int copies, Fitting? design, out double alloyFlow, out double cellFlow)
    {
        alloyFlow = cellFlow = 0;
        if (!Valid(yard) || At(yard).Port is not { } port || !Enum.IsDefined(hull) || copies is < 1 or > 10)
            return new(default, default, 0, "Select a yard and 1 to 10 hulls.");
        if (design is { } fit && WorkshopBlocker(hull, fit) is { } reason)
            return new(default, default, 0, reason);
        var required = QuoteBatchInputs(hull, design, copies);
        var missing = new Load(Alloy: Math.Max(0, required.Alloy - port.Stock.Alloy),
            Cells: Math.Max(0, required.Cells - port.Stock.Cells));
        if (missing.Total == 0) return new(required, missing, 0, "The depot has the full batch.");
        if (!port.Has(Facility.Shipyard) || !port.Has(Facility.Exchange) || port.Owner != Banner.Freehold ||
            !Flagship.Docked || !Flagship.Alive || Flagship.Sector != yard)
            return new(required, missing, 0, "Dock at a Freehold yard with an exchange to buy inputs.");
        if (!port.MarketStock.Covers(missing))
            return new(required, missing, 0, "Exchange stock is short. Deliver the missing inputs.");
        if (AvailableCapacity(yard, false) < missing.Total)
            return new(required, missing, 0, "Make room in the depot or plan fewer hulls.");

        // Price cells after the alloy leaves the exchange, just like two consecutive tickets.
        var alloy = EvaluateOrder(BuildContext(yard, port, Material.Alloy, Banner.Freehold), missing.Alloy, true);
        var cells = BuildContext(yard, port, Material.Cells, Banner.Freehold);
        if (alloy.TotalValue + port.Funds > int.MaxValue) return new(required, missing, 0, "Yard treasury full.");
        var cell = EvaluateOrder(cells with
        {
            Occupied = cells.Occupied - missing.Alloy,
            FreeFunds = cells.FreeFunds + (int)alloy.TotalValue
        }, missing.Cells, true);
        alloyFlow = alloy.FinalFlow;
        cellFlow = cell.FinalFlow;
        var cost = alloy.TotalValue + cell.TotalValue;
        if (cost + port.Funds > int.MaxValue) return new(required, missing, 0, "Yard treasury full.");
        return new(required, missing, (int)cost, cost > Credits ? $"Short by {cost - Credits:N0} cr for supplies." : null);
    }

    private ActionResult PurchaseSupply(SupplyYard cmd)
    {
        var plan = PriceSupply(cmd.Yard, cmd.Hull, cmd.Copies, cmd.Design, out var alloy, out var cells);
        if (plan.Blocker != null) return ActionResult.Reject(plan.Blocker);
        if (plan.Price != cmd.ExpectedPrice || plan.Missing != cmd.ExpectedShortage)
            return ActionResult.Reject("Stock or prices changed. Review the batch again.");
        var port = At(cmd.Yard).Port!;
        Of(Banner.Freehold).Credits -= plan.Price;
        port.Funds += plan.Price;
        RecordEconomy(EconomyEntryKind.Construction, cmd.Yard, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, plan.Price);
        void MoveInput(Material material, int amount, double pressure)
        {
            if (amount == 0) return;
            port.MarketStock = port.MarketStock.Add(material, -amount);
            port.Stock = port.Stock.Add(material, amount);
            port.MarketVolume += amount;
            RecordStockFlow(port, material, StockPool.Exchange, -amount);
            RecordStockFlow(port, material, StockPool.Depot, amount);
            SetFlow(cmd.Yard, material, pressure);
        }
        MoveInput(Material.Alloy, plan.Missing.Alloy, alloy);
        MoveInput(Material.Cells, plan.Missing.Cells, cells);
        return ActionResult.Accept($"Depot received {plan.Missing.Total} t for {plan.Price:N0} cr. No hulls ordered.");
    }
}
