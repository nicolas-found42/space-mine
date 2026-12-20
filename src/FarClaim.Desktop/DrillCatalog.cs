using System.Text.Json;
using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal enum DrillCategory { Flight, Mining, Combat, Helm, Station }

internal enum MedalTier { None, Bronze, Silver, Gold }

internal sealed record DrillDefinition(
    int Id,
    string Name,
    DrillCategory Category,
    string Objective,
    float TimeLimit,
    float GoldTime,
    float SilverTime,
    float BronzeTime);

internal sealed record DrillProgress(float BestTime, MedalTier Medal);

internal sealed class DrillProgressFile
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string filePath;

    public DrillProgressFile() : this(Path.Combine(GameSettings.Folder, "drill-progress.json"))
    {
    }

    public DrillProgressFile(string filePath) => this.filePath = filePath;

    public Dictionary<int, DrillProgress> Drills { get; set; } = new();

    public static DrillProgressFile Load() => Load(Path.Combine(GameSettings.Folder, "drill-progress.json"));

    public static DrillProgressFile Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<DrillProgressFile>(File.ReadAllText(path), JsonOptions) is { } loaded)
                return new DrillProgressFile(path) { Drills = loaded.Drills ?? new() };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
        }
        return new DrillProgressFile(path);
    }

    public void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(filePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
    }

    public DrillProgress? Get(int drillId) => Drills.GetValueOrDefault(drillId);

    public void Record(int drillId, float time, MedalTier medal)
    {
        if (Get(drillId) is { } best)
        {
            time = Math.Min(time, best.BestTime);
            if (best.Medal > medal) medal = best.Medal;
        }
        Drills[drillId] = new(time, medal);
    }
}

internal sealed partial class FarClaimGame
{
    private static readonly DrillCategory[] DrillCategories = Enum.GetValues<DrillCategory>();
    private static readonly DrillDefinition[] DrillCatalog =
    [
        // Flight & momentum
        new(1, "Brake zone", DrillCategory.Flight, "Stop inside the marked zone from speed", 60f, 8f, 14f, 22f),
        new(2, "Slalom", DrillCategory.Flight, "Pass 5 gates in sequence", 90f, 25f, 40f, 60f),
        new(3, "Drift corridor", DrillCategory.Flight, "Hold drift through the marked lane", 60f, 12f, 20f, 30f),
        new(4, "Docking", DrillCategory.Flight, "Berth inside the ring under 105 u/s", 90f, 20f, 35f, 55f),
        // Mining
        new(5, "Bulk cut", DrillCategory.Mining, "Extract 20 t as fast as possible", 120f, 30f, 50f, 80f),
        new(6, "Survey sweep", DrillCategory.Mining, "Survey 3 boulders, then cut", 90f, 20f, 35f, 55f),
        new(7, "Precision trace", DrillCategory.Mining, "Assay a grade-3 vein", 60f, 15f, 25f, 40f),
        new(8, "Core split", DrillCategory.Mining, "Steady a core pulse (X+Space)", 90f, 25f, 40f, 60f),
        // Combat
        new(9, "Destroy the rig", DrillCategory.Combat, "Destroy the hostile rig", 120f, 30f, 50f, 80f),
        new(10, "Shield discipline", DrillCategory.Combat, "Win using shield bursts", 120f, 35f, 55f, 85f),
        new(11, "Heat discipline", DrillCategory.Combat, "Win without venting lockout", 120f, 35f, 55f, 85f),
        new(12, "Boarding", DrillCategory.Combat, "Disable, then board with 2 crew", 180f, 60f, 90f, 130f),
        // Helm & navigation
        new(13, "Gate approach", DrillCategory.Helm, "Track gate + approach maneuver", 90f, 20f, 35f, 55f),
        new(14, "Cargo recovery", DrillCategory.Helm, "Track cargo + match velocity", 90f, 25f, 40f, 60f),
        new(15, "Orbit hold", DrillCategory.Helm, "Hold station around a moving rock 10 s", 60f, 15f, 25f, 40f),
        new(16, "Atlas plot", DrillCategory.Helm, "Plot and jump a 3-hop course", 120f, 30f, 50f, 80f),
        // Station & fleet
        new(17, "Sell loop", DrillCategory.Station, "Dock, sell hold, undock", 120f, 30f, 50f, 80f),
        new(18, "Refit", DrillCategory.Station, "Buy and install a fitting", 120f, 30f, 50f, 80f),
        new(19, "First crew order", DrillCategory.Station, "Commission miner, transmit mining order", 180f, 45f, 70f, 110f),
        new(20, "Relay supply", DrillCategory.Station, "Deliver flux cells to a relay depot", 180f, 50f, 80f, 120f)
    ];

    private static readonly string[] DrillCategoryNames =
        ["FLIGHT & MOMENTUM", "MINING", "COMBAT", "HELM & NAVIGATION", "STATION & FLEET"];

    private static MedalTier MedalForTime(DrillDefinition drill, float time)
    {
        if (time <= drill.GoldTime) return MedalTier.Gold;
        if (time <= drill.SilverTime) return MedalTier.Silver;
        if (time <= drill.BronzeTime) return MedalTier.Bronze;
        return MedalTier.None;
    }

    private static string MedalLabel(MedalTier medal) => medal switch
    {
        MedalTier.Gold => "GOLD",
        MedalTier.Silver => "SILVER",
        MedalTier.Bronze => "BRONZE",
        _ => "—"
    };

    private Ship? SetupDrill(DrillDefinition drill, Campaign campaign)
    {
        var ship = campaign.Flagship;
        ship.Position = new(0, 460);
        ship.Velocity = default;
        ship.Heading = 0;
        ship.Docked = false;
        if (drill.Id != 19) campaign.Local.Rocks.Clear();

        Rock AddRock(int id, int x, int y, int radius, int units = 0, int grade = 1, bool scanned = true, int trace = 0)
        {
            var rock = new Rock
            {
                Id = new(id), Position = ship.Position + new Numerics(x, y), Radius = radius,
                Units = units, Grade = grade, Material = Material.Ore, Scanned = scanned, TraceRemaining = trace
            };
            campaign.Local.Rocks.Add(rock);
            return rock;
        }

        switch (drill.Id)
        {
            case 1:
                ship.Velocity = new(220, 0);
                break;
            case 2:
                for (var i = 0; i < 5; i++)
                    AddRock(100 + i, 200 + i * 180, i % 2 == 0 ? 80 : -80, 12);
                break;
            case 3:
                for (var i = 0; i < 6; i++)
                {
                    AddRock(200 + i, 150 + i * 100, 60, 10);
                    AddRock(300 + i, 150 + i * 100, -60, 10);
                }
                ship.Velocity = new(80, 0);
                break;
            case 4:
                ship.Position = new(-200, 460);
                ship.Velocity = new(60, 0);
                break;
            case 5:
                AddRock(1, 115, 0, 24, 80, 2);
                break;
            case 6:
                for (var i = 0; i < 3; i++)
                    AddRock(10 + i, 120 + i * 80, (i - 1) * 60, 20, 40, 2, scanned: false);
                break;
            case 7:
                AddRock(1, 115, 0, 24, 60, 3, trace: 12);
                break;
            case 8:
                AddRock(1, 115, 0, 28, 100, 3);
                break;
            case >= 9 and <= 12:
                campaign.Execute(new SetRelation(Banner.Cinder, Relation.War));
                var target = new Ship
                {
                    Id = new(campaign.State.NextShip++), Banner = Banner.Cinder, Name = "Cinder Rig",
                    Hull = Hull.Rig, Fit = Catalog.DefaultFit(Hull.Rig), Sector = ship.Sector, Next = ship.Sector,
                    Order = Order.StandbyAt(ship.Sector), Position = ship.Position + new Numerics(190, 0)
                };
                target.HitPoints = target.MaximumHull;
                target.Crew = target.RequiredCrew;
                campaign.State.Ships.Add(target);
                target.Shield = 0;
                target.ShieldDelay = 3600;
                if (drill.Id == 12) ship.Crew = 3;
                return target;
            case 13:
                var destination = FirstLane(ship.Sector);
                var gate = campaign.GatePosition(ship.Sector, destination);
                var inward = gate.LengthSquared() > 1 ? Numerics.Normalize(gate) : new Numerics(-1, 0);
                ship.Position = gate - inward * (Campaign.JumpRadius + 220);
                ship.Heading = MathF.Atan2(gate.Y - ship.Position.Y, gate.X - ship.Position.X);
                break;
            case 14:
                ship.Position = new(-100, 460);
                campaign.Local.Flotsam.Clear();
                campaign.Local.Flotsam.Add(new Flotsam
                {
                    Position = ship.Position + new Numerics(220, 80), Velocity = new Numerics(35, -18),
                    Units = 4, Material = Material.Ore, TicksLeft = 3600
                });
                break;
            case 15:
                var moving = AddRock(1, 200, 0, 30);
                moving.Body = RockBody.Whole(moving);
                moving.Body.Velocity = new Numerics(18, 0);
                break;
            case 17 or 18 or 19:
                ship.Docked = true;
                if (drill.Id == 17) ship.Cargo = new Load(Ore: 10);
                if (drill.Id == 19)
                {
                    campaign.State.Progress.Sold = Campaign.FirstSaleTons;
                    campaign.Of(Banner.Freehold).Credits += Catalog.Ship(Hull.Miner).Price;
                }
                break;
            case 20:
                ship.Cargo = new Load(Cells: 5);
                break;
        }
        return null;
    }

    private bool DrillObjectiveMet(PracticeSession run)
    {
        var ship = campaign.Flagship;
        var progress = campaign.State.Progress;
        return run.Drill.Id switch
        {
            1 => ship.Velocity.Length() < 30 && !ship.Docked &&
                Numerics.Distance(run.Start, ship.Position) is > 50 and < 130,
            2 => AdvanceSlalom(run, ship),
            3 => run.DriftingNow && ship.Velocity.Length() > 40 && MathF.Abs(ship.Position.Y - run.Start.Y) < 50 &&
                ship.Position.X - run.Start.X > 400,
            4 => ship.Docked,
            5 => progress.HandMined >= 20,
            6 => progress.HandMined > 0 && campaign.Local.Rocks.Count(r => r.Id.Value is >= 10 and < 20 && r.Scanned) >= 3,
            7 => progress.Assayed > 0,
            8 => progress.CoresSplit > 0,
            9 => run.Target is { Alive: false },
            10 => run.Target is { Alive: false } && run.ShieldBurstUsed,
            11 => run.Target is { Alive: false } && !run.Vented,
            12 => campaign.State.Boarding is not null,
            13 => reference == Reference.Gate && maneuver == Maneuver.Approach &&
                LockedGate(ship) is { } gate && Numerics.Distance(ship.Position, gate) <= Campaign.JumpRadius,
            14 => reference == Reference.Cargo && maneuver == Maneuver.Match &&
                pickup is { } cargo && Numerics.Distance(ship.Velocity, cargo.Velocity) <= 12,
            15 => reference == Reference.Seam && helmRock is { } rock &&
                maneuver is Maneuver.Hold or Maneuver.Clockwise or Maneuver.Counterclockwise &&
                campaign.State.Tick - run.StartTick >= 10 * Campaign.TicksPerSecond &&
                Numerics.Distance(ship.Position, rock.Position) <= HoldRange + rock.Bounds + 160,
            16 => run.Jumps >= 3 && run.MaxCourseHops >= 3,
            17 => progress.Sold > 0 && !ship.Docked && ship.Cargo.Total == 0,
            18 => progress.Refit > 0,
            19 => campaign.State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold &&
                s.Hull == Hull.Miner && s.Order.Duty == Duty.Mine),
            20 => ship.Cargo.Cells < run.StartCells &&
                campaign.Local.Port is { Owner: Banner.Freehold } port &&
                port.Stock.Cells >= run.StartStockCells + run.StartCells,
            _ => false
        };
    }

    private bool AdvanceSlalom(PracticeSession run, Ship ship)
    {
        var gate = campaign.Local.Rocks.FirstOrDefault(r => r.Id.Value == 100 + run.GatesPassed);
        if (gate is null || Numerics.Distance(gate.Position, ship.Position) >= 50) return false;
        run.GatesPassed++;
        return run.GatesPassed == 5;
    }
}
