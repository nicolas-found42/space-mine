using System.Numerics;

namespace FarClaim.Core;

public sealed record StartLift(SectorId Sector, bool Deep) : Command;
public sealed record OpenLift(SectorId Sector) : Command;
public sealed record MarkSeam(SectorId Sector, RockId Rock) : Command;

public sealed record MoonLift(long Started, bool Deep)
{
    public int Tons => Deep ? 60 : 24;
    public int Seconds => Deep ? 60 : 24;
    public int Pieces => Deep ? 3 : 2;
    public long Ready => Started + Seconds * Campaign.TicksPerSecond;
    public long Deadline => Ready + 30 * Campaign.TicksPerSecond;
    public static Load Cost(bool deep) => new(Cells: deep ? 4 : 2, Silica: deep ? 2 : 1);
}

public sealed partial class Campaign
{
    public bool HasDrill(SectorId at) => State.Strategic?.MoonDrillSectors.Contains(at.Value) == true;

    private bool ControlsDrill(SectorId at) => Valid(at) && HasDrill(at) &&
        At(at).Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay);

    private ActionResult ScheduleLift(StartLift cmd)
    {
        if (!ControlsDrill(cmd.Sector)) return ActionResult.Reject("Install a moon drill at a Freehold relay first.");
        var sector = At(cmd.Sector);
        if (sector.Lift != null) return ActionResult.Reject("The drill is committed to a lift.");
        var port = sector.Port!;
        var cost = MoonLift.Cost(cmd.Deep);
        if (!port.Stock.Covers(cost))
            return ActionResult.Reject($"Stock {cost.Cells} cells and {cost.Silica} silica in the depot.");
        port.Stock -= cost;
        RecordDepotUse(port, cost);
        sector.Lift = new(State.Tick, cmd.Deep);
        return ActionResult.Accept($"Lift started · {sector.Lift.Tons} t ready in {sector.Lift.Seconds} s. Passive feed paused.");
    }

    public static int MissingSlots(Sector sector, MoonLift lift) =>
        Math.Max(0, sector.Rocks.Count + lift.Pieces - MaximumRocks);

    private ActionResult FractureLift(SectorId at)
    {
        if (!ControlsDrill(at) || At(at).Lift is not { } lift)
            return ActionResult.Reject("No Freehold lift here.");
        if (State.Tick < lift.Ready) return ActionResult.Reject("Wait for the chunk to surface.");
        if (State.Tick >= lift.Deadline) return ActionResult.Reject("Recovery trap engaged. Make room in the depot.");
        var sector = At(at);
        if (MissingSlots(sector, lift) > 0)
            return ActionResult.Reject($"Clear {MissingSlots(sector, lift)} rocks for the cluster.");
        // Keep the entire arc away from existing rocks and ships. Never move the pilot to make space.
        var angle = (State.Seed % 360 + at.Value * 31 + lift.Started / TicksPerSecond % 360) * MathF.PI / 180;
        for (var attempt = 0; attempt < 48; attempt++)
        {
            var radial = Unit(angle + attempt * 2.4f);
            var center = radial * (600 + 200 * (attempt % 6));
            if (sector.Rocks.Any(r => Vector2.Distance(r.Position, center) < r.Bounds + 144) ||
                State.Ships.Any(s => s.Sector == at && Vector2.Distance(s.Position, center) < 180)) continue;
            var tangent = new Vector2(-radial.Y, radial.X);
            for (var i = 0; i < lift.Pieces; i++)
            {
                var rock = new Rock
                {
                    Id = new(State.NextRock++), Position = center + tangent * ((i * 2 - lift.Pieces + 1) * 43),
                    Radius = lift.Deep ? 30 : 23, Grade = lift.Deep ? 4 : 3, Scanned = true, Lunar = true,
                    Material = Catalog.Sector(at).Ore, Units = lift.Tons / lift.Pieces, TraceRemaining = lift.Deep ? 3 : 2
                };
                sector.Rocks.Add(rock);
            }
            sector.Lift = null;
            return ActionResult.Accept($"{lift.Pieces} lunar seams · {lift.Tons} t in the belt. Mark a seam for the crew.");
        }
        return ActionResult.Reject("Lift arc obstructed. Move clear and retry.");
    }

    private void StepLifts()
    {
        if (State.Strategic is not { MoonDrillSectors.Count: > 0 }) return;
        foreach (var sector in State.Sectors)
        {
            if (sector.Lift is not { } lift || !ControlsDrill(sector.Id)) continue;
            var name = Catalog.Sector(sector.Id).Name;
            if (State.Tick >= lift.Ready && State.Tick - lift.Ready < TicksPerSecond)
                Report($"{name} · open the moon lift within 30 s in Mining (V).", NoticeKind.Scan);
            var recovered = lift.Tons / 3;
            if (State.Tick < lift.Deadline || AvailableCapacity(sector.Id, false) < recovered) continue;
            var port = sector.Port!;
            var material = Catalog.Sector(sector.Id).Ore;
            port.Stock = port.Stock.Add(material, recovered);
            RecordStockFlow(port, material, StockPool.Depot, recovered);
            sector.Lift = null;
            State.Progress.Residue += lift.Tons - recovered;
            Report($"{name} · trap saved {recovered} t. Remaining {lift.Tons - recovered} t dispersed.", NoticeKind.Info);
        }
    }

    private ActionResult MoveProbe(MarkSeam cmd)
    {
        if (!Valid(cmd.Sector) || At(cmd.Sector).Rocks.Find(r => r.Id == cmd.Rock && r.Scanned) is not { } target)
            return ActionResult.Reject("Select a surveyed seam still in the belt.");
        var place = !target.Priority;
        foreach (var rock in At(cmd.Sector).Rocks) rock.Priority = false;
        target.Priority = place;
        return ActionResult.Accept(place ? $"Seam {cmd.Rock.Value} marked for matching Freehold miners." : "Probe recalled.");
    }
}
