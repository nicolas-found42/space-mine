using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum Bench { Parts, Tuning, Livery, Library, Orders, Trial, Crew, Rigs, Ghost }
    private enum Naming { Ship, Design, Rename, Package, Search, Publisher }
    private Bench bench;
    private bool cargoPage, framePage, handlingStats, layoutPage;
    private Ship? workshopShip;
    private readonly Ship mockup = new() { Banner = Banner.Freehold };
    private Fitting Draft { get => mockup.Fit; set => ChangeDraft(mockup.Hull, value); }
    private readonly record struct Sketch(Hull Hull, Fitting Fit);
    private readonly List<Sketch> history = [];
    private int revision;
    private string? nextPart;

    private void ChangeDraft(Hull hull, Fitting fit)
    {
        if (mockup.Hull == hull && Draft == fit) return;
        history.RemoveRange(revision + 1, history.Count - revision - 1);
        if (history.Count == 64) history.RemoveAt(0);
        history.Add(new(hull, fit));
        ReviewSketch(history.Count - 1);
    }

    private void ReviewSketch(int index)
    {
        revision = index;
        (mockup.Hull, mockup.Fit) = history[revision];
        paletteOrder = null;
        deleting = null;
    }

    private int libraryPage, copies = 1;
    private FitDoctrineId? deleting;
    private Naming? naming;
    private string lettering = "";

    private void StartDesign(Ship ship)
    {
        if (workshopShip == ship) return;
        paletteOrder = null;
        workshopShip = ship;
        detailing = cargoPage = framePage = handlingStats = layoutPage = sectionsPage = ghostDoctrine = false;
        if (portraitConsole) FitViewport();
        ResetLibrary();
        excluded.Clear();
        orderView = OrderView.Summary;
        history.Clear();
        history.Add(new(ship.Hull, ship.Fit));
        ReviewSketch(0);
        pinned = null;
        copies = 1;
        libraryPage = 0;
        bench = Bench.Parts;
        deleting = null;
        focus = -1;
    }

    private void EndDesign()
    {
        workshopShip = null;
        if (portraitConsole) FitViewport();
        naming = null;
        focus = -1;
    }

    private void BeginName(Naming field)
    {
        nameCharacter = 0;
        naming = field;
        lettering = field == Naming.Search ? search : "";
    }

    private void TypeLetter(char c)
    {
        if (naming is null || c is < ' ' or > '~' || lettering.Length >= (naming == Naming.Ship ? 22 : 32)) return;
        lettering += c;
    }

    private void EditName(KeyboardState keyboard)
    {
        bool Press(Keys key) => keyboard.IsKeyDown(key) && lastKeyboard.IsKeyUp(key);
        if (Press(Keys.Escape)) naming = null;
        else if (Press(Keys.Back) && lettering.Length > 0) lettering = lettering[..^1];
        else if (Press(Keys.Enter) && naming == Naming.Search)
        {
            search = lettering.Trim();
            libraryPage = 0;
            naming = null;
        }
        else if (Press(Keys.Enter) && !string.IsNullOrWhiteSpace(lettering) && workshopShip is { } ship)
        {
            if (naming == Naming.Ship)
            {
                if (Apply(new RenameShip(ship.Id, lettering)).Ok) naming = null;
            }
            else if (naming == Naming.Rename && editing is { } id && campaign.FindDoctrine(id) is { } entry)
            {
                if (Apply(new CatalogDesign(id, lettering, entry.Tag)).Ok) naming = null;
            }
            else if (naming == Naming.Publisher && editing is { } listingId && campaign.FindDoctrine(listingId) is { } listing)
            {
                if (PublishBlueprint(listing, lettering.Trim())) naming = null;
            }
            else if (naming == Naming.Package && editing is { } source && campaign.FindDoctrine(source) is { } origin)
            {
                if (Apply(new SaveFitDoctrine(lettering, origin.Hull, origin.Fit, origin.Tag, selection)).Ok)
                {
                    naming = null;
                    ResetLibrary();
                }
            }
            else if (naming == Naming.Design && Apply(new SaveFitDoctrine(lettering, mockup.Hull, Draft)).Ok)
            {
                naming = null;
                ResetLibrary();
                ShowBench(Bench.Library);
            }
        }
    }

    private void ShowBench(Bench page)
    {
        paletteOrder = null;
        deleting = null;
        cargoPage = framePage = layoutPage = sectionsPage = false;
        ghostDoctrine = false;
        editing = null;
        sharing = blueprintLab = communityListings = false;
        orderView = OrderView.Summary;
        bench = page;
    }

    private void DrawWorkshop(Ship ship)
    {
        var hull = mockup.Hull;
        var current = ship.Hull == hull ? ship.Fit : Catalog.DefaultFit(hull);
        mockup.Cargo = ship.Hull == hull ? ship.Cargo : default;
        var x = 60;
        foreach (var page in Enum.GetValues<Bench>().Where(page => page != Bench.Ghost))
        {
            TabButton(new(x, 242, 94, 40), page.ToString().ToUpperInvariant(), () => ShowBench(page), true, page == bench);
            x += 101;
        }
        draw.Rect(62, 282, 903, 1, Ink.Line);
        Button(new(868, 242, 97, 40), "CLOSE", EndDesign);
        draw.Head(Catalog.Ship(hull).Name, 61, 293, 30, Ink.Text);
        Button(new(337, 292, 145, 34), "NEXT HULL", () =>
        {
            var next = NextEnum(hull);
            ChangeDraft(next, Catalog.DefaultFit(next));
        });
        Button(new(492, 292, 135, 34), "FACTORY", () => Draft = Catalog.DefaultFit(hull));
        Button(new(637, 292, 155, 34), "MY SHIP", () => ChangeDraft(ship.Hull, ship.Fit));
        Button(new(802, 292, 163, 34), "RENAME SHIP", () => BeginName(Naming.Ship), hull == ship.Hull,
            disabledReason: "PREVIEWING ANOTHER HULL · RETURN TO MY SHIP");

        var problem = campaign.WorkshopBlocker(hull, Draft);
        if (naming is { } field)
        {
            draw.Head(field switch
            {
                Naming.Ship => $"Name vessel FC-{ship.Id.Value:000}",
                Naming.Rename => "Rename saved design",
                Naming.Package => "Save selected parts",
                Naming.Search => "Search design names",
                Naming.Publisher => "Publish blueprint under author name",
                _ => "Save new design"
            }, 62, 400, 36, Ink.Text);
            Label(field == Naming.Ship ? "Up to 22 characters" : "Up to 32 characters", 62, 465);
            Fill(new(62, 494, 903, 48), Ink.Inset);
            Frame(new(62, 494, 903, 48), Ink.Amber);
            draw.Text(lettering + "_", 78, 507, 18, Ink.Text);
            if (controllerActive)
            {
                var selected = ControllerAlphabet[nameCharacter];
                Label($"D-pad selects · Up or Down skips ten · X adds [ {(selected == ' ' ? "SPACE" : selected.ToString())} ]", 62, 566, Ink.Text);
                Label("Y erases · A confirms · B cancels", 62, 594);
            }
            else Label("Enter confirms · Backspace erases · Esc cancels", 62, 566);
            return;
        }

        nextPart = null;
        switch (bench)
        {
            case Bench.Rigs: DrawRigs(); break;
            case Bench.Crew: DrawCrewPlan(); break;
            case Bench.Trial: DrawTrial(current); break;
            case Bench.Ghost: DrawGhostFit(ship); break;
            case Bench.Parts:
                if (cargoPage) DrawCargoGear(ship);
                else if (layoutPage) DrawHullLayout();
                else if (sectionsPage) DrawHullSections();
                else if (framePage) DrawFrame();
                else DrawDraftParts(current);
                break;
            case Bench.Tuning: DrawTuning(); break;
            case Bench.Livery: DrawPaint(); break;
            case Bench.Library: DrawDesigns(); break;
            case Bench.Orders: DrawOrders(ship, problem); break;
        }

        var single = new InstallDesign(selectedSector, hull, Draft, [ship.Id]);
        var quote = campaign.QuoteDesign(single);
        var blocker = problem ?? (hull == ship.Hull ? quote.Blocker : "Preview hull · use Orders to build or refit a group.");
        draw.Rect(62, 714, 900, 1, Ink.Line);
        DrawTrimmed(problem ?? nextPart ?? blocker ?? "Ready to install · full part exchange credit. No charge for tuning or paint.", 62, 731, 900, 15,
            problem != null ? Ink.Red : nextPart != null ? Ink.Text : blocker != null ? Ink.Amber : Ink.Mint);
        var designBlocker = Campaign.DesignBlocker(hull, Draft);
        Button(new(62, 770, 192, 41), "SAVE AS", () => BeginName(Naming.Design), designBlocker is null, disabledReason: designBlocker);
        Button(new(265, 770, 222, 41), $"UNDO FC-{ship.Id.Value:000}", () =>
        {
            if (Apply(new UndoRefit(ship.Id)).Ok) Draft = ship.Fit;
        }, ship.Hull == hull && campaign.CanUndoRefit(ship.Id) && selectedSector == ship.Sector,
            disabledReason: ship.Hull != hull ? "PREVIEWING ANOTHER HULL" : selectedSector != ship.Sector ? "SELECT THE SHIP'S YARD" :
                "NO REFIT TO UNDO");
        Button(new(498, 770, 207, 41), "SELECT SHIP", () => Navigate(Deck.Fleet));
        if (hull == ship.Hull)
        {
            var cost = Campaign.DesignDelta(current, Draft).NetCost;
            Control(new(716, 770, 249, 41), $"FIT FC-{ship.Id.Value:000} · {PriceLabel(cost)}", () => Apply(single),
                blocker is null, style: ControlStyle.Primary, disabledReason: blocker);
        }
        else
        {
            Button(new(716, 770, 249, 41), $"ORDERS · {Campaign.DesignPrice(hull, Draft):N0} CR", () => ShowBench(Bench.Orders), bench != Bench.Orders,
                disabledReason: "ORDERS ARE OPEN");
        }
    }

    private static string PriceLabel(int amount) => amount < 0 ? $"+{-amount:N0} CR" : $"{amount:N0} CR";

    private void DrawDraftParts(Fitting current)
    {
        Label("SOCKET", 62, 354);
        Label("REFERENCE", 189, 354);
        Label("DRAFT", 415, 354);
        Button(new(566, 338, 204, 34), "FRAME MATERIALS", () => { framePage = handlingStats = true; });
        Button(new(780, 338, 185, 34), "CARGO SYSTEMS", () => cargoPage = true);
        var y = 380;
        foreach (var socket in Catalog.Slots)
        {
            var before = current.At(socket);
            var after = Draft.At(socket);
            var supported = Catalog.Ship(mockup.Hull).SupportsSlot(socket);
            var changed = before != after;
            var cost = (after is { } next ? Catalog.Part(next).Price : 0) - (before is { } old ? Catalog.Part(old).Price : 0);
            Label(socket.ToString().ToUpperInvariant(), 62, y + 10, Ink.Text);
            Label(before is { } part ? Catalog.Part(part).Name : "Empty", 189, y + 10);
            var label = !supported ? "NO SOCKET" : after is { } module ? Catalog.Part(module).Name.ToUpperInvariant() : "EMPTY";
            var button = new Rectangle(413, y, 330, 35);
            Cycler(button, label, () => Draft = NextPart(socket), supported, changed, disabledReason: "THIS HULL HAS NO SOCKET HERE");
            if (supported && (button.Contains(cursor.ToPoint()) || nextPart == null && HasKeyboardFocus(button, label)))
            {
                var candidate = NextPart(socket);
                var partName = candidate.At(socket) is { } id ? Catalog.Part(id).Name : "Empty";
                var delta = Campaign.DesignDelta(Draft, candidate);
                var watts = Catalog.Draw(candidate);
                var capacity = Catalog.CoreCapacity(candidate);
                nextPart = $"NEXT · {partName}   /   {watts}/{capacity} PWR   /   {Catalog.Mass(mockup.Hull, candidate)} T DRY   /   " +
                    $"{delta.NetCost:+#,0;-#,0;0} CR" + (watts > capacity ? $"   /   SHORT {watts - capacity} PWR" : "");
            }
            draw.Right(changed ? $"{cost:+#,0;-#,0;0} CR" : "KEEP", 963, y + 10, 15, changed ? Ink.Amber : Ink.Dim);
            y += 41;
        }
    }

    private Fitting NextPart(Slot socket)
    {
        var parts = Catalog.ModulesForSlot(socket);
        var index = 0;
        while (index < parts.Length && Draft.At(socket) != parts[index]) index++;
        return index == parts.Length - 1 && socket == Slot.Plant ? Draft.WithoutPlant() :
            Draft.With(socket, parts[index >= parts.Length - 1 ? 0 : index + 1]);
    }

    private void DrawDraftPreview(Ship ship)
    {
        var hull = mockup.Hull;
        var same = hull == ship.Hull;
        var current = same ? ship.Fit : Catalog.DefaultFit(hull);
        mockup.TonsDelivered = same ? ship.TonsDelivered : 0;
        mockup.Id = same ? ship.Id : default;
        var tons = mockup.Cargo.Total + (same ? ship.Packed.Total : 0);
        var before = Campaign.DescribeFlight(hull, current, tons);
        var after = Campaign.DescribeFlight(hull, Draft, tons);
        draw.Head("Draft", 1034, 242, 34, Ink.Text);
        if (naming == null)
        {
            Button(new(1114, 242, 127, 38), "UNDO EDIT", () => ReviewSketch(revision - 1), revision > 0, disabledReason: "NOTHING TO UNDO");
            Button(new(1250, 242, 131, 38), "REDO EDIT", () => ReviewSketch(revision + 1), revision + 1 < history.Count,
                disabledReason: "NOTHING TO REDO");
        }
        DrawTrimmed(same ? $"FC-{ship.Id.Value:000} · {ship.Name}" : "FACTORY REFERENCE", 1035, 290, 345, 15, Ink.Dim);
        var trail = Procedural.Pigment(Draft.Paintwork.Trail, Procedural.Banners[(int)Banner.Freehold]);
        var outlets = DrivePortsFor(mockup);
        var heading = new Vector2(MathF.Cos(-.21f), MathF.Sin(-.21f));
        for (var side = -1; side <= 1; side += 2)
        {
            var port = side < 0 ? outlets.RearPort : outlets.RearStarboard;
            var nozzle = new Vector2(1204, 405) + (heading * port.X + new Vector2(-heading.Y, heading.X) * port.Y) * 193;
            DrawDrivePlume(nozzle, -heading, MathF.PI - .21f, 57, 18, .8f, trail, settings.LowFlash || settings.FieldLegibility);
        }
        DrawShipAssembly(mockup, new(1204, 405), 193, -.21f, true);
        var y = 507;
        void Row(string label, string left, string right, bool alert = false)
        {
            Label(label, 1035, y);
            draw.Right(left, 1270, y, 15, Ink.Dim);
            draw.Right(right, 1381, y, 15, alert ? Ink.Red : right == left ? Ink.Text : Ink.Amber);
            y += 24;
        }
        Label($"LOAD {tons} T", 1035, y);
        draw.Right(same ? "SHIP" : "STOCK", 1270, y, 15, Ink.Dim);
        draw.Right("DRAFT", 1381, y, 15, Ink.Dim);
        y += 24;
        Row("POWER", $"{Catalog.Draw(current)}/{Catalog.CoreCapacity(current)}", $"{Catalog.Draw(Draft)}/{Catalog.CoreCapacity(Draft)}",
            Catalog.Draw(Draft) > Catalog.CoreCapacity(Draft));
        Row("Hold, t", $"{Catalog.CargoCapacity(hull, current)}", $"{mockup.Capacity}", mockup.Cargo.Total > mockup.Capacity);
        if (naming == null)
            Button(new(1035, 725, 172, 35), handlingStats ? "MINING STATS" : "HANDLING STATS",
                () => handlingStats = !handlingStats);
        if (naming == null)
            Button(new(1215, 725, 166, 35), "GHOST FITTING", () => ShowBench(Bench.Ghost), true, bench == Bench.Ghost);
        if (handlingStats)
        {
            Row("Loaded, t", $"{before.LoadedMass:0.#}", $"{after.LoadedMass:0.#}");
            Row("Acceleration, u/s²", $"{before.ColdAcceleration:0}", $"{after.ColdAcceleration:0}");
            Row("Top speed, u/s", $"{before.MaximumSpeed:0}", $"{after.MaximumSpeed:0}");
            Row("Turn, deg/s", $"{before.TurnRate * 180 / MathF.PI:0}", $"{after.TurnRate * 180 / MathF.PI:0}");
            Row("Time to stop, s", $"{before.BrakeSeconds:0.00}", $"{after.BrakeSeconds:0.00}");
            Row("Drive heat, %/s", $"{before.ThrustHeatPerSecond:+0.0;-0.0;0}", $"{after.ThrustHeatPerSecond:+0.0;-0.0;0}");
            return;
        }
        Row("Acceleration, u/s²", $"{before.ColdAcceleration:0}", $"{after.ColdAcceleration:0}");
        Row("Drive heat, %/s", $"{before.ThrustHeatPerSecond:+0.0;-0.0;0}", $"{after.ThrustHeatPerSecond:+0.0;-0.0;0}");
        Row("Scan, u", $"{current.ScanRadius()}", $"{Draft.ScanRadius()}");
        Row("Cut reach, u", $"{current.Tune.Reach(current.Beam)}", $"{Draft.Tune.Reach(Draft.Beam)}");
        Row("CUT RATE", $"{Catalog.Part(current.Beam).Rating * current.Cutting(false) * Catalog.Mounts(hull, current).CuttingScale:0.0}",
            $"{Catalog.Part(Draft.Beam).Rating * Draft.Cutting(false) * Catalog.Mounts(hull, Draft).CuttingScale:0.0}");
        Row("SHIELD", $"{Catalog.Part(current.Shield).Rating}", $"{mockup.MaximumShield}");
    }
}
