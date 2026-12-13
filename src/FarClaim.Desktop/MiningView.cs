using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawCoreReadout(Rock rock)
    {
        var energy = campaign.State.PulseTarget == rock.Id ? campaign.State.PulseEnergy : 0;
        var low = Campaign.BandStart(rock);
        var high = Campaign.BandEnd(rock);
        var active = energy > 0;
        var inBand = energy >= low && energy <= high;
        var tint = energy > high ? Ink.Red : inBand ? Ink.Mint : Ink.Amber;
        Section($"G{rock.Grade} · {rock.Units} T {ShortMaterial(rock.Material)}", 1015, 749, Cyan, Mark.Prospect);
        draw.Right($"CORE {Campaign.CoreYield(rock)} T · {Math.Min(rock.Units, rock.TraceRemaining)} TRACE", 1382, 749, 14, Ink.Text);
        var action = energy > high ? "Release X to cool" : inBand ? "Steady cut" : "X + SPACE   Steady pulse";
        draw.Head(action, 1015, 770, 25, tint);
        draw.Right($"{rock.NotchTicks * 100 / Campaign.SplitTicks}% SPLIT", 1382, 776, 14, Ink.Text);
        draw.Rect(1015, 802, 366, 10, Ink.Line);
        draw.Rect(1015 + low * 3.66f, 802, (high - low) * 3.66f, 10, Ink.Mint);
        draw.Rect(1015 + high * 3.66f, 802, (100 - high) * 3.66f, 10, Ink.Alpha(Ink.Red, 125));
        draw.Rect(1015 + energy * 3.66f, 799, 3, 16, Ink.Text);
        draw.Text(active ? $"POWER {energy:0}% · KEEP {low}-{high}% · 100% VENTS" : "R CUT   Z TRACE   T STRIP / LOSS", 1015, 823, 15, Ink.Text);
    }

    private int seamPage;

    private void DrawMining()
    {
        var sector = campaign.At(selectedSector);
        var spec = Catalog.Sector(selectedSector);
        var port = sector.Port;
        var home = port is { Owner: Banner.Freehold } && port.Has(Facility.Relay);
        void Browse(int delta)
        {
            selectedSector = new((selectedSector.Value + delta + Catalog.SectorCount) % Catalog.SectorCount);
            seamPage = 0;
        }
        Surface(new(41, 254, 434, 578), Cyan);
        Button(new(62, 275, 52, 34), "<", () => Browse(-1));
        Button(new(402, 275, 52, 34), ">", () => Browse(1));
        draw.Center(spec.Name.ToUpperInvariant(), new(258, 284), 17, Ink.Text);
        var seams = sector.Rocks.Where(r => r.Scanned).OrderByDescending(r => r.Lunar).ToArray();
        var pages = Math.Max(1, (seams.Length + 4) / 5);
        seamPage = Math.Clamp(seamPage, 0, pages - 1);
        var marked = Array.Find(seams, r => r.Priority);
        Section($"SURVEY   {seams.Length}/{sector.Rocks.Count}", 62, 334, Cyan, Mark.Prospect);
        draw.Right($"{seams.Sum(r => r.Units)} T KNOWN", 454, 334, 15, Ink.Text);
        DrawBeltPlot(sector, marked);
        if (seams.Length == 0) Label(sector.Id == campaign.Flagship.Sector ? "Press Q in flight to survey." : "Fly here and press Q to survey.", 76, 606);
        for (var i = 0; i < 5 && seamPage * 5 + i < seams.Length; i++)
        {
            var rock = seams[seamPage * 5 + i];
            var y = 544 + i * 41;
            var source = rock.Lunar ? $"MOON #{rock.Id.Value}" : $"#{rock.Id.Value}";
            Control(new(62, y, 392, 36), $"{source}  {ShortMaterial(rock.Material)}  G{rock.Grade}  {rock.Units} T  {Math.Min(rock.TraceRemaining, rock.Units)} TRACE",
                () => Apply(new MarkSeam(sector.Id, rock.Id)), selected: rock.Priority,
                glyph: CommodityMarks[(int)rock.Material], tint: Procedural.Materials[(int)rock.Material]);
        }
        Button(new(62, 765, 98, 35), "PREV", () => seamPage--, seamPage > 0);
        draw.Center($"{seamPage + 1} / {pages}", new(258, 773), 15, Ink.Text);
        Button(new(356, 765, 98, 35), "NEXT", () => seamPage++, seamPage + 1 < pages);

        Surface(new(495, 254, 448, 578), Ink.Amber);
        Section("MOON DRILL", 516, 280, Ink.Amber, Mark.Mine);
        var installed = campaign.HasDrill(sector.Id);
        StatusTag(!home ? "NO RELAY" : !installed ? "OFFLINE" : sector.Lift == null ? "PASSIVE" : "LIFT",
            new(790, 274, 131, 27), installed && home ? Ink.Mint : Ink.Dim);
        draw.Head(Campaign.MaterialName(spec.Ore), 516, 320, 36, Ink.Text);
        Label($"Trace · {Campaign.MaterialName(spec.Trace)}", 516, 364, Cyan);
        Label(home ? $"Depot · {port!.Stock.Cells} cells · {port.Stock.Silica} silica" : "Requires a Freehold relay here.", 516, 396);
        Label("Passive feed · up to 3 t every 5 s", 516, 427);
        Button(new(516, 463, 405, 38), installed ? "DRILL INSTALLED" : $"INSTALL DRILL   {Campaign.MoonDrillCost} CR",
            () => Apply(new InstallMoonDrill(sector.Id)), home && !installed && campaign.Credits >= Campaign.MoonDrillCost);
        draw.SectionRule(516, 532, 405, "LUNAR LIFT", Ink.Amber);
        if (sector.Lift is { } lift)
        {
            var tick = campaign.State.Tick;
            var lifting = tick < lift.Ready;
            var late = tick >= lift.Deadline;
            var wait = (int)Math.Ceiling(((lifting ? lift.Ready : lift.Deadline) - tick) / (double)Campaign.TicksPerSecond);
            var slots = Campaign.MissingSlots(sector, lift);
            draw.Head(late ? "Trap waiting for room" : lifting ? $"Surfacing in {wait} s" : $"Open within {wait} s", 516, 556, 31, Ink.Text);
            draw.Rect(516, 606, 405, 9, Ink.Line);
            var fraction = lifting ? (float)(tick - lift.Started) / (lift.Ready - lift.Started) : (float)(lift.Deadline - tick) / (lift.Deadline - lift.Ready);
            draw.Rect(516, 606, Math.Clamp(fraction, 0, 1) * 405, 9, lifting ? Ink.Amber : Ink.Mint);
            Label($"{lift.Pieces} seams · {lift.Tons} t · feed paused", 516, 638);
            Label(late ? $"Needs {lift.Tons / 3} t free in depot" : slots > 0 ? $"Clear {slots} rocks for the cluster" :
                $"Missed window · trap keeps {lift.Tons / 3} t", 516, 672, Ink.Amber);
            Button(new(516, 732, 405, 46), "OPEN INTO BELT", () =>
            {
                if (Apply(new OpenLift(sector.Id)).Ok) seamPage = 0;
            }, home && !lifting && !late && slots == 0);
        }
        else
        {
            Label("A lift pauses passive feed.", 516, 564);
            Label("Open within 30 s to mine the cluster.", 516, 592);
            Label("Miss it and the trap keeps one third.", 516, 620, Ink.Amber);
            void LiftButton(bool deep, int y)
            {
                var offer = new MoonLift(0, deep);
                var cost = MoonLift.Cost(deep);
                Button(new(516, y, 405, 42), $"{offer.Tons} T / {offer.Seconds} S   {cost.Cells} CELLS + {cost.Silica} SILICA",
                    () => Apply(new StartLift(sector.Id, deep)), installed && home && port!.Stock.Covers(cost));
            }
            LiftButton(false, 674);
            LiftButton(true, 732);
        }

        Surface(new(963, 254, 438, 578), Ink.Mint);
        Section("FOREMAN", 984, 280, Ink.Mint, Mark.Fleet);
        draw.Head(marked == null ? "No probe placed" : $"Seam #{marked.Id.Value}", 984, 320, 32, Ink.Text);
        Label(marked == null ? "Select a surveyed row to mark it." : $"G{marked.Grade} · {marked.Units} t {ShortMaterial(marked.Material)} · select to clear", 984, 367);
        Label("Matching Mine orders cut here first.", 984, 396);
        var ledger = campaign.State.Progress;
        draw.SectionRule(984, 454, 392, "PILOT LOG", Ink.Mint);
        Label($"Hand cut    {ledger.HandMined} t", 984, 488);
        Label($"Cores split {ledger.CoresSplit}", 984, 518);
        Label($"Residue     {ledger.Residue} t", 984, 548, Ink.Amber);
        draw.SectionRule(984, 598, 392, "CUTTING GUIDE", Cyan);
        Label("R    Cut a surveyed face for bulk", 984, 632);
        Label("Z    Sample a trace vein", 984, 662);
        Label("T    Strip 7 t · lose up to 3 t", 984, 692);
        Label("X    Pulse twice in the marked band", 984, 722);
        Label("     Hold SPACE to steady the cut", 984, 752, Cyan);
    }

    private void DrawBeltPlot(Sector sector, Rock? marked)
    {
        var center = new Vector2(258, 447);
        draw.Box(new(62, 363, 392, 166), Ink.Inset);
        foreach (var radius in new[] { 38, 76 }) draw.Circle(center, radius, Ink.Line, 1);
        if (sector.Port != null) DrawMark(Mark.Station, center, 5, Ink.Dim);
        foreach (var rock in sector.Rocks)
        {
            var point = center + X(rock.Position) * (76f / Campaign.Radius);
            var color = rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint;
            draw.Circle(point, rock.Scanned ? 3 : 1, color, 2, 8);
            if (rock == marked) draw.Circle(point, 8, Ink.Amber, 2);
        }
        if (sector.Id == campaign.Flagship.Sector)
            DrawMark(Mark.Pilot, center + X(campaign.Flagship.Position) * (76f / Campaign.Radius), 6, Ink.Text);
        Label("BELT", 76, 379, Ink.Dim);
        if (marked != null) draw.Right($"#{marked.Id.Value}", 440, 379, 15, Ink.Amber);
    }
}
