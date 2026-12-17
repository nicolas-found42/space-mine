using FarClaim.Core;

namespace FarClaim.Scenarios;

// Research note 02: treat recipes, facilities, station levels and yard hulls as one linked graph.
// Check the hard data for invalid entries, then evaluate economic reachability as a fixed point over
// the starter capabilities and report each blocked capability with its minimal missing inputs.
internal static class UnlockGraphScenarios
{
    private enum Kind { Material, Facility, Level, Hull }

    private readonly record struct Capability(Kind Kind, int Value)
    {
        public override string ToString() => Kind switch
        {
            Kind.Material => ((Material)Value).ToString(),
            Kind.Facility => Catalog.Station((Facility)Value).Name,
            Kind.Level => $"station level {Value}",
            _ => Catalog.Ship((Hull)Value).Name
        };
    }

    private sealed record Starter(HashSet<Material> Mined, HashSet<Facility> Facilities, int Level, bool PlantModules);

    private readonly record struct Edge(Capability Product, Capability[] Requires);

    public static void Run()
    {
        CatalogIntegrity();
        var game = Campaign.New(41702);
        var starter = StarterCapabilities(game);
        var edges = Edges();
        CheckAcyclic(edges);

        var (reached, blocked) = Evaluate(edges, starter);
        var everything = Catalog.Materials.Select(m => new Capability(Kind.Material, (int)m))
            .Concat(Catalog.Facilities.Select(f => new Capability(Kind.Facility, (int)f)))
            .Concat(Catalog.Hulls.Select(h => new Capability(Kind.Hull, (int)h)))
            .Append(new(Kind.Level, 3));
        var missing = everything.Where(item => !reached.Contains(item)).ToList();
        Check.That(missing.Count == 0, "Unreachable from the opening: " + string.Join("; ",
            missing.Select(item => $"{item} needs {string.Join(", ", blocked.GetValueOrDefault(item) ?? [])}")));

        // A refinery needs alloy while it, or a smelter plant, is the only alloy source: without either at
        // the start the graph must report that bootstrap deadlock instead of quietly reaching it.
        var stripped = starter with { Facilities = [], PlantModules = false };
        var (deadlocked, reasons) = Evaluate(edges, stripped);
        var refinery = new Capability(Kind.Facility, (int)Facility.Refinery);
        var alloy = new Capability(Kind.Material, (int)Material.Alloy);
        Check.That(!deadlocked.Contains(refinery) && !deadlocked.Contains(alloy) &&
            reasons.GetValueOrDefault(refinery) is { } needs && needs.Contains(alloy) && needs.Count <= 2,
            "The evaluator failed to report the refinery bootstrap deadlock with its minimal missing input.");
        var shipyard = new Capability(Kind.Facility, (int)Facility.Shipyard);
        Check.That(reasons.GetValueOrDefault(new Capability(Kind.Hull, (int)Hull.Frigate)) is { } frigate &&
            frigate.Contains(alloy) && !deadlocked.Contains(shipyard),
            "A blocked hull did not name the missing material behind its yard.");

        LiveGatesMatchGraph();
        Console.WriteLine($"  Unlock graph: {edges.Count} edges, acyclic; opening reaches {reached.Count} capabilities " +
            $"from {starter.Mined.Count} mined materials and {starter.Facilities.Count} starter facilities; " +
            $"stripped start reports {Facility.Refinery} blocked by {string.Join(", ", reasons[refinery])}.");
    }

    private static void CatalogIntegrity()
    {
        var hullNames = Catalog.Hulls.Select(hull => Catalog.Ship(hull).Name).ToList();
        var facilityNames = Catalog.Facilities.Select(facility => Catalog.Station(facility).Name).ToList();
        Check.That(hullNames.Distinct().Count() == hullNames.Count && facilityNames.Distinct().Count() == facilityNames.Count,
            "Duplicate hull or facility names.");
        foreach (var hull in Catalog.Hulls)
        {
            var spec = Catalog.Ship(hull);
            Check.That(spec.Price > 0 && spec.Materials.Total > 0 && Catalog.Materials.All(m => spec.Materials[m] >= 0),
                $"{spec.Name} has an invalid cost.");
        }
        foreach (var facility in Catalog.Facilities)
        {
            var spec = Catalog.Station(facility);
            Check.That(spec.Price > 0 && spec.Cost.Total > 0 && Catalog.Materials.All(m => spec.Cost[m] >= 0),
                $"{spec.Name} has an invalid cost.");
        }
        foreach (var material in Catalog.Materials)
            if (Catalog.TryGetRefiningRecipe(material, out var recipe))
                Check.That(recipe.Input == material && recipe.Output != material && recipe.InputUnits > 0 && recipe.OutputUnits > 0,
                    $"Refining recipe for {material} is invalid.");
        for (var level = 1; level < 3; level++)
            Check.That(Campaign.UpgradeCost(level).Total > 0 && Campaign.UpgradePrice(level) > 0, $"Station level {level + 1} has no cost.");
    }

    private static Starter StarterCapabilities(Campaign game)
    {
        var mined = new HashSet<Material>();
        foreach (var sector in game.State.Sectors)
        {
            if (!game.Charted(sector.Id) || game.IsDeadspace(sector.Id)) continue;
            var spec = Catalog.Sector(sector.Id);
            mined.Add(spec.Ore);
            mined.Add(spec.Trace);
        }
        var facilities = new HashSet<Facility>();
        var level = 0;
        foreach (var sector in game.State.Sectors)
            if (sector.Port is { Owner: Banner.Freehold } port)
            {
                foreach (var facility in Catalog.Facilities)
                    if (port.Has(facility)) facilities.Add(facility);
                level = Math.Max(level, port.Level);
            }
        // Plant modules are bought with credits alone, so they seed refining without a facility.
        var plants = Catalog.TryGetPlantRecipe(Module.Smelter, out _) && Catalog.TryGetPlantRecipe(Module.Fractionator, out _);
        return new(mined, facilities, Math.Max(1, level), plants);
    }

    private static List<Edge> Edges()
    {
        static Capability M(Material m) => new(Kind.Material, (int)m);
        static Capability F(Facility f) => new(Kind.Facility, (int)f);
        static IEnumerable<Capability> Inputs(Load load) => Catalog.Materials.Where(m => load[m] > 0).Select(M);
        var edges = new List<Edge>();
        foreach (var material in Catalog.Materials)
            if (Catalog.TryGetRefiningRecipe(material, out var recipe))
                edges.Add(new(M(recipe.Output), [M(recipe.Input), F(Facility.Refinery)]));
        foreach (var facility in Catalog.Facilities)
            edges.Add(new(F(facility), [.. Inputs(Catalog.Station(facility).Cost)]));
        for (var level = 2; level <= 3; level++)
            edges.Add(new(new(Kind.Level, level), [new(Kind.Level, level - 1), .. Inputs(Campaign.UpgradeCost(level - 1))]));
        foreach (var hull in Catalog.Hulls)
        {
            var gate = hull switch { Hull.Capital => 3, Hull.Frigate => 2, _ => 1 };
            edges.Add(new(new(Kind.Hull, (int)hull), [F(Facility.Shipyard), new(Kind.Level, gate), .. Inputs(Catalog.Ship(hull).Materials)]));
        }
        return edges;
    }

    private static void CheckAcyclic(List<Edge> edges)
    {
        // Hard prerequisites must form a DAG once recipe edges are counted as alternatives only.
        var hard = edges.Where(edge => edge.Product.Kind != Kind.Material).ToList();
        var state = new Dictionary<Capability, int>();
        bool Visit(Capability node)
        {
            if (state.TryGetValue(node, out var mark)) return mark == 2;
            state[node] = 1;
            foreach (var edge in hard.Where(edge => edge.Product == node))
                foreach (var need in edge.Requires)
                    if (!Visit(need)) return false;
            state[node] = 2;
            return true;
        }
        foreach (var edge in hard)
            Check.That(Visit(edge.Product), $"The unlock graph has a cycle through {edge.Product}.");
        Check.That(hard.Select(edge => edge.Product).Distinct().Count() == hard.Count, "Duplicate unlock definitions.");
    }

    private static (HashSet<Capability> Reached, Dictionary<Capability, List<Capability>> Blocked) Evaluate(
        List<Edge> edges, Starter starter)
    {
        var reached = new HashSet<Capability>(starter.Mined.Select(m => new Capability(Kind.Material, (int)m)));
        foreach (var facility in starter.Facilities) reached.Add(new(Kind.Facility, (int)facility));
        for (var level = 1; level <= starter.Level; level++) reached.Add(new(Kind.Level, level));
        if (starter.PlantModules)
            foreach (var module in new[] { Module.Smelter, Module.Fractionator })
                if (Catalog.TryGetPlantRecipe(module, out var recipe) && reached.Contains(new(Kind.Material, (int)recipe.Input)))
                    reached.Add(new(Kind.Material, (int)recipe.Output));
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var edge in edges)
                if (!reached.Contains(edge.Product) && edge.Requires.All(reached.Contains))
                    changed |= reached.Add(edge.Product);
        }
        var blocked = new Dictionary<Capability, List<Capability>>();
        foreach (var edge in edges)
        {
            if (reached.Contains(edge.Product)) continue;
            var needs = edge.Requires.Where(need => !reached.Contains(need)).ToList();
            if (!blocked.TryGetValue(edge.Product, out var known) || needs.Count < known.Count) blocked[edge.Product] = needs;
        }
        return (reached, blocked);
    }

    // The graph's level gates must match the live yard command, so tooltips and commands agree.
    private static void LiveGatesMatchGraph()
    {
        var game = Campaign.New(41702);
        var yard = game.State.Sectors.FirstOrDefault(sector => sector.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Shipyard));
        if (yard is null)
        {
            yard = game.State.Sectors.First(sector => sector.Port is { Owner: Banner.Freehold });
            yard.Port!.Facilities |= Catalog.Flag(Facility.Shipyard);
        }
        var port = yard.Port!;
        game.Flagship.Sector = game.Flagship.Next = yard.Id;
        game.Flagship.Docked = true;
        game.Of(Banner.Freehold).Credits = 100_000;
        foreach (var (hull, gate) in new[] { (Hull.Frigate, 2), (Hull.Capital, 3) })
        {
            port.Build = null;
            port.Level = gate - 1;
            Check.That(!game.Execute(new QueueHull(hull, yard.Id)).Ok, $"{Catalog.Ship(hull).Name} queued below level {gate}.");
            port.Level = gate;
            Check.That(game.Execute(new QueueHull(hull, yard.Id)).Ok, $"{Catalog.Ship(hull).Name} was refused at level {gate}.");
        }
    }
}
