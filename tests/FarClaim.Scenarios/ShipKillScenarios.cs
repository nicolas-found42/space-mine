using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class ShipKillScenarios
{
    // The client throws hull fragments with the lost ship's own drift, so the breakup cue must name the
    // ship it came from. The cue carries no new state and the save is unchanged by it.
    public static void Run()
    {
        var game = Campaign.New(41702);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var flagship = game.Flagship;
        var enemy = game.State.Ships.First(item => item.Banner == Banner.Cinder);
        enemy.Sector = enemy.Next = flagship.Sector;
        enemy.Position = flagship.Position + new Vector2(260, 0);
        enemy.Velocity = new Vector2(0, 90);
        enemy.HitPoints = 1;
        enemy.Shield = 0;
        game.State.Shots.Add(new() { Owner = flagship.Id, Banner = flagship.Banner, Position = enemy.Position - new Vector2(53, 0),
            Damage = 30, TicksLeft = 30, Velocity = new(5500, 0) });
        game.ClearSignals();
        Signal? breakup = null;
        for (var tick = 0; tick < 20 && breakup is null; tick++)
        {
            game.Step();
            breakup = game.Signals.Where(s => s.Kind == NoticeKind.Break && s.Subject == enemy.Id).Cast<Signal?>().FirstOrDefault();
            game.ClearSignals();
        }
        Check.That(!enemy.Alive && breakup is { Material: Material.Alloy } cue && cue.Banner == Banner.Cinder &&
            Vector2.Distance(cue.From, enemy.Position) < 1,
            "A ship lost in the flagship's sector did not name itself on its breakup cue.");
    }
}
