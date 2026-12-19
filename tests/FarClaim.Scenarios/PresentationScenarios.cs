using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class PresentationScenarios
{
    public static void Run()
    {
        var game = Campaign.Legacy();
        var ship = game.Flagship;
        ship.Sector = Catalog.Home;
        ship.Next = Catalog.Home;
        ship.Docked = false;
        ship.Position = new Vector2(Campaign.BerthRadius + 1, 0);
        ship.Velocity = Vector2.Zero;
        game.ClearSignals();
        Check.That(!game.Execute(new Dock()).Ok && game.Signals.Count == 0 && !ship.Docked,
            "A berth request outside the perimeter emitted a confirmation.");
        ship.Position = new Vector2(Campaign.BerthRadius, 0);
        ship.Velocity = new Vector2(Campaign.MaximumDockSpeed + 1, 0);
        Check.That(!game.Execute(new Dock()).Ok && game.Signals.Count == 0 && !ship.Docked,
            "An overspeed berth emitted a confirmation.");
        ship.Velocity = new Vector2(Campaign.MaximumDockSpeed, 0);
        Check.Give(game, new Dock());
        Check.That(ship.Docked && ship.Velocity == Vector2.Zero && game.Signals.Single().Kind == NoticeKind.Dock,
            "An accepted berth did not commit a single clamp signal.");
        game.ClearSignals();
        Check.Give(game, new Dock());
        Check.That(!ship.Docked && game.Signals.Single().Kind == NoticeKind.Undock,
            "An accepted departure did not commit a single release signal.");
        game.ClearSignals();

        var destination = new SectorId(1);
        Check.That(!game.Execute(new Jump(destination)).Ok && game.Signals.Count == 0 && ship.Sector == Catalog.Home,
            "A jump outside the departure window emitted an arrival cue.");
        ship.Position = Campaign.Gate(Catalog.Home, destination);
        ship.Velocity = Vector2.Zero;
        Check.Give(game, new Jump(destination));
        Check.That(ship.Sector == destination && game.Signals.Single().Kind == NoticeKind.Jump,
            "An accepted jump did not commit a single arrival signal.");
    }
}
