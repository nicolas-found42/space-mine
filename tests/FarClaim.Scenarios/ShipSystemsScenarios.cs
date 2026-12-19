using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

// Ships and combat systems from research notes 18, 19 and 32: capacitor brownouts with a player-set shutdown order.
internal static class ShipSystemsScenarios
{
    // An undocked flagship at Home in open space, no rocks, every other ship removed and Cinder at war.
    private static Campaign Arena()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Local.Rocks.Clear();
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        var player = game.Flagship;
        player.Docked = false;
        player.Position = new(0, 600);
        player.Velocity = default;
        player.Heading = 0;
        player.Heat = 0;
        return game;
    }

    private static Ship Spawn(Campaign game, Banner banner, Hull hull, Vector2 position, Duty duty, float heading = 0)
    {
        var spec = Catalog.Ship(hull);
        var fit = Catalog.DefaultFit(hull);
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Name = $"{banner} {hull} {game.State.NextShip}", Banner = banner, Hull = hull,
            Sector = Catalog.Home, Next = Catalog.Home, Fit = fit, Position = position, Heading = heading,
            HitPoints = spec.HullPoints, Shield = Catalog.Part(fit.Shield).Rating, Crew = spec.Crew,
            Order = new(duty, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ship);
        return ship;
    }

    public static void Boarding()
    {
        var game = Arena();
        var player = game.Flagship;
        player.Hull = Hull.Escort;
        player.Fit = Catalog.DefaultFit(player.Hull);
        player.Crew = 2;
        var target = Spawn(game, Banner.Cinder, Hull.Rig, player.Position + new Vector2(100, 0), Duty.Standby);
        var board = new BoardShip(target.Id);
        Check.That(!game.Execute(board).Ok, "An intact hull could be taken.");
        target.Fault = Subsystem.Drive;
        target.FaultTicks = 300;
        Check.Give(game, board);
        Check.Tick(game, 30);
        var fork = Campaign.Deserialize(game.Serialize());
        target.Position = player.Position + new Vector2(400, 0);
        Check.Tick(game, 1);
        Check.That(game.State.Boarding == null && player.Crew == 2 && target.Banner == Banner.Cinder,
            "Breaking contact cost a crew member or captured the target.");
        Check.Tick(fork, Campaign.BoardingTicks - 30);
        var result = Campaign.Deserialize(fork.Serialize());
        Check.That(result.State.Boarding == null && result.Flagship.Crew == 1 &&
            result.Find(target.Id) is { Banner: Banner.Freehold, Crew: 1, Order.Duty: Duty.Standby } &&
            !result.Execute(board).Ok, $"Boarding failed: {result.State.Boarding}, crew {result.Flagship.Crew}, target {result.Find(target.Id)?.Banner} at {result.Find(target.Id)?.Position}, player {result.Flagship.Position}, log {string.Join(" ", result.State.Log.TakeLast(4).Select(entry => entry.Text))}.");
    }

    private static bool Rejects(Campaign game)
    {
        try { Campaign.Deserialize(game.Serialize()); }
        catch (InvalidDataException) { return true; }
        return false;
    }

    public static void Brownouts()
    {
        // A fit one point inside its 82-point brazier core: 16 drive + 20 cutter + 10 array + 15 shield + 20 lance.
        var game = Arena();
        var player = game.Flagship;
        player.Fit = player.Fit with
        {
            Drive = Module.Torch, Beam = Module.DeepBeam, Core = Module.HotCore, Scanner = Module.SurveyArray,
            Shield = Module.Bulwark, Gun = Module.ArcLance, Plant = null
        };
        player.Shield = player.MaximumShield;
        var rated = Campaign.AssessPower(player);
        Check.That(rated is { Core: 82, Supply: 82, Demand: 81, Shed: 0 }, $"Unexpected rated balance {rated}.");
        Check.Tick(game, 120);
        Check.That(player.Brownout == 0 && player.CapacitorDrain == 0, "A fit inside its core browned out.");

        // Overheating the cutter asks 29 of the core: the capacitor bridges the 8-point gap for about five seconds.
        Check.Give(game, new ToggleOverheat(player.Id, Slot.Beam));
        Check.Tick(game, 60);
        Check.That(player.Brownout == 0 && player.CapacitorDrain is > 0f and < 1f,
            $"The capacitor did not bridge a short deficit (drain {player.CapacitorDrain:0.00}).");
        var shedAt = 60;
        while (player.Brownout == 0 && shedAt < 600)
        {
            Check.Tick(game, 1);
            shedAt++;
        }
        Check.That(shedAt is > 240 and < 400, $"The capacitor emptied after {shedAt} ticks, not about five seconds.");
        Check.That(player.Brownout == 1 << (int)Slot.Beam && Campaign.OverheatOutputMultiplier(player, Slot.Beam) == 0f &&
            Campaign.OverheatOutputMultiplier(player, Slot.Gun) > 0f,
            $"The lowest-priority powered module was not the one shut down ({Campaign.ShedNames(player.Brownout)}).");
        Check.That(game.State.Log.Any(entry => entry.Text.Contains("brownout · beam", StringComparison.Ordinal)),
            "The brownout was not announced.");

        // Raising the cutter to the top moves the cut to the scanner, the new bottom with a draw.
        Check.Give(game, new SetPowerPriority(player.Id, Slot.Beam, 1));
        Check.That(Campaign.PowerOrder(player)[0] == Slot.Beam && player.Brownout == 1 << (int)Slot.Scanner,
            $"Re-ranking did not move the shutdown ({Campaign.ShedNames(player.Brownout)}).");
        var cooldown = player.ScanCooldown;
        game.Step(new FlightInput(0, 0, false, true, false, false));
        Check.That(player.ScanCooldown == Math.Max(0, cooldown - 1), "A shut-down scanner still swept.");
        Check.That(!game.Execute(new SetPowerPriority(player.Id, Slot.Hold, 2)).Ok &&
            !game.Execute(new SetPowerPriority(player.Id, Slot.Gun, 7)).Ok, "An unpowered slot or a rank past six was accepted.");

        // Mid-brownout state survives a save; a duplicated slot in the order is refused.
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.Flagship is { Brownout: 1 << (int)Slot.Scanner, CapacitorDrain: > .9f } kept &&
            kept.PowerPriority is [Slot.Beam, Slot.Drive, Slot.Shield, Slot.Gun, Slot.Scanner, Slot.Plant],
            "Brownout state or the power order did not survive a save.");
        var corrupt = Campaign.Deserialize(game.Serialize());
        corrupt.Flagship.PowerPriority = [Slot.Beam, Slot.Beam, Slot.Shield, Slot.Gun, Slot.Scanner, Slot.Plant];
        Check.That(Rejects(corrupt), "A power order naming one module twice was accepted.");
        corrupt.Flagship.PowerPriority = null;
        corrupt.Flagship.CapacitorDrain = 1.5f;
        Check.That(Rejects(corrupt), "A capacitor drained past empty was accepted.");

        // Releasing the overheat ends the deficit and restores everything; the capacitor refills from the surplus.
        Check.Give(game, new ToggleOverheat(player.Id, Slot.Beam));
        Check.Tick(game, 1);
        Check.That(player.Brownout == 0 && game.State.Log.Any(entry => entry.Text.Contains("power restored", StringComparison.Ordinal)),
            "Power did not come back once demand fit the core.");
        // Only the one-point surplus refills it, so a fit this tight recovers slowly: a quarter in ten seconds.
        Check.Tick(game, 600);
        Check.That(player.CapacitorDrain is > .7f and < .8f, $"The capacitor did not refill from the surplus ({player.CapacitorDrain:0.00}).");

        // A core below half hull sags: at 20% it delivers 59 of 82, so the bottom two powered modules go dark.
        player.CapacitorDrain = 1f;
        player.HitPoints = player.MaximumHull * .2f;
        Check.Tick(game, 1);
        var sag = Campaign.AssessPower(player);
        Check.That(sag.Supply == 59 && player.Brownout == (1 << (int)Slot.Scanner | 1 << (int)Slot.Gun),
            $"A damaged core shut down {Campaign.ShedNames(player.Brownout)} at {sag.Supply} supply.");
        player.FireCooldown = 0;
        Check.Tick(game, 20, new FlightInput(0, 0, false, false, false, true));
        Check.That(game.State.Shots.Count == 0, "A gun shut down by a brownout still fired.");

        // A shed shield bleeds away rather than holding its charge.
        Check.Give(game, new SetPowerPriority(player.Id, Slot.Shield, 6));
        var held = player.Shield;
        Check.Tick(game, 60);
        Check.That(Campaign.PowerShed(player, Slot.Shield) && player.Shield < held * .85f,
            $"A shut-down shield kept its charge ({held:0} -> {player.Shield:0}).");

        // Docking clears the brownout and refills the capacitor.
        player.Position = new(0, 95);
        player.Velocity = default;
        Check.Give(game, new Dock());
        Check.That(player.Brownout == 0 && player.CapacitorDrain == 0, "A berthed ship stayed browned out.");

        // A default fit runs at half its core and never browns out, even badly damaged and hot.
        var plain = Arena();
        plain.Flagship.HitPoints = plain.Flagship.MaximumHull * .05f;
        plain.Flagship.Heat = 90;
        Check.Tick(plain, 600);
        Check.That(plain.Flagship.Brownout == 0, $"A default fit browned out ({Campaign.ShedNames(plain.Flagship.Brownout)}).");

        // AI hulls step once a second off the flagship: an overheated rival that loses its core sheds too.
        var rival = Spawn(game, Banner.Cinder, Hull.Frigate, new(3000, 3000), Duty.Standby);
        rival.Sector = new((Catalog.Home.Value + 1) % Catalog.SectorCount);
        rival.HitPoints = rival.MaximumHull * .05f;
        rival.Heat = 100;
        rival.OverheatMask = (byte)(1 << (int)Slot.Gun | 1 << (int)Slot.Drive | 1 << (int)Slot.Shield | 1 << (int)Slot.Beam);
        var rivalBalance = Campaign.AssessPower(rival);
        Check.Tick(game, 60 * 4);
        Console.WriteLine($"  brownout: capacitor bridged {shedAt} ticks before the beam shut down; re-ranked to the scanner; " +
            $"20% hull core gave {sag.Supply}/82 and shut down {Campaign.ShedNames((byte)(1 << (int)Slot.Scanner | 1 << (int)Slot.Gun))}; " +
            $"rival {rivalBalance.Demand}/{rivalBalance.Supply} shut down {Campaign.ShedNames(rival.Brownout)}");
        Check.That(rivalBalance.Demand <= rivalBalance.Supply || rival.Brownout != 0,
            "An off-screen hull past its core never browned out.");
    }
}
