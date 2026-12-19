using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal enum MiningJob { WaitingForRange, Ready, Extracting, HoldFull, Cooling, Suspended, BurnedOut, Unpowered, Survey, Pulse }

// Readouts that summarize simulation state the player would otherwise infer from several gauges.
internal sealed partial class FarClaimGame
{
    // Set from the last flight input sent to the simulation; the strip uses it to tell a held cutter
    // from one that is merely aimed.
    private bool cutterHeld;

    private int? heldCutMode;
    private BeamOutcome? observedCut;
    private string ReleaseHint => !cutterHeld ? "" : $"Release {HeldToolKey} · ";
    private string HeldToolKey => controllerActive || heldCutMode == cutMode ? CutKey : heldCutMode switch
    {
        1 => Shortcut(Bind.Precision), 2 => Shortcut(Bind.Strip), 3 => Shortcut(Bind.Pulse), _ => CutKey
    };
    private int ActiveTool => heldCutMode ?? cutMode;
    private Rock? CutterTarget => campaign.AimedRock(ActiveTool is 1 or 2 or 3);
    private (MiningJob Job, int Gap)? mining;
    private bool CutterBlocked => mining?.Job is MiningJob.Cooling or MiningJob.Suspended
        or MiningJob.BurnedOut or MiningJob.Unpowered or MiningJob.HoldFull;

    private string CutterAdvice => mining?.Job switch
    {
        MiningJob.Cooling => $"{ReleaseHint}Cool below {Campaign.CutterHeatLimit}%",
        MiningJob.Suspended => $"{ReleaseHint}Cool below {Campaign.HeatGuardThreshold}%",
        MiningJob.BurnedOut => "Return to port for repairs",
        MiningJob.Unpowered => "Check power priority",
        MiningJob.HoldFull => "Return to an Exchange",
        _ => ""
    };

    private string ToolLabel => !cutterHeld ? CutModeNames[ActiveTool].Name : observedCut switch
    {
        BeamOutcome.PrecisionCut => "TRACE",
        BeamOutcome.StripCut => "STRIP",
        BeamOutcome.RockCut => "BULK",
        _ => CutModeNames[ActiveTool].Name
    };

    private (MiningJob Job, int Gap)? AssessMiningJob(Ship ship, Sector sector)
    {
        if (ship.Docked || ActiveTool == 4 || SkimTarget() != null) return null;
        var aimed = CutterTarget;
        var full = ship.Cargo.Total >= ship.Capacity;
        var nearest = float.PositiveInfinity;
        if (GuidedSeam(ship, sector) is { } target)
            nearest = System.Numerics.Vector2.Distance(ship.Position, target.Position) - target.Bounds;
        else
            foreach (var rock in sector.Rocks)
                if (rock.Scanned && rock.Units > 0)
                    nearest = Math.Min(nearest, System.Numerics.Vector2.Distance(ship.Position, rock.Position) - rock.Bounds);
        if (aimed is null && float.IsPositiveInfinity(nearest)) return null;
        // A live core can still vent material even when no more cargo will fit.
        if (full && campaign.State.PulseTarget == null && ActiveTool != 3) return (MiningJob.HoldFull, 0);
        switch (Campaign.CutterStatus(ship))
        {
            case CutterState.Cooling: return (MiningJob.Cooling, 0);
            case CutterState.Suspended: return (MiningJob.Suspended, 0);
            case CutterState.BurnedOut: return (MiningJob.BurnedOut, 0);
        }
        // A brownout still allows a beam to fire, but its cutting output is zero.
        if (Campaign.PowerShed(ship, Slot.Beam)) return (MiningJob.Unpowered, 0);
        if (aimed is null)
        {
            // The cutter fires from 13 u ahead of the hull; the gap is what the bow still has to close.
            var gap = nearest - 13 - ship.Fit.Tune.Reach(ship.Fit.Beam);
            return (MiningJob.WaitingForRange, (int)MathF.Ceiling(Math.Max(0, gap)));
        }
        if (!aimed.Scanned && ActiveTool == 3) return (MiningJob.Survey, 0);
        if (ActiveTool == 3 || campaign.State.PulseTarget != null) return (MiningJob.Pulse, 0);
        return (cutterHeld && observedCut != null ? MiningJob.Extracting : MiningJob.Ready, 0);
    }

    private string CutterLabel => mining switch
    {
        (MiningJob.WaitingForRange, > 0 and var gap) => $"RANGE {gap} U",
        (MiningJob.WaitingForRange, _) => "AIM AT ROCK",
        (MiningJob.Cooling, _) => "CUTTER COOLING",
        (MiningJob.Suspended, _) => "HEAT GUARD",
        (MiningJob.BurnedOut, _) => "CUTTER BURNED OUT",
        (MiningJob.Unpowered, _) => "NO CUTTER POWER",
        (MiningJob.HoldFull, _) => "HOLD FULL",
        (MiningJob.Survey, _) => "SCAN BEFORE PULSE",
        (MiningJob.Pulse, _) => "CORE PULSE",
        (MiningJob.Extracting, _) => "EXTRACTING",
        (MiningJob.Ready, _) => "READY TO MINE",
        _ => ""
    };

    private void DrawMiningJobStrip(Ship ship)
    {
        if (mining == null) return;
        var strip = new Rectangle(997, 696, 411, 34);
        var tint = CutterBlocked ? Ink.Amber : mining.Value.Job == MiningJob.Extracting ? Ink.Mint : Cyan;
        CutFill(strip, 6, Instrument);
        DrawMark(CutterBlocked ? Mark.Lock : Mark.Mine, new(1019, 713), 9, tint);
        DrawTrimmed(CutterLabel, 1040, 703, 230, 18, tint);
        var meter = mining.Value.Job is MiningJob.Cooling or MiningJob.Suspended ? $"{ship.Heat:0}% HEAT" :
            $"{Math.Max(0, ship.Capacity - ship.Cargo.Total)} T FREE";
        draw.Right(meter, 1388, 705, 15, Ink.Text);
    }

    // A queued edit that has not reached the ship yet: a dashed amber rim and a corner tag, so a
    // selected tab or an armed button is not mistaken for the order the ship is flying.
    private void DrawPendingMark(Rectangle box)
    {
        var inner = box;
        inner.Inflate(-3, -3);
        const int dash = 6;
        for (var x = inner.Left; x < inner.Right; x += dash * 2)
        {
            var length = Math.Min(dash, inner.Right - x);
            draw.Rect(x, inner.Top, length, 1, Ink.Amber);
            draw.Rect(x, inner.Bottom - 1, length, 1, Ink.Amber);
        }
        for (var y = inner.Top; y < inner.Bottom; y += dash * 2)
        {
            var length = Math.Min(dash, inner.Bottom - y);
            draw.Rect(inner.Left, y, 1, length, Ink.Amber);
            draw.Rect(inner.Right - 1, y, 1, length, Ink.Amber);
        }
        const string tag = "PENDING";
        var width = (int)MathF.Ceiling(draw.Mono.Measure(tag, 9)) + 8;
        var chip = new Rectangle(box.Right - width - 8, box.Y - 6, width, 12);
        draw.Rect(chip.X, chip.Y, chip.Width, chip.Height, Ink.Amber);
        draw.Text(tag, chip.X + 4, chip.Y + 1, 9, Ink.Background);
    }

    // The refinery spends only depot stock that the port's supply priority leaves to industry, two
    // tons per batch. Showing the reserved share and inbound freight beside the batch size explains
    // a line that idles with ore visibly in the depot.
    private void DrawRefineryInputs(SectorId sector, Port port, int y)
    {
        draw.Text("INPUT", 534, y - 5, 10, Ink.Dim);
        draw.Right("AVAIL", 621, y - 5, 10, Ink.Dim);
        draw.Right("RESV", 664, y - 5, 10, Ink.Dim);
        draw.Right("INBD", 712, y - 5, 10, Ink.Dim);
        draw.Right("BATCH", 772, y - 5, 10, Ink.Dim);
        var row = y + 9;
        var status = new List<string>(2);
        var starved = false;
        foreach (var (input, output, work) in new[]
            { (Material.Ore, "ALLOY", port.Processing.AlloyWork), (Material.Ice, "CELLS", port.Processing.CellsWork) })
        {
            var spendable = Campaign.DepotSpendable(port, input, PortSupplyPriority.Industry);
            var reserved = port.Stock[input] - spendable;
            var forecast = campaign.ForecastSupply(sector, input, StockPool.Depot);
            var shortfall = spendable < RefineryBatch;
            starved |= shortfall;
            draw.Text(ShortMaterial(input), 534, row, 11, shortfall ? Ink.Amber : Ink.Text);
            draw.Right($"{spendable} T", 621, row, 11, shortfall ? Ink.Amber : Ink.Mint);
            draw.Right(reserved > 0 ? $"{reserved} T" : "—", 664, row, 11, reserved > 0 ? Ink.Amber : Ink.Dim);
            draw.Right(forecast.Inbound > 0 ? $"+{forecast.Inbound} T" : "—", 712, row, 11, forecast.Inbound > 0 ? Cyan : Ink.Dim);
            draw.Right($"{RefineryBatch} T", 772, row, 11, Ink.Text);
            status.Add(shortfall ? $"NEED {ShortMaterial(input)}" : $"{output} {work:P0}");
            row += 14;
        }
        if (port.Owner == Banner.Freehold) status.Add(SensorKitStatus(port));
        DrawTrimmed(string.Join(" · ", status), 534, row + 1, 240, 11, starved ? Ink.Amber : Ink.Mint);
    }

    private const int RefineryBatch = 2;

    // A rival's frontier founding as a headline (phase, site, time until a deferred decision is
    // retried) and the blocker on its own line, so neither is trimmed away.
    internal static (string Headline, string? Blocker) DescribeRivalFounding(FoundingReadiness founding, long tick)
    {
        var deferred = founding.RetryAt > tick && founding.Project is null or { Phase: FoundingPhase.Cancelled };
        var retry = deferred ? $" · RETRY IN {(founding.RetryAt - tick + Campaign.TicksPerSecond - 1) / Campaign.TicksPerSecond}S" : "";
        var blocker = founding.Blocker is { Length: > 0 } reason ? reason.ToUpperInvariant() : null;
        if (founding.Project is not { } project)
            return deferred ? ($"FOUNDING DEFERRED{retry}", blocker) : (blocker ?? "NO FRONTIER PROJECT REPORTED", null);
        var phase = project.Phase switch
        {
            FoundingPhase.Reserved => "FOUNDING RESERVED",
            FoundingPhase.Commissioning => "COMMISSIONING",
            FoundingPhase.Claimed => "CLAIMED",
            _ => "CANCELLED"
        };
        return ($"{phase} · {Catalog.Sector(project.Site).Name.ToUpperInvariant()}{retry}", blocker);
    }

    // Signed freight contracts on the Routes layer: the supplier-to-destination path in amber (red
    // when blocked) with a pill naming the lot, the time to the deadline and the blocker or ETA.
    private void DrawFreightContractLines(float phase)
    {
        Span<SectorId> path = stackalloc SectorId[16];
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || ship.Banner != Banner.Freehold || ship.Freight is not { } job ||
                campaign.AssessFreight(ship) is not { } outlook) continue;
            var terms = job.Terms;
            if (!campaign.Charted(terms.Supplier) || !campaign.Charted(terms.Destination)) continue;
            var count = 0;
            path[count++] = terms.Supplier;
            var at = terms.Supplier;
            while (at != terms.Destination && count < path.Length &&
                   campaign.FindLane(at, terms.Destination, Banner.Freehold, false, out var next, out _) && next != at)
                path[count++] = at = next;
            if (at != terms.Destination && count < path.Length) path[count++] = terms.Destination;
            var tint = outlook.Blocker is null ? Ink.Amber : Ink.Red;
            for (var i = 1; i < count; i++)
                draw.Dash(MapPoint(path[i - 1]), MapPoint(path[i]), Ink.Alpha(tint, 220), 9, 2.6f, -phase);
            var a = MapPoint(path[0]);
            var b = MapPoint(path[Math.Min(1, count - 1)]);
            var along = b - a;
            var normal = along.LengthSquared() > 1 ? Vector2.Normalize(new(-along.Y, along.X)) : new(0, -1);
            if (normal.Y > 0) normal = -normal;
            // The flagship's arrival depends on the pilot, so only fleet carriers show an estimate.
            var detail = outlook.Blocker ?? (ship.Id != campaign.Flagship.Id && outlook.ArrivalSeconds is { } eta ? $"ETA {eta}S" :
                job.Phase == FreightPhase.Loaded ? "LOADED" : "AWAITING PICKUP");
            DrawMapPill(a + along * .42f + normal * 16, $"{terms.Units} T {ShortMaterial(terms.Material)} · {outlook.RemainingSeconds}S · {detail}",
                10, tint);
        }
    }

    // What is already booked toward a stock that a ship or yard is waiting on, so a player can tell a
    // wait that will clear by itself from one that needs a new supply order.
    private string InboundSuffix(SectorId at, Material material, StockPool pool, bool sentence = false)
    {
        var forecast = campaign.ForecastSupply(at, material, pool);
        var text = forecast.Inbound <= 0 ? " · NONE INBOUND" : forecast.ArrivalSeconds is { } eta
            ? $" · +{forecast.Inbound} T ETA {eta}S" : $" · +{forecast.Inbound} T INBOUND";
        // Fleet status lines are sentence case; keep the ETA acronym upright there.
        return sentence ? text.ToLowerInvariant().Replace("eta ", "ETA ", StringComparison.Ordinal) : text;
    }

    // The single step that advances a pledged corridor proof, read from the same witness rules
    // Core applies: a relay recharge is only witnessed when it draws a spendable depot cell.
    private string CorridorProofNextAction(CorridorProof proof)
    {
        var offer = proof.Offer;
        var first = Catalog.Sector(offer.First).Name.ToUpperInvariant();
        var second = Catalog.Sector(offer.Second).Name.ToUpperInvariant();
        if (proof.SecondRecharged && (offer.Mode == CorridorEvidence.FrontierDelivery || proof.FirstRecharged))
            return campaign.ProofEndpointsInCorridor(offer, fullySupplied: true)
                ? "PROOF WITNESSED · HOLD THE CORRIDOR"
                : "NEXT · KEEP BOTH RELAYS CLAIMED, SUPPLIED AND CLEAR";
        if (offer.Mode == CorridorEvidence.ReserveEndurance)
            return RechargeStep(proof.FirstRecharged ? offer.Second : offer.First);
        if (proof.InDepot >= 2) return RechargeStep(offer.Second);
        if (proof.InHold > 0) return $"NEXT · STORE {proof.InHold} T CELLS IN {second} DEPOT";
        return $"NEXT · LOAD 2 T CELLS AT {first} FOR {second}";

        string RechargeStep(SectorId at)
        {
            var name = Catalog.Sector(at).Name.ToUpperInvariant();
            return campaign.At(at).Port is { } port && Campaign.DepotSpendable(port, Material.Cells, PortSupplyPriority.Survival) > 0
                ? $"NEXT · {name} RECHARGES AT 6S CHARGE · NOW {port.SupplySeconds}S"
                : $"NEXT · STOCK A CELL IN {name} DEPOT TO RECHARGE";
        }
    }

    // Shield-link state for a Freehold escort (its own link) or for a ship an escort is guarding
    // (the best link covering it), in the short form the tactical contact label has room for.
    private string? WardTag(Ship ship)
    {
        if (ship.Banner != Banner.Freehold) return null;
        if (ship.Order.Ward is not null) return $"WARD {ShortWard(campaign.AssessWard(ship))}";
        WardCoverage? best = null;
        foreach (var escort in campaign.State.Ships)
        {
            if (!escort.Alive || escort.Order.Ward != ship.Id) continue;
            var coverage = campaign.AssessWard(escort);
            if (best is null || coverage.Condition == WardCondition.Ready ||
                coverage.Condition == WardCondition.Recovering && best.Value.Condition != WardCondition.Ready) best = coverage;
        }
        return best is { } link ? $"WARDED {ShortWard(link)}" : null;

        static string ShortWard(WardCoverage coverage) => coverage.Condition switch
        {
            WardCondition.Ready => "READY",
            WardCondition.InTransit => "IN TRANSIT",
            WardCondition.OutOfRange => "OUT OF RANGE",
            WardCondition.ShieldEmpty => "SHIELDS DOWN",
            WardCondition.Recovering => $"RECOVERS {coverage.RecoverySeconds}s",
            WardCondition.WardMissing => "LOST",
            _ => "OFF"
        };
    }

    internal enum LaneRisk { None, Watch, High, Strike }

    // Raids strike ships approaching a sector, so a lane carries the worse risk of its two ends.
    // Heat 70 is where Core starts tracking a hauler for a strike.
    internal LaneRisk AssessLaneRisk(SectorId a, SectorId b, out int? strikeSeconds)
    {
        var first = campaign.AssessLaneRaid(a);
        var second = campaign.AssessLaneRaid(b);
        strikeSeconds = first.WarningSeconds is { } x ? second.WarningSeconds is { } y ? Math.Min(x, y) : x : second.WarningSeconds;
        var heat = Math.Max(first.Heat, second.Heat);
        return strikeSeconds is not null ? LaneRisk.Strike : heat >= 70f ? LaneRisk.High : heat >= 30f ? LaneRisk.Watch : LaneRisk.None;
    }

    // A hatch pattern rather than a colour alone: sparse amber ticks for watch, dense red ticks for high
    // heat, and a strike countdown pill while raiders are tracking a ship on the lane.
    private void DrawLaneRiskPatterns()
    {
        for (var index = 0; index < atlasBoard.LaneCount; index++)
        {
            var lane = atlasBoard.Lanes[index];
            if (!campaign.Charted(lane.A) || !campaign.Charted(lane.B)) continue;
            var risk = AssessLaneRisk(lane.A, lane.B, out var strike);
            if (risk == LaneRisk.None) continue;
            var a = MapPoint(lane.A);
            var b = MapPoint(lane.B);
            var length = Vector2.Distance(a, b);
            var usable = length - 2 * AtlasBoard.NodeClearancePx;
            if (usable <= 12f) continue;
            var axis = (b - a) / length;
            var normal = new Vector2(-axis.Y, axis.X);
            var tint = risk == LaneRisk.Watch ? Ink.Amber : Ink.Red;
            var spacing = risk == LaneRisk.Watch ? 18f : 9f;
            var half = risk == LaneRisk.Watch ? 4f : 5.5f;
            for (var along = AtlasBoard.NodeClearancePx + spacing * .5f; along < length - AtlasBoard.NodeClearancePx; along += spacing)
            {
                var at = a + axis * along;
                // Slanted ticks read as hatching even where a lane runs parallel to a flow arrow.
                draw.Line(at - normal * half - axis * 2f, at + normal * half + axis * 2f, Ink.Alpha(tint, 200), 1.4f);
            }
            if (strike is { } seconds)
                DrawMapPill((a + b) * .5f - normal * 14f, $"STRIKE {seconds}S", 10, Ink.Red);
        }
    }
}
