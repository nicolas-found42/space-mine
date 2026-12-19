using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal static class FlightScenarios
{
    private static Campaign ClearSky()
    {
        var game = Campaign.Legacy();
        game.Local.Rocks.Clear();
        var ship = game.Flagship;
        ship.Position = new(450, 0);
        ship.Heading = 0;
        ship.Velocity = default;
        return game;
    }

    public static void Drive()
    {
        var game = ClearSky();
        var ship = game.Flagship;
        var shield = ship.Shield;
        Check.Tick(game, 30, new() { Boost = true });
        var standard = ClearSky();
        Check.Tick(standard, 30, new() { Thrust = 1 });
        Check.That(ship.Velocity.X > standard.Flagship.Velocity.X * 2 && ship.Shield < shield &&
            ship.Heat > standard.Flagship.Heat && ship.DriveOutput.Boosting, "Burst missing or free.");
        ship.Shield = 0;
        game.Step(new() { Boost = true });
        Check.That(!ship.DriveOutput.Boosting, "Empty shield funded boost.");
        game = ClearSky();
        ship = game.Flagship;
        var travel = new FlightInput { Travel = true };
        Check.Tick(game, Campaign.TravelSpool - 1, travel);
        Check.That(ship.TravelTicks == Campaign.TravelSpool - 1 && ship.Velocity == default, "Early travel.");
        var copy = Campaign.Deserialize(game.Serialize());
        Check.Tick(copy, 110, travel);
        Check.Tick(game, 110, travel);
        Check.That(game.Digest() == copy.Digest() && ship.Velocity.X > Campaign.DescribeFlight(ship.Hull, ship.Fit, 0).MaximumSpeed,
            "Travel speed or saved charge diverged.");
        game.Step(travel with { Brake = true });
        Check.That(ship.TravelTicks == 0, "Brake did not drop travel.");
        ship.Heat = 100;
        game.Step(travel with { Boost = true });
        Check.That(ship.TravelTicks == 0 && !ship.DriveOutput.Boosting, "Heat lock failed.");
        game = ClearSky();
        ship = game.Flagship;
        ship.Velocity = new(180, 0);
        Check.Tick(game, 240, new() { Retro = true });
        Check.That(ship.Velocity.Length() < 1 && Math.Abs(ship.Heading) > 2.8f, "Retro did not flip and settle.");
    }

    public static void Verbs()
    {
        var game = ClearSky();
        var ship = game.Flagship;
        ship.Velocity = new(120, 0);
        ship.Heading = 0;
        Check.Tick(game, 60, new() { Drift = true, Turn = 1, Thrust = 1 });
        Check.That(ship.Velocity == new Vector2(120, 0) && Math.Abs(ship.Heading) > 1.5f && ship.DriveOutput.Thrust == 0,
            $"Drift did not hold velocity while turning: v {ship.Velocity}, heading {ship.Heading}.");

        game = ClearSky();
        ship = game.Flagship;
        var shield = ship.Shield;
        game.Step(new() { Dash = true, Strafe = 1 });
        var right = new Vector2(0, 1);
        Check.That(Vector2.Dot(ship.Velocity, right) > Campaign.DashImpulse * .5f && ship.DashCooldown == Campaign.DashRecharge - 0 &&
            ship.Shield <= shield - Campaign.DashShieldCost + .01f, $"Dash missing, free or forward: v {ship.Velocity}.");
        var after = ship.Velocity;
        game.Step(new() { Dash = true, Strafe = 1 });
        Check.That(Vector2.Dot(ship.Velocity - after, right) < 5, "Dash ignored its cooldown.");
        var copy = Campaign.Deserialize(game.Serialize());
        Check.That(copy.Flagship.DashCooldown == ship.DashCooldown, "Dash cooldown did not survive a save.");
        Check.Tick(game, Campaign.DashRecharge, default);
        Check.That(ship.DashCooldown == 0, "Dash never recharged.");
        ship.Shield = Campaign.DashShieldCost - 1;
        var before = ship.Velocity;
        game.Step(new() { Dash = true });
        Check.That((ship.Velocity - before).Length() < 5, "An empty shield funded a dash.");

        game = ClearSky();
        ship = game.Flagship;
        ship.Heat = 95;
        ship.FireCooldown = 0;
        game.Step(new() { Vent = true, Fire = true });
        Check.That(ship.VentTicks > 0 && ship.Shield == 0 && ship.FireCooldown == 0, "Vent did not drop shields or lock the gun.");
        Check.Tick(game, Campaign.VentDuration, new() { Fire = true });
        Check.That(ship.Heat < 10 && ship.VentTicks == 0 && ship.Shield == 0, $"Vent left heat {ship.Heat} or shields regenerating.");
        game.Step(new() { Fire = true });
        Check.That(ship.FireCooldown > 0, "Gun stayed locked after the vent ended.");
        var hot = ClearSky();
        hot.Flagship.Heat = 95;
        Check.Tick(hot, Campaign.VentDuration, default);
        Check.That(hot.Flagship.Heat > 60, "Passive cooling matched a vent, so venting is pointless.");
    }

    public static void Guidance()
    {
        var game = ClearSky();
        var ship = game.Flagship;
        var berth = new FlightFix(default, default, 95);
        ship.Position = new(850, 250);
        ship.Velocity = new(80, -55);
        var copy = Campaign.Deserialize(game.Serialize());
        var controls = new List<FlightInput>();
        for (var i = 0; i < 720; i++)
        {
            var input = game.Guide(default, berth, Maneuver.Approach, 150);
            controls.Add(input);
            game.Step(input);
        }
        Check.That(!ship.Docked && ship.Position.Length() < Campaign.BerthRadius && ship.Velocity.Length() < 3,
            $"Berth approach ended at {ship.Position} v {ship.Velocity}.");
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(controls, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        foreach (var input in System.Text.Json.JsonSerializer.Deserialize<List<FlightInput>>(bytes,
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true })!) copy.Step(input);
        Check.That(game.Digest() == copy.Digest(), "Recorded guidance diverged.");
        Check.Give(game, new Dock());
        Check.Give(game, new Dock());
        foreach (var mode in new[] { Maneuver.Hold, Maneuver.Clockwise, Maneuver.Counterclockwise })
        {
            for (var i = 0; i < 600; i++) game.Step(game.Guide(default, berth, mode, 190));
            var motion = game.MotionAt(berth, 190);
            Check.That(Math.Abs(motion.Distance - 190) < 14 && Math.Abs(motion.Closing) < 3 &&
                (mode == Maneuver.Hold ? Math.Abs(motion.Slip) < 1 : mode == Maneuver.Clockwise ? motion.Slip < -25 : motion.Slip > 25),
                $"{mode} failed to settle: {motion}");
        }
        var drift = new FlightFix(default, new(34, -12));
        for (var i = 0; i < 180; i++) game.Step(game.Guide(default, drift, Maneuver.Match, 0));
        Check.That(Vector2.Distance(ship.Velocity, drift.Velocity) < 1, "Did not match inertial frame.");
        var manual = new FlightInput { Strafe = -1 };
        Check.That(game.Guide(manual, berth, Maneuver.Hold, 150) == manual, "Pilot input was overwritten.");
        game = Campaign.Legacy();
        var ice = game.Local.Rocks[0];
        ice.Scanned = true;
        ice.Material = Material.Ice;
        ice.Units = 18;
        game.Local.Rocks.RemoveRange(1, game.Local.Rocks.Count - 1);
        game.Flagship.Position = game.CloudFix(ice).Position;
        for (var i = 0; i < 360; i++)
            game.Step(game.Guide(new() { Skim = true }, game.CloudFix(ice), Maneuver.Approach, 0));
        Check.That(game.State.Progress.Condensed == 6 && game.MotionAt(game.CloudFix(ice), 0).Distance < 5,
            "Lost the rotating plume during skimming.");
    }

    public static void Instruments()
    {
        var game = ClearSky();
        var ship = game.Flagship;
        ship.Velocity = new(300, 0);
        ship.Heading = MathF.PI;
        var rock = Campaign.Legacy().Local.Rocks[0];
        rock.Position = ship.Position + new Vector2(205, 0);
        game.Local.Rocks.Add(rock);
        var track = game.PredictDrift();
        Check.That(track.Contact == rock.Id && track.ImpactIn is > .3f and < .7f &&
            track.Distance > track.BrakeDistance, "Missed flight path while facing away.");
        rock.Position += new Vector2(0, rock.Radius + 13);
        Check.That(game.PredictDrift().Contact == null, "False alarm on near miss.");
        rock.Position = ship.Position + new Vector2(rock.Radius + 26, 0);
        Check.That(game.PredictDrift().Distance < track.BrakeDistance, "Late warning missing.");
        game.Local.Rocks.Clear();
        var start = ship.Position;
        Check.Tick(game, 200, new() { Brake = true });
        Check.That(Math.Abs(Vector2.Distance(ship.Position, start) - track.BrakeDistance) < .1f, "Stop marker diverged.");
        ship.Velocity = new(300, 0);
        ship.Cargo = new(Ore: ship.Capacity);
        Check.That(game.PredictDrift().ReverseDistance > track.ReverseDistance, "Reverse prediction ignored mass.");
    }

    public static void Current()
    {
        var game = ClearSky();
        Check.That(game.Current == null, "Home gained a current.");
        var ship = game.Flagship;
        ship.Next = ship.Sector = new(2);
        game.Local.Rocks.Clear();
        var stream = game.Current!.Value;
        for (var i = 0; i <= 100; i++)
        {
            var approach = Vector2.Lerp(Campaign.Gate(ship.Sector, Catalog.Home), new(0, 177), i / 100f);
            Check.That(stream.Strength(approach) == 0, "Rime Cut stream captured the Home gate approach.");
        }
        ship.Position = new(0, stream.Center(0));
        var drift = new FlightInput { Assist = FlightAssist.Free };
        Check.Tick(game, 40, drift);
        var downstream = ship.Velocity.X;
        Check.That(downstream > 80 && !stream.Surge && ship.Heat < 5, "Quiet core lacked a tailwind.");
        ship.Position = new(0, stream.Center(0) + Slipstream.HalfWidth);
        ship.Velocity = default;
        Check.Tick(game, 40, drift);
        Check.That(ship.Velocity == default, "Flow leaked outside channel.");
        ship.Position = new(0, stream.Center(0));
        game.State.Tick = 10 * Campaign.TicksPerSecond - 1;
        Check.That(!game.Current!.Value.Surge, "Front arrived early.");
        var resumed = Campaign.Deserialize(game.Serialize());
        Check.Tick(game, 30, drift);
        Check.Tick(resumed, 30, drift);
        Check.That(game.Current!.Value.Surge && ship.Velocity.X < -50 && ship.Velocity.Y > 40 &&
            ship.Heat > 5 && game.Digest() == resumed.Digest(), "Surge or phase restore failed.");
        game.State.Tick = 16 * Campaign.TicksPerSecond;
        Check.That(!game.Current!.Value.Surge, "Throat did not reopen.");
        ship.Next = ship.Sector = new(4);
        var south = game.Current!.Value;
        Check.That(!south.North && south.Flow(0).X < 0 && south.Center(0) > 0, "Gas flow did not reverse.");
    }

    public static void Convoy()
    {
        var game = ClearSky();
        Check.Park(game, Catalog.Home);
        game.Of(Banner.Freehold).Credits = 6500;
        game.Local.Port!.Stock = new(Alloy: 54, Cells: 50);
        var pilot = game.Flagship;
        var wing = new Ship[2];
        for (var i = 0; i < wing.Length; i++)
        {
            Check.Give(game, new Commission(Hull.Escort, Catalog.Home));
            var member = wing[i] = game.State.Ships[^1];
            Check.Give(game, new Recruit(member.Id, member.RequiredCrew));
            Check.Give(game, new Assign(member.Id, new(Duty.Escort, Catalog.Home, Catalog.Home, Ward: pilot.Id)));
            member.Position = new(700, i == 0 ? 80 : -80);
        }
        Check.Give(game, new Dock());
        pilot.Position = new(750, 0);
        pilot.Heading = 0;
        Check.Give(game, new FormWing(WingShape.Line, true));
        Check.Tick(game, 240);
        Check.That(wing[0].Position.Y > 110 && wing[1].Position.Y < -110, $"Line lost slots {wing[0].Position} / {wing[1].Position}");
        Check.Give(game, new FormWing(WingShape.Hold, false));
        pilot.Position = new(1320, 0);
        Check.Tick(game, 300);
        Check.That(wing.All(s => Math.Abs(s.Position.X - 750) < 65) && game.WingReadiness().Closing == 2,
            "Hold moved with the lead.");
        Check.Give(game, new FormWing(WingShape.Column, false));
        Check.Tick(game, 600);
        Check.That(wing[0].Position.X > wing[1].Position.X && game.WingReadiness().Ready == 2, "Wing did not regroup.");
        SectorId next = new(1);
        pilot.Position = Campaign.Gate(Catalog.Home, next);
        foreach (var member in wing) member.Position = pilot.Position - new Vector2(100, 0);
        wing[1].Fuel = 0;
        var fuel = wing[0].Fuel;
        Check.That(game.PlotFlight(new(3), next) is { WingFuel: 0, ToStop: 1 }, "Preview omitted the dry escort.");
        var together = new Jump(next, Departure.Together);
        Check.That(!game.Execute(together).Ok && pilot.Sector == Catalog.Home && wing[0].Fuel == fuel &&
            game.WingReadiness().Blocked == 1, "Partial commitment despite fuel blocker.");
        var copy = Campaign.Deserialize(game.Serialize());
        Check.That(copy.State.Wing == game.State.Wing, "Lost formation on resume.");
        Check.Give(copy, new Jump(next, Departure.Ready));
        Check.That(copy.Find(wing[0].Id)!.Sector == next && copy.Find(wing[1].Id)!.Sector == Catalog.Home &&
            copy.Find(wing[0].Id)!.Fuel == fuel - 1, "Wrong partial jump manifest.");
        wing[1].Fuel = 1;
        var arrival = Campaign.Gate(next, Catalog.Home) * .93f;
        var obstacle = game.At(next).Rocks[0];
        obstacle.Position = arrival + Vector2.Normalize(arrival) * 100;
        Check.Give(game, together);
        Check.That(wing.All(s => s.Sector == next && Vector2.Distance(s.Position, obstacle.Position) > obstacle.Radius + 20) &&
            Vector2.Distance(wing[0].Position, wing[1].Position) > 40 && wing[0].Fuel == fuel - 1 && wing[1].Fuel == 0,
            "Convoy arrived on an obstacle or paid the wrong fuel.");
        Check.World(Campaign.Deserialize(game.Serialize()));
    }

    public static void Divert()
    {
        foreach (var side in new[] { -35, 0, 35 })
        {
            var game = ClearSky();
            var ship = game.Flagship;
            ship.Position = new(1200, 0);
            ship.Heading = MathF.PI;
            var rock = Campaign.Legacy().Local.Rocks[0];
            rock.Position = new(560, side);
            rock.Radius = 86;
            game.Local.Rocks.Add(rock);
            var berth = new FlightFix(default, default, 95);
            var closest = float.MaxValue;
            for (var i = 0; i < 1200; i++)
            {
                game.Step(game.Guide(default, berth, Maneuver.Approach, 150));
                closest = Math.Min(closest, Vector2.Distance(rock.Position, ship.Position));
            }
            Check.That(closest > rock.Radius + 23 && ship.Position.Length() < Campaign.BerthRadius &&
                ship.Velocity.Length() < 3, $"Missed detour at offset {side}, closest {closest}, ended {ship.Position}.");
        }
    }

    public static void Itinerary()
    {
        var game = ClearSky();
        var to = new SectorId(3);
        var via = new SectorId(1);
        var digest = game.Digest();
        var route = game.PlotFlight(to, via);
        Check.That(route is { Next.Value: 1, Hops: 2, ToStop: 1, WingFuel: null } && game.Digest() == digest,
            "Flight preview changed state or skipped its waypoint.");
        game.At(via).HostileSeconds = 30;
        Check.That(game.PlotFlight(to, via) == null && game.PlotFlight(to) is { Next.Value: 2, Hops: 2 },
            "Unsafe waypoint was ignored or the alternate safe lane was lost.");
        game.At(new(2)).HostileSeconds = 30;
        Check.That(game.PlotFlight(to) == null && game.PlotFlight(new(-1)) == null, "Unreachable course leaked a gate.");
    }

    public static void Jets()
    {
        var game = ClearSky();
        var ship = game.Flagship;
        game.Step(new() { Thrust = -1 });
        Check.That(ship.Velocity.X < 0 && ship.DriveOutput.Reverse > 0 && ship.DriveOutput.Thrust == 0, "Reverse jet failed.");
        ship.Velocity = default;
        ship.Heading = -MathF.PI / 2;
        Check.Tick(game, 30, new() { Strafe = 1 });
        Check.That(ship.Velocity.X > 5 && Math.Abs(ship.Velocity.Y) < .01f, "Jets ignored heading.");
        Check.Tick(game, 45, new() { Strafe = -1 });
        Check.That(ship.Velocity.X < 0 && ship.DriveOutput.Strafe < 0, "No opposite jet.");
        var bad = new FlightInput { Strafe = float.NaN };
        Check.That(!bad.IsFinite() && bad.Sanitized().IsIdle() && (bad with { Strafe = .1f }).WithDeadzone(.2f).IsIdle(),
            "Invalid or idle side axis survived.");
        var diagonal = ClearSky();
        var straight = ClearSky();
        diagonal.Step(new() { Thrust = 1, Strafe = 1 });
        straight.Step(new() { Thrust = 1 });
        Check.That(diagonal.Flagship.Velocity.Length() < straight.Flagship.Velocity.Length() &&
            diagonal.Flagship.Velocity.Y > 0, "Diagonal input exceeded engine budget.");
        ship.Velocity = new(70, 40);
        Check.Tick(game, 60, new() { Turn = 1, Assist = FlightAssist.Free });
        Check.That(ship.Velocity == new Vector2(70, 40), "Free drift lost momentum.");
        ship.Heading = ship.TurnSpeed = 0;
        Check.Tick(game, 60, new() { Assist = FlightAssist.Course });
        Check.That(Math.Abs(ship.Velocity.Y) < 4 && ship.Velocity.X > 60, "Course jets did not cancel slip.");
        Check.Tick(game, 120, new() { Assist = FlightAssist.Free, Brake = true });
        Check.That(ship.Velocity.Length() < 1, "Brake failed in free drift.");
    }
}
