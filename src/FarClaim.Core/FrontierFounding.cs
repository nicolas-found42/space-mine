namespace FarClaim.Core;

public enum FoundingPhase { Reserved, Commissioning, Claimed, Cancelled }

public sealed class FrontierFounding
{
    public int Id { get; init; }
    public Banner Banner { get; init; }
    public SectorId Yard { get; init; }
    public SectorId Site { get; init; }
    public ShipId Founder { get; init; }
    public Load Kit { get; init; }
    public int HeldCredits { get; set; }
    public int SpentCredits { get; set; }
    public Load SpentMaterials { get; set; }
    public FoundingPhase Phase { get; set; }
    public long ChangedAt { get; set; }
    public long BuildReadyAt { get; set; }
    public bool ReturningKit { get; set; }
    public string? Blocker { get; set; }
}

public readonly record struct FoundingReadiness(FrontierFounding? Project, string? Blocker, long RetryAt);

public sealed partial class Campaign
{
    public FoundingReadiness AssessFounding(Banner banner)
    {
        if (State.Strategic is not { } strategy) return default;
        var active = strategy.FoundingProjects.Find(project => project.Banner == banner);
        return strategy.FoundingDecisions.TryGetValue(banner, out var last)
            ? new(active, active?.Blocker ?? last.Blocker, last.RetryAt)
            : new(active, active?.Blocker, 0);
    }

    private static Load RivalFoundingReserve(Banner banner) => banner switch
    {
        Banner.Meridian => new(Alloy: 10, Cells: 3),
        Banner.Cinder => new(Alloy: 8, Cells: 4),
        _ => new(Alloy: 8, Cells: 3)
    };

    private static int RivalFoundingCreditReserve(Banner banner) => banner == Banner.Meridian ? 120 : 80;

    private void DeferFounding(Banner banner, string reason) =>
        Strategic.FoundingDecisions[banner] = new(null, reason, State.Tick + 12L * TicksPerSecond);

    private void StepFrontierFounding()
    {
        if (State.Strategic is not { } strategy) return;
        foreach (var project in strategy.FoundingProjects)
        {
            var site = At(project.Site);
            if (project.Phase == FoundingPhase.Reserved)
            {
                var founder = Find(project.Founder);
                if (founder is not { Alive: true, Order.Duty: Duty.Found })
                    CancelFounding(project, "Founder lost or diverted");
                else if (site.Port is not null || !Charted(project.Site) || IsDeadspace(project.Site))
                    CancelFounding(project, "Anchor already occupied");
                else if (At(project.Yard).Port?.Owner != project.Banner)
                    CancelFounding(project, "Founding yard lost");
                else if (State.Tick - project.ChangedAt > 90L * TicksPerSecond)
                    CancelFounding(project, "The founder could not reach a legal anchor");
            }
            else if (project is { Phase: FoundingPhase.Cancelled, ReturningKit: true })
            {
                if (Find(project.Founder) is not { Alive: true, Cargo.Total: > 0 })
                    project.ReturningKit = false;
            }
            else if (project.Phase == FoundingPhase.Commissioning)
            {
                if (site.Port?.Owner != project.Banner)
                    CancelFounding(project, "Commissioned relay lost");
                else if (site.Controller == project.Banner)
                {
                    project.Phase = FoundingPhase.Claimed;
                    project.ChangedAt = State.Tick;
                    project.Blocker = null;
                }
                else
                    project.Blocker = site.HostileSeconds > 0 ? "Hostiles are jamming the relay" :
                        Supplied(site.Id) ? "Holding the supplied anchor" : "The relay requires Flux Cells";
            }
        }
    }

    private void CancelFounding(FrontierFounding project, string reason)
    {
        var faction = Of(project.Banner);
        faction.Credits = SafeAdd(faction.Credits, project.HeldCredits);
        project.HeldCredits = 0;
        project.Phase = FoundingPhase.Cancelled;
        project.ChangedAt = State.Tick;
        project.Blocker = reason;
        DeferFounding(project.Banner, reason);
        if (Find(project.Founder) is { Alive: true, Order.Duty: Duty.Found } carrier &&
            carrier.Order.Source == project.Site)
        {
            project.ReturningKit = carrier.Cargo.Total > 0;
            ReturnFounder(carrier, State.Tick / TicksPerSecond);
        }
    }

    private bool FinishFrontierFounding(Ship ship, SectorId at, long clock)
    {
        var project = State.Strategic?.FoundingProjects.Find(item => item.Founder == ship.Id && item.Site == at);
        if (project is null) return false; // Carrier orders in older saves have no project.
        if (project.Phase == FoundingPhase.Cancelled)
        {
            ReturnFounder(ship, clock);
            return true;
        }

        if (project.Phase != FoundingPhase.Reserved) return false;
        var sector = At(at);
        if (sector.Port is not null || !Charted(at) || IsDeadspace(at) || At(project.Yard).Port?.Owner != project.Banner || !ship.Cargo.Covers(project.Kit))
        {
            CancelFounding(project, "Site, yard or construction kit no longer available");
            return true;
        }

        if (sector.HostileSeconds > 0)
        {
            project.BuildReadyAt = 0;
            project.Blocker = "Hostiles contest the anchor";
            Wait(ship, project.Blocker);
            return true;
        }

        if (!Move(ship, at))
        {
            project.Blocker = "Founder is en route";
            return true;
        }

        if (project.BuildReadyAt == 0) project.BuildReadyAt = State.Tick + 3L * TicksPerSecond;
        if (project.BuildReadyAt > State.Tick)
        {
            project.Blocker = "Preparing the relay foundation";
            Wait(ship, project.Blocker);
            return true;
        }

        // The shared installation path spends the previously reserved price and the physical kit.
        var faction = Of(project.Banner);
        var price = project.HeldCredits;
        faction.Credits = SafeAdd(faction.Credits, price);
        project.HeldCredits = 0;
        var result = Build(project.Banner, at, Facility.Relay, ship);
        if (!result.Ok)
        {
            CancelFounding(project, result.Message);
            return true;
        }

        var supplies = project.Kit.Cells - Catalog.Station(Facility.Relay).Cost.Cells;
        ship.Cargo = ship.Cargo.Add(Material.Cells, -supplies);
        var port = sector.Port!;
        port.Stock = port.Stock.Add(Material.Cells, supplies);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, supplies);
        RecordEconomy(EconomyEntryKind.DepotTransfer, at, project.Banner, EconomyAccount.Vessel, EconomyAccount.Depot,
            material: Material.Cells, units: supplies, ship: ship.Id);
        project.SpentMaterials = Catalog.Station(Facility.Relay).Cost;
        project.SpentCredits = price;
        project.ChangedAt = State.Tick;
        project.Phase = FoundingPhase.Commissioning;
        project.Blocker = "Holding the supplied anchor";
        SetStandingOrder(ship, new(Duty.Mine, at, project.Yard, Catalog.Sector(at).Ore));
        ship.Status = "Frontier relay is commissioning";
        return true;
    }

    private bool ContinueReturningKit(Ship carrier, long clock)
    {
        if (State.Strategic?.FoundingProjects.Find(project => project.Founder == carrier.Id &&
            project is { Phase: FoundingPhase.Cancelled, ReturningKit: true }) is not { } returning) return false;
        if (carrier.Cargo.Total == 0)
        {
            returning.ReturningKit = false;
            return false;
        }

        var yard = carrier.Order.Destination;
        if (At(yard).Port?.Owner != carrier.Banner)
        {
            if (RivalYard(carrier.Banner) is not { } replacement)
            {
                Wait(carrier, "Founding kit retained · no owned recovery yard");
                return true;
            }
            yard = replacement.Item1;
            SetStandingOrder(carrier, new(Duty.Mine, yard, yard, Catalog.Sector(yard).Ore));
        }
        DepositMine(carrier, clock);
        return true;
    }

    private void ReturnFounder(Ship ship, long clock)
    {
        var home = ship.Order.Destination;
        if (At(home).Port?.Owner != ship.Banner && RivalYard(ship.Banner) is { } alternative)
            home = alternative.Item1;
        SetStandingOrder(ship, new(Duty.Mine, home, home, Catalog.Sector(home).Ore));
        if (ship.Cargo.Total > 0 && ship.TransitSeconds == 0 && At(home).Port?.Owner == ship.Banner) DepositMine(ship, clock);
    }
}
