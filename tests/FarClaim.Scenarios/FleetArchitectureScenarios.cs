using FarClaim.Core;

namespace FarClaim.Scenarios;

internal static class FleetArchitectureScenarios
{
    public static void Houses()
    {
        var focuses = new HashSet<FactionFocus>();
        var flags = new HashSet<int>();
        for (var seed = 0; seed < 10; seed++)
        {
            var game = Campaign.New(seed);
            var copy = Campaign.Deserialize(game.Serialize());
            var rerolled = Campaign.New(seed);
            var profiles = game.State.Factions.Select(f => f.Profile!).ToArray();
            Check.That(profiles.Select(p => p.Color).Distinct().Count() == 4 &&
                profiles.Select(p => p.House).Distinct().Count() == 4 &&
                profiles.Select(p => p.Focus).Distinct().Count() == 4, "Duplicate generated house.");
            flags.Add(profiles[0].Color);
            foreach (var banner in Catalog.Banners)
            {
                var profile = game.Of(banner).Profile!;
                focuses.Add(profile.Focus);
                Check.That(profile == copy.Of(banner).Profile && profile == rerolled.Of(banner).Profile,
                    "A generated flag or business changed on reload or restart.");
                if (banner == Banner.Freehold) continue;
                var fleet = game.State.Ships.Where(s => s.Banner == banner).ToList();
                Check.That(fleet.Any(s => s.Hull == profile.Tender), "Missing specialist crew.");
                if (profile.Focus == FactionFocus.Trading)
                    Check.That(fleet.Count(s => s.Order.Duty == Duty.Haul) == 2, "Trader missed freight duty.");
                if (profile.Focus == FactionFocus.Military)
                    Check.That(fleet.Count(s => s.Order.Duty == Duty.Patrol) == 2, "Guard missed patrol duty.");
            }
            copy.Of(Banner.Meridian).Profile = profiles[0];
            Check.That(!FactionProfile.Valid(copy.State.Factions), "Duplicate house passed validation.");
        }
        Check.That(flags.Count > 1 && focuses.SetEquals(Enum.GetValues<FactionFocus>()), "Chart seed did not vary identities.");
        Check.That(Campaign.Legacy().State.Factions.All(f => f.Profile == null), "Legacy campaign rerolled.");

        // Hold fleet size and yard conditions constant to isolate purchase preferences.
        foreach (var focus in focuses)
        {
            var profile = new FactionProfile(focus, 1, 1);
            int mining = 0, freight = 0, combat = 0, survey = 0;
            for (var i = 0; i < 10; i++)
            {
                switch (profile.Purchase(mining, freight, combat, survey, 3))
                {
                    case Hull.Hauler or Hull.Lighter: freight++; break;
                    case Hull.Escort or Hull.Frigate or Hull.Capital: combat++; break;
                    case Hull.Surveyor: survey++; break;
                    default: mining++; break;
                }
            }
            Check.That(focus switch
            {
                FactionFocus.Military => combat == 6 && freight == 1,
                FactionFocus.Trading => freight == 6 && combat == 1,
                FactionFocus.Mining => mining == 6,
                FactionFocus.Diplomacy => survey == 4,
                _ => mining == 4 && freight == 4
            }, $"Unexpected {focus} mix.");
        }
    }

    public static void RivalYards()
    {
        // Same starting roster, treasury and chart. Switch only the rival's business.
        static Hull Order(FactionFocus focus)
        {
            var game = Campaign.New(41702);
            const Banner flag = Banner.Meridian;
            var rival = game.Of(flag);
            var profile = rival.Profile!;
            var other = game.State.Factions.FirstOrDefault(f => f.Profile!.Focus == focus);
            if (other != null) other.Profile = other.Profile! with { Focus = profile.Focus };
            rival.Profile = profile with { Focus = focus };
            var yard = game.State.Sectors.Single(s => s.Port?.Owner == flag && s.Port.Has(Facility.Shipyard)).Port!;
            Check.Tick(game, 5 * Campaign.TicksPerSecond);
            var order = yard.Build ?? throw new InvalidOperationException($"No {focus} order.");
            Check.That(order.Buyer == flag && order.Phase == YardPhase.Building, "Unfunded rival order.");
            Console.WriteLine($"    {focus} yard funded {order.Hull} after five seconds.");
            return order.Hull;
        }
        Check.That(Order(FactionFocus.Trading) is Hull.Hauler or Hull.Lighter &&
            Order(FactionFocus.Military) is Hull.Escort or Hull.Frigate, "Rival yard ignored its focus.");

        var old = Campaign.New(41702);
        foreach (var faction in old.State.Factions) faction.Profile = null;
        var restored = Campaign.Deserialize(old.Serialize());
        Check.That(restored.State.Factions.All(f => f.Profile == null) &&
            restored.HouseLabel(Banner.Meridian) == Catalog.Faction(Banner.Meridian).Name,
            "A profile-less save acquired new identities.");
    }

    public static void Banks()
    {
        foreach (var hull in Catalog.Hulls)
        {
            var game = Campaign.New(41702);
            var ship = game.Flagship;
            game.Local.Rocks.Clear();
            ship.Hull = hull;
            ship.Fit = Catalog.DefaultFit(hull);
            ship.Crew = ship.RequiredCrew;
            ship.Position = new(500, 0);
            ship.Heading = 0;
            var bank = Catalog.Mounts(hull);
            var miner = hull is Hull.Miner or Hull.Dredger;
            var combat = hull is Hull.Escort or Hull.Frigate or Hull.Capital;
            Check.That(bank.Guns > 1 == combat && bank.Cutters > 1 == miner && bank.Utilities == (miner ? 3 : 2),
                $"Role mount mismatch on {hull}.");
            if (combat) Check.That(ship.Capacity < 70, "Military hold competes with mining.");
            if (miner) Check.That(ship.Capacity is >= 70 and < 95, "Mining hold outside role.");
            if (hull is Hull.Lighter or Hull.Hauler) Check.That(ship.Capacity >= 95, "Small merchant hold.");

            game.ClearSignals();
            game.Step(new(0, 0, false, false, true, true));
            var beams = game.Signals.Where(s => s.Kind == NoticeKind.Beam && s.Source == ship.Id).ToList();
            var shots = game.State.Shots.Where(s => s.Owner == ship.Id).ToList();
            Check.That(shots.Count == bank.Guns * (ship.Fit.Gun == Module.Scattergun ? 3 : 1) &&
                shots.Select(s => s.Position.Y).Distinct().Count() >= bank.Guns, $"{hull} fired {shots.Count} shots.");
            Check.That(beams.Count == bank.Cutters && beams.Select(b => b.Lane).Distinct().Count() == bank.Cutters &&
                beams.Select(b => b.From.Y).Distinct().Count() == bank.Cutters, $"{hull} cut {beams.Count} lanes.");

            var rigs = new RigPair(RigKit.Radiator, RigKit.Brake).MountDorsal(RigKit.Aperture);
            var fit = ship.Fit with { Rigs = rigs };
            Check.That((Campaign.DesignBlocker(hull, fit) == null) == miner, "Incorrect dorsal restriction.");
            if (!miner) continue;
            ship.Fit = fit;
            var loaded = Campaign.Deserialize(game.Serialize()).Flagship;
            Check.That(loaded.Fit.Rigs == rigs && loaded.Fit.ScanRadius() == Catalog.DefaultFit(hull).ScanRadius() + 170,
                "Lost the third kit or its scan bonus.");
            var offline = rigs with { DorsalOffline = true };
            Check.That(!offline.Has(RigKit.Aperture) && offline.Mass() == rigs.Mass() &&
                offline.Draw() == rigs.Draw() - 4 && rigs.Mount(false, RigKit.Aperture).Dorsal == RigKit.Empty,
                "Dorsal power breaker or kit relocation failed.");
        }
    }
}
