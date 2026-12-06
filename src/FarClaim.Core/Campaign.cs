using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    public const int TicksPerSecond = 60;
    public const float StepTime = 1f / TicksPerSecond;
    public const int Radius = 2200;
    public const int BerthRadius = 146;
    public const int JumpRadius = 182;
    public const int MaximumShips = 320;
    private const int MaximumRocks = 38;
    private const int MaximumDebris = 190;
    private readonly List<Signal> signals = new(96);
    private readonly List<Ship> active = new(96);
    private readonly ShipGrid grid = new();
    private readonly ShipGrid boltGrid = new();

    public CampaignState State { get; }
    public Ship Flagship => Find(State.Flagship) ?? throw new InvalidOperationException("Campaign has no flagship.");
    public IReadOnlyList<Signal> Signals => signals;
    public Sector Local => At(Flagship.Sector);
    public Sector At(SectorId id) => State.Sectors[id.Value];
    public Ship? Find(ShipId id)
    {
        foreach (var ship in State.Ships)
            if (ship.Id == id) return ship;
        return null;
    }
    public Faction Of(Banner banner) => State.Factions[(int)banner];
    public int Credits => Of(Banner.Freehold).Credits;

    public static string MaterialName(Material material) => material switch
    {
        Material.Ore => "Ferric ore", Material.Silica => "Silica", Material.Ice => "Process ice",
        Material.Alloy => "Hull alloy", Material.Cells => "Flux cells", Material.Relics => "Relics",
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    private Campaign(CampaignState state) => State = state;

    public static Campaign New(int seed = 41702)
    {
        var game = new Campaign(new()
        {
            Seed = seed,
            Random = unchecked((uint)seed * 747796405u) | 1u
        });
        foreach (var banner in Catalog.Banners)
            game.State.Factions.Add(new() { Banner = banner, Credits = banner == Banner.Freehold ? 265 : 3500 });
        for (var a = 0; a < Catalog.Banners.Length; a++)
        for (var b = a + 1; b < Catalog.Banners.Length; b++)
        {
            var status = (a, b) switch { (0, 1) or (1, 3) => Relation.Trade, (1, 2) or (2, 3) => Relation.War, _ => Relation.Neutral };
            game.State.Diplomacy.Add(new() { A = (Banner)a, B = (Banner)b, Status = status });
        }

        for (var i = 0; i < Catalog.SectorCount; i++)
        {
            var sector = new Sector { Id = new(i), CivilianSpend = i == 0 ? 76000 : 30000 };
            game.State.Sectors.Add(sector);
            for (var n = 0; n < 31; n++)
                game.AddRock(sector, generated: false);
        }

        game.Establish(new(0), Banner.Freehold, Facilities.Exchange | Facilities.Shipyard | Facilities.Relay,
            new(Ore: 20, Silica: 24, Ice: 16, Alloy: 26, Cells: 30), 10000);
        game.Establish(new(8), Banner.Meridian, Facilities.Exchange | Facilities.Shipyard | Facilities.Refinery | Facilities.Relay,
            new(Ore: 52, Silica: 45, Ice: 51, Alloy: 68, Cells: 49, Relics: 6), 5000);
        game.Establish(new(5), Banner.Cinder, Facilities.Exchange | Facilities.Shipyard | Facilities.Refinery | Facilities.Relay,
            new(Ore: 50, Silica: 16, Ice: 35, Alloy: 64, Cells: 50, Relics: 3), 5000);
        game.Establish(new(9), Banner.Vesper, Facilities.Exchange | Facilities.Shipyard | Facilities.Refinery | Facilities.Relay,
            new(Ore: 27, Silica: 30, Ice: 55, Alloy: 59, Cells: 55, Relics: 25), 5000);
        game.Establish(new(4), Banner.Meridian, Facilities.Exchange | Facilities.Depot | Facilities.Relay,
            new(Ore: 18, Silica: 52, Ice: 20, Alloy: 17, Cells: 26, Relics: 11), 4700);
        var flagship = game.NewShip(Banner.Freehold, Hull.Rig, Catalog.Home, "Tin Finch");
        game.State.Flagship = flagship.Id;
        flagship.Position = new(45, 172);
        flagship.Status = "Flagship";
        var starter = game.At(Catalog.Home);
        for (var i = 0; i < 3; i++)
        {
            var rock = starter.Rocks[i];
            rock.Position = new(269 + i * 109, 173 + i * 70);
            rock.Material = i == 2 ? Material.Ice : Material.Ore;
            rock.Units = 20;
            rock.Radius = 30 + i * 3;
            rock.Grade = 2;
            rock.TraceRemaining = 0;
        }
        game.SeedFleet(Banner.Meridian, new(8), new(4), new(6));
        game.SeedFleet(Banner.Cinder, new(5), new(7), new(3));
        game.SeedFleet(Banner.Vesper, new(9), new(11), new(7));
        game.Report("Wake Exchange to Tin Finch. Scan the belt on your bow.", NoticeKind.Info);
        return game;
    }

    private void SeedFleet(Banner banner, SectorId home, SectorId mine, SectorId patrol)
    {
        var miner = NewShip(banner, Hull.Miner, home);
        miner.Order = new(Duty.Mine, mine, home);
        var hauler = NewShip(banner, Hull.Hauler, home);
        hauler.Order = new(Duty.Haul, home, home, Material.Cells);
        var escort = NewShip(banner, Hull.Escort, home);
        escort.Order = new(Duty.Patrol, patrol, home);
        var spare = NewShip(banner, Hull.Rig, home);
        spare.Order = new(Duty.Mine, home, home);
    }

    private void Establish(SectorId id, Banner banner, Facilities facilities, Load stock, int funds)
    {
        var sector = At(id);
        sector.Controller = banner;
        sector.Port = new() { Owner = banner, Facilities = facilities, SupplySeconds = 16, Stock = stock.Add(Material.Cells, -1), MarketStock = new(Ore: 8, Silica: 8, Ice: 8, Alloy: 8, Cells: 8, Relics: 4), Funds = funds };
        sector.ControlSeconds = 18;
    }

    private Ship NewShip(Banner banner, Hull hull, SectorId id, string? name = null)
    {
        var fit = Catalog.DefaultFit(hull);
        var serial = State.NextShip++;
        var ship = new Ship
        {
            Id = new(serial), Banner = banner, Hull = hull, Sector = id, Next = id, Fit = fit,
            Name = name ?? $"{Catalog.Ship(hull).Name.Split(' ')[0]} {serial:00}",
            Crew = banner == Banner.Freehold && serial != 1 ? 0 : Catalog.Ship(hull).Crew,
            HitPoints = Catalog.Ship(hull).HullPoints, Shield = Catalog.Part(fit.Shield).Rating,
            Position = Unit(serial * 2.39996f) * (210 + serial % 5 * 33),
            Order = new(Duty.Standby, id, id)
        };
        State.Ships.Add(ship);
        return ship;
    }

    private void AddRock(Sector sector, bool generated)
    {
        var spec = Catalog.Sector(sector.Id);
        var id = State.NextRock++;
        var grade = 1 + Range(4);
        var kind = Range(100) switch { < 59 => spec.Ore, < 88 => spec.Trace, < 96 => Material.Ore, _ => Material.Ice };
        var rock = new Rock
        {
            Id = new(id), Position = Unit(Range(6284) / 1000f) * (405 + Range(Radius - 520)),
            Radius = 14 + Range(30), Grade = grade, TraceRemaining = kind != spec.Trace && grade >= 3 ? grade - 1 : 0,
            Material = kind, Units = 12 + Range(20) + grade * 3
        };
        if (generated) sector.DriftedTons += rock.Units;
        sector.Rocks.Add(rock);
    }

    private int Range(int exclusiveMaximum)
    {
        var x = State.Random;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        State.Random = x;
        return (int)(x % (uint)exclusiveMaximum);
    }

    public static Vector2 Gate(SectorId from, SectorId to) =>
        Vector2.Normalize(Catalog.Sector(to).Map - Catalog.Sector(from).Map) * (Radius - 135);
    public static Vector2 Unit(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
    public static float Angle(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);
    public static float Wrap(float angle) => MathF.IEEERemainder(angle, MathF.Tau);
    public static bool Valid(SectorId id) => id.Value is >= 0 and < Catalog.SectorCount;
    public static bool Connected(SectorId a, SectorId b) => Array.Exists(Catalog.Lanes, lane =>
        (lane.A == a && lane.B == b) || (lane.B == a && lane.A == b));

    public Relation Between(Banner a, Banner b) => a == b ? Relation.Trade :
        State.Diplomacy.Find(relation => (relation.A == a && relation.B == b) || (relation.A == b && relation.B == a))!.Status;
    private bool Hostile(Banner a, Banner b) => Between(a, b) == Relation.War;

    public bool Accessible(Banner banner, SectorId id) => At(id).Port is { } port && !Hostile(banner, port.Owner);

    private void Report(string text, NoticeKind kind = NoticeKind.Info)
    {
        State.Log.Insert(0, new(text, kind, State.Tick));
        if (State.Log.Count > 10) State.Log.RemoveAt(10);
    }

    private void Emit(NoticeKind kind, Vector2 from, Vector2 to, Banner banner, Material material = Material.Ore)
    {
        if (signals.Count < 180)
            signals.Add(new(kind, from, to, banner, material));
    }

    public void Step(FlightInput input = default)
    {
        State.Tick++;
        var ship = Flagship;
        Fly(ship, input);
        var sector = At(ship.Sector);
        UpdateTactical(sector, ship);
        UpdateDebris(sector, ship);
        if (State.Tick % TicksPerSecond == 0)
        {
            UpdateEconomy();
            AdvanceCharters();
        }
    }

    public void ClearSignals() => signals.Clear();

    public ActionResult Execute(Command command)
    {
        var result = command switch
        {
            Dock => ToggleDock(),
            Jump jump => TryJump(jump.Destination),
            Exchange trade => ManualTrade(trade.Material, trade.Amount),
            Store store => Transfer(store.Material, store.Amount),
            TradeHold => SellCargo(),
            ClaimContract => SettleCharter(),
            Equip equip => FitModule(equip.Ship, equip.Module),
            Commission commission => BuyShip(Banner.Freehold, commission.Hull, commission.At),
            Assign assign => OrderShip(assign.Ship, assign.Order),
            Recruit recruit => Hire(recruit.Ship, recruit.Count),
            Construct construct => BuildPlayer(construct.At, construct.Facility),
            Upgrade upgrade => UpgradePort(upgrade.At),
            SwitchFlagship change => ChangeFlagship(change.Ship),
            Repair repair => RepairShip(repair.Ship),
            SetRelation policy => ChangeRelation(policy.Banner, policy.Relation),
            ServicePlant recipe => RunPlant(recipe.Material),
            DeliverFuel supply => SupplyCrewShip(supply.Ship),
            _ => ActionResult.Reject("Unknown instruction.")
        };
        Report(result.Message, result.Ok ? NoticeKind.Info : NoticeKind.Alert);
        if (result.Ok) AdvanceCharters();
        return result;
    }
}
