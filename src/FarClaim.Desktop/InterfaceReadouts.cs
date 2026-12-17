using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal enum MiningJob { WaitingForRange, Ready, Extracting, HoldFull }

// Readouts that summarize simulation state the player would otherwise infer from several gauges.
internal sealed partial class FarClaimGame
{
    // Set from the last flight input sent to the simulation; the strip uses it to tell a held cutter
    // from one that is merely aimed.
    private bool cutterHeld;

    private static readonly string[] MiningJobLabels = ["WAIT FOR RANGE", "READY TO MINE", "EXTRACTING", "HOLD FULL"];

    private (MiningJob Job, int Gap)? AssessMiningJob(Ship ship, Sector sector)
    {
        if (ship.Docked) return null;
        var aimed = campaign.AimedRock();
        var full = ship.Cargo.Total >= ship.Capacity;
        var nearest = float.PositiveInfinity;
        foreach (var rock in sector.Rocks)
            if (rock.Scanned && rock.Units > 0)
                nearest = Math.Min(nearest, System.Numerics.Vector2.Distance(ship.Position, rock.Position) - rock.Bounds);
        if (aimed is null && float.IsPositiveInfinity(nearest)) return null;
        if (full) return (MiningJob.HoldFull, 0);
        if (aimed is null)
        {
            // The cutter fires from 13 u ahead of the hull; the gap is what the bow still has to close.
            var gap = nearest - 13 - ship.Fit.Tune.Reach(ship.Fit.Beam);
            return (MiningJob.WaitingForRange, (int)MathF.Ceiling(Math.Max(0, gap)));
        }
        var beamLive = ship.Heat < 94 && Campaign.Suspended(ship) != HeatGuard.Cutters &&
            !Campaign.IsModuleBurnedOut(ship, Slot.Beam);
        return (cutterHeld && beamLive ? MiningJob.Extracting : MiningJob.Ready, 0);
    }

    private void DrawMiningJobStrip(Ship ship, Sector sector)
    {
        if (AssessMiningJob(ship, sector) is not var (job, gap)) return;
        var strip = new Rectangle(997, 704, 411, 24);
        CutFill(strip, 5, Ink.Alpha(Instrument, 230));
        var cell = strip.Width / MiningJobLabels.Length;
        for (var i = 0; i < MiningJobLabels.Length; i++)
        {
            var box = new Rectangle(strip.X + i * cell + 2, strip.Y + 2, cell - 4, strip.Height - 4);
            var current = (int)job == i;
            var tint = (MiningJob)i switch
            {
                MiningJob.HoldFull => Ink.Amber, MiningJob.Extracting => Ink.Mint, MiningJob.Ready => Cyan, _ => Ink.Text
            };
            if (current) CutFill(box, 3, tint);
            else CutOutline(box, 3, Ink.Alpha(Ink.Line, 160), 1);
            var label = current && job == MiningJob.WaitingForRange && gap > 0 ? $"RANGE {gap} U" : MiningJobLabels[i];
            draw.Center(label, new(box.Center.X, box.Y + 4), 10, current ? Ink.Background : Ink.Dim);
        }
    }
}
