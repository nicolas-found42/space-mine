using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawTuning()
    {
        var t = Draft.Tune;
        var y = 359;
        void Setting(string label, Enum value, ShipTuning next, string effect, bool enabled = true, string? disabledReason = null)
        {
            Label(label, 62, y + 10);
            Cycler(new(218, y, 195, 36), value.ToString().ToUpperInvariant(),
                () => Draft = Draft with { Tune = next }, enabled, disabledReason: disabledReason);
            DrawTrimmed(effect, 434, y + 10, 532, 15, Ink.Text);
            y += 43;
        }
        Setting("MASS FLOW", t.Drive, t with { Drive = NextEnum(t.Drive) },
            $"Thrust {t.Thrust():P0} with bus · drive heat {t.DriveHeat():P0}");
        Setting("STEERING", t.Steering, t with { Steering = NextEnum(t.Steering) },
            $"Turn limit {t.Turn():P0} · response {t.Slew():P0}");
        Setting("CUTTER OPTICS", t.Cutter, t with { Cutter = NextEnum(t.Cutter) },
            $"Rock {Draft.Cutting(false):P0} · trace {Draft.Cutting(true):P0} · heat {t.CutHeat():P0}");
        Setting("SURVEY", t.Scan, t with { Scan = NextEnum(t.Scan) },
            $"{Draft.ScanRadius()} u · recharge {t.ScanTicks() * Campaign.StepTime:0.00} s · deep needs 4 power");
        Setting("TRACTOR", t.Collector, t with { Collector = NextEnum(t.Collector) },
            $"{Draft.TractorRadius()} u · pull {t.Pull():P0} · wide needs 5 power");
        Setting("PLANT [K]", t.Plant, t with { Plant = NextEnum(t.Plant) }, Draft.Plant is null ?
            "Fit a processing plant to tune production." : t.Plant switch
            {
                Processing.Cold => "1 t per cycle · 7 heat · 3 extra power",
                Processing.Batch => "2 t per cycle · 30 heat · 5 extra power",
                _ => "1 t per cycle · 13 heat"
            }, Draft.Plant is not null, "FIT A PROCESSING PLANT FIRST");
        Setting("POWER [B]", t.Power, t with { Power = NextEnum(t.Power) },
            $"Thrust {t.Thrust():P0} · cut {Draft.Cutting(false):P0} · shield charge {t.Recharge() * Draft.Rigs.Recharge():P0}");
        Setting("HEAT GUARD", t.Shed, t with { Shed = NextEnum(t.Shed) }, t.Shed switch
        {
            HeatGuard.Manual => "No automatic cutoff. F6 controls thermal boosts.",
            HeatGuard.Drive => "At 88% heat throttle falls to quarter power.",
            HeatGuard.Shields => "At 88% heat shield charging pauses.",
            _ => "At 88% heat extraction pauses."
        });
    }

    private bool detailing;

    private void DrawPaint()
    {
        var look = Draft.Paintwork;
        if (detailing) { DrawDetails(look); return; }
        var count = 0;
        void Picker(string title, Enum value, Livery next)
        {
            var x = 62 + count % 2 * 462;
            var y = 365 + count / 2 * 57;
            Label(title, x, y + 11);
            Cycler(new(x + 141, y, 236, 40), value.ToString().ToUpperInvariant(), () => Draft = Draft with { Paintwork = next });
            if (value is Paint pigment)
                draw.Rect(x + 390, y + 6, 27, 27, Procedural.Pigment(pigment, Procedural.Banners[(int)Banner.Freehold]));
            count++;
        }
        Picker("HULL PAINT", look.Hull, look with { Hull = NextEnum(look.Hull) });
        Picker("TRIM", look.Trim, look with { Trim = NextEnum(look.Trim) });
        Picker("EXHAUST", look.Trail, look with { Trail = NextEnum(look.Trail) });
        Picker("FINISH", look.Finish, look with { Finish = NextEnum(look.Finish) });
        Picker("STRIPES", look.Mark, look with { Mark = NextEnum(look.Mark) });
        Picker("EMBLEM", look.Badge, look with { Badge = NextEnum(look.Badge) });
        Picker("PROW", look.Nose, look with { Nose = NextEnum(look.Nose) });
        Picker("VANES", look.Wings, look with { Wings = NextEnum(look.Wings) });
        Picker("NOZZLES", look.Engines, look with { Engines = NextEnum(look.Engines) });
        Button(new(524, 593, 132, 40), "DETAILS", () => detailing = true);
        Button(new(665, 593, 236, 40), "RESET LIVERY", () => Draft = Draft with { Paintwork = default });
        Label(campaign.State.Exploration?.VaneSource is { } found ? $"Salvaged vanes recovered at {campaign.Spec(found).Name}." :
            "Salvaged vanes come from probe sites in Command.", 62, 657);
        Label("Bodywork is cosmetic. Save a design to reuse the colors and silhouette.", 62, 684);
    }

    private void DrawDesigns()
    {
        if (blueprintLab) { DrawBlueprintLab(); return; }
        if (sharing) { DrawExchangeFiles(); return; }
        if (editing is { } id && campaign.FindDoctrine(id) is { } selected) { DrawPackage(selected); return; }
        var stock = Catalog.DefaultFit(mockup.Hull);
        void Recipe(int x, string name, Fitting fit) =>
            Button(new(x, 360, 214, 38), name, () => { Draft = fit; ShowBench(Bench.Parts); });
        Recipe(62, "PROSPECTOR", stock with { Core = Module.FluxCore, Scanner = Module.SurveyArray,
            Tune = new() { Scan = SurveyBand.Deep, Cutter = Optics.Assay } });
        Recipe(291, "ROCK BREAKER", stock with { Beam = Module.DeepBeam, Core = Module.FluxCore,
            Tune = new() { Collector = Tractor.Wide, Cutter = Optics.Fracture } });
        Recipe(520, "PACKET RUNNER", stock with { Drive = Module.VectorDrive, Core = Module.FluxCore,
            Hold = Module.ShieldedRack, Tune = new() { Power = PowerBus.Engines } });
        if (Catalog.Ship(mockup.Hull).SupportsSlot(Slot.Plant))
            Recipe(749, "REFINER", stock with { Core = Module.FluxCore, Hold = Module.ExpandedRack, Plant = Module.Smelter });
        else
            Recipe(749, "ICE SCOUT", stock with { Scanner = Module.SurveyArray, Hold = Module.ExpandedRack,
                Tune = new() { Drive = DriveTrim.Economy, Collector = Tractor.Wide, Scan = SurveyBand.Rapid } });
        var list = (campaign.State.FitDoctrines ?? []).Where(MatchesDesign).ToList();
        var count = list.Count;
        libraryPage = Math.Clamp(libraryPage, 0, Math.Max(0, (count - 1) / 5));
        Button(new(62, 406, 152, 35), "BLUEPRINT LAB", () => blueprintLab = true);
        Button(new(225, 406, 166, 35), hullOnly ? "THIS HULL" : "ALL HULLS", () => { hullOnly = !hullOnly; libraryPage = 0; }, true, hullOnly);
        Cycler(new(401, 406, 176, 35), filter?.ToString().ToUpperInvariant() ?? "ALL TAGS", CycleFilter);
        Button(new(587, 406, 220, 35), search.Length == 0 ? "SEARCH" : Trim(search, 185, 15), () => BeginName(Naming.Search));
        Button(new(817, 406, 147, 35), "CLEAR", ResetLibrary);
        if (count == 0) Label("No matches. Clear filters or save a design with Save As.", 62, 480);
        for (var i = 0; i < 5 && i + libraryPage * 5 < count; i++)
        {
            var design = list[count - 1 - libraryPage * 5 - i];
            var y = 450 + i * 42;
            Label(Trim(design.Name, 248, 15), 62, y + 10, Ink.Text);
            Label(design.Parts == default ? Catalog.Ship(design.Hull).Name : "Part set", 322, y + 10);
            Label(design.Tag.ToString(), 461, y + 10);
            Button(new(563, y, 114, 35), design.Parts == default ? "LOAD" : "OVERLAY", () =>
            {
                if (design.Parts == default) ChangeDraft(design.Hull, design.Fit);
                else if (!Overlay(design.Fit, design.Parts)) return;
                ShowBench(Bench.Parts);
            });
            Button(new(687, y, 119, 35), "USE PAINT", () => Draft = Draft with { Paintwork = design.Fit.Paintwork });
            Button(new(816, y, 148, 35), "MANAGE", () =>
            {
                editing = design.Id;
                selection = design.Parts;
                deleting = null;
            });
        }
        Button(new(62, 668, 135, 35), "NEWER", () => libraryPage--, libraryPage > 0, disabledReason: "ALREADY AT THE NEWEST DESIGNS");
        Button(new(208, 668, 135, 35), "OLDER", () => libraryPage++, (libraryPage + 1) * 5 < count, disabledReason: "NO OLDER DESIGNS");
        Button(new(355, 668, 164, 35), "IMPORT", OpenExchangeFiles);
        Button(new(531, 668, 210, 35), "POD CARRIER", () => LoadIndustrial(LaunchBay.Pod));
        Button(new(753, 668, 211, 35), "ICE COLLECTOR", () => LoadIndustrial(LaunchBay.Collector));
    }

    private void DrawOrders(Ship ship, string? problem)
    {
        var hull = mockup.Hull;
        var port = campaign.At(selectedSector).Port;
        if (orderView == OrderView.Plan) { DrawSupplyPlan(problem); return; }
        if (orderView == OrderView.Service) { DrawService(ship); return; }
        var eligible = campaign.YardGroup(selectedSector, hull);
        if (orderView == OrderView.Roster) { DrawRoster(eligible); return; }
        var group = eligible.Where(id => !excluded.Contains(id)).ToArray();
        var order = new InstallDesign(selectedSector, hull, Draft, group);
        var quote = campaign.QuoteDesign(order);
        draw.Head("Group refit", 62, 357, 29, Ink.Text);
        Button(new(493, 350, 222, 39), "SELECT HULLS", () => orderView = OrderView.Roster, eligible.Length > 0,
            disabledReason: "NO HULLS OF THIS CLASS AT THIS YARD");
        Button(new(726, 350, 238, 39), $"SERVICE FC-{ship.Id.Value:000}", () => orderView = OrderView.Service);
        Label($"{group.Length}/{eligible.Length} hulls selected · {quote.ChangedShips} to change · net {PriceLabel(quote.NetCost)}", 62, 403, Ink.Text);
        DrawTrimmed(string.Join(", ", group.Select(id => $"FC-{id.Value:000} {campaign.Find(id)!.Name}")), 62, 434, 900, 15, Ink.Dim);
        DrawTrimmed(quote.Blocker ?? "Applies all parts, paint and tuning. Undo per ship.", 62, 476, 617, 15,
            quote.Blocker == null ? Ink.Dim : Ink.Amber);
        Button(new(706, 464, 258, 41), $"REFIT GROUP · {quote.ChangedShips}", () => Apply(order), quote.Blocker is null,
            disabledReason: quote.Blocker);
        draw.Rect(62, 521, 901, 1, Ink.Line);
        draw.Head("New construction", 62, 537, 29, Ink.Text);
        Button(new(706, 532, 258, 39), "BATCH SUPPLIES", () => orderView = OrderView.Plan, port != null,
            disabledReason: "SELECT A SECTOR WITH A PORT");
        var price = Campaign.DesignPrice(hull, Draft);
        var materials = campaign.QuoteHullInputs(hull, Draft);
        Label($"{price:N0} cr, {materials.Alloy} t alloy and {materials.Cells} t cells each. Hulls are funded one at a time.", 62, 584);
        var yard = port is not null && port.Has(Facility.Shipyard) && (port.Owner == Banner.Freehold ||
            campaign.IsHostedYard(selectedSector) && campaign.Flagship.Docked && campaign.Flagship.Sector == selectedSector);
        var issue = problem ?? (!yard ? "Select your yard or dock at a host yard." : port!.Build is { } project ? DescribeWorkshopBuild(project) :
            hull == Hull.Frigate && port.Level < 2 || hull == Hull.Capital && port.Level < 3 ? "Upgrade the yard first." : null);
        Button(new(62, 616, 62, 41), "-", () => copies--, copies > 1, disabledReason: "AT LEAST ONE SHIP");
        draw.Center(copies == 1 ? "1 SHIP" : $"{copies} SHIPS", new(180, 629), 15, Ink.Text);
        Button(new(237, 616, 62, 41), "+", () => copies++, copies < 10, disabledReason: "AT MOST TEN SHIPS PER ORDER");
        Label($"TOTAL {price * copies:N0} CR", 337, 629, Ink.Text);
        Button(new(706, 616, 258, 41), $"QUEUE {copies} AT YARD", () =>
        {
            if (Apply(new BuildDesign(selectedSector, hull, Draft, copies)).Ok) service = ServicePage.Shipyard;
        }, issue is null, disabledReason: issue);
        DrawTrimmed(issue ?? (price <= campaign.Credits && materials.Alloy <= port!.Stock.Alloy && materials.Cells <= port.Stock.Cells
            ? "The depot and treasury cover the first hull." : $"First hull still needs {Math.Max(0, price - campaign.Credits):N0} cr, " +
            $"{Math.Max(0, materials.Alloy - port!.Stock.Alloy)} t alloy and {Math.Max(0, materials.Cells - port.Stock.Cells)} t cells."),
            62, 678, 896, 15, issue == null ? Ink.Dim : Ink.Amber);
    }
}
