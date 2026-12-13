using System.Numerics;

namespace FarClaim.Core;

public enum TapMode { Idle, Careful, Rush }
public enum TapAction { Survey, Preserve, Clear, Careful, Rush, Stop, Collect }
public sealed record WorkDeposit(SectorId Sector, RockId Anchor, TapAction Action) : Command;

public sealed class Deposit
{
    public const int BinSize = 12;
    public RockId Anchor { get; init; }
    public Vector2 Position { get; init; }
    public Material Feed { get; init; }
    public int Remaining { get; set; }
    public int Stored { get; set; }
    public bool Nest { get; set; }
    public TapMode Mode { get; set; }
    public long NextCycle { get; set; }

    public int Seconds => Mode == TapMode.Rush ? 4 : 8;
    public int Power => Mode == TapMode.Rush ? 2 : 1;
    public int Batch => Math.Min(Math.Min(BinSize - Stored, Remaining), Mode == TapMode.Rush ? 6 : 4);
}

public sealed partial class Campaign
{
    private static bool CanDrill(Sector sector) => sector.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay);

    private ActionResult WorkTap(WorkDeposit cmd)
    {
        if (!Valid(cmd.Sector) || !CanDrill(At(cmd.Sector))) return ActionResult.Reject("Requires a Freehold relay.");
        var sector = At(cmd.Sector);
        var port = sector.Port!;
        if (cmd.Action == TapAction.Survey)
        {
            if (sector.Deposit != null) return ActionResult.Reject("Finish the current deposit first.");
            var rock = sector.Rocks.Find(r => r.Priority && r.Id == cmd.Anchor && r.Scanned);
            if (rock == null || rock.Bored) return ActionResult.Reject("Mark an unsampled seam first.");
            var cost = new Load(Alloy: 1, Cells: 1);
            if (!port.Stock.Covers(cost)) return ActionResult.Reject("Supply the depot with 1 alloy and 1 cell.");
            port.Stock -= cost;
            RecordDepotUse(port, cost);
            rock.Bored = true;
            var spec = Catalog.Sector(cmd.Sector);
            var signal = unchecked((uint)(rock.Id.Value * 31 + State.Seed));
            // The bore reaches a buried stratum. Surface mining can continue independently.
            var site = new Deposit
            {
                Anchor = rock.Id, Position = rock.Position, Remaining = 12 + 6 * rock.Grade,
                Feed = signal % 3 == 0 ? spec.Trace : rock.Material,
                Nest = signal % 5 == 0
            };
            sector.Deposit = site;
            return ActionResult.Accept(site.Nest ? "Lantern colony exposed. Preserve the nest or work the entire seam." :
                $"Bore returned {site.Remaining} t of {MaterialName(site.Feed)}. Select an extraction rate.");
        }
        if (sector.Deposit is not { } tap || tap.Anchor != cmd.Anchor)
            return ActionResult.Reject("This survey has expired.");
        if (cmd.Action == TapAction.Collect)
        {
            var amount = Math.Min(tap.Stored, AvailableCapacity(sector.Id, false));
            if (amount == 0) return ActionResult.Reject("Check bin contents and available depot space.");
            tap.Stored -= amount;
            port.Stock = port.Stock.Add(tap.Feed, amount);
            RecordStockFlow(port, tap.Feed, StockPool.Depot, amount);
            if (tap.Stored == 0 && tap.Remaining == 0) sector.Deposit = null;
            return ActionResult.Accept($"Pipeline delivered {amount} t {MaterialName(tap.Feed)} to the depot.");
        }
        if (cmd.Action is TapAction.Preserve or TapAction.Clear)
        {
            if (!tap.Nest) return ActionResult.Reject("No active colony at this bore.");
            tap.Nest = false;
            if (cmd.Action == TapAction.Clear) return ActionResult.Accept("Colony dispersed. Full deposit accessible.");
            tap.Remaining -= 6;
            AwardOperationalData(25);
            return ActionResult.Accept("Lantern refuge · 6 t protected · 25 operational data.");
        }
        if (tap.Nest || tap.Remaining == 0) return ActionResult.Reject("Resolve the nest or drain the spent bin.");
        var mode = cmd.Action switch
        {
            TapAction.Careful => TapMode.Careful,
            TapAction.Rush => TapMode.Rush,
            TapAction.Stop => TapMode.Idle,
            _ => (TapMode?)null
        };
        if (mode == null || mode == tap.Mode) return ActionResult.Reject("Select another extraction rate.");
        tap.Mode = mode.Value;
        tap.NextCycle = tap.Mode == TapMode.Idle ? 0 : State.Tick + tap.Seconds * TicksPerSecond;
        return ActionResult.Accept(tap.Mode == TapMode.Idle ? "Tap paused." : $"{tap.Mode} extraction · {tap.Seconds} s cycles.");
    }

    private void StepDeposit(Sector sector)
    {
        if (sector.Deposit is not { Mode: not TapMode.Idle } tap || State.Tick < tap.NextCycle ||
            !CanDrill(sector) || tap.Batch == 0 || sector.Port!.Stock.Cells < tap.Power) return;
        var port = sector.Port!;
        var batch = tap.Batch;
        port.Stock = port.Stock.Add(Material.Cells, -tap.Power);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, -tap.Power);
        tap.Stored += batch;
        tap.Remaining -= batch;
        if (tap.Mode == TapMode.Rush && tap.Remaining > 0)
        {
            tap.Remaining--;
            State.Progress.Residue++;
        }
        if (tap.Remaining == 0) tap.Mode = TapMode.Idle;
        tap.NextCycle = tap.Mode == TapMode.Idle ? 0 : State.Tick + tap.Seconds * TicksPerSecond;
        if (tap.Remaining == 0 || tap.Stored == Deposit.BinSize)
            Report($"{Catalog.Sector(sector.Id).Name} · drain {tap.Stored} t from the extractor in Mining (V).", NoticeKind.Info);
    }

    private static bool ValidDeposit(CampaignState state, Deposit tap) =>
        tap.Anchor.Value > 0 && tap.Anchor.Value < state.NextRock && Finite(tap.Position) &&
        tap.Position.LengthSquared() <= Radius * Radius && Enum.IsDefined(tap.Mode) &&
        tap.Feed is Material.Ore or Material.Ice or Material.Silica or Material.Relics &&
        tap.Stored is >= 0 and <= Deposit.BinSize && tap.Remaining is >= 0 and <= 36 &&
        tap.Stored + tap.Remaining is > 0 and <= 36 &&
        (!tap.Nest || tap.Mode == TapMode.Idle && tap.Stored == 0 && tap.Remaining >= 18) &&
        (tap.Mode == TapMode.Idle ? tap.NextCycle == 0 :
            tap.Remaining > 0 && tap.NextCycle > 0 && tap.NextCycle <= state.Tick + tap.Seconds * TicksPerSecond);
}
