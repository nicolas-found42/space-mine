using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class WorkshopExpansionScenarios
{
    public static void Run()
    {
        LayoutAndGhostFit();
        ResearchAndConstruction();
        RecoveredCopyLicensing();
    }

    private static void LayoutAndGhostFit()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        var ship = game.Flagship;
        ship.Hull = Hull.Escort;
        ship.Fit = Catalog.DefaultFit(ship.Hull) with { Core = Module.FluxCore, Gun = Module.Coilgun };
        var stock = ship.Fit;
        var frame = new ShipFrame { Layout = HullLayout.Starter, AuxiliaryGun = Module.Scattergun };
        var dual = stock with { Frame = frame };
        Check.That(Campaign.DesignBlocker(ship.Hull, dual) is null, "A connected auxiliary layout was rejected.");
        Check.That(Campaign.DesignBlocker(ship.Hull, dual with { Plant = Module.Smelter }) is not null,
            "A plant and secondary gun occupied the service trunk together.");
        Check.That(Campaign.DesignBlocker(Hull.Rig, dual) is not null, "The Wren accepted a second gun.");
        Check.That(Campaign.DesignBlocker(ship.Hull,
            dual with { Frame = frame with { Layout = frame.Layout.Toggle(0) } }) is not null,
            "A disconnected panel was accepted.");
        Check.That(Campaign.DesignBlocker(ship.Hull,
            dual with { Frame = frame with { Layout = frame.Layout.Toggle(3) } }) is not null,
            "Obstructed hardpoint had forward clearance.");

        game.Of(Banner.Freehold).Credits = 1200;
        var balance = game.Credits;
        var wallet = Check.Money(game);
        var digest = game.Digest();
        var preview = game.SimulateFit(ship.Id, dual);
        var price = Campaign.DesignDelta(stock, dual).NetCost;
        Check.That(preview.NetCost == price && preview.ChangedSlots > 0 &&
            preview.ProposedProfile.WeaponBurstDps > preview.CurrentProfile.WeaponBurstDps &&
            preview.ProposedProfile.PowerDraw > preview.CurrentProfile.PowerDraw &&
            preview.ProposedProfile.DryMass > preview.CurrentProfile.DryMass && game.Digest() == digest,
            "Ghost fitting did not report the new hardpoint's tradeoffs without changing the save.");
        var conditions = new TrialConditions(100, false, false, false);
        var original = Campaign.Trial(ship.Hull, stock, conditions);
        var upgraded = Campaign.Trial(ship.Hull, dual, conditions);
        Check.That(upgraded.TestRounds == original.TestRounds + 3 && upgraded.VolleyHeat > original.VolleyHeat &&
            game.Digest() == digest, "The isolated volley did not exercise the auxiliary gun.");

        var listing = new BlueprintListing(1, "Ore Cartographers", new(1, "Screen Pattern", ship.Hull, dual, default, default));
        var imported = BlueprintListing.Import(listing.Export());
        var code = imported.Plan.ShareCode();
        Check.That(Blueprint.Import(code) == imported.Plan, "Blueprint clipboard code lost a fitted part.");
        foreach (var invalid in new[] { "FC1-?", code[..^8], BlueprintCode.Encode("{}"),
                     BlueprintCode.Encode(imported.Plan.Export().Replace("Scattergun", "MissingGun")) })
        {
            try { Blueprint.Import(invalid); throw new InvalidOperationException("Accepted invalid clipboard code."); }
            catch (InvalidDataException) { }
        }
        Check.That(imported == listing && imported.BuildPrice() == Campaign.DesignPrice(ship.Hull, dual),
            "A shared listing lost its layout, identity or build price.");
        Check.Give(game, new SaveFitDoctrine(imported.Plan.Name, imported.Plan.Hull, imported.Plan.Fit));
        Check.Give(game, new ApplyFitDoctrine(ship.Id, game.State.FitDoctrines![^1].Id));
        Check.That(ship.Fit == dual && game.Credits == balance - price && Check.Money(game) == wallet &&
            Campaign.Deserialize(game.Serialize()).Flagship.Fit == dual, "The installed shared design lost its parts or funds.");
        var range = Campaign.Deserialize(game.Serialize());
        range.Local.Rocks.Clear();
        range.Flagship.Docked = false;
        var trigger = default(FlightInput) with { Fire = true };
        range.Step(trigger);
        Check.That(range.Flagship.FireCooldown == 16 && range.Flagship.AuxiliaryCooldown == 28,
            "Coil and scatter mounts must use their own firing cycles.");
        range = Campaign.Deserialize(range.Serialize());
        Check.Tick(range, 16, trigger);
        Check.That(range.Flagship.FireCooldown == 16 && range.Flagship.AuxiliaryCooldown == 12,
            "The main gun waited for or retriggered the auxiliary gun after reload.");
        Check.Tick(range, 12, trigger);
        Check.That(range.Flagship.FireCooldown == 4 && range.Flagship.AuxiliaryCooldown == 28,
            "The auxiliary mount failed to fire between primary volleys.");
        Check.Give(game, new UndoRefit(ship.Id));
        Check.That(ship.Fit == stock && game.Credits == balance && Check.Money(game) == wallet, "The exact refund did not settle.");

        Check.Give(game, new SetShipDoctrine(ship.Id, TargetingDoctrine.FocusBatteries, FleetRole.EwarJammer, DroneMode.Defense));
        Check.That(ship.Doctrine == TargetingDoctrine.FocusBatteries && ship.Role == FleetRole.EwarJammer &&
            ship.Drones == DroneMode.Defense, "Tactical orders did not reach the selected ship.");
    }

    private static void ResearchAndConstruction()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        const Hull hull = Hull.Escort;
        var fit = Catalog.DefaultFit(hull) with { Frame = new() { Layout = HullLayout.Starter } };
        var inputs = game.QuoteHullInputs(hull, fit);
        var work = game.QuoteHullWork(hull, fit);
        var before = (game.Credits, game.Governance.OperationalData);
        Check.That(!game.Execute(new ResearchBlueprint(hull, true)).Ok &&
            game.HullBlueprint(hull) == null && (game.Credits, game.Governance.OperationalData) == before,
            "Rejected research registered an original or moved campaign resources.");
        game.Of(Banner.Freehold).Credits = 8000;
        game.AwardOperationalData(250);
        for (var level = 0; level < 3; level++) Check.Give(game, new ResearchBlueprint(hull, true));
        Check.Give(game, new ResearchBlueprint(hull, false));
        var afterInputs = game.QuoteHullInputs(hull, fit);
        Check.That(afterInputs.Alloy < inputs.Alloy && game.QuoteHullWork(hull, fit) < work &&
            game.QuoteSupply(Catalog.Home, hull, 2, fit).Required == afterInputs * 2,
            "Research, modular inputs and batch supplies used different construction budgets.");
        Check.Give(game, new BuildDesign(Catalog.Home, hull, fit, 2));
        var saved = Campaign.Deserialize(game.Serialize());
        Check.That(saved.Local.Port!.Build is { } project && project.Materials == afterInputs &&
            project.WorkTarget == game.QuoteHullWork(hull, fit) && project.Design == fit,
            "The work order did not retain its researched plan and modular inputs across a save.");
    }

    private static void RecoveredCopyLicensing()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        const Hull hull = Hull.Escort;
        var fit = Catalog.DefaultFit(hull);
        var normal = game.QuoteHullInputs(hull, fit);
        var yard = game.Local.Port!;
        yard.Stock = default;
        game.GrantBlueprint(hull, isOriginal: false, runs: 1);
        var copied = game.QuoteHullInputs(hull, fit);
        Check.That(copied.Alloy < normal.Alloy && game.QuoteSupply(Catalog.Home, hull, 2, fit).Required == copied + normal,
            "A finite copy was quoted against more than one build run.");
        Check.Give(game, new BuildDesign(Catalog.Home, hull, fit, 2));
        Check.That(game.HullBlueprint(hull)?.RunsRemaining == 0 &&
            game.Local.Port!.Build is { ReservedCopyRuns: 1, Phase: YardPhase.AwaitingFunding },
            "One pending order did not reserve exactly one run.");
        var saved = Campaign.Deserialize(game.Serialize());
        var pending = saved.Local.Port!.Build ?? throw new InvalidOperationException("Pending build lost its reservation.");
        Check.Give(saved, new CancelHull(Catalog.Home, pending.Id));
        Check.That(saved.HullBlueprint(hull)?.RunsRemaining == 1 &&
            !saved.Execute(new ResearchBlueprint(hull, true)).Ok, "Cancelling did not restore the copy or bypassed invention.");
        saved.Of(Banner.Freehold).Credits = 8000;
        saved.AwardOperationalData(300);
        Check.Give(saved, new DevelopBlueprint(hull));
        Check.That(saved.HullBlueprint(hull) is { IsOriginal: true, RunsRemaining: -1, MaterialEfficiency: Campaign.CopyMaterialEfficiency } &&
            saved.QuoteSupply(Catalog.Home, hull, 2, fit).Required == copied * 2,
            "Development did not unlock repeatable construction from a recovered copy.");
    }

}
