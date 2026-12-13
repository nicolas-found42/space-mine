using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class ShipDesignScenarios
{
    public static void RefitSafety()
    {
        var game = Campaign.New();
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        game.Of(Banner.Freehold).Credits = 4000;
        var original = ship.Fit;
        Check.Give(game, new Equip(ship.Id, Module.ExpandedRack));
        ship.Cargo = new(Ore: 21);
        var credits = game.Credits;
        Check.That(!game.Execute(new UndoRefit(ship.Id)).Ok && ship.Capacity >= 21 && game.Credits == credits,
            "Undo stranded cargo or changed credits.");
        ship.Cargo = default;
        Check.Give(game, new UndoRefit(ship.Id));
        Check.That(ship.Fit == original, "Blocked undo lost the original fit.");
        foreach (var invalid in new[] { original with { Hold = Module.Vernier }, original with { Core = (Module)999 },
                     original with { Plant = Module.Smelter }, original with { Beam = Module.DeepBeam, Scanner = Module.SurveyArray,
                         Drive = Module.VectorDrive } })
            Check.That(!game.Execute(new SaveFitDoctrine("Bad", ship.Hull, invalid)).Ok, "Saved an illegal design.");
        Check.Give(game, new SaveFitDoctrine("Good", ship.Hull, original));
        game.State.FitDoctrines![0].Fit = default;
        try { Campaign.Deserialize(game.Serialize()); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Loaded a corrupted design.");
    }

    public static void FleetDesigns()
    {
        var game = Campaign.New();
        Check.Park(game, Catalog.Home);
        var yard = game.Local.Port!;
        game.Of(Banner.Freehold).Credits = 6000;
        yard.Stock = new(Alloy: 12);
        var spec = Catalog.Standard with { Hold = Module.ExpandedRack };
        Check.Give(game, new SaveFitDoctrine("Freighter", Hull.Rig, spec));
        var price = Campaign.DesignPrice(Hull.Rig, spec);
        Check.Give(game, new BuildDesign(Catalog.Home, Hull.Rig, spec, 2));
        Check.That(game.Credits == 6000 - price && yard.Build?.ExtraCopies == 1, "Paid for an unstarted copy.");
        Check.Give(game, new DeleteDesign(game.State.FitDoctrines![0].Id));
        game = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 15 * Campaign.TicksPerSecond);
        var group = game.YardGroup(Catalog.Home, Hull.Rig);
        Check.That(group.Length == 3 && group.Count(id => game.Find(id)!.Fit == spec) == 2 &&
            game.Local.Port!.Build is null, "The design snapshot did not survive deletion or launch.");
        var last = game.Find(group[^1])!;
        Check.Give(game, new RenameShip(last.Id, "  Drift  "));
        Check.That(last.Name == "Drift" && !game.Execute(new RenameShip(last.Id, "  ")).Ok, "Invalid registry.");
        last.Cargo = new(Ore: 21);
        var fit = Catalog.Standard with { Drive = Module.Torch };
        var order = new InstallDesign(Catalog.Home, Hull.Rig, fit, group);
        var before = game.Credits;
        Check.That(!game.Execute(order).Ok && game.Credits == before && game.Flagship.Fit != fit, "Partial refit on overload.");
        last.Cargo = default;
        Check.That(!game.Execute(order with { Ships = [last.Id, last.Id] }).Ok, "Accepted duplicate hulls.");
        var quote = game.QuoteDesign(order);
        var money = Check.Money(game);
        Check.Give(game, order);
        Check.That(group.All(id => game.Find(id)!.Fit == fit) && game.Credits == before - quote.NetCost &&
            Check.Money(game) == money, "Batch did not settle at the quoted amount.");
        foreach (var id in group) Check.Give(game, new UndoRefit(id));
        Check.That(game.Credits == before && last.Fit == spec && game.Flagship.Fit == Catalog.Standard, "Group undo failed.");
    }
}
