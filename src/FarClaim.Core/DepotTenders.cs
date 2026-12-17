using System.Text.Json.Serialization;

namespace FarClaim.Core;

public readonly record struct TenderGroupId(int Value);
public sealed record EstablishTenderGroup(string Name, SectorId Home, SectorId[] Destinations, int ReserveCells, int ReserveGoods) : Command;
public sealed record OrderTenderDelivery(TenderGroupId Group, SectorId Destination, Material Material, int Units) : Command;
public sealed record RecallTenderGroup(TenderGroupId Group) : Command;

public enum DepotTenderPhase { Outbound, Returning }
public enum DepotTenderEvent { Dispatched, Delivered, Recalled, Returned }
public sealed record DepotTenderReceipt(int Order, SectorId Destination, Material Material, int Units, DepotTenderEvent Event, long Tick);
public sealed record DepotTenderVoyage(int Order, SectorId Destination, SectorId Current, SectorId Next, long Arrives,
    Material Material, int Units, int Fuel, DepotTenderPhase Phase);

public sealed class DepotTenderGroup
{
    public TenderGroupId Id { get; set; }
    public string Name { get; set; } = "";
    public SectorId Home { get; set; }
    public SectorId[] Destinations { get; set; } = [];
    public int ReserveCells { get; set; }
    public int ReserveGoods { get; set; }
    public int LastOrder { get; set; }
    public DepotTenderVoyage? Voyage { get; set; }
    public List<DepotTenderReceipt> History { get; set; } = [];
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<DepotTenderGroup>? TenderGroups { get; set; }
}

public sealed partial class Campaign
{
    public const int TenderHold = 12;
    public const int TenderServiceRadius = 3;
    private const int TenderHopTicks = 6 * TicksPerSecond;

    private bool IsTenderDepot(SectorId sector) => Valid(sector) && At(sector).Port is
        { Owner: Banner.Freehold, Integrity: > 0 } port && port.Has(Facility.Depot);

    public int? TenderRouteHops(SectorId home, SectorId destination)
    {
        if (home == destination || !IsTenderDepot(home) || !IsTenderDepot(destination)) return null;
        if (!FindLane(home, destination, Banner.Freehold, false, out _, out var away) ||
            !FindLane(destination, home, Banner.Freehold, false, out _, out var back) ||
            away > TenderServiceRadius || back > TenderServiceRadius) return null;
        return away + back;
    }

    private ActionResult CreateDepotTender(EstablishTenderGroup cmd)
    {
        var name = (cmd.Name ?? "").Trim();
        if (name.Length is < 1 or > 32) return ActionResult.Reject("Choose a tender group name of 1–32 characters.");
        if (State.TenderGroups is { Count: >= 8 }) return ActionResult.Reject("The depot register supports eight tender groups.");
        if (cmd.ReserveCells is < 0 or > 48 || cmd.ReserveGoods is < 0 or > 48)
            return ActionResult.Reject("Depot reserves must be between zero and 48 tonnes.");
        if (cmd.Destinations is not { Length: > 0 and <= 6 } || cmd.Destinations.Distinct().Count() != cmd.Destinations.Length ||
            cmd.Destinations.Any(destination => TenderRouteHops(cmd.Home, destination) is null))
            return ActionResult.Reject("Choose up to six distinct Freehold depots within three legal hops of home.");
        if (State.TenderGroups?.Any(group => string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase)) == true)
            return ActionResult.Reject("That tender group name is already registered.");

        var registry = State.TenderGroups ??= [];
        registry.Add(new()
        {
            Id = new(registry.Count + 1), Name = name, Home = cmd.Home, Destinations = [.. cmd.Destinations],
            ReserveCells = cmd.ReserveCells, ReserveGoods = cmd.ReserveGoods
        });
        return ActionResult.Accept($"Established {name} at {Catalog.Sector(cmd.Home).Name}.");
    }

    public string? TenderDeliveryBlocker(DepotTenderGroup group, SectorId destination, Material material, int units, out int fuel)
    {
        fuel = 0;
        if (group.Voyage is not null) return "Tender group already has an active order.";
        if (units is < 1 or > TenderHold || !Enum.IsDefined(material)) return "Choose a valid cargo manifest.";
        if (!group.Destinations.Contains(destination) || TenderRouteHops(group.Home, destination) is not { } route)
            return "Destination is outside the group's currently permitted depot routes.";
        fuel = route;
        if (FindLane(group.Home, destination, Banner.Freehold, false, out var first, out _) &&
            Credits < MeridianTransitDuty(group.Home, first))
            return "Company treasury cannot cover the first lane's cargo transit duty.";
        var source = At(group.Home).Port!;
        var stock = source.Stock;
        var cellsRequired = fuel + (material == Material.Cells ? units : 0);
        var remaining = stock.Cells - cellsRequired;
        if (DepotSpendable(source, Material.Cells, PortSupplyPriority.Market) < cellsRequired ||
            material != Material.Cells && DepotSpendable(source, material, PortSupplyPriority.Market) < units)
            return "Home depot supply priority protects required stock.";
        if (remaining < Math.Max(group.ReserveCells, material == Material.Cells ? group.ReserveGoods : 0))
            return "Home depot cannot fuel the round trip and protect its cell reserve.";
        if (material != Material.Cells && stock[material] - group.ReserveGoods < units)
            return "Home depot cannot supply the manifest and protect its cargo reserve.";
        if (AvailableCapacity(destination, false) < units)
            return "Receiving depot lacks room for the manifest.";
        return null;
    }

    private ActionResult DispatchDepotTender(OrderTenderDelivery cmd)
    {
        var group = State.TenderGroups?.Find(group => group.Id == cmd.Group);
        if (group is null) return ActionResult.Reject("Select a tender group.");
        if (group.LastOrder == int.MaxValue) return ActionResult.Reject("The tender group's order register is full.");
        if (TenderDeliveryBlocker(group, cmd.Destination, cmd.Material, cmd.Units, out var fuel) is { } blocker)
            return ActionResult.Reject(blocker);

        var home = At(group.Home).Port!;
        home.Stock = home.Stock.Add(Material.Cells, -fuel).Add(cmd.Material, -cmd.Units);
        RecordStockFlow(home, Material.Cells, StockPool.Depot, -fuel);
        RecordStockFlow(home, cmd.Material, StockPool.Depot, -cmd.Units);
        var voyage = new DepotTenderVoyage(++group.LastOrder, cmd.Destination, group.Home, group.Home, 0,
            cmd.Material, cmd.Units, fuel, DepotTenderPhase.Outbound);
        group.Voyage = voyage;
        LogTender(group, voyage, DepotTenderEvent.Dispatched, cmd.Units);
        StartTenderHop(group, voyage, cmd.Destination);
        return ActionResult.Accept($"{group.Name} departed with {cmd.Units} t and {fuel} fuel cells for its round trip.");
    }

    private string? TenderHopBlocker(DepotTenderGroup group, DepotTenderVoyage trip, SectorId destination,
        out SectorId hop, out int duty)
    {
        duty = 0;
        if (!FindLane(trip.Current, destination, Banner.Freehold, false, out hop, out var remaining) || remaining <= 0)
            return "Waiting for an open route";
        if (trip.Phase == DepotTenderPhase.Outbound)
        {
            if (!IsTenderDepot(group.Home) ||
                !FindLane(destination, group.Home, Banner.Freehold, false, out _, out var returnHops))
                return "Waiting for a safe route home";
            remaining += returnHops;
        }
        if (remaining > trip.Fuel) return "Waiting for a shorter route";
        duty = trip.Units > 0 ? MeridianTransitDuty(trip.Current, hop) : 0;
        return Credits < duty ? "Waiting for cargo transit duty" : null;
    }

    private void StartTenderHop(DepotTenderGroup group, DepotTenderVoyage trip, SectorId destination)
    {
        if (TenderHopBlocker(group, trip, destination, out var hop, out var duty) is not null) return;
        CollectMeridianTransitDuty(duty, trip.Current);
        group.Voyage = trip with { Next = hop, Arrives = State.Tick + TenderHopTicks, Fuel = trip.Fuel - 1 };
    }

    public string DepotTenderStatus(DepotTenderGroup group, DepotTenderVoyage trip)
    {
        if (trip.Next != trip.Current)
            return $"{Catalog.Sector(trip.Current).Mark} → {Catalog.Sector(trip.Next).Mark}";
        var destination = trip.Phase == DepotTenderPhase.Outbound ? trip.Destination : group.Home;
        if (!IsTenderDepot(destination)) return "Waiting for depot access";
        if (trip.Current == destination)
            return AvailableCapacity(destination, false) < trip.Units + (trip.Phase == DepotTenderPhase.Returning ? trip.Fuel : 0)
                ? "Waiting for space at depot" : "At depot";
        return TenderHopBlocker(group, trip, destination, out _, out _) ?? $"At {Catalog.Sector(trip.Current).Mark}";
    }

    private ActionResult RecallDepotTender(RecallTenderGroup cmd)
    {
        var group = State.TenderGroups?.Find(group => group.Id == cmd.Group);
        if (group?.Voyage is not { Phase: DepotTenderPhase.Outbound } trip)
            return ActionResult.Reject("Select a tender currently outbound.");
        group.Voyage = trip with { Phase = DepotTenderPhase.Returning };
        LogTender(group, trip, DepotTenderEvent.Recalled, trip.Units);
        return ActionResult.Accept($"{group.Name} will complete its current hop and return its manifest to home.");
    }

    private void LogTender(DepotTenderGroup group, DepotTenderVoyage trip, DepotTenderEvent outcome, int units)
    {
        if (group.History.Count >= 32) group.History.RemoveAt(0);
        group.History.Add(new(trip.Order, trip.Destination, trip.Material, units, outcome, State.Tick));
    }

    private void StepDepotTenders()
    {
        if (State.TenderGroups is not { } groups) return;
        foreach (var group in groups)
        {
            if (group.Voyage is not { } trip || trip.Arrives > State.Tick) continue;
            if (trip.Next != trip.Current)
                group.Voyage = trip = trip with { Current = trip.Next, Arrives = 0 };

            if (trip.Phase == DepotTenderPhase.Outbound && !IsTenderDepot(trip.Destination))
            {
                LogTender(group, trip, DepotTenderEvent.Recalled, trip.Units);
                group.Voyage = trip = trip with { Phase = DepotTenderPhase.Returning };
            }

            var destination = trip.Phase == DepotTenderPhase.Outbound ? trip.Destination : group.Home;
            if (trip.Current != destination)
            {
                StartTenderHop(group, trip, destination);
                continue;
            }

            if (!IsTenderDepot(destination)) continue;
            var returning = trip.Phase == DepotTenderPhase.Returning;
            if (AvailableCapacity(destination, false) < trip.Units + (returning ? trip.Fuel : 0)) continue;
            var depot = At(destination).Port!;
            depot.Stock = depot.Stock.Add(trip.Material, trip.Units);
            if (trip.Units > 0) RecordStockFlow(depot, trip.Material, StockPool.Depot, trip.Units);

            if (returning)
            {
                depot.Stock = depot.Stock.Add(Material.Cells, trip.Fuel);
                if (trip.Fuel > 0) RecordStockFlow(depot, Material.Cells, StockPool.Depot, trip.Fuel);
                group.Voyage = null;
                LogTender(group, trip, DepotTenderEvent.Returned, trip.Units);
            }
            else
            {
                group.Voyage = trip with { Phase = DepotTenderPhase.Returning, Units = 0 };
                State.Progress.Delivered += trip.Units;
                Of(Banner.Freehold).Shipped += trip.Units;
                RecordEconomy(EconomyEntryKind.DepotTransfer, destination, Banner.Freehold, EconomyAccount.Vessel,
                    EconomyAccount.Depot, material: trip.Material, units: trip.Units);
                AwardOperationalData(Math.Clamp(trip.Units / 8, 1, 8));
                LogTender(group, trip, DepotTenderEvent.Delivered, trip.Units);
                Report($"{group.Name} delivered {trip.Units} t to {Catalog.Sector(destination).Name}.", NoticeKind.Trade);
            }
        }
    }

    private static void ValidateDepotTenders(CampaignState state)
    {
        if (state.TenderGroups is not { } groups) return;
        if (groups.Count > 8) throw new InvalidDataException("Invalid tender register size.");
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            if (group is null || group.Id.Value != i + 1 || group.Name is not { Length: > 0 and <= 32 } ||
                !Valid(group.Home) || group.ReserveCells is < 0 or > 48 || group.ReserveGoods is < 0 or > 48 ||
                group.Destinations is not { Length: > 0 and <= 6 } ||
                group.Destinations.Any(destination => !Valid(destination) || destination == group.Home) ||
                group.Destinations.Distinct().Count() != group.Destinations.Length || group.LastOrder < 0 ||
                group.History is not { Count: <= 32 } ||
                group.History.Any(entry => entry is null || entry.Order <= 0 || entry.Order > group.LastOrder ||
                    !group.Destinations.Contains(entry.Destination) || entry.Units is < 0 or > TenderHold ||
                    !Enum.IsDefined(entry.Material) || !Enum.IsDefined(entry.Event) || entry.Tick < 0 || entry.Tick > state.Tick))
                throw new InvalidDataException("Invalid depot tender group.");
            if (group.Voyage is { } trip && (trip.Order <= 0 || trip.Order != group.LastOrder ||
                !group.Destinations.Contains(trip.Destination) || !Valid(trip.Current) || !Valid(trip.Next) ||
                !Enum.IsDefined(trip.Phase) || !Enum.IsDefined(trip.Material) || trip.Units is < 0 or > TenderHold ||
                trip.Phase == DepotTenderPhase.Outbound && (trip.Units == 0 ||
                    group.History.Any(entry => entry.Order == trip.Order && entry.Event == DepotTenderEvent.Delivered)) ||
                trip.Fuel is < 0 or > TenderServiceRadius * 2 ||
                trip.Current != trip.Next && (LaneNetwork.Build(state.Config?.Lanes, state.Config?.LaneRevision ?? 0)?.Connected(trip.Current, trip.Next) != true || trip.Arrives <= 0 || trip.Arrives - state.Tick < -TicksPerSecond ||
                    trip.Arrives - state.Tick > TenderHopTicks)))
                throw new InvalidDataException("Invalid depot tender voyage.");
        }
    }
}
