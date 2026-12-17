using FarClaim.Core;

namespace FarClaim.Scenarios;

// Research note 08: exact-boundary cases for rival founding before any seeded soak.
internal static class FoundingEdgeScenarios
{
    // Meridian decides on clocks where clock % 12 == 4: the fixture lands on 40 s, the next decision is 52 s.
    private const int FirstDecision = 40;
    private const int NextDecision = 52;

    public static void Run()
    {
        ExactAffordability();
        ReversedCandidateOrder();
        SaveBeforeSpend();
    }

    private static int Price => Catalog.Station(Facility.Relay).Price;

    private static void ExactAffordability()
    {
        // A standby miner is left alone by the rival planner, so the same founder is still ready at the next decision.
        var (game, yard, hauler) = DiplomacyScenarios.FoundingFixture(-1);
        game.State.Ships.Remove(hauler);
        var founder = AddFounder(game, yard, Hull.Miner, "Standby founder");
        var rival = game.Of(Banner.Meridian).Credits;
        Check.Tick(game, 1);
        Check.That(game.AssessFounding(Banner.Meridian).Project is null && founder.Order.Duty != Duty.Found &&
            game.Of(Banner.Meridian).Credits == rival &&
            !game.State.Ships.Any(ship => ship.Order.Duty == Duty.Found),
            $"One credit short of price plus reserve still produced a project, spend or founder order: {game.AssessFounding(Banner.Meridian).Project?.Phase} duty {founder.Order.Duty} credits {rival} → {game.Of(Banner.Meridian).Credits}.");

        // Hold the rival one unit short until the tick before the next decision, then add the missing unit.
        while (game.State.Tick < NextDecision * Campaign.TicksPerSecond - 1)
        {
            game.Of(Banner.Meridian).Credits = Price + 119;
            Check.Tick(game, 1);
            Check.That(game.AssessFounding(Banner.Meridian).Project is null,
                $"A short rival reserved a project at tick {game.State.Tick}.");
        }
        game.Of(Banner.Meridian).Credits = Price + 120;
        var money = Check.Money(game);
        Check.Tick(game, 1);
        var project = game.AssessFounding(Banner.Meridian).Project;
        Check.That(project is { Phase: FoundingPhase.Reserved } && project.ChangedAt == NextDecision * Campaign.TicksPerSecond &&
            project.HeldCredits == Price && game.Of(Banner.Meridian).Credits == 120 &&
            game.State.Strategic!.FoundingProjects.Count(item => item.Banner == Banner.Meridian) == 1 &&
            game.State.Ships.Count(ship => ship.Order.Duty == Duty.Found) == 1 && Check.Money(game) == money,
            $"Adding the missing credit did not reserve exactly one project on the next decision tick: {project?.Phase} at {project?.ChangedAt}.");

        // A further decision while the project is active must not reserve or spend again.
        Check.Tick(game, 12 * Campaign.TicksPerSecond);
        Check.That(game.State.Strategic!.FoundingProjects.Count(item => item.Banner == Banner.Meridian) == 1 &&
            project!.HeldCredits + project.SpentCredits == Price, "A second decision reserved or spent again.");
    }

    private static (Campaign Game, Ship Second) TwoFounders(bool reversed)
    {
        var (game, yard, founder) = DiplomacyScenarios.FoundingFixture(0);
        var second = AddFounder(game, yard, founder.Hull, "Second founder");
        second.Position = founder.Position;
        if (reversed) game.State.Ships.Reverse();
        return (game, second);
    }

    private static Ship AddFounder(Campaign game, Sector yard, Hull hull, string name)
    {
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Banner = Banner.Meridian, Hull = hull, Name = name,
            Sector = yard.Id, Next = yard.Id, Fit = Catalog.Standard, Fuel = 12, Crew = Catalog.Ship(hull).Crew,
            Order = new(Duty.Standby, yard.Id, yard.Id)
        };
        ship.HitPoints = ship.MaximumHull;
        ship.Shield = ship.MaximumShield;
        game.State.Ships.Add(ship);
        return ship;
    }

    private static void ReversedCandidateOrder()
    {
        (int Founder, SectorId Site, Load Kit, int Held, int Credits, Load Stock, long Money, int Projects, int Founders) Outcome(bool reversed)
        {
            var (game, _) = TwoFounders(reversed);
            var money = Check.Money(game);
            Check.Tick(game, 1);
            var project = game.AssessFounding(Banner.Meridian).Project
                ?? throw new InvalidOperationException($"No project with {(reversed ? "reversed" : "stored")} candidates.");
            var yard = game.At(project.Yard).Port!;
            Check.That(Check.Money(game) == money, "Competing founders changed total money.");
            return (project.Founder.Value, project.Site, project.Kit, project.HeldCredits, game.Of(Banner.Meridian).Credits, yard.Stock,
                Check.Money(game), game.State.Strategic!.FoundingProjects.Count,
                game.State.Ships.Count(ship => ship.Order.Duty == Duty.Found));
        }
        var stored = Outcome(false);
        var reversed = Outcome(true);
        Check.That(stored.Projects == 1 && stored.Founders == 1 && stored.Held == Price,
            $"Two founders competing for one budget produced {stored.Projects} projects and {stored.Founders} founder orders.");
        Check.That(stored == reversed, $"Reversing candidate storage changed the outcome: {stored} vs {reversed}.");
    }

    private static void SaveBeforeSpend()
    {
        // Save on the tick before the decision: both copies must reserve the same project.
        var (game, _, _) = DiplomacyScenarios.FoundingFixture(0);
        var money = Check.Money(game);
        var early = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 1);
        Check.Tick(early, 1);
        Check.That(game.Digest() == early.Digest() && game.AssessFounding(Banner.Meridian).Project is { Phase: FoundingPhase.Reserved },
            "A save taken before the founding decision diverged on load.");

        // Save again on the last tick before the held credits are spent at the anchor.
        var project = game.AssessFounding(Banner.Meridian).Project!;
        Campaign? beforeSpend = null;
        for (var tick = 0; tick < 120 * Campaign.TicksPerSecond && project.Phase == FoundingPhase.Reserved; tick++)
        {
            if (project.BuildReadyAt > 0 && project.BuildReadyAt == game.State.Tick + 1 && beforeSpend is null)
                beforeSpend = Campaign.Deserialize(game.Serialize());
            Check.Tick(game, 1);
            if (beforeSpend is not null) Check.Tick(beforeSpend, 1);
        }
        Check.That(beforeSpend is not null && project.Phase == FoundingPhase.Commissioning,
            $"The founder never reached the spend tick: {project.Phase}, ready {project.BuildReadyAt}.");
        var loaded = beforeSpend!.AssessFounding(Banner.Meridian).Project!;
        Check.That(loaded is { Phase: FoundingPhase.Commissioning, HeldCredits: 0 } && loaded.SpentCredits == Price &&
            project.SpentCredits == Price && loaded.SpentMaterials == project.SpentMaterials &&
            beforeSpend.Digest() == game.Digest() && Check.Money(game) == money && Check.Money(beforeSpend) == money,
            $"Loading the save taken before the spend paid {loaded.SpentCredits} vs {project.SpentCredits} or diverged.");
        Console.WriteLine($"  Founding edges: short by one credit refused, missing unit reserved at {NextDecision} s, " +
            $"reversed candidates matched, saves before decision and before spend paid {Price} cr once with replay parity.");
    }
}
