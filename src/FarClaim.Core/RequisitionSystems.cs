using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum RequisitionPhase { ToSupplier, ToTarget, Done, Failed }

public sealed class RequisitionRun
{
    public int Id { get; set; }
    public SectorId Target { get; set; }
    public SectorId Supplier { get; set; }
    public ShipId Carrier { get; set; }
    public int AlloyRemaining { get; set; } = 12;
    public int CellsRemaining { get; set; } = 6;
    public RequisitionPhase Phase { get; set; }
    public bool PayerPort { get; set; }
    public int Cost { get; set; }
    public long CreatedTick { get; set; }
    public long DeadlineTick { get; set; }
    public long LastStepTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Order RetainedOrder { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasRetained { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

public readonly record struct RequisitionQuote(SectorId Target, SectorId Supplier, ShipId Carrier, int Alloy, int Cells,
    int Purchase, int Wage, int Fuel, int Escort, int Total, bool PayerIsPort, int Hops, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NextRequisitionId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RequisitionRun>? Requisitions { get; set; }
}

public sealed partial class Campaign
{
    public const int RequisitionAlloy = 12;
    public const int RequisitionCells = 6;
    public const int RequisitionAlloyPrice = 18;
    public const int RequisitionCellsPrice = 12;
    public const int RequisitionWage = 40;
    public const int RequisitionFuelPrice = 4;
    public const long RequisitionDeadlineTicks = 180L * TicksPerSecond;

    public RequisitionQuote QuoteRequisitionConvoy(SectorId target)
    {
        if (!Valid(target) || At(target).Port is not { Owner: Banner.Freehold } depot)
            return new(target, default, default, 0, 0, 0, 0, 0, 0, 0, false, 0,
                "Target sector must have an owned Freehold port.");
        var needed = new Load(Alloy: RequisitionAlloy, Cells: RequisitionCells);
        if (depot.Stock.Total + ReservedCapacity(target, false) + needed.Total > depot.WarehouseCapacity)
            return new(target, default, default, 0, 0, 0, 0, 0, 0, 0, false, 0,
                "Clear depot space for 12 Alloy and 6 Cells.");
        SectorId? supplier = null;
        ShipId? carrier = null;
        var bestHops = int.MaxValue;
        var totalCost = 0;
        var hops = 0;
        foreach (var source in State.Sectors)
        {
            if (source.Id == target || source.Port is not { Owner: Banner.Freehold } port ||
                port.Stock.Alloy < RequisitionAlloy || port.Stock.Cells < RequisitionCells) continue;
            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Id == State.Flagship ||
                    ship.TransitSeconds > 0 || ship.Crew < ship.RequiredCrew || ship.Freight is not null ||
                    ship.Shipment is not null || ship.Posting is not null || ship.Withdrawal is not null ||
                    ship.Capacity < RequisitionAlloy + RequisitionCells) continue;
                if (!FindLane(ship.Sector, source.Id, ship.Banner, false, out _, out var pickup) ||
                    !FindLane(source.Id, target, ship.Banner, false, out _, out var delivery) ||
                    pickup + delivery > ship.Fuel) continue;
                if (pickup + delivery >= bestHops) continue;
                var purchase = RequisitionAlloy * RequisitionAlloyPrice + RequisitionCells * RequisitionCellsPrice;
                var fuel = (pickup + delivery) * RequisitionFuelPrice;
                var cost = purchase + RequisitionWage + fuel;
                if (Credits + depot.Funds < cost) continue;
                bestHops = pickup + delivery;
                supplier = source.Id;
                carrier = ship.Id;
                hops = pickup + delivery;
                totalCost = cost;
            }
        }
        if (supplier is not { } chosen || carrier is not { } haul)
            return new(target, default, default, 0, 0, 0, 0, 0, 0, 0, false, 0,
                $"No owned supplier with 12 Alloy and 6 Cells plus an available carrier can reach {Catalog.Sector(target).Name}.");
        var buy = RequisitionAlloy * RequisitionAlloyPrice + RequisitionCells * RequisitionCellsPrice;
        var fuelCost = hops * RequisitionFuelPrice;
        var payerPort = depot.Funds >= totalCost;
        return new(target, chosen, haul, RequisitionAlloy, RequisitionCells, buy, RequisitionWage, fuelCost, 0,
            totalCost, payerPort, hops, null);
    }

    private ActionResult StartRequisitionConvoy(SectorId target)
    {
        var quote = QuoteRequisitionConvoy(target);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        if (State.Requisitions is { } active && active.Any(r => r.Phase is RequisitionPhase.ToSupplier or RequisitionPhase.ToTarget && r.Target == target))
            return ActionResult.Reject("A requisition convoy is already bound for that port.");
        var gov = Governance;
        if (gov.CharterAuthority < DirectiveAuthorityCost)
            return ActionResult.Reject($"Directive requires {DirectiveAuthorityCost} Charter Authority (have {gov.CharterAuthority}).");
        var depot = At(target).Port!;
        var supplier = At(quote.Supplier).Port!;
        if (quote.PayerIsPort) depot.Funds -= quote.Total;
        else Of(Banner.Freehold).Credits -= quote.Total;
        supplier.Funds = checked(supplier.Funds + quote.Total);
        RecordEconomy(EconomyEntryKind.FleetStores, target, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, quote.Total);
        gov.CharterAuthority -= DirectiveAuthorityCost;
        var ship = Find(quote.Carrier)!;
        var run = new RequisitionRun
        {
            Id = ++State.NextRequisitionId, Target = target, Supplier = quote.Supplier, Carrier = ship.Id,
            AlloyRemaining = RequisitionAlloy, CellsRemaining = RequisitionCells,
            Phase = RequisitionPhase.ToSupplier, PayerPort = quote.PayerIsPort, Cost = quote.Total,
            CreatedTick = State.Tick, DeadlineTick = State.Tick + RequisitionDeadlineTicks, LastStepTick = State.Tick,
            RetainedOrder = ship.Order, HasRetained = true
        };
        (State.Requisitions ??= []).Add(run);
        ship.Order = Order.StandbyAt(ship.Sector);
        return ActionResult.Accept($"Requisition Convoy mobilized from {Catalog.Sector(quote.Supplier).Name} with {ship.Name}: " +
            $"{quote.Alloy} Alloy + {quote.Cells} Cells, {quote.Total} cr paid by " +
            $"{(quote.PayerIsPort ? Catalog.Sector(target).Name + " depot" : "the company treasury")}, " +
            $"{quote.Hops} hops / {RequisitionFuelPrice * quote.Hops} cr fuel, wage {quote.Wage} cr.");
    }

    internal void StepRequisitions()
    {
        if (State.Requisitions is not { Count: > 0 } runs) return;
        foreach (var run in runs)
        {
            if (run.Phase is RequisitionPhase.Done or RequisitionPhase.Failed) continue;
            if (State.Tick - run.LastStepTick < TicksPerSecond) continue;
            run.LastStepTick = State.Tick;
            if (State.Tick >= run.DeadlineTick)
            {
                FailRequisition(run, "deadline expired");
                continue;
            }
            if (Find(run.Carrier) is not { Alive: true } ship)
            {
                FailRequisition(run, "carrier lost");
                continue;
            }
            if (ship.TransitSeconds > 0) continue;
            if (run.Phase == RequisitionPhase.ToSupplier)
            {
                if (ship.Sector != run.Supplier)
                {
                    if (!Move(ship, run.Supplier)) continue;
                    continue;
                }
                if (At(run.Supplier).Port is not { Owner: Banner.Freehold, Stock.Alloy: >= RequisitionAlloy } source ||
                    source.Stock.Cells < RequisitionCells)
                {
                    FailRequisition(run, "supplier stock unavailable before pickup");
                    continue;
                }
                var space = ship.Capacity - ship.Cargo.Total;
                var alloy = Math.Min(run.AlloyRemaining, Math.Min(source.Stock.Alloy, space));
                space -= alloy;
                var cells = Math.Min(run.CellsRemaining, Math.Min(source.Stock.Cells, space));
                if (alloy < run.AlloyRemaining || cells < run.CellsRemaining)
                {
                    FailRequisition(run, "carrier hold cannot fit the requisition lot");
                    continue;
                }
                source.Stock = source.Stock.Add(Material.Alloy, -alloy).Add(Material.Cells, -cells);
                RecordStockFlow(source, Material.Alloy, StockPool.Depot, -alloy);
                RecordStockFlow(source, Material.Cells, StockPool.Depot, -cells);
                ship.Cargo = ship.Cargo.Add(Material.Alloy, alloy).Add(Material.Cells, cells);
                run.Phase = RequisitionPhase.ToTarget;
                ship.Status = $"Requisition loaded for {Catalog.Sector(run.Target).Name}";
            }
            else if (run.Phase == RequisitionPhase.ToTarget)
            {
                if (ship.Sector != run.Target)
                {
                    if (!Move(ship, run.Target)) continue;
                    continue;
                }
                if (At(run.Target).Port is not { Owner: Banner.Freehold } depot)
                {
                    FailRequisition(run, "target port lost");
                    continue;
                }
                var room = depot.WarehouseCapacity - depot.Stock.Total - ReservedCapacity(run.Target, false);
                var alloy = Math.Min(run.AlloyRemaining, Math.Min(ship.Cargo.Alloy, room));
                room -= alloy;
                var cells = Math.Min(run.CellsRemaining, Math.Min(ship.Cargo.Cells, room));
                if (alloy == 0 && cells == 0)
                {
                    ship.Status = "Requisition waiting for depot space";
                    continue;
                }
                if (alloy > 0)
                {
                    ship.Cargo = ship.Cargo.Add(Material.Alloy, -alloy);
                    depot.Stock = depot.Stock.Add(Material.Alloy, alloy);
                    RecordStockFlow(depot, Material.Alloy, StockPool.Depot, alloy);
                    run.AlloyRemaining -= alloy;
                }
                if (cells > 0)
                {
                    ship.Cargo = ship.Cargo.Add(Material.Cells, -cells);
                    depot.Stock = depot.Stock.Add(Material.Cells, cells);
                    RecordStockFlow(depot, Material.Cells, StockPool.Depot, cells);
                    run.CellsRemaining -= cells;
                }
                if (alloy > 0)
                    EmitFact(SettlementFactKind.FreightDelivered, $"requisition:{run.Id}:alloy",
                        $"requisition:{run.Id}:alloy:{State.Tick}", actor: ship.Id.Value.ToString(),
                        receiver: run.Target.Value.ToString(), beneficiary: Banner.Freehold, quantity: alloy,
                        cost: run.Cost, ship: ship.Id, origin: run.Supplier, destination: run.Target,
                        material: Material.Alloy, detail: "requisition=delivered;sealed=company");
                if (cells > 0)
                    EmitFact(SettlementFactKind.FreightDelivered, $"requisition:{run.Id}:cells",
                        $"requisition:{run.Id}:cells:{State.Tick}", actor: ship.Id.Value.ToString(),
                        receiver: run.Target.Value.ToString(), beneficiary: Banner.Freehold, quantity: cells,
                        cost: run.Cost, ship: ship.Id, origin: run.Supplier, destination: run.Target,
                        material: Material.Cells, detail: "requisition=delivered;sealed=company");
                if (run.AlloyRemaining == 0 && run.CellsRemaining == 0)
                {
                    run.Phase = RequisitionPhase.Done;
                    run.Note = "delivered";
                    if (run.HasRetained && ship.Alive) ship.Order = run.RetainedOrder;
                    ship.Status = "Requisition delivered";
                    Report($"Requisition Convoy delivered 12 Alloy and 6 Cells to {Catalog.Sector(run.Target).Name}.", NoticeKind.Trade);
                }
            }
        }
    }

    private void FailRequisition(RequisitionRun run, string reason)
    {
        run.Phase = RequisitionPhase.Failed;
        run.Note = reason;
        if (Find(run.Carrier) is { Alive: true } ship && run.HasRetained) ship.Order = run.RetainedOrder;
        Report($"Requisition convoy {run.Id} failed: {reason}. Consumed authority and purchases are not refunded.", NoticeKind.Alert);
    }

    private bool DeepScanObservationReady(SectorId target, out string? blocker)
    {
        blocker = null;
        if (!Charted(target)) { blocker = "Select a charted sector to sweep."; return false; }
        var telemetry = new RelayTelemetry();
        telemetry.Refresh(this);
        if (telemetry.Read(target).Live || TryGetScoutReport(target, out _)) return true;
        var sweep = QuoteProbeSweep(target);
        if (sweep.Blocker is null && sweep.KitSource is { } source)
        {
            var port = At(source).Port!;
            port.Processing.SensorKits -= 1;
            return true;
        }
        if (Credits >= ScanProbePrice)
        {
            Of(Banner.Freehold).Credits -= ScanProbePrice;
            PayCivic(EconomyEntryKind.Services, target, Banner.Freehold, EconomyAccount.Faction, ScanProbePrice);
            return true;
        }
        blocker = "Deep-Scan Sweep needs live relay coverage, a fresh scout report, a deliverable sensor kit or a paid probe.";
        return false;
    }

    internal static bool ValidRequisitions(CampaignState state)
    {
        if (state.NextRequisitionId < 0) return false;
        if (state.Requisitions is not { } runs) return true;
        var ids = new HashSet<int>();
        foreach (var run in runs)
        {
            if (run is null || run.Id <= 0 || run.Id > state.NextRequisitionId || !ids.Add(run.Id) ||
                !Valid(run.Target) || !Valid(run.Supplier) || run.Carrier.Value <= 0 || !Enum.IsDefined(run.Phase) ||
                run.AlloyRemaining is < 0 or > RequisitionAlloy || run.CellsRemaining is < 0 or > RequisitionCells ||
                run.Cost < 0 || run.CreatedTick < 0 || run.CreatedTick > state.Tick ||
                run.LastStepTick < 0 || run.LastStepTick > state.Tick || run.Note is { Length: > 120 } ||
                run.Phase == RequisitionPhase.ToSupplier && run.AlloyRemaining != RequisitionAlloy)
                return false;
        }
        return true;
    }
}
