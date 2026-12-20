using System.Numerics;
using FarClaim.Core;

namespace FarClaim.Scenarios;

// Localized hull damage: hits wear the section they strike, a worn-through section tears away with the hull's
// momentum and takes its function with it, and a lost hull separates into drifting sections instead of exploding.
internal static class SectionDamageScenarios
{
    private static Campaign Arena()
    {
        var game = Campaign.New(41702);
        Check.Park(game, Catalog.Home);
        game.Local.Rocks.Clear();
        game.State.Ships.RemoveAll(ship => ship.Id != game.Flagship.Id);
        Check.Give(game, new SetRelation(Banner.Cinder, Relation.War));
        return game;
    }

    private static Ship Spawn(Campaign game, Banner banner, Hull hull, Vector2 position, float heading = 0)
    {
        var spec = Catalog.Ship(hull);
        var fit = Catalog.DefaultFit(hull);
        var ship = new Ship
        {
            Id = new(game.State.NextShip++), Name = $"{banner} {hull} {game.State.NextShip}", Banner = banner, Hull = hull,
            Sector = Catalog.Home, Next = Catalog.Home, Fit = fit, Position = position, Heading = heading,
            HitPoints = spec.HullPoints, Crew = spec.Crew, FireCooldown = 600,
            Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
        };
        game.State.Ships.Add(ship);
        return ship;
    }

    // One bolt aimed at a hull-local point (X toward the prow, Y toward starboard, in hull radii).
    private static void Bolt(Campaign game, Ship target, Vector2 local, Vector2 from, Module gun = Module.Coilgun,
        float speed = 670, int damage = 14)
    {
        var forward = new Vector2(MathF.Cos(target.Heading), MathF.Sin(target.Heading));
        var across = new Vector2(-forward.Y, forward.X);
        var radius = Campaign.ShipRadius(target);
        var aim = target.Position + (forward * local.X + across * local.Y) * radius;
        game.State.Shots.Add(new()
        {
            Owner = new(9000), Emitter = gun, Banner = target.Banner == Banner.Cinder ? Banner.Freehold : Banner.Cinder, Position = from,
            Velocity = Vector2.Normalize(aim - from) * speed, Damage = damage, TicksLeft = 80
        });
    }

    // Holds the target in place with its shield down so each bolt reaches the hull.
    private static void Hold(Ship ship, Vector2 at, bool patch = true)
    {
        ship.Position = at;
        ship.Velocity = default;
        ship.TurnSpeed = 0;
        ship.Shield = 0;
        // A badly hurt AI hull would spool a withdrawal jump and leave the range.
        ship.Withdrawal = null;
        ship.TransitSeconds = 0;
        if (patch) ship.HitPoints = ship.MaximumHull;
    }

    public static void TornSection()
    {
        var game = Arena();
        var player = game.Flagship;
        player.Docked = false;
        var at = new Vector2(0, 600);
        Hold(player, at);
        player.Heading = 0;
        // A hull with a recorded bill, so the torn section carries salvage.
        player.ConstructionBill = new Load(Alloy: 60, Cells: 20);
        var salvage = game.Local.Flotsam.Sum(item => item.Units) + player.Payload;
        var drive = Campaign.SubsystemOutput(player, Subsystem.Drive);
        Signal? torn = null;
        var volleys = 0;
        // Kinetic bolts from dead astern strike the engine section.
        while (!player.Lost(HullSection.Engines) && volleys < 80)
        {
            Hold(player, at);
            Bolt(game, player, new(-.75f, 0), at + new Vector2(-400, 0));
            volleys++;
            Check.Tick(game, 40, observe: signal =>
            {
                if (signal is { Kind: NoticeKind.Break, Sections: not 0 } && signal.Subject == player.Id) torn = signal;
            });
        }
        Console.WriteLine($"  torn section: engines lost after {volleys} stern bolts; wear keel {player.WearOf(HullSection.Keel):0.00}, " +
            $"bridge {player.WearOf(HullSection.Bridge):0.00}; drive {drive:0.00} -> {Campaign.SubsystemOutput(player, Subsystem.Drive):0.00}");
        Check.That(player.Lost(HullSection.Engines) && player.Alive, "Stern bolts never tore the engine section away.");
        Check.That(!player.Lost(HullSection.Port) && !player.Lost(HullSection.Starboard) && !player.Lost(HullSection.Bridge) &&
            player.WearOf(HullSection.Bridge) == 0 && player.WearOf(HullSection.Port) == 0,
            "Stern hits wore sections they never struck.");
        Check.That(torn is { } signal && signal.Sections == 1 << (int)HullSection.Engines &&
            Vector2.Dot(signal.From - player.Position, Vector2.UnitX) < 0,
            "The torn engine section did not leave from the stern.");
        Check.That(Campaign.SubsystemOutput(player, Subsystem.Drive) is > .2f and < .4f && drive == 1,
            "Losing the engine section did not cut the drive to manoeuvring thrusters.");
        Check.That(game.Local.Flotsam.Sum(item => item.Units) + player.Payload > salvage, "The torn section dropped no salvage.");

        // Damage stays with the hull through a save.
        var reopened = Campaign.Deserialize(game.Serialize());
        Check.That(reopened.Flagship.Severed == player.Severed && reopened.Flagship.Wear!.SequenceEqual(player.Wear!),
            "Section damage did not survive a save.");
        game.Step();
        reopened.Step();
        Check.That(reopened.Digest() == game.Digest(), "Section damage diverged after reopening.");
        foreach (var corrupt in new Action<Ship>[]
        {
            ship => ship.Wear = [0, 0, 0],
            ship => ship.Wear = [0, 1.5f, 0, 0, 0],
            ship => ship.Severed = 1 << (int)HullSection.Keel,
            ship => { ship.Wear = null; ship.Severed = 1 << (int)HullSection.Port; },
        })
        {
            var broken = Campaign.Deserialize(game.Serialize());
            corrupt(broken.Flagship);
            var rejected = false;
            try { Campaign.Deserialize(broken.Serialize()); }
            catch (InvalidDataException) { rejected = true; }
            Check.That(rejected, "A save with invalid section damage was accepted.");
        }

        // A port rebuilds the lost section.
        Check.Park(game, Catalog.Home);
        var quote = game.QuoteRepair(player);
        Check.That(quote.Blocker is null && quote.WearCost >= Campaign.SectionRefitCost, "A torn section could not be quoted for repair.");
        Check.Give(game, new Repair(player.Id));
        Check.That(player.Severed == 0 && player.Wear is null && Campaign.SubsystemOutput(player, Subsystem.Drive) == 1,
            "A port repair did not rebuild the torn section.");
    }

    public static void ImpactWeight()
    {
        // The same 20-point hull blow on a frigate's port flank, by damage type, closing speed and angle.
        var game = Arena();
        float Wear(DamageType type, Vector2 velocity)
        {
            var target = Spawn(game, Banner.Freehold, Hull.Frigate, new(0, 600));
            var point = target.Position - Vector2.UnitY * Campaign.ShipRadius(target);
            Check.That(Campaign.SectionAt(target, point) == HullSection.Port, "A blow to the port side missed the port flank.");
            var hit = game.WearSection(target, point, 20, type, Campaign.ImpactSeverity(target, point, velocity, 670));
            game.State.Ships.Remove(target);
            return hit.Wear;
        }
        var square = Wear(DamageType.Kinetic, new(0, 670));
        var fast = Wear(DamageType.Kinetic, new(0, 900));
        var chase = Wear(DamageType.Kinetic, new(0, 420));
        var grazing = Wear(DamageType.Kinetic, new(-660, 120));
        var thermal = Wear(DamageType.Thermal, new(0, 670));
        var em = Wear(DamageType.Em, new(0, 670));
        Console.WriteLine($"  impact weight: square {square:0.000}, fast {fast:0.000}, chase {chase:0.000}, grazing {grazing:0.000}, " +
            $"thermal {thermal:0.000}, EM {em:0.000}");
        Check.That(fast > square && chase < square, "Closing speed did not weigh section wear.");
        Check.That(grazing > 0 && grazing < square * .6f, "A grazing blow wore a section as hard as a square one.");
        Check.That(square > thermal && thermal > em && em > 0, "Damage type did not weigh section wear.");

        // Every section answers to its own part of the hull.
        var probe = Spawn(game, Banner.Freehold, Hull.Frigate, new(0, 600), MathF.PI / 2);
        var r = Campaign.ShipRadius(probe);
        Check.That(Campaign.SectionAt(probe, probe.Position + new Vector2(0, -.8f * r)) == HullSection.Engines &&
            Campaign.SectionAt(probe, probe.Position + new Vector2(0, .3f * r)) == HullSection.Bridge &&
            Campaign.SectionAt(probe, probe.Position + new Vector2(0, .8f * r)) == HullSection.Keel &&
            Campaign.SectionAt(probe, probe.Position + new Vector2(.8f * r, 0)) == HullSection.Port &&
            Campaign.SectionAt(probe, probe.Position + new Vector2(-.8f * r, 0)) == HullSection.Starboard,
            "Hit locations did not follow the hull's heading.");
    }

    public static void Breakup()
    {
        var game = Arena();
        var target = Spawn(game, Banner.Cinder, Hull.Frigate, new(0, 600));
        var at = target.Position;
        Signal? breakup = null;
        var drift = new Vector2(30, -12);
        for (var volley = 0; volley < 300 && target.Alive; volley++)
        {
            Hold(target, at, patch: false);
            target.Velocity = drift;
            // Rake the starboard flank first so a section is already gone when the hull fails.
            Bolt(game, target, volley < 30 ? new(0, .8f) : new(.2f, 0), at + (volley < 30 ? new Vector2(0, 400) : new(400, 0)));
            Check.Tick(game, 30, observe: signal =>
            {
                if (signal.Kind == NoticeKind.Break && signal.Subject == target.Id && signal.Sections != 0) breakup = signal;
            });
        }
        Console.WriteLine($"  breakup: alive {target.Alive}, severed {target.Severed}, sections drifting {breakup?.Sections}");
        Check.That(!target.Alive && breakup is { } last && last.Sections == (Campaign.AllSections & ~target.Severed) &&
            (last.Sections & (1 << (int)HullSection.Keel)) != 0, "A lost hull did not separate into its remaining sections.");
        Check.That(target.Lost(HullSection.Starboard) && (breakup!.Value.Sections & (1 << (int)HullSection.Starboard)) == 0,
            "A section torn away earlier drifted off a second time.");
        Check.That(Vector2.Distance(breakup!.Value.To - breakup.Value.From, drift) < 20,
            "The separating sections did not carry the hull's drift.");
    }

    public static void SectionSpill()
    {
        // A torn flank sheds loose cargo before contracted freight; losing the contracted load closes the job.
        var game = Arena();
        var player = game.Flagship;
        player.Docked = false;
        var at = new Vector2(0, 600);
        Hold(player, at);
        player.Heading = 0;
        var capacity = player.Capacity;
        player.Cargo = new(Ore: capacity - 12, Cells: 12);
        var drop = game.State.Sectors.First(sector => sector.Id != Catalog.Home && sector.Port is { Owner: not Banner.Cinder });
        player.Freight = new FreightContract(new(1), new FreightTerms(Catalog.Home, drop.Id, Banner.Freehold, drop.Port!.Owner,
            Material.Cells, 12, 10, 60, 60, Collateral: 30), game.State.Tick + 600 * 60, FreightPhase.Loaded);
        game.State.LatestFreightId = Math.Max(game.State.LatestFreightId, 1);
        void Tear(HullSection section, Vector2 local, Vector2 from)
        {
            for (var volley = 0; volley < 120 && !player.Lost(section); volley++)
            {
                Hold(player, at);
                player.Heading = 0;
                Bolt(game, player, local, at + from);
                Check.Tick(game, 30);
            }
            Check.That(player.Lost(section) && player.Alive, $"Flank bolts never tore the {section} section away.");
        }
        Tear(HullSection.Port, new(0, -.8f), new(0, -400));
        var firstFlank = (player.Capacity, player.Cargo.Ore, player.Cargo.Cells);
        Check.That(player.Payload <= player.Capacity && player.Cargo.Cells == 12 && player.Freight is { Phase: FreightPhase.Loaded },
            $"A torn flank spilled contracted cells before loose ore: {firstFlank}, freight {player.LastFreight?.Outcome}.");
        Check.That(Campaign.Deserialize(game.Serialize()).Flagship.Freight == player.Freight, "A save lost the surviving freight.");
        Tear(HullSection.Starboard, new(0, .8f), new(0, 400));
        Console.WriteLine($"  section spill: hold {capacity} -> {firstFlank.Capacity} (ore {firstFlank.Ore}, cells {firstFlank.Cells}) -> " +
            $"{player.Capacity} (cells {player.Cargo.Cells}); freight {player.LastFreight?.Outcome}");
        Check.That(player.Payload <= player.Capacity && player.Cargo.Cells < 12 && player.Freight is null &&
            player.LastFreight is { Outcome: FreightOutcome.CargoLost }, "Spilling contracted cells left the freight job open.");
        Check.That(Campaign.Deserialize(game.Serialize()).Flagship.LastFreight?.Outcome == FreightOutcome.CargoLost,
            "A save after the spill did not load.");

        // A section's salvage leaves with it, so the final wreck pays only what is left of the half-bill.
        var wreckGame = Arena();
        var target = Spawn(wreckGame, Banner.Cinder, Hull.Frigate, new(0, 600));
        target.ConstructionBill = new Load(Alloy: 60, Cells: 20);
        var cap = Campaign.WreckRecovery(target);
        var spot = target.Position;
        for (var volley = 0; volley < 300 && target.Alive; volley++)
        {
            Hold(target, spot, patch: false);
            Bolt(wreckGame, target, volley < 30 ? new(0, .8f) : new(.2f, 0), spot + (volley < 30 ? new Vector2(0, 400) : new(400, 0)));
            Check.Tick(wreckGame, 30);
        }
        var alloy = wreckGame.Local.Flotsam.Where(item => item.Material == Material.Alloy).Sum(item => item.Units);
        var cells = wreckGame.Local.Flotsam.Where(item => item.Material == Material.Cells).Sum(item => item.Units);
        Console.WriteLine($"  wreck salvage: severed {target.Severed}, alloy {alloy}/{cap.Alloy}, cells {cells}/{cap.Cells}");
        Check.That(!target.Alive && target.Severed != 0 && alloy == cap.Alloy && cells == cap.Cells,
            $"Section and wreck salvage paid {alloy} alloy and {cells} cells against a {cap.Alloy}/{cap.Cells} cap.");
    }

    public static void Collision()
    {
        // An off-centre ram into a stationary frigate's starboard bow sets both hulls turning and wears the struck section.
        var game = Arena();
        var player = game.Flagship;
        player.Docked = false;
        player.Position = new(0, 600);
        player.Heading = MathF.PI / 2;
        player.Velocity = new(0, 170);
        player.Shield = 0;
        var frigate = Spawn(game, Banner.Cinder, Hull.Frigate, new(-14, 640));
        var (playerSpin, frigateSpin) = (0f, 0f);
        for (var tick = 0; tick < 4; tick++)
        {
            game.Step();
            playerSpin = MathF.Max(playerSpin, MathF.Abs(player.TurnSpeed));
            frigateSpin = MathF.Max(frigateSpin, MathF.Abs(frigate.TurnSpeed));
        }
        Console.WriteLine($"  collision: player spin {playerSpin:0.00}, frigate spin {frigateSpin:0.00}, " +
            $"frigate wear port {frigate.WearOf(HullSection.Port):0.000}, bridge {frigate.WearOf(HullSection.Bridge):0.000}, keel {frigate.WearOf(HullSection.Keel):0.000}");
        Check.That(playerSpin > .05f && frigateSpin > .05f,
            "An off-centre ram did not set the hulls turning.");
        Check.That(frigate.Wear is not null && player.Wear is not null, "A ram wore no section on either hull.");

        // Hulls are capsules along their keels: a ship lying off the prow touches at a distance where one off the
        // beam does not, and turning the hull swaps the two.
        var hauler = Spawn(game, Banner.Cinder, Hull.Hauler, new(400, 0));
        var escort = Spawn(game, Banner.Freehold, Hull.Escort, default);
        var gap = (Campaign.ShipRadius(hauler) + Campaign.ShipRadius(escort)) * .8f;
        bool Touches(Vector2 offset)
        {
            escort.Position = hauler.Position + offset;
            return Campaign.HullsTouch(hauler, escort, out _, out _, out _);
        }
        Check.That(Touches(new(gap, 0)) && !Touches(new(0, gap)), "Hull contact ignored the length of the hull.");
        hauler.Heading = MathF.PI / 2;
        escort.Heading = MathF.PI / 2;
        Check.That(!Touches(new(gap, 0)) && Touches(new(0, gap)), "Hull contact ignored the hull's heading.");
    }

    // The builder: every frame takes donor sections from sister frames within one size class, flanks stay balanced,
    // the price, mass and draw follow the sections, and the same rule guards the yard, blueprints and saves.
    public static void SectionBuild()
    {
        foreach (var hull in Catalog.Hulls)
        {
            var stock = Catalog.DefaultFit(hull);
            var donors = HullSections.Donors(hull).ToArray();
            Check.That(donors[0] == hull && donors.Length >= 2 && donors.Skip(1).All(d => d != hull && HullSections.Fits(hull, d)),
                $"{hull} offered no sister sections.");
            foreach (var donor in donors.Skip(1))
            foreach (var slot in HullSections.Slots)
            {
                var sections = new HullSections().With(slot, hull, donor, pair: true);
                var fit = stock with { Frame = stock.Frame with { Sections = sections } };
                var delta = sections.Total();
                Check.That(Campaign.DesignBlocker(hull, fit) is null, $"{donor} {slot} was refused on a {hull}: {Campaign.DesignBlocker(hull, fit)}");
                Check.That(Catalog.Mass(hull, fit) == Catalog.Mass(hull, stock) + delta.Mass &&
                    Catalog.Draw(fit) == Catalog.Draw(stock) + delta.Draw &&
                    Campaign.DesignPrice(hull, fit) == Catalog.Ship(hull).Price + delta.Price, $"{donor} {slot} budget diverged on {hull}.");
                var mounts = Catalog.Mounts(hull, fit);
                var keelBank = slot == HullSection.Keel ? Catalog.Mounts(donor) : Catalog.Mounts(hull);
                Check.That(mounts.Guns == keelBank.Guns && mounts.Cutters == keelBank.Cutters &&
                    mounts.Utilities == Catalog.Mounts(hull).Utilities && mounts.SupportsAuxiliary == Catalog.Mounts(hull).SupportsAuxiliary,
                    $"{donor} {slot} on {hull} mounted {mounts}, expected the keel's guns and cutters.");
                var plan = new Blueprint(1, "Hybrid", hull, fit, default, default);
                Check.That(Blueprint.Import(plan.Export()) == plan, $"Blueprint lost the {donor} {slot} on {hull}.");
            }
            foreach (var far in Catalog.Hulls.Where(h => !HullSections.Fits(hull, h)))
            {
                var fit = stock with { Frame = stock.Frame with { Sections = new(Keel: far) } };
                Check.That(Campaign.DesignBlocker(hull, fit) is { } issue && issue.StartsWith("Keel:") && issue.Contains("size class"),
                    $"A {far} keel fitted a {hull}.");
            }
            var odd = donors.Skip(1).Where(d => Catalog.HullTier(d) != Catalog.HullTier(hull)).Select(d => (Hull?)d).FirstOrDefault();
            if (odd is { } offTier)
            {
                var lopsided = stock with { Frame = stock.Frame with { Sections = new(Port: offTier) } };
                Check.That(Campaign.DesignBlocker(hull, lopsided) is { } issue && issue.Contains("flanks"), $"{hull} accepted lopsided flanks.");
            }
        }

        var game = Arena();
        var ship = game.Flagship;
        var hullType = ship.Hull;
        var sister = HullSections.Donors(hullType).Skip(1).First();
        var fitted = new HullSections().With(HullSection.Keel, hullType, sister).With(HullSection.Port, hullType, sister, pair: true);
        var before = ship.Fit;
        var design = before with { Frame = before.Frame with { Sections = fitted } };
        Check.That(Campaign.DesignBlocker(hullType, design with { Frame = design.Frame with { Layout = HullLayout.Starter } }) is { } grid &&
            grid.Contains("panel grid"), "A panel grid and fitted sections were accepted together.");
        var credits = game.Credits;
        var cost = Campaign.DesignDelta(before, design).NetCost;
        Check.That(cost == fitted.Total().Price, $"Section refit cost {cost}, expected {fitted.Total().Price}.");
        Check.Give(game, new InstallDesign(Catalog.Home, hullType, design, [ship.Id]));
        Check.That(ship.Fit.Frame.Sections == fitted && game.Credits == credits - cost, "The yard did not fit or charge for the sections.");
        Check.That(Campaign.Deserialize(game.Serialize()).Flagship.Fit.Frame.Sections == fitted, "A save lost the fitted sections.");
        Check.That(Catalog.Mounts(ship) == Catalog.Mounts(hullType) with { Guns = Catalog.Mounts(sister).Guns, Cutters = Catalog.Mounts(sister).Cutters },
            $"The flagship's {sister} keel mounted {Catalog.Mounts(ship)} instead of its own battery and cutters.");
        var far2 = Catalog.Hulls.FirstOrDefault(h => !HullSections.Fits(hullType, h));
        Check.That(!game.Execute(new InstallDesign(Catalog.Home, hullType, before with { Frame = before.Frame with { Sections = new(Keel: far2) } }, [ship.Id])).Ok,
            "The yard fitted an out-of-class keel.");
        Console.WriteLine($"  section build: {hullType} takes {string.Join("/", HullSections.Donors(hullType).Skip(1))}; keel+flanks from {sister} cost {cost} cr and mount {Catalog.Mounts(ship).Guns} gun/{Catalog.Mounts(ship).Cutters} cutter");
    }
}
