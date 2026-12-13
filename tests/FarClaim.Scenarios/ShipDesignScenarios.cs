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
}
