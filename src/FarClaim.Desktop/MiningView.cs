using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private double fuelTipSeconds;
    private Ledger? fuelTipShownFor;
    private bool focusFuelChoice;
    private string OperationsKey => controllerActive ? FlightKey(Buttons.Y) : Shortcut(Bind.Operations);
    private bool skimHeld;
    private Rock? SkimTarget() => ActiveTool == 4 ? campaign.NearbyCloud() :
        ActiveTool == 0 ? campaign.BulkCloud() : null;
    private string SkimKey => skimHeld && cutMode != 4 ? Shortcut(Bind.Skim) : CutKey;

    private void DrawExtractionDial(Rock rock)
    {
        var work = Math.Clamp(rock.Fracture / Campaign.Hardness(rock), 0, 1);
        var center = new Vector2(1072, 802);
        draw.Circle(center, 48, Ink.Line, 9);
        draw.Arc(center, 48, -MathHelper.PiOver2, MathF.Tau * work, Ink.Mint, 9);
        draw.Center($"{work:0%}", center - new Vector2(0, 13), 22, Ink.Text);
        Section("EXTRACTING", 1150, 750, Ink.Mint, Mark.Mine);
        var hold = $"Hold {HeldToolKey}";
        draw.Head(hold, 1150, 774, TextSizeInside(draw.Display, hold, 36, 230, 44), Ink.Text);
        DrawTrimmed($"G{rock.Grade}   ·   {rock.Units} T {ShortMaterial(rock.Material)}", 1150, 828, 231, 16, Ink.Dim);
    }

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
        if (CutterBlocked)
        {
            DrawTrimmed(CutterAdvice, 1015, 779, 370, 21, Ink.Amber);
            DrawTrimmed(mining?.Job is MiningJob.Cooling or MiningJob.Suspended
                ? $"{BrakeKey} brake · Let the beam cool" : "Cutting paused", 1015, 820, 366, 16, Ink.Text);
            return;
        }
        var anchored = rock.AnchorCell != null && rock.NotchTicks >= Campaign.SplitTicks / 2;
        var resonator = Campaign.CanResonate(campaign.Flagship, rock);
        if (!active && !anchored && ActiveTool != 3 && (controllerActive || settings.OnboardingEnabled && !FirstSaleComplete))
        {
            var tool = ToolLabel;
            var label = ActiveTool == 4 ? "Find a fuel ice cloud" : campaign.Flagship.Heat >= 80 && cutterHeld ? $"Release {HeldToolKey} to cool" :
                mining?.Job == MiningJob.Extracting ? $"{tool}   {rock.Fracture / Campaign.Hardness(rock):0%} fractured" :
                $"Hold {CutKey} · {tool}";
            if (mining?.Job == MiningJob.Extracting && campaign.Flagship.Heat < 80)
            {
                var work = $"Hold {HeldToolKey}   /   {rock.Fracture / Campaign.Hardness(rock):0%} fractured";
                draw.Head(work, 1015, 769, TextSizeInside(draw.Display, work, 30, 365, 33), Ink.Mint);
            }
            else DrawTrimmed(label, 1015, 775, 365, 21, Ink.Text);
            var fraction = Math.Clamp(rock.Fracture / Campaign.Hardness(rock), 0, 1);
            Segments(1015, 805, 366, 8, fraction, Ink.Mint, 24);
            var toolHint = controllerActive
                ? $"{FlightKey(Buttons.DPadLeft)}/{FlightKey(Buttons.DPadRight)} tool · {BrakeKey} brake"
                : $"{BrakeKey} brake · Fly close to collect cargo";
            DrawTrimmed(toolHint, 1015, 820, 365, 15, Cyan);
            return;
        }
        var pulseKey = controllerActive || cutMode == 3 ? CutKey : Shortcut(Bind.Pulse);
        var brakeKey = BrakeKey;
        var action = energy > high ? $"Release {pulseKey} to cool" : anchored ? "Anchor set" :
            inBand ? "Steady cut" : resonator ? $"{pulseKey} + {brakeKey}   Resonate" : $"{pulseKey} + {brakeKey}   Steady pulse";
        draw.Head(action, 1015, 770, 25, tint);
        draw.Right($"{rock.NotchTicks * 100 / Campaign.SplitTicks}% SPLIT", 1382, 776, 14, Ink.Text);
        draw.Rect(1015, 802, 366, 10, Ink.Line);
        draw.Rect(1015 + low * 3.66f, 802, (high - low) * 3.66f, 10, Ink.Mint);
        draw.Rect(1015 + high * 3.66f, 802, (100 - high) * 3.66f, 10, Ink.Alpha(Ink.Red, 125));
        draw.Rect(1015 + energy * 3.66f, 799, 3, 16, Ink.Text);
        var cutKey = Shortcut(Bind.Cut);
        var precisionKey = Shortcut(Bind.Precision);
        var stripKey = Shortcut(Bind.Strip);
        var hint = campaign.Flagship.Fit.Beam switch
        {
            Module.ForkCutter => $"{cutKey} TWIN CUT   {precisionKey}/{stripKey} CENTER CUT",
            Module.VeinSieve => $"{cutKey}/{precisionKey} TRACE UP TO 2 T   {stripKey} STRIP",
            Module.HaulBeam => $"{cutKey} REEL IN CARGO OR CUT",
            _ => $"{cutKey} CUT   {precisionKey} TRACE   {stripKey} STRIP / LOSS"
        };
        if (controllerActive) hint = $"Hold {CutKey} and {BrakeKey} · Release {CutKey} to cool";
        var aimKey = controllerActive ? AimStick : Shortcut(Bind.CursorAim);
        DrawTrimmed(anchored && resonator ? "HOLD TO SPLIT THE WEAK SECTION" : anchored ? $"{aimKey} AIM TO SPLIT · STAY TO PEEL" : active ? $"POWER {energy:0}% · KEEP {low}-{high}% · 100% VENTS" : hint, 1015, 823, 365, 15, Ink.Text);
    }

    private int seamPage;

    private void DrawDrillWellhead(Sector sector)
    {
        if (!campaign.HasDrill(sector.Id) || sector.Port is not { Owner: Banner.Freehold } port ||
            !port.Has(Facility.Relay) || !sector.DrillSurfaceMode && sector.DrillSurfaceStock == 0) return;
        var position = Campaign.DrillWellhead(sector.Id);
        if (!ClearFlightBounds(position, Campaign.DrillPickupRange)) return;
        var center = X(position);
        var tint = sector.DrillSurfaceStock > 0 ? Ink.Amber : Ink.Dim;
        draw.Circle(center, Campaign.DrillPickupRange, Ink.Alpha(tint, 140), 1.5f, 24);
        DrawMark(Mark.Mine, center, 14, tint);
        draw.Center($"WELLHEAD · {sector.DrillSurfaceStock} T", center + new Vector2(0, 26), 16, tint);
    }

    private void DrawMining()
    {
        if (!campaign.Charted(selectedSector)) selectedSector = campaign.Flagship.Sector;
        var sector = campaign.At(selectedSector);
        var spec = Catalog.Sector(selectedSector);
        var port = sector.Port;
        var home = port is { Owner: Banner.Freehold } && port.Has(Facility.Relay);
        void Browse(int delta)
        {
            for (var offset = 1; offset < Catalog.SectorCount; offset++)
            {
                var candidate = new SectorId((selectedSector.Value + delta * offset + Catalog.SectorCount) % Catalog.SectorCount);
                if (!campaign.Charted(candidate)) continue;
                selectedSector = candidate;
                seamPage = 0;
                break;
            }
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
        if (seams.Length == 0) Label(sector.Id == campaign.Flagship.Sector ? $"Press {ScanKey} in flight to survey." : $"Fly here and press {ScanKey} to survey.", 76, 606);
        for (var i = 0; i < 5 && seamPage * 5 + i < seams.Length; i++)
        {
            var rock = seams[seamPage * 5 + i];
            var y = 544 + i * 41;
            var source = rock.Lunar ? $"MOON #{rock.Id.Value}" : $"#{rock.Id.Value}";
            Control(new(62, y, 392, 36), $"{source}  {ShortMaterial(rock.Material)}  G{rock.Grade}  {rock.Units} T  {Math.Min(rock.TraceRemaining, rock.Units)} TRACE",
                () => Apply(new MarkSeam(sector.Id, rock.Id)), selected: rock.Priority,
                glyph: CommodityMarks[(int)rock.Material], tint: Procedural.Materials[(int)rock.Material]);
        }
        Button(new(62, 765, 98, 35), "PREV", () => seamPage--, seamPage > 0, disabledReason: "ALREADY AT THE FIRST PAGE");
        draw.Center($"{seamPage + 1} / {pages}", new(258, 773), 15, Ink.Text);
        Button(new(356, 765, 98, 35), "NEXT", () => seamPage++, seamPage + 1 < pages, disabledReason: "NO MORE SEAMS");

        Surface(new(495, 254, 448, 578), Ink.Amber);
        Section("MOON DRILL", 516, 280, Ink.Amber, Mark.Mine);
        var installed = campaign.HasDrill(sector.Id);
        StatusTag(!home ? "NO RELAY" : !installed ? "OFFLINE" : sector.Lift == null ? "PASSIVE" : "LIFT",
            new(790, 274, 131, 27), installed && home ? Ink.Mint : Ink.Dim);
        draw.Head(MaterialLabel(spec.Ore), 516, 320, 36, Ink.Text);
        Label($"Trace · {MaterialLabel(spec.Trace)}", 516, 364, Cyan);
        if (home)
        {
            Section("DEPOT", 516, 396, Ink.Text, Mark.Depot);
            Section($"{port!.Stock.Cells} CELLS", 614, 396, Ink.Mint, Mark.Cells);
            Section($"{port.Stock.Silica} SILICA", 759, 396, Ink.Text, Mark.Silica);
        }
        else Label("Requires a Freehold relay here.", 516, 396);
        Label("Passive feed · up to 3 t every 5 s", 516, 427);
        if (installed && home)
        {
            var issue = campaign.DrillPickupIssue(sector.Id);
            Button(new(516, 456, 202, 34), sector.DrillSurfaceMode ? "ROUTE TO DEPOT" : "ROUTE TO SURFACE",
                () => Apply(new SetDrillSurfaceMode(sector.Id, !sector.DrillSurfaceMode)));
            Button(new(728, 456, 193, 34), $"TAKE {sector.DrillSurfaceStock} T",
                () => Apply(new CollectDrillStock(sector.Id)), issue == null, disabledReason: issue);
            Label(sector.DrillSurfaceMode || sector.DrillSurfaceStock > 0
                ? issue ?? "Wellhead in range · load the bin."
                : "Feed routed to the depot.", 516, 499);
        }
        else Button(new(516, 463, 405, 38), $"INSTALL DRILL   {Campaign.MoonDrillCost} CR",
            () => Apply(new InstallMoonDrill(sector.Id)), home && campaign.Credits >= Campaign.MoonDrillCost,
            disabledReason: !home ? "NEEDS A FREEHOLD RELAY IN THIS SECTOR" : $"NEED {Campaign.MoonDrillCost - campaign.Credits:N0} CR MORE");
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
            }, home && !lifting && !late && slots == 0, disabledReason: !home ? "RELAY LOST IN THIS SECTOR" :
                lifting ? $"STILL SURFACING · {wait} S" : late ? $"NEEDS {lift.Tons / 3} T FREE IN THE DEPOT" : $"CLEAR {slots} ROCKS FOR THE CLUSTER");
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
                    () => Apply(new StartLift(sector.Id, deep)), installed && home && port!.Stock.Covers(cost),
                    disabledReason: !home ? "NEEDS A FREEHOLD RELAY IN THIS SECTOR" : !installed ? "INSTALL A MOON DRILL FIRST" :
                        $"DEPOT NEEDS {cost.Cells} CELLS AND {cost.Silica} SILICA");
            }
            LiftButton(false, 674);
            LiftButton(true, 732);
        }

        Surface(new(963, 254, 438, 578), Ink.Mint);
        if (marked is not null)
        {
            var header = new Rectangle(974, 264, 415, 154);
            Illustration(art.Wake, header, 190);
            draw.HorizGradRect(header, Ink.Background, Ink.Alpha(Ink.Background, 55));
            DrawStone(spec.Biome, marked, new(1321, 318), 104);
        }
        Section("FOREMAN", 984, 280, Ink.Mint, Mark.Fleet);
        draw.Head(marked == null ? "No probe placed" : $"Seam #{marked.Id.Value}", 984, 320, 32, Ink.Text);
        Label(marked == null ? "Select a surveyed row to mark it." : $"G{marked.Grade} · {marked.Units} t {ShortMaterial(marked.Material)} · select to clear", 984, 367);
        Label("Matching Mine orders cut here first.", 984, 396);
        TabButton(new(984, 430, 119, 36), "DEEP TAP", () => millPage = MillPage.Tap, true, millPage == MillPage.Tap);
        TabButton(new(1115, 430, 119, 36), "LOG", () => millPage = MillPage.Log, true, millPage == MillPage.Log);
        TabButton(new(1246, 430, 130, 36), "PRESS", () => millPage = MillPage.Press, true, millPage == MillPage.Press);
        if (millPage == MillPage.Press)
        {
            DrawPress();
            return;
        }
        if (millPage == MillPage.Tap)
        {
            DrawTap(sector, marked, home);
            return;
        }
        var ledger = campaign.State.Progress;
        draw.SectionRule(984, 480, 392, "PILOT LOG", Ink.Mint);
        Label($"Hand cut    {ledger.HandMined} t", 984, 506);
        draw.Right($"VAPOR {ledger.Condensed} T", 1376, 506, 15, Cyan);
        draw.Right($"DRONE {ledger.DroneMined} T", 1376, 532, 15, Cyan);
        Label($"Cores split {ledger.CoresSplit}", 984, 532);
        Label($"Residue     {ledger.Residue} t", 984, 558, Ink.Amber);
        draw.SectionRule(984, 598, 392, "CUTTING GUIDE", Cyan);
        Label($"{CutKey} · Bulk cuts rock or skims vapor", 984, 632);
        Label("Aim away from rock to skim fuel ice.", 984, 662);
        Label(controllerActive ? $"{FlightKey(Buttons.DPadLeft)} / {FlightKey(Buttons.DPadRight)} · Change tool" :
            $"{Shortcut(Bind.Skim)} · Force skim    {Shortcut(Bind.Cutter)} · Drone cut", 984, 692);
        Label("Trace samples veins · Strip loses ore", 984, 722);
        Label($"Pulse twice · Hold {BrakeKey} to steady", 984, 752, Cyan);
        Label("Press for fuel · Refine ice for cells", 984, 782);
    }

    private void DrawBeltPlot(Sector sector, Rock? marked)
    {
        var center = new Vector2(258, 447);
        var scope = new Rectangle(62, 363, 392, 166);
        draw.Box(scope, Ink.Inset);
        Illustration(art.Wake, scope, 112);
        DrawGrid(scope, Cyan, 21);
        draw.Glow(center, 196, Ink.Alpha(Cyan, 48));
        for (var step = 0; step < 48; step++)
        {
            var direction = new Vector2(MathF.Cos(step * MathHelper.Pi / 24), MathF.Sin(step * MathHelper.Pi / 24));
            draw.Line(center + direction * (step % 4 == 0 ? 69 : 73), center + direction * 76,
                step % 4 == 0 ? Cyan : Ink.BorderBright, 1.5f);
        }
        foreach (var radius in new[] { 38, 76 }) draw.Circle(center, radius, Ink.Line, 1);
        if (sector.Deposit is { } tap)
            draw.Circle(center + X(tap.Position) * (76f / Campaign.Radius), 12, Ink.Mint, 2, 6);
        if (sector.Port != null) DrawMark(Mark.Station, center, 5, Ink.Dim);
        if (campaign.HasDrill(sector.Id) && (sector.DrillSurfaceMode || sector.DrillSurfaceStock > 0))
        {
            var wellhead = center + X(Campaign.DrillWellhead(sector.Id)) * (76f / Campaign.Radius);
            DrawMark(Mark.Mine, wellhead, 6, Ink.Amber);
            draw.Text("WELLHEAD", 76, 477, 13, Ink.Amber);
        }
        foreach (var rock in sector.Rocks)
        {
            var point = center + X(rock.Position) * (76f / Campaign.Radius);
            var color = rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint;
            if (!rock.Scanned && rock.Material == Material.Ice)
                draw.Rect(point.X - 2, point.Y - 2, 4, 4, Ink.Faint);
            else draw.Circle(point, rock.Scanned ? 3 : 1, color, 2, 8);
            if (rock == marked) draw.Circle(point, 8, Ink.Amber, 2);
        }
        if (sector.Id == campaign.Flagship.Sector)
            DrawMark(Mark.Pilot, center + X(campaign.Flagship.Position) * (76f / Campaign.Radius), 6, Ink.Text);
        Label("BELT", 76, 379, Ink.Dim);
        draw.Text("SQ · FUEL ICE?", 76, 498, 13, Ink.Dim);
        if (marked is null) return;
        draw.Right($"#{marked.Id.Value}", 440, 379, 15, Ink.Amber);
        var target = center + X(marked.Position) * (76f / Campaign.Radius);
        draw.Line(target + new Vector2(9, 0), new(349, target.Y), Ink.Alpha(Ink.Amber, 123));
        draw.Line(new(349, target.Y), new(381, 401), Ink.Alpha(Ink.Amber, 123));
        DrawStone(Catalog.Sector(sector.Id).Biome, marked, new(400, 439), 62);
        draw.CornerBrackets(new(367, 406, 66, 66), Ink.Amber);
    }

    private enum MillPage { Tap, Log, Press }
    private MillPage millPage;

    private void DrawTap(Sector sector, Rock? marked, bool home)
    {
        var site = sector.Deposit;
        void Run(TapAction action) => Apply(new WorkDeposit(sector.Id, site?.Anchor ?? marked!.Id, action));
        if (site == null)
        {
            draw.Head("Below the seam", 984, 497, 30, Ink.Text);
            Label("A bore finds a buried deposit.", 984, 548);
            Label("The extractor runs while you fly.", 984, 578);
            Label("Drain its 12 t bin to the depot.", 984, 608);
            Label("Survey · 1 alloy + 1 cell", 984, 661, Cyan);
            Label(!home ? "Requires a Freehold relay." : marked == null ? "Mark a seam to begin." :
                marked.Bored ? "Spent · mark a fresh seam." : $"Depot · {sector.Port!.Stock.Alloy} alloy · {sector.Port.Stock.Cells} cells", 984, 694);
            Button(new(984, 747, 392, 42), "BORE MARKED SEAM", () => Run(TapAction.Survey), home && marked is { Bored: false },
                disabledReason: !home ? "REQUIRES A FREEHOLD RELAY" : marked is null ? "MARK A SEAM TO BEGIN" : "SEAM SPENT · MARK A FRESH SEAM");
            return;
        }
        Section($"BORE #{site.Anchor.Value} · {ShortMaterial(site.Feed)} · {site.Remaining} T LEFT", 984, 499, Cyan, Mark.Found);
        if (site.Nest)
        {
            draw.Head("Lantern colony", 984, 536, 32, Ink.Mint);
            Label("A nest clings to the inner wall.", 984, 585);
            Label("Leave 6 t in place for 25 data,", 984, 615);
            Label("or scatter the colony for ore.", 984, 645);
            Button(new(984, 695, 392, 40), "PROTECT NEST", () => Run(TapAction.Preserve), home, disabledReason: "RELAY LOST IN THIS SECTOR");
            Button(new(984, 749, 392, 40), "CLEAR NEST", () => Run(TapAction.Clear), home, disabledReason: "RELAY LOST IN THIS SECTOR");
            return;
        }
        var wait = Math.Max(0, (int)Math.Ceiling((site.NextCycle - campaign.State.Tick) / (double)Campaign.TicksPerSecond));
        var status = !home ? "Relay lost" : site.Remaining == 0 ? "Spent" : site.Stored == Deposit.BinSize ? "Bin full" :
            site.Mode == TapMode.Idle ? "Paused" : sector.Port!.Stock.Cells < site.Power ? "Needs cells" : $"{site.Mode} · {wait} s";
        draw.Head(status, 984, 535, 29, Ink.Text);
        draw.Right($"BIN  {site.Stored}/{Deposit.BinSize} T", 1376, 545, 15, Ink.Mint);
        draw.Rect(984, 577, 392, 9, Ink.Line);
        draw.Rect(984, 577, 392f * site.Stored / Deposit.BinSize, 9, Ink.Mint);
        Label("Careful · 4 t / 8 s · 1 cell", 984, 609);
        Label("Rush · 6 t / 4 s · 2 cells · 1 lost", 984, 636, Ink.Amber);
        var ready = home && site.Remaining > 0;
        var tapBlocker = !home ? "RELAY LOST IN THIS SECTOR" : "THIS BORE IS SPENT";
        Button(new(984, 672, 132, 40), "CAREFUL", () => Run(TapAction.Careful), ready, site.Mode == TapMode.Careful, disabledReason: tapBlocker);
        Button(new(1126, 672, 121, 40), "RUSH", () => Run(TapAction.Rush), ready, site.Mode == TapMode.Rush, disabledReason: tapBlocker);
        Button(new(1257, 672, 119, 40), "STOP", () => Run(TapAction.Stop), ready, site.Mode == TapMode.Idle, disabledReason: tapBlocker);
        var room = campaign.AvailableCapacity(sector.Id, false);
        Button(new(984, 749, 392, 40), $"DRAIN TO DEPOT   {room} T FREE", () => Run(TapAction.Collect), home && site.Stored > 0 && room > 0,
            disabledReason: !home ? "RELAY LOST IN THIS SECTOR" : site.Stored == 0 ? "THE BIN IS EMPTY" : "NO FREE DEPOT CAPACITY");
    }

    private void DrawPress()
    {
        var ship = campaign.Flagship;
        var limit = campaign.PressLimit();
        var room = ship.Capacity - ship.Cargo.Total;
        Section($"HOLD {ship.Cargo.Total}/{ship.Capacity} T · SEALED {ship.Packed.Total} T · {ship.Heat:0}% HEAT", 984, 497, Cyan, Mark.Pilot);
        Label($"Sealed cargo · {limit} t limit each · +12 heat", 984, 531);
        var row = 561;
        foreach (var material in new[] { Material.Ore, Material.Ice, Material.Silica })
        {
            var sealedTons = ship.Packed[material];
            var available = campaign.PressableTons(material);
            DrawTrimmed($"{ShortMaterial(material)} {sealedTons} T", 984, row + 7, 114, 13, Ink.Text);
            Button(new(1101, row, 130, 35), $"PRESS {available} T",
                () => Apply(new PressOre(material)), available > 0 && ship.Heat <= 88 && ship.Shipment == null,
                disabledReason: ship.Shipment != null ? "HOLD IS COMMITTED TO A SHIPMENT" : ship.Heat > 88 ? "TOO HOT · COOL BELOW 88%" :
                    $"NO LOOSE {ShortMaterial(material)} TO PRESS");
            Button(new(1241, row, 135, 35), sealedTons > room ? $"FREE {sealedTons - room} T" : "UNPACK",
                () => Apply(new PressOre(material, true)), sealedTons > 0 && sealedTons <= room,
                disabledReason: sealedTons == 0 ? "NOTHING SEALED TO UNPACK" : $"FREE {sealedTons - room} T OF HOLD FIRST");
            row += 39;
        }
        draw.SectionRule(984, 687, 392, $"FUEL ICE · {ship.Cargo.Ice} T LOOSE · TANK {ship.Fuel}/24", Cyan);
        var blocker = campaign.IceFuelBlocker();
        if (ship.Shipment != null) blocker = "Finish your shipment before converting.";
        else if (blocker != null && ship.Cargo.Ice < 2) blocker = "Collect or unpack 2 t of fuel ice.";
        DrawTrimmed(blocker ?? $"Convert 2 t to {campaign.IceFuelYield} fuel · +18 heat", 984, 716, 392, 15, blocker == null ? Ink.Text : Ink.Amber);
        Control(new(984, 747, 212, 40), "CONVERT FUEL ICE", () => Apply(new ReclaimIce()),
            blocker == null, primaryFocus: blocker == null, visible: $"2 T → {campaign.IceFuelYield} FUEL", disabledReason: blocker);
        Control(new(1204, 747, 172, 40), "KEEP IN HOLD", () => Navigate(Deck.Cockpit));
        DrawTrimmed(ship.Fit.Plant == Module.Fractionator ? "Fractionator · double fuel or 1 cell per 2 t" :
            "Fit a fractionator for double fuel or cells.", 984, 797, 392, 13, Ink.Dim);
    }

    private void DrawVapor(Rock rock)
    {
        var center = X(campaign.VaporCenter(rock));
        var tint = Procedural.Materials[(int)Material.Ice];
        var radius = Campaign.CloudRadius;
        var phase = reducedMotion ? 0 : worldTime * .22f;
        draw.Glow(center, radius * 2, Ink.Alpha(tint, 80));
        for (var i = 0; i < 16; i++)
        {
            var angle = i * MathHelper.TwoPi / 16;
            var drift = angle + phase + rock.Id.Value;
            var axis = new Vector2(MathF.Cos(drift), MathF.Sin(drift));
            var point = center + axis * (24 + i * 19 % 60);
            draw.Glow(point, 48, Ink.Alpha(tint, 62));
            draw.Line(point - axis * 4, point + axis * 2, Ink.Alpha(tint, 170), 1.5f);
            draw.Arc(center, radius, angle, .24f, Ink.Alpha(tint, 162), 1.6f, 6);
        }
        // Keep the fuel symbol on the far lip, clear of the ship and the source rock.
        var offset = center - X(rock.Position);
        if (offset.LengthSquared() < 1) return;
        var lip = center + Vector2.Normalize(offset) * radius;
        var badge = new Rectangle((int)lip.X - 13, (int)lip.Y - 13, 26, 26);
        CutFill(badge, 7, Instrument);
        CutOutline(badge, 7, tint);
        DrawMark(Mark.Ice, lip, 9, tint);
    }

    private void DrawScoop(Ship ship, Rock cloud)
    {
        var issue = Campaign.ScoopBlocker(ship);
        Section($"FUEL ICE · {cloud.Units} T LEFT", 1015, 749, Cyan, Mark.Ice);
        DrawTrimmed(issue ?? $"Hold {SkimKey} to skim", 1015, 773, 365, 24, issue == null ? Ink.Mint : Ink.Amber);
        draw.Rect(1015, 810, 366, 9, Ink.Line);
        draw.Rect(1015, 810, 366f * cloud.CondenseTicks / Campaign.TicksPerSecond, 9, Cyan);
        DrawTrimmed($"1 T/S · {ship.Cargo.Ice} T ABOARD · {OperationsKey} FUEL OPTIONS", 1015, 832, 365, 15, Ink.Text);
    }
}
