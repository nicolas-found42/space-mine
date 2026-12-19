using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class BlueprintScenarios
{
    public static void FrameTrades()
    {
        var options = Enum.GetValues<Framing>();
        foreach (var hull in Catalog.Hulls)
        {
            var stock = Catalog.DefaultFit(hull);
            foreach (var bow in options)
            foreach (var spine in options)
            foreach (var stern in options)
            {
                var fit = stock with { Frame = new(bow, spine, stern) };
                var delta = fit.Frame.Total();
                var design = new Blueprint(1, "Trial frame", hull, fit, default, default);
                Check.That(Catalog.Mass(hull, fit) == Catalog.Mass(hull, stock) + delta.Mass &&
                    Catalog.Draw(fit) == Catalog.Draw(stock) + delta.Draw &&
                    Campaign.DesignPrice(hull, fit) == Catalog.Ship(hull).Price + delta.Price &&
                    Campaign.DesignDelta(fit, stock).NetCost == -delta.Price, "Frame budget diverged on " + hull);
                if (Campaign.DesignBlocker(hull, fit) == null)
                    Check.That(Blueprint.Import(design.Export()) == design, "Lost frame on " + hull);
            }
        }
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        var credits = game.Credits;
        var stockRun = Campaign.Trial(ship.Hull, ship.Fit, new(100, false, false, false));
        var carbon = ship.Fit with { Frame = new() { Bow = Framing.Carbon } };
        var ceramic = ship.Fit with { Frame = new() { Bow = Framing.Ceramic } };
        var light = Campaign.Trial(ship.Hull, carbon, new(100, false, false, false));
        var cool = Campaign.Trial(ship.Hull, ceramic, new(100, false, false, false));
        Check.That(light.Speed > stockRun.Speed && stockRun.Speed > cool.Speed &&
            light.PeakHeat > stockRun.PeakHeat && stockRun.PeakHeat > cool.PeakHeat, "Thermal and speed tradeoffs missed the trial.");
        Check.Give(game, new InstallDesign(Catalog.Home, ship.Hull, carbon, [ship.Id]));
        Check.That(game.Credits == credits - 145 && Campaign.Deserialize(game.Serialize()).Flagship.Fit == carbon, "Unpaid or lost frame.");
        Check.Give(game, new UndoRefit(ship.Id));
        Check.That(ship.Fit.Frame == default && credits == game.Credits, "Frame reversal failed.");
        ship.ModuleWear = [99, 73, 0, 0, 0, 0, 0, 0];
        Check.Give(game, new BuyRepairPaste(ship.Id, 1));
        Check.That(!game.Execute(new ApplyRepairPaste(ship.Id, (Slot)99)).Ok && !game.Execute(new ApplyRepairPaste(ship.Id, Slot.Hold)).Ok,
            "Used paste on a sound or missing module.");
        Check.Give(game, new ApplyRepairPaste(ship.Id, Slot.Drive));
        Check.That(ship.RepairPaste == 0 && ship.ModuleWear[0] == 0 && ship.ModuleWear[1] == 73, "Focused repair affected other modules.");
    }

    public static void Supplies()
    {
        var game = Campaign.New(41702);
        var home = Catalog.Home;
        Check.Park(game, home);
        var port = game.Local.Port!;
        port.Stock = new(Alloy: 9);
        port.MarketStock = new(Alloy: 12, Cells: 10);
        game.Of(Banner.Freehold).Credits = 12000;
        var quote = game.QuoteSupply(home, Hull.Escort, 2);
        Check.That(quote.Blocker == null && quote.Required == new Load(Alloy: 16, Cells: 4) &&
            quote.Missing == new Load(Alloy: 7, Cells: 4), "Batch did not subtract current stock.");
        var command = new SupplyYard(home, Hull.Escort, 2, quote.Missing, quote.Price);
        var before = (game.Credits, port.Funds, port.Stock, port.MarketStock, port.MarketVolume);
        Check.That(!game.Execute(command with { ExpectedPrice = quote.Price - 1 }).Ok &&
            !game.Execute(command with { ExpectedShortage = default }).Ok &&
            before == (game.Credits, port.Funds, port.Stock, port.MarketStock, port.MarketVolume), "Stale quote moved assets.");
        var retail = Campaign.Deserialize(game.Serialize());
        Check.Give(retail, new Exchange(Material.Alloy, 7));
        Check.Give(retail, new Store(Material.Alloy, -7));
        Check.Give(retail, new Exchange(Material.Cells, 4));
        Check.Give(retail, new Store(Material.Cells, -4));
        var money = Check.Money(game);
        Check.Give(game, command);
        Check.That(game.Credits == retail.Credits && port.Funds == retail.Local.Port!.Funds && Check.Money(game) == money &&
            port.MarketStock == retail.Local.Port.MarketStock && port.Stock == quote.Required && port.Build == null &&
            game.Flagship.Cargo.Total == 0 && !game.Execute(command).Ok, "Batch shopping differed from two exchange tickets.");
        Check.Give(game, new BuildDesign(home, Hull.Escort, Catalog.DefaultFit(Hull.Escort), 2));
        Check.That(port.Build?.ExtraCopies == 1 && port.Stock == Catalog.Ship(Hull.Escort).Materials, "First keel consumed both batches.");
    }

    public static void Exchange()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        var donor = Catalog.DefaultFit(Hull.Miner) with
        {
            Scanner = Module.SurveyArray, Beam = Module.SplitBeam, Core = Module.FluxCore, Plant = Module.Smelter,
            CargoGear = new() { Bay = LaunchBay.Collector, Priority = Material.Ice },
            Tune = new() { Cutter = Optics.Assay, Plant = Processing.Cold },
            Rigs = new(RigKit.Aperture, RigKit.Winch) { PortOffline = true },
            Paintwork = new() { Wings = Vanes.Salvaged, Details = new() { Port = Fairing.Skid, Decal = Stencil.Bars } }
        };
        var parts = new PartSet().Toggle(Slot.Scanner).Toggle(Slot.Beam);
        Check.Give(game, new SaveFitDoctrine("Seam", Hull.Miner, donor, DesignTag.Survey, parts));
        var entry = game.State.FitDoctrines!.Single();
        var plan = Blueprint.From(entry);
        var text = plan.Export();
        Check.That(Blueprint.Import(text) == plan && !text.Contains("Credits") && !text.Contains("Registry"),
            "Design export lost gear or leaked campaign state.");
        foreach (var invalid in new[] { "", "{}", text[..^3], text.Replace("Salvaged", "Unknown"),
                     text.Replace("SplitBeam", "Vernier"), text.Replace("\"Version\":1", "\"Version\":9"),
                     new string('x', Blueprint.Limit + 1) })
        {
            try { Blueprint.Import(invalid); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Invalid blueprint was accepted.");
        }
        Check.Give(game, new CatalogDesign(entry.Id, "Trace sampler", DesignTag.Mining));
        var recovered = Campaign.Deserialize(game.Serialize()).FindDoctrine(entry.Id)!;
        Check.That(recovered.Name == "Trace sampler" && recovered.Tag == DesignTag.Mining && recovered.Parts == parts &&
            plan.Name == "Seam" && ship.Fit == Catalog.Standard, "A rename changed the ship or the original snapshot.");
        var overlay = parts.Overlay(ship.Fit, donor);
        Check.That(overlay == (Catalog.Standard with { Beam = donor.Beam, Scanner = donor.Scanner, Tune = new() { Cutter = Optics.Assay } }),
            "Unselected parts leaked into the overlay.");
        Check.That(game.WorkshopBlocker(plan.Hull, plan.Fit) != null &&
            Campaign.DesignBlocker(ship.Hull, parts.Toggle(Slot.Plant).Overlay(ship.Fit, donor)) != null,
            "An imported pattern bypassed salvage or socket restrictions.");
        game.Of(Banner.Freehold).Credits = 3000;
        Check.Give(game, new ApplyFitDoctrine(ship.Id, entry.Id));
        Check.That(ship.Fit == overlay, "Part set applied the whole donor hull.");
        Check.Give(game, new UndoRefit(ship.Id));
        Check.That(ship.Fit == Catalog.Standard, "Part set could not be reversed.");
        foreach (var hull in Catalog.Hulls)
        {
            var plain = new Blueprint(1, "Factory", hull, Catalog.DefaultFit(hull), default, default);
            Check.That(Blueprint.Import(plain.Export()) == plain, "Factory blueprint failed on " + hull);
        }
    }
}
