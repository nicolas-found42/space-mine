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
        var work = Campaign.SpallProgress(rock);
        var center = new Vector2(1073, 802);
        draw.Circle(center, 46, Ink.Line, 8);
        draw.Arc(center, 46, -MathHelper.PiOver2, MathF.Tau * work, Ink.Amber, 8);
        draw.Center($"{work:0%}", center - new Vector2(0, 13), 22, Ink.Text);
        Topic("EXTRACTING", 1150, 754, width: 231);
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
        Topic($"G{rock.Grade} · {rock.Units} T {ShortMaterial(rock.Material)}", 1015, 747, width: 190);
        draw.Right($"CORE {Campaign.CoreYield(rock)} T · {Math.Min(rock.Units, rock.TraceRemaining)} TRACE", 1381, 747, 14, Ink.Dim);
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
                mining?.Job == MiningJob.Extracting ? $"{tool}   {Campaign.SpallProgress(rock):0%} to next ton" :
                $"Hold {CutKey} · {tool}";
            if (mining?.Job == MiningJob.Extracting && campaign.Flagship.Heat < 80)
            {
                var work = $"Hold {HeldToolKey}   /   {Campaign.SpallProgress(rock):0%} to next ton";
                draw.Head(work, 1015, 769, TextSizeInside(draw.Display, work, 30, 365, 33), Ink.Mint);
            }
            else DrawTrimmed(label, 1015, 775, 365, 21, Ink.Text);
            var fraction = Campaign.SpallProgress(rock);
            Meter(1015, 805, 366, 8, fraction, Ink.Amber);
            var toolHint = controllerActive
                ? $"{FlightKey(Buttons.DPadLeft)}/{FlightKey(Buttons.DPadRight)} tool · {BrakeKey} brake"
                : $"{BrakeKey} brake · Fly close to collect cargo";
            DrawTrimmed(toolHint, 1015, 820, 365, 14, Ink.Dim);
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
        var spec = campaign.Spec(selectedSector);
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
        Surface(new(41, 254, 434, 578));
        Button(new(62, 275, 52, 34), "<", () => Browse(-1));
        Button(new(402, 275, 52, 34), ">", () => Browse(1));
        draw.Center(spec.Name.ToUpperInvariant(), new(258, 282), 17, Ink.Text);
        var seams = sector.Rocks.Where(r => r.Scanned).OrderByDescending(r => r.Lunar).ToArray();
        var pages = Math.Max(1, (seams.Length + 4) / 5);
        seamPage = Math.Clamp(seamPage, 0, pages - 1);
        var marked = Array.Find(seams, r => r.Priority);
        Fact(62, 332, 392, $"Surveyed {seams.Length} of {sector.Rocks.Count}", $"{seams.Sum(r => r.Units)} t known");
        DrawBeltPlot(sector, marked);
        if (seams.Length == 0) Label(sector.Id == campaign.Flagship.Sector ? $"Press {ScanKey} in flight to survey." : $"Fly here and press {ScanKey} to survey.", 76, 606);
        for (var i = 0; i < 5 && seamPage * 5 + i < seams.Length; i++)
        {
            var rock = seams[seamPage * 5 + i];
            var y = 544 + i * 41;
            var source = rock.Lunar ? $"MOON #{rock.Id.Value}" : $"#{rock.Id.Value}";
            var row = new Rectangle(62, y, 392, 36);
            var trace = Math.Min(rock.TraceRemaining, rock.Units);
            Control(row, $"{source}  {ShortMaterial(rock.Material)}  G{rock.Grade}  {rock.Units} T  {trace} TRACE",
                () => Apply(new MarkSeam(sector.Id, rock.Id)), selected: rock.Priority, style: ControlStyle.Item, visible: "");
            if (rock.Priority)
            {
                Fill(row, Ink.Select);
                Frame(row, Ink.Amber);
            }
            else draw.Rect(row.X, row.Bottom + 2, row.Width, 1, Ink.Line);
            Dot(new(row.X + 14, row.Center.Y), 4, Procedural.Materials[(int)rock.Material]);
            draw.Text(source, row.X + 28, y + 9, 15, Ink.Text);
            draw.Text(ShortMaterial(rock.Material), row.X + 136, y + 9, 15, Ink.Text);
            draw.Text($"G{rock.Grade}", row.X + 214, y + 9, 15, Ink.Dim);
            draw.Right($"{rock.Units} T", row.X + 296, y + 9, 15, Ink.Text);
            draw.Right($"{trace} TRACE", row.Right - 10, y + 9, 15, Ink.Dim);
        }
        Button(new(62, 765, 98, 35), "PREV", () => seamPage--, seamPage > 0, disabledReason: "ALREADY AT THE FIRST PAGE");
        draw.Center($"{seamPage + 1} / {pages}", new(258, 773), 15, Ink.Text);
        Button(new(356, 765, 98, 35), "NEXT", () => seamPage++, seamPage + 1 < pages, disabledReason: "NO MORE SEAMS");

        Surface(new(495, 254, 448, 578));
        Section("MOON DRILL", 516, 280);
        var installed = campaign.HasDrill(sector.Id);
        StatusTag(!home ? "NO RELAY" : !installed ? "NOT INSTALLED" : sector.Lift == null ? "FEEDING" : "LIFTING", new(790, 274, 131, 27), installed && home ? Ink.Mint : Ink.Dim, 1);
        Fact(516, 320, 405, "Ore", MaterialLabel(spec.Ore));
        Fact(516, 347, 405, "Trace", MaterialLabel(spec.Trace));
        Fact(516, 374, 405, "Passive feed", "Up to 3 t every 5 s");
        if (home) Fact(516, 401, 405, "Depot", $"{Counted(port!.Stock.Cells, "cell")} · {port.Stock.Silica} silica");
        else Fact(516, 401, 405, "Depot", "Needs a Freehold relay", Ink.Amber);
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
        else Button(new(516, 463, 405, 38), $"INSTALL DRILL · {Campaign.MoonDrillCost} CR",
            () => Apply(new InstallMoonDrill(sector.Id)), home && campaign.Credits >= Campaign.MoonDrillCost,
            disabledReason: !home ? "NEEDS A FREEHOLD RELAY IN THIS SECTOR" : $"NEED {Campaign.MoonDrillCost - campaign.Credits:N0} CR MORE");
        draw.Rect(516, 530, 405, 1, Ink.Line);
        Section("LUNAR LIFT", 516, 546);
        if (sector.Lift is { } lift)
        {
            var tick = campaign.State.Tick;
            var lifting = tick < lift.Ready;
            var late = tick >= lift.Deadline;
            var wait = (int)Math.Ceiling(((lifting ? lift.Ready : lift.Deadline) - tick) / (double)Campaign.TicksPerSecond);
            var slots = Campaign.MissingSlots(sector, lift);
            draw.Head(late ? "Trap waiting for room" : lifting ? $"Surfacing in {wait} s" : $"Open within {wait} s", 516, 580, 26, Ink.Text);
            var fraction = lifting ? (float)(tick - lift.Started) / (lift.Ready - lift.Started) : (float)(lift.Deadline - tick) / (lift.Deadline - lift.Ready);
            Meter(516, 618, 405, 4, fraction, lifting ? Ink.Dim : Ink.Mint);
            Label($"{Counted(lift.Pieces, "seam")} · {lift.Tons} t · feed paused", 516, 636);
            Label(late ? $"Needs {lift.Tons / 3} t free in depot" : slots > 0 ? $"Clear {Counted(slots, "rock")} for the cluster" :
                $"Missed window · trap keeps {lift.Tons / 3} t", 516, 664, late || slots > 0 ? Ink.Amber : Ink.Dim);
            Control(new(516, 732, 405, 46), "OPEN INTO BELT", () =>
            {
                if (Apply(new OpenLift(sector.Id)).Ok) seamPage = 0;
            }, home && !lifting && !late && slots == 0, style: ControlStyle.Primary, disabledReason: !home ? "RELAY LOST IN THIS SECTOR" :
                lifting ? $"STILL SURFACING · {wait} S" : late ? $"NEEDS {lift.Tons / 3} T FREE IN THE DEPOT" : $"CLEAR {slots} ROCKS FOR THE CLUSTER");
        }
        else
        {
            DrawGuideParagraph("A lift pauses the passive feed and raises a cluster of seams. Open it within 30 s, or the trap keeps only one third.",
                516, 580, 405, 15, Ink.Dim);
            void LiftButton(bool deep, int y)
            {
                var offer = new MoonLift(0, deep);
                var cost = MoonLift.Cost(deep);
                Button(new(516, y, 405, 42), $"LIFT {offer.Tons} T IN {offer.Seconds} S · {cost.Cells} CELLS, {cost.Silica} SILICA",
                    () => Apply(new StartLift(sector.Id, deep)), installed && home && port!.Stock.Covers(cost),
                    disabledReason: !home ? "NEEDS A FREEHOLD RELAY IN THIS SECTOR" : !installed ? "INSTALL A MOON DRILL FIRST" :
                        $"DEPOT NEEDS {cost.Cells} CELLS AND {cost.Silica} SILICA");
            }
            LiftButton(false, 674);
            LiftButton(true, 732);
        }

        Surface(new(963, 254, 438, 578));
        if (marked is not null) DrawStone(spec.Biome, marked, new(1332, 328), 84);
        Section("FOREMAN", 984, 280);
        draw.Head(marked == null ? "No seam marked" : $"Seam #{marked.Id.Value}", 984, 312, 28, Ink.Text);
        Label(marked == null ? "Select a surveyed seam to mark it." : $"G{marked.Grade} · {marked.Units} t {ShortMaterial(marked.Material)}", 984, 354, Ink.Text);
        Label(marked == null ? "Crews on matching Mine orders cut it first." : "Crews on matching Mine orders cut here first.", 984, 382);
        TabButton(new(984, 430, 119, 36), "DEEP TAP", () => millPage = MillPage.Tap, true, millPage == MillPage.Tap);
        TabButton(new(1115, 430, 119, 36), "LOG", () => millPage = MillPage.Log, true, millPage == MillPage.Log);
        TabButton(new(1246, 430, 130, 36), "PRESS", () => millPage = MillPage.Press, true, millPage == MillPage.Press);
        draw.Rect(984, 466, 392, 1, Ink.Line);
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
        Fact(984, 488, 392, "Cut by hand", $"{ledger.HandMined} t");
        Fact(984, 514, 392, "Vapor skimmed", $"{ledger.Condensed} t");
        Fact(984, 540, 392, "Cut by drone", $"{ledger.DroneMined} t");
        Fact(984, 566, 392, "Cores split", $"{ledger.CoresSplit}");
        Fact(984, 592, 392, "Lost to residue", $"{ledger.Residue} t");
        draw.Rect(984, 624, 392, 1, Ink.Line);
        Section("CUTTING GUIDE", 984, 642);
        Fact(984, 674, 392, "Bulk cut, or skim fuel ice away from rock", CutKey);
        if (controllerActive)
            Fact(984, 700, 392, "Change tool", $"{FlightKey(Buttons.DPadLeft)} {FlightKey(Buttons.DPadRight)}");
        else
        {
            Fact(984, 700, 392, "Force skim", Shortcut(Bind.Skim));
            Fact(984, 726, 392, "Send the drone to cut", Shortcut(Bind.Cutter));
        }
        Fact(984, 752, 392, "Hold to steady a pulse", BrakeKey);
        Label("Trace samples veins. Strip is fast but loses ore.", 984, 784);
    }

    private void DrawBeltPlot(Sector sector, Rock? marked)
    {
        const float radius = 72;
        var center = new Vector2(258, 446);
        Fill(new(62, 363, 392, 166), Ink.Inset);
        Vector2 At(System.Numerics.Vector2 position) => center + X(position) * (radius / Campaign.Radius);
        draw.Circle(center, radius, Ink.Line, 1);
        if (sector.Deposit is { } tap) draw.Circle(At(tap.Position), 10, Ink.Mint, 1.5f, 24);
        if (sector.Port != null) DrawMark(Mark.Station, center, 5, Ink.Dim);
        if (campaign.HasDrill(sector.Id) && (sector.DrillSurfaceMode || sector.DrillSurfaceStock > 0))
        {
            var wellhead = At(Campaign.DrillWellhead(sector.Id));
            DrawMark(Mark.Mine, wellhead, 6, Ink.Text);
            draw.Text("WELLHEAD", 76, 374, 13, Ink.Dim);
            DrawMark(Mark.Mine, new(148, 382), 5, Ink.Dim);
        }
        foreach (var rock in sector.Rocks)
        {
            var point = At(rock.Position);
            var color = rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint;
            if (!rock.Scanned && rock.Material == Material.Ice)
                draw.Rect(point.X - 2, point.Y - 2, 4, 4, Ink.Faint);
            else Dot(point, rock.Scanned ? 3 : 1.5f, color);
        }
        if (sector.Id == campaign.Flagship.Sector) DrawMark(Mark.Pilot, At(campaign.Flagship.Position), 6, Ink.Text);
        draw.Rect(76, 512, 4, 4, Ink.Faint);
        draw.Text("Likely fuel ice", 86, 505, 13, Ink.Dim);
        if (marked is null) return;
        var target = At(marked.Position);
        draw.Circle(target, 9, Ink.Amber, 2);
        draw.Right($"#{marked.Id.Value}", 440, 374, 15, Ink.Text);
    }

    private enum MillPage { Tap, Log, Press }
    private MillPage millPage;

    private void DrawTap(Sector sector, Rock? marked, bool home)
    {
        var site = sector.Deposit;
        void Run(TapAction action) => Apply(new WorkDeposit(sector.Id, site?.Anchor ?? marked!.Id, action));
        if (site == null)
        {
            draw.Head("Below the seam", 984, 490, 24, Ink.Text);
            DrawGuideParagraph("A bore finds a buried deposit. Its extractor runs while you fly. Drain the 12 t bin to the depot.",
                984, 528, 392, 15, Ink.Dim);
            Fact(984, 616, 392, "Cost", "1 alloy + 1 cell");
            if (home) Fact(984, 641, 392, "Depot", $"{sector.Port!.Stock.Alloy} alloy · {Counted(sector.Port.Stock.Cells, "cell")}");
            if (!home || marked is not { Bored: false })
                Label(!home ? "Needs a Freehold relay." : marked == null ? "Mark a seam to begin." : "This seam is spent. Mark a fresh one.", 984, 720, Ink.Amber);
            Button(new(984, 747, 392, 42), "BORE MARKED SEAM", () => Run(TapAction.Survey), home && marked is { Bored: false },
                disabledReason: !home ? "REQUIRES A FREEHOLD RELAY" : marked is null ? "MARK A SEAM TO BEGIN" : "SEAM SPENT · MARK A FRESH SEAM");
            return;
        }
        Fact(984, 490, 392, $"Bore #{site.Anchor.Value} · {MaterialLabel(site.Feed)}", $"{site.Remaining} t left");
        if (site.Nest)
        {
            draw.Head("Lantern colony", 984, 530, 26, Ink.Text);
            DrawGuideParagraph("A nest clings to the inner wall. Leave 6 t in place for 25 data, or scatter the colony for ore.",
                984, 574, 392, 15, Ink.Dim);
            Button(new(984, 695, 392, 40), "PROTECT NEST", () => Run(TapAction.Preserve), home, disabledReason: "RELAY LOST IN THIS SECTOR");
            Button(new(984, 749, 392, 40), "CLEAR NEST", () => Run(TapAction.Clear), home, disabledReason: "RELAY LOST IN THIS SECTOR");
            return;
        }
        var wait = Math.Max(0, (int)Math.Ceiling((site.NextCycle - campaign.State.Tick) / (double)Campaign.TicksPerSecond));
        var status = !home ? "Relay lost" : site.Remaining == 0 ? "Spent" : site.Stored == Deposit.BinSize ? "Bin full" :
            site.Mode == TapMode.Idle ? "Paused" : sector.Port!.Stock.Cells < site.Power ? "Needs cells" : $"{site.Mode} · {wait} s";
        draw.Head(status, 984, 528, 26, Ink.Text);
        draw.Right($"BIN {site.Stored}/{Deposit.BinSize} T", 1376, 537, 15, Ink.Text);
        Meter(984, 570, 392, 4, site.Stored / (float)Deposit.BinSize, Ink.Dim);
        Fact(984, 596, 392, "Careful", "4 t in 8 s · 1 cell");
        Fact(984, 623, 392, "Rush", "6 t in 4 s · 2 cells · 1 t lost");
        var ready = home && site.Remaining > 0;
        var tapBlocker = !home ? "RELAY LOST IN THIS SECTOR" : "THIS BORE IS SPENT";
        Button(new(984, 672, 132, 40), "CAREFUL", () => Run(TapAction.Careful), ready, site.Mode == TapMode.Careful, disabledReason: tapBlocker);
        Button(new(1126, 672, 121, 40), "RUSH", () => Run(TapAction.Rush), ready, site.Mode == TapMode.Rush, disabledReason: tapBlocker);
        Button(new(1257, 672, 119, 40), "STOP", () => Run(TapAction.Stop), ready, site.Mode == TapMode.Idle, disabledReason: tapBlocker);
        var room = campaign.AvailableCapacity(sector.Id, false);
        Button(new(984, 749, 392, 40), $"DRAIN TO DEPOT · {room} T FREE", () => Run(TapAction.Collect), home && site.Stored > 0 && room > 0,
            disabledReason: !home ? "RELAY LOST IN THIS SECTOR" : site.Stored == 0 ? "THE BIN IS EMPTY" : "NO FREE DEPOT CAPACITY");
    }

    private void DrawPress()
    {
        var ship = campaign.Flagship;
        var limit = campaign.PressLimit();
        var room = ship.Capacity - ship.Cargo.Total;
        Fact(984, 488, 392, $"Hold {ship.Cargo.Total}/{ship.Capacity} t · {ship.Packed.Total} t sealed", $"{ship.Heat:0}% heat", ship.Heat > 88 ? Ink.Red : Ink.Text);
        Label($"Pressing seals up to {limit} t of each cargo. +12 heat.", 984, 520);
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
        draw.Rect(984, 684, 392, 1, Ink.Line);
        Fact(984, 694, 392, $"Fuel ice · {ship.Cargo.Ice} t loose", $"Tank {ship.Fuel}/24");
        var blocker = campaign.IceFuelBlocker();
        if (ship.Shipment != null) blocker = "Finish your shipment before converting.";
        else if (blocker != null && ship.Cargo.Ice < 2) blocker = "Collect or unpack 2 t of fuel ice.";
        DrawTrimmed(blocker ?? $"Convert 2 t to {campaign.IceFuelYield} fuel · +18 heat", 984, 720, 392, 15, blocker == null ? Ink.Text : Ink.Amber);
        Control(new(984, 747, 212, 40), "CONVERT FUEL ICE", () => Apply(new ReclaimIce()),
            blocker == null, style: ControlStyle.Primary, primaryFocus: blocker == null, visible: $"2 T → {campaign.IceFuelYield} FUEL", disabledReason: blocker);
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
        Fill(badge, Instrument);
        Frame(badge, tint);
        DrawMark(Mark.Ice, lip, 9, tint);
    }

    private void DrawScoop(Ship ship, Rock cloud)
    {
        var issue = Campaign.ScoopBlocker(ship);
        Topic($"FUEL ICE · {cloud.Units} T LEFT", 1015, 747);
        DrawTrimmed(issue ?? $"Hold {SkimKey} to skim", 1015, 773, 365, 24, issue == null ? Ink.Mint : Ink.Amber);
        draw.Rect(1015, 810, 366, 9, Ink.Line);
        draw.Rect(1015, 810, 366f * cloud.CondenseTicks / Campaign.TicksPerSecond, 9, Ink.Amber);
        var fuel = $"1 T/S · {ship.Cargo.Ice} T · {OperationsKey} FUEL OPTIONS";
        draw.Text(fuel, 1015, 832, TextSizeInside(draw.Body, fuel, 15, 365, 20), Ink.Text);
    }
}
