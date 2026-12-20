using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace FarClaim.Core;

public sealed record ModuleSpec(Slot Slot, string Name, int Price, int Mass, int Draw, int Heat, int Rating, string Effect)
{
    public bool IsActiveCooling() => Heat < 0;
    public bool IsPowerSource() => Slot == Slot.Core && Rating > 0;
    public bool IsPassive() => Draw <= 0 && Heat <= 0;
    public bool MatchesSlot(Slot slot) => Slot == slot;
    public int HeatGeneration() => Heat > 0 ? Heat : 0;
    public int CoolingCapacity() => Heat < 0 ? -Heat : 0;

    public float RatingPerTon() => Mass > 0 ? Rating / (float)Mass : 0f;
    public float PricePerTon() => Mass > 0 ? Price / (float)Mass : Price;
    public float ThermalEfficiency() => Heat > 0 ? Rating / (float)Heat : Rating;

    // Non-linear resale depreciation: intact hardware holds resale value well,
    // while sub-50% structural condition degrades sharply toward salvage value.
    public int ResaleValue(float condition = 1f, float marketFactor = 1f)
    {
        if (Price <= 0)
            return 0;

        var c = CatalogMath.Clamp01(condition);
        var m = Math.Clamp(CatalogMath.SanitizeFinite(marketFactor, 1f), 0.25f, 2.5f);
        var salvageFloor = 0.18f;
        var retention = salvageFloor + (0.72f - salvageFloor) * (c * MathF.Sqrt(c));
        var credits = Price * retention * m;
        return Math.Max(1, (int)MathF.Round(credits));
    }
}

public sealed record HullSpec(string Name, int Price, Load Materials, int Mass, int HullPoints, int Cargo, int Slots, int Crew, int GunScale)
{
    public bool SupportsSlot(Slot slot) => (uint)(int)slot < (uint)Math.Max(0, Slots);

    public int EffectiveCargoCapacity(ModuleSpec? holdModule)
    {
        var bonus = holdModule is { Slot: Slot.Hold } ? Math.Max(0, holdModule.Rating) : 0;
        long total = (long)Math.Max(0, Cargo) + bonus;
        return total > int.MaxValue ? int.MaxValue : (int)total;
    }

    public float ArmorDensity() => Mass > 0 ? HullPoints / (float)Mass : 0f;
    public float MassPerCrew() => Crew > 0 ? Mass / (float)Crew : Mass;
    public float GunScaleMultiplier() => GunScale > 0 ? MathF.Pow(GunScale / 7f, 0.85f) : 0f;

    // Surface-area radiator scaling follows the square-cube law (Mass^(2/3)),
    // creating natural thermal trade-offs between agile rigs and heavy hulls.
    public float BaseRadiatorCapacity() => Mass > 0 ? 2.1f * MathF.Pow(Mass, 2f / 3f) : 0f;

    // Superlinear repair cost: light hull abrasion is cheap; deep frame damage escalates sharply.
    public int EstimateRepairCost(float currentIntegrity)
    {
        var integrity = CatalogMath.Clamp01(currentIntegrity);
        var damage = 1f - integrity;
        if (damage <= 1e-4f || Price <= 0)
            return 0;

        var severityMultiplier = 0.32f + 0.58f * damage * damage;
        var cost = Price * damage * severityMultiplier;
        return Math.Max(1, (int)MathF.Ceiling(cost));
    }
}

public sealed record FacilitySpec(string Name, int Price, Load Cost, string Effect)
{
    // Orbital congestion surcharge scales mildly with existing station density.
    public int AdjustedBuildPrice(int existingFacilityCount)
    {
        if (Price <= 0)
            return 0;

        var count = Math.Clamp(existingFacilityCount, 0, 16);
        var congestionFactor = 1f + 0.06f * count + 0.01f * count * count;
        var scaled = Price * congestionFactor;
        return scaled >= int.MaxValue ? int.MaxValue : (int)MathF.Round(scaled);
    }

    public int CycleUpkeep(int totalFacilityCount)
    {
        if (Price <= 0)
            return 0;

        var count = Math.Clamp(totalFacilityCount, 1, 16);
        // Shared station infrastructure yields modest upkeep economy of scale.
        var efficiency = 1f / (1f + 0.06f * (count - 1));
        return Math.Max(1, (int)MathF.Round(Price * 0.045f * efficiency));
    }
}

public sealed record BannerSpec(string Name, string ShortName, string Doctrine)
{
    public bool MatchesIdentifier(ReadOnlySpan<char> token)
    {
        if (token.IsEmpty)
            return false;

        var trimmed = token.Trim();
        return trimmed.Equals(ShortName.AsSpan(), StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals(Name.AsSpan(), StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record SectorSpec(string Name, string Mark, Biome Biome, Vector2 Map, Material Ore, Material Trace, string Survey)
{
    public bool IsPrimarySource(Material material) => Ore == material;
    public bool IsTraceSource(Material material) => Trace == material;
    public bool Produces(Material material) => Ore == material || Trace == material;

    public float DistanceTo(SectorSpec other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var d = Vector2.Distance(Map, other.Map);
        return float.IsFinite(d) ? d : 0f;
    }

    public float DistanceSquaredTo(SectorSpec other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var d2 = Vector2.DistanceSquared(Map, other.Map);
        return float.IsFinite(d2) ? d2 : 0f;
    }

    public BiomeProfile Environment() => Catalog.BiomeEnvironment(Biome);

    public float YieldWeight(Material material)
    {
        var env = Catalog.BiomeEnvironment(Biome);
        var baseYield = material == Ore ? 1.0f : material == Trace ? 0.38f : 0f;
        return baseYield > 0f ? baseYield / env.MiningDifficulty : 0f;
    }
}

public enum ThermalState
{
    Nominal = 0,
    Warm = 1,
    Hot = 2,
    Critical = 3
}

[Flags]
public enum FitAuditFlags
{
    None = 0,
    MissingDrive = 1 << 0,
    MissingCore = 1 << 1,
    SlotMismatch = 1 << 2,
    SlotLimitExceeded = 1 << 3,
    PowerOverload = 1 << 4,
    PowerMarginTight = 1 << 5,
    ThermalSustainedDeficit = 1 << 6,
    ThermalIdleDeficit = 1 << 7,
    LowThrustToWeight = 1 << 8,
    Unshielded = 1 << 9,
    Unarmed = 1 << 10
}

public readonly record struct BiomeProfile(
    Biome Biome,
    float AmbientHeatOffset,
    float RadiatorEfficiency,
    float SensorMultiplier,
    float NavigationDrag,
    float HullAttritionPerUnit,
    float MiningDifficulty,
    float ShieldLoadFactor);

public readonly record struct BannerDoctrineProfile(
    Banner Banner,
    float TradeSpreadModifier,
    float IndustrialYieldBonus,
    float CombatAggression,
    float SurveyReachBonus,
    float RaidingPropensity,
    float DefensePriority);

public readonly record struct FitAudit(
    FitAuditFlags Flags,
    int InstalledModules,
    int SlotCapacity,
    int PowerDraw,
    int PowerCapacity,
    float SustainedThermalMargin,
    float ThrustToWeight)
{
    public bool IsLegal => (Flags & (FitAuditFlags.SlotMismatch | FitAuditFlags.SlotLimitExceeded)) == FitAuditFlags.None;
    public bool IsFlightCapable => IsLegal && (Flags & (FitAuditFlags.MissingDrive | FitAuditFlags.MissingCore | FitAuditFlags.PowerOverload)) == FitAuditFlags.None;
    public int PowerMargin => PowerCapacity - PowerDraw;
}

public readonly record struct ShipPerformanceProfile(
    int DryMass,
    float WetMass,
    int CargoCapacity,
    float CargoLoadRatio,
    int PowerDraw,
    int PowerCapacity,
    float PowerUtilization,
    float PowerEfficiency,
    float IdleHeatLoad,
    float PeakHeatLoad,
    float RadiatorCapacity,
    float ActiveCooling,
    float SustainedHeatMargin,
    float ThermalCapacity,
    float TimeToOverheatSeconds,
    float ThermalThrottleFactor,
    float ThrustToWeight,
    float EffectiveAcceleration,
    float CruiseSpeed,
    float TurnRateDegreesPerSec,
    float EffectiveShields,
    float EffectiveScanRange,
    float ExtractionRate,
    float WeaponBurstDps,
    float WeaponSustainedDps,
    float CombatRating,
    float IndustrialRating,
    float LogisticsRating,
    FitAudit Audit);

public readonly record struct RefiningRecipe(Material Input, int InputUnits, Material Output, int OutputUnits)
{
    public bool IsValid => InputUnits > 0 && OutputUnits > 0;
}

public readonly record struct RefiningResult(
    Material Input,
    Material Output,
    int ConsumedInput,
    int ProducedOutput,
    int RemainingInput)
{
    public bool ProducedAny => ProducedOutput > 0;
}

public readonly record struct MarketQuote(
    Material Material,
    int BasePrice,
    int MidPrice,
    int BidPrice,
    int AskPrice,
    float ScarcityMultiplier,
    float SpreadRatio)
{
    public int Spread => AskPrice - BidPrice;
}

public readonly record struct SectorStrategicMetrics(
    SectorId Sector,
    int Degree,
    int HopsFromHome,
    float DistanceFromHome,
    float BetweennessCentrality,
    bool IsChokepoint,
    float ResourceValueIndex,
    BiomeProfile Environment);

public readonly record struct RouteSummary(
    SectorId From,
    SectorId To,
    bool IsReachable,
    bool CanComplete,
    int Hops,
    float MapDistance,
    float EstimatedTransitSeconds,
    float CumulativeHazard,
    float AverageDrag,
    float PeakAmbientHeatOffset);

internal static class CatalogMath
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SanitizeFinite(float value, float fallback = 0f) =>
        float.IsFinite(value) ? value : fallback;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Clamp01(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SmoothStep(float edge0, float edge1, float x)
    {
        if (edge1 <= edge0)
            return x >= edge1 ? 1f : 0f;

        var t = Math.Clamp((SanitizeFinite(x) - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

public static partial class Catalog
{
    public static readonly Material[] Materials = Enum.GetValues<Material>();
    public static Module[] Modules { get; private set; } = Enum.GetValues<Module>();
    public static readonly Slot[] Slots = Enum.GetValues<Slot>();
    public static readonly Hull[] Hulls = Enum.GetValues<Hull>();
    public static readonly Facility[] Facilities = Enum.GetValues<Facility>();
    public static readonly Banner[] Banners = Enum.GetValues<Banner>();
    public static readonly Duty[] Duties = Enum.GetValues<Duty>();

    private static readonly ModuleSpec[] PartList =
    [
        new(Slot.Drive, "Vernier cluster", 95, 8, 6, 5, 128, "Agile and cool"),
        new(Slot.Drive, "Spindle torch", 245, 16, 16, 14, 216, "High sustained thrust"),
        new(Slot.Drive, "Vector lattice", 480, 12, 21, 8, 246, "Responsive heavy-hull drive"),
        new(Slot.Beam, "Needle cutter", 85, 5, 6, 17, 11, "Single-point extraction"),
        new(Slot.Beam, "Split cutter", 260, 12, 12, 23, 23, "Faster rock fracture"),
        new(Slot.Beam, "Bore resonator", 490, 22, 20, 31, 38, "Heavy-duty extraction"),
        new(Slot.Hold, "Clamp rack", 75, 6, 0, 0, 0, "Light cargo rack"),
        new(Slot.Hold, "Pannier frame", 195, 17, 0, 0, 19, "Adds 19 t of cargo"),
        new(Slot.Hold, "Armored vault", 385, 31, 0, 0, 32, "Adds 32 t of cargo"),
        new(Slot.Core, "Rail dynamo", 95, 10, 0, 0, 54, "54 power capacity"),
        new(Slot.Core, "Brazier core", 310, 24, 0, 4, 82, "82 power, runs warm"),
        new(Slot.Core, "Flux spindle", 655, 21, 0, -3, 110, "110 power, active cooling"),
        new(Slot.Scanner, "Echo transponder", 90, 3, 3, 1, 900, "900 survey radius"),
        new(Slot.Scanner, "Far-field array", 250, 7, 10, 3, 1080, "1080 survey radius"),
        new(Slot.Shield, "Film shield", 120, 8, 5, 5, 30, "30 points of shielding"),
        new(Slot.Shield, "Bulwark ring", 360, 17, 15, 9, 83, "83 points of shielding"),
        new(Slot.Gun, "Coil repeater", 110, 10, 7, 13, 14, "Fast midrange rounds"),
        new(Slot.Gun, "Arc lance", 405, 20, 20, 26, 31, "Long-range energy bolts"),
        new(Slot.Gun, "Shard volley", 330, 16, 15, 20, 11, "Three close-range rounds"),
        new(Slot.Plant, "Field smelter", 235, 14, 10, 7, 1, "Turns 3 ore into 1 alloy"),
        new(Slot.Plant, "Ice fractionator", 275, 12, 13, 5, 1, "2 fuel ice → 4 fuel or 1 cell"),
        new(Slot.Beam, "Fork cutter", 365, 15, 16, 25, 32, "Two parallel cuts on R"),
        new(Slot.Beam, "Vein sieve", 410, 10, 15, 21, 19, "R or Z recovers up to 2 t trace"),
        new(Slot.Beam, "Haul beam", 345, 16, 17, 18, 18, "R reels in loose cargo at range"),
        new(Slot.Gun, "Prism driver", 430, 17, 18, 25, 24, "Splits into three in flight"),
        new(Slot.Gun, "Stasis orb", 285, 13, 12, 14, 8, "Slows ships, rocks and cargo"),
        new(Slot.Gun, "Shield leech", 465, 15, 19, 25, 15, "Recovers half the shield it drains")
    ];

    private static readonly HullSpec[] HullList =
    [
        new("Wren rig", 360, new(Alloy: 2), 38, 105, 20, 7, 1, 7),
        new("Kestrel miner", 570, new(Alloy: 4), 62, 140, 70, 8, 2, 9),
        new("Tern hauler", 770, new(Alloy: 6), 96, 190, 95, 8, 2, 10),
        new("Pike escort", 960, new(Alloy: 8, Cells: 2), 80, 225, 19, 8, 3, 21),
        new("Stave frigate", 1660, new(Alloy: 14, Cells: 5), 151, 365, 37, 8, 4, 35),
        new("Keel capital", 2950, new(Alloy: 25, Cells: 10), 264, 620, 66, 8, 6, 61),
        new("Kite surveyor", 680, new(Alloy: 4, Cells: 1), 31, 88, 14, 7, 1, 6),
        new("Osprey dredger", 1080, new(Alloy: 9, Cells: 3), 98, 174, 82, 8, 3, 8),
        new("Manta lighter", 1320, new(Alloy: 12, Cells: 3), 145, 210, 116, 8, 4, 7)
    ];

    private static readonly FacilitySpec[] FacilityList =
    [
        new("Exchange", 280, new(Alloy: 5, Cells: 2), "Trade and a civilian reserve"),
        new("Refinery", 350, new(Alloy: 6, Cells: 2), "Ore to alloy, ice to cells"),
        new("Depot", 250, new(Alloy: 4, Cells: 1), "Expands warehouse capacity"),
        new("Shipyard", 650, new(Alloy: 10, Cells: 4), "Builds and recruits ships"),
        new("Battery", 430, new(Alloy: 7, Cells: 3), "Defends the orbital claim"),
        new("Claim relay", 570, new(Alloy: 9, Cells: 5), "Asserts territorial control")
    ];

    public static readonly Fitting Standard = new(Module.Vernier, Module.StarterBeam, Module.Rack, Module.Dynamo,
        Module.Echo, Module.Bubble, Module.Coilgun);

    private static readonly BannerSpec[] BannerList =
    [
        new("Wayfarer Freehold", "FREEHOLD", "Independent prospectors and convoy guilds"),
        new("Meridian Compact", "MERIDIAN", "Industrial trade and defended shipping lanes"),
        new("Cinder Regency", "CINDER", "Expansionist shipyards, escorts and raids"),
        new("Vesper Survey", "VESPER", "Long surveys, remote claims and precise strikes")
    ];

    private static readonly (SectorId A, SectorId B)[] ClassicLaneLinks =
    [
        (new(0), new(1)), (new(0), new(2)), (new(1), new(3)), (new(1), new(4)), (new(2), new(3)),
        (new(2), new(5)), (new(3), new(5)), (new(3), new(6)), (new(4), new(6)), (new(4), new(8)),
        (new(5), new(7)), (new(5), new(10)), (new(6), new(7)), (new(6), new(8)), (new(7), new(9)),
        (new(7), new(11)), (new(8), new(9)), (new(9), new(11)), (new(10), new(11))
    ];

    private static readonly SectorSpec[] SectorList = BuildSectorList();

    public static readonly (SectorId A, SectorId B)[] Lanes = BuildLanes(SectorList);

    internal static ReadOnlySpan<(SectorId A, SectorId B)> ClassicLanes => ClassicLaneLinks;

    private static SectorSpec[] BuildSectorList()
    {
        const int ClassicCount = 12;
        var sectors = new List<SectorSpec>(SectorCount)
        {
            new("Needle's Wake", "NW", Biome.Cinders, new(0.18f, 0.61f), Material.Ore, Material.Ice, "Iron and ice caught in the wake of a burnt moon."),
            new("Glass Orchard", "GO", Biome.Shards, new(0.31f, 0.38f), Material.Silica, Material.Ore, "Brittle silicate spires surround an old observatory."),
            new("Rime Cut", "RC", Biome.Veil, new(0.38f, 0.78f), Material.Ice, Material.Ore, "Cold fog hides deep shelves of process ice."),
            new("Copper Reach", "CR", Biome.Cinders, new(0.48f, 0.53f), Material.Ore, Material.Silica, "A hot belt and the crossroads of the inner charter."),
            new("Morrow Sound", "MS", Biome.Gas, new(0.43f, 0.16f), Material.Ice, Material.Silica, "A broad gas shadow along a surveyed trade corridor."),
            new("The Sinter", "TS", Biome.Cinders, new(0.64f, 0.72f), Material.Ore, Material.Silica, "Red clinker and wreck metal from a failed crossing."),
            new("Lacuna", "LA", Biome.Dark, new(0.63f, 0.35f), Material.Relics, Material.Silica, "A dark gap littered with intact survey instruments."),
            new("Anchor Deep", "AD", Biome.Veil, new(0.77f, 0.57f), Material.Ice, Material.Ore, "Slow ice reefs with long sightlines to the lanes."),
            new("Kiln Meridian", "KM", Biome.Gas, new(0.80f, 0.20f), Material.Ore, Material.Silica, "Old industrial space along the Compact's patrol route."),
            new("Sable Verge", "SV", Biome.Dark, new(0.92f, 0.42f), Material.Relics, Material.Ice, "An outer passage where the survey beacons go dark."),
            new("Candle Drift", "CD", Biome.Shards, new(0.76f, 0.88f), Material.Silica, Material.Ore, "A low belt reflecting the light of the Sinter."),
            new("The Still", "ST", Biome.Veil, new(0.91f, 0.74f), Material.Ice, Material.Relics, "Ice in the quiet beyond the final official beacon.")
        };

        // Extend the fixed inner chart to the default 100-sector frontier with
        // deterministic names, biomes, resource pairs, and jittered grid maps.
        string[] heads = ["Amber", "Brine", "Cobalt", "Dust", "Ember", "Frost", "Glimmer", "Hollow", "Iron", "Juniper", "Kite", "Lumen", "Mica", "Nettle", "Opal", "Pale", "Quill"];
        string[] tails = ["Basin", "Verge", "Reach", "Sound", "Spires", "Drift", "Hollow", "Garth", "Shelf", "Field", "Crossing", "Wake", "Passage"];
        var materialCycle = new[] { Material.Ore, Material.Silica, Material.Ice, Material.Relics };
        var usedNames = new HashSet<string>(sectors.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        var usedMarks = new HashSet<string>(sectors.Select(s => s.Mark), StringComparer.OrdinalIgnoreCase);
        var mapPoints = sectors.Select(s => s.Map).ToList();
        var candidates = new List<(float X, float Y, float Nearest)>();
        const int Grid = 11;
        for (var gy = 0; gy < Grid; gy++)
        for (var gx = 0; gx < Grid; gx++)
        {
            var cell = gy * Grid + gx;
            var jitterX = (Hash01(cell, 17) - 0.5f) * 0.036f;
            var jitterY = (Hash01(cell, 53) - 0.5f) * 0.036f;
            var x = Math.Clamp((gx + 0.5f) / Grid + jitterX, 0.04f, 0.96f);
            var y = Math.Clamp((gy + 0.5f) / Grid + jitterY, 0.04f, 0.96f);
            var nearest = mapPoints.Min(p => Vector2.DistanceSquared(p, new Vector2(x, y)));
            candidates.Add((x, y, nearest));
        }
        var ordered = candidates
            .OrderByDescending(c => c.Nearest)
            .ThenBy(c => (int)MathF.Round(c.Y * 1000f))
            .ThenBy(c => (int)MathF.Round(c.X * 1000f))
            .ToList();
        var nameTotal = heads.Length * tails.Length;
        for (var i = ClassicCount; i < SectorCount; i++)
        {
            var n = i - ClassicCount;
            var nameIndex = (n * 37 + 11) % nameTotal;
            var name = $"{heads[nameIndex % heads.Length]} {tails[nameIndex / heads.Length]}";
            var attempt = 0;
            while (!usedNames.Add(name))
            {
                attempt++;
                nameIndex = (nameIndex + 1) % nameTotal;
                name = $"{heads[nameIndex % heads.Length]} {tails[nameIndex / heads.Length]}";
                if (attempt > nameTotal) throw new InvalidOperationException("Sector name pool exhausted.");
            }
            var mark = $"S{i}";
            if (!usedMarks.Add(mark)) throw new InvalidOperationException("Sector mark pool exhausted.");
            var point = ordered[n];
            var ore = materialCycle[(i * 3 + i / 4) % materialCycle.Length];
            var trace = materialCycle[((i * 3 + i / 4) + 1 + i % 3) % materialCycle.Length];
            if (trace == ore) trace = materialCycle[(Array.IndexOf(materialCycle, ore) + 1) % materialCycle.Length];
            var biome = (Biome)((i * 2 + i / 5) % 5);
            sectors.Add(new(name, mark, biome, new(point.X, point.Y), ore, trace,
                $"Survey charter sector {i + 1}: a {biome.ToString().ToLowerInvariant()} frontier beyond the inner lanes."));
            mapPoints.Add(new(point.X, point.Y));
        }
        return [.. sectors];
    }

    private static float Hash01(int a, int b)
    {
        var h = unchecked((uint)(a * 374761393 + b * 668265263));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return (h ^ (h >> 16)) / 4294967296f;
    }

    private static (SectorId A, SectorId B)[] BuildLanes(SectorSpec[] sectors)
    {
        var lanes = new List<(SectorId A, SectorId B)>(SectorCount + 16);
        lanes.AddRange(ClassicLaneLinks);
        const int ClassicCount = 12;
        // Each new sector joins the tree of its nearest classic chart sector, so
        // every legacy route between the original 12 sectors stays unchanged.
        var roots = new int[SectorCount];
        for (var i = 0; i < ClassicCount; i++) roots[i] = i;
        for (var i = ClassicCount; i < SectorCount; i++)
        {
            var best = 0;
            var bestDist = float.PositiveInfinity;
            for (var root = 0; root < ClassicCount; root++)
            {
                var d = Vector2.DistanceSquared(sectors[i].Map, sectors[root].Map);
                if (d < bestDist) { bestDist = d; best = root; }
            }
            roots[i] = best;
        }
        var connected = new List<int>[ClassicCount];
        for (var r = 0; r < ClassicCount; r++) connected[r] = [r];
        for (var i = ClassicCount; i < SectorCount; i++)
        {
            var group = connected[roots[i]];
            var best = group[0];
            var bestDist = float.PositiveInfinity;
            foreach (var candidate in group)
            {
                var d = Vector2.DistanceSquared(sectors[i].Map, sectors[candidate].Map);
                if (d < bestDist || d == bestDist && candidate < best) { bestDist = d; best = candidate; }
            }
            lanes.Add((new(Math.Min(i, best)), new(Math.Max(i, best))));
            group.Add(i);
        }
        return [.. lanes];
    }

    public const int SectorCount = 100;
    public static readonly SectorId Home = new(0);

    // Facility bit indices matching FacilityList order.
    private const int ExchangeFacilityIndex = 0;
    private const int RefineryFacilityIndex = 1;
    private const int DepotFacilityIndex = 2;
    private const int ShipyardFacilityIndex = 3;
    private const int BatteryFacilityIndex = 4;
    private const int ClaimRelayFacilityIndex = 5;

    // Plant module indices matching PartList order.
    private const int FieldSmelterIndex = 19;
    private const int IceFractionatorIndex = 20;

    private const float ReferenceHullMass = 38f;
    private const float TieEpsilon = 1e-5f;

    // Private canonical snapshots shield hot-path queries from external mutation of public arrays.
    private static readonly Slot[] CanonicalSlots = Enum.GetValues<Slot>();
    private static readonly Material[] CanonicalMaterials = Enum.GetValues<Material>();
    private static readonly (SectorId A, SectorId B)[] CanonicalLanes = (Lanes.Clone() as (SectorId A, SectorId B)[])!;

    // CSR index of modules grouped by Slot for zero-allocation ReadOnlySpan<Module> queries.
    private static readonly int[] SlotModuleOffsets;
    private static readonly Module[] ModulesBySlot;

    // Precomputed sector topology (CSR adjacency + all-pairs shortest paths + strategic metrics).
    private static readonly int[] NeighborOffsets;
    private static readonly SectorId[] NeighborIds;
    private static readonly float[] NeighborLaneLengths;
    private static readonly int[] HopDistances;
    private static readonly int[] NextHopByHops;
    private static readonly float[] TravelDistances;
    private static readonly int[] NextHopByDistance;
    private static readonly SectorStrategicMetrics[] StrategicMetricsTable;

    // Precomputed resource logistics tables indexed by [sector * MaterialCount + materialIndex].
    private static readonly int MaterialCount;
    private static readonly int[] MinHopsToPrimaryMaterial;
    private static readonly int[] MinHopsToAnyMaterial;
    private static readonly int[] NearestPrimarySectorForMaterial;
    private static readonly int[] NearestAnySectorForMaterial;

    private static readonly BiomeProfile[] BiomeProfiles =
    [
        new(Biome.Cinders, AmbientHeatOffset: 0.18f, RadiatorEfficiency: 0.78f, SensorMultiplier: 0.90f, NavigationDrag: 1.08f, HullAttritionPerUnit: 0.08f, MiningDifficulty: 0.95f, ShieldLoadFactor: 1.12f),
        new(Biome.Shards, AmbientHeatOffset: 0.00f, RadiatorEfficiency: 1.00f, SensorMultiplier: 0.82f, NavigationDrag: 1.24f, HullAttritionPerUnit: 0.14f, MiningDifficulty: 1.18f, ShieldLoadFactor: 1.18f),
        new(Biome.Veil, AmbientHeatOffset: -0.14f, RadiatorEfficiency: 1.22f, SensorMultiplier: 0.70f, NavigationDrag: 1.12f, HullAttritionPerUnit: 0.03f, MiningDifficulty: 0.88f, ShieldLoadFactor: 0.96f),
        new(Biome.Gas, AmbientHeatOffset: 0.06f, RadiatorEfficiency: 0.92f, SensorMultiplier: 0.66f, NavigationDrag: 1.30f, HullAttritionPerUnit: 0.05f, MiningDifficulty: 1.05f, ShieldLoadFactor: 1.22f),
        new(Biome.Dark, AmbientHeatOffset: -0.20f, RadiatorEfficiency: 1.28f, SensorMultiplier: 0.58f, NavigationDrag: 1.00f, HullAttritionPerUnit: 0.02f, MiningDifficulty: 1.12f, ShieldLoadFactor: 0.92f)
    ];

    static Catalog()
    {
        if (SectorList.Length != SectorCount)
            throw new InvalidOperationException("SectorList length must match SectorCount.");

        // Build slot-grouped module CSR table.
        var slotCount = CanonicalSlots.Length;
        SlotModuleOffsets = new int[slotCount + 1];
        for (var i = 0; i < PartList.Length; i++)
        {
            var s = (int)PartList[i].Slot;
            if ((uint)s < (uint)slotCount)
                SlotModuleOffsets[s + 1]++;
        }

        for (var s = 0; s < slotCount; s++)
            SlotModuleOffsets[s + 1] += SlotModuleOffsets[s];

        ModulesBySlot = new Module[SlotModuleOffsets[slotCount]];
        var slotWriteCursor = new int[slotCount];
        Array.Copy(SlotModuleOffsets, slotWriteCursor, slotCount);
        for (var i = 0; i < PartList.Length; i++)
        {
            var s = (int)PartList[i].Slot;
            if ((uint)s < (uint)slotCount)
                ModulesBySlot[slotWriteCursor[s]++] = (Module)i;
        }

        // Validate and build CSR adjacency graph for sectors.
        var degree = new int[SectorCount];
        var seenEdge = new bool[SectorCount * SectorCount];
        var validEdgeCount = 0;
        for (var i = 0; i < CanonicalLanes.Length; i++)
        {
            var a = CanonicalLanes[i].A.Value;
            var b = CanonicalLanes[i].B.Value;
            if ((uint)a >= SectorCount || (uint)b >= SectorCount || a == b)
                throw new InvalidOperationException($"Invalid lane ({a}, {b}) in Catalog.Lanes.");

            if (seenEdge[a * SectorCount + b])
                continue;

            seenEdge[a * SectorCount + b] = seenEdge[b * SectorCount + a] = true;
            degree[a]++;
            degree[b]++;
            validEdgeCount++;
        }

        NeighborOffsets = new int[SectorCount + 1];
        for (var i = 0; i < SectorCount; i++)
            NeighborOffsets[i + 1] = NeighborOffsets[i] + degree[i];

        NeighborIds = new SectorId[validEdgeCount * 2];
        NeighborLaneLengths = new float[validEdgeCount * 2];
        var writeCursor = new int[SectorCount];
        Array.Copy(NeighborOffsets, writeCursor, SectorCount);

        Array.Clear(seenEdge);
        for (var i = 0; i < CanonicalLanes.Length; i++)
        {
            var a = CanonicalLanes[i].A.Value;
            var b = CanonicalLanes[i].B.Value;
            if (seenEdge[a * SectorCount + b])
                continue;

            seenEdge[a * SectorCount + b] = seenEdge[b * SectorCount + a] = true;

            var length = Vector2.Distance(SectorList[a].Map, SectorList[b].Map);
            if (!float.IsFinite(length) || length < 0f)
                length = 0f;

            var posA = writeCursor[a]++;
            NeighborIds[posA] = new(b);
            NeighborLaneLengths[posA] = length;

            var posB = writeCursor[b]++;
            NeighborIds[posB] = new(a);
            NeighborLaneLengths[posB] = length;
        }

        // Sort each sector's neighbor slice ascending by SectorId.Value for strict determinism.
        for (var s = 0; s < SectorCount; s++)
        {
            var start = NeighborOffsets[s];
            var end = NeighborOffsets[s + 1];
            for (var i = start + 1; i < end; i++)
            {
                var keyId = NeighborIds[i];
                var keyLen = NeighborLaneLengths[i];
                var j = i - 1;
                while (j >= start && NeighborIds[j].Value > keyId.Value)
                {
                    NeighborIds[j + 1] = NeighborIds[j];
                    NeighborLaneLengths[j + 1] = NeighborLaneLengths[j];
                    j--;
                }

                NeighborIds[j + 1] = keyId;
                NeighborLaneLengths[j + 1] = keyLen;
            }
        }

        // Precompute all-pairs shortest hops, shortest physical distances, and Brandes betweenness centrality.
        HopDistances = new int[SectorCount * SectorCount];
        NextHopByHops = new int[SectorCount * SectorCount];
        TravelDistances = new float[SectorCount * SectorCount];
        NextHopByDistance = new int[SectorCount * SectorCount];
        var centrality = new float[SectorCount];

        Array.Fill(HopDistances, -1);
        Array.Fill(NextHopByHops, -1);
        Array.Fill(TravelDistances, float.PositiveInfinity);
        Array.Fill(NextHopByDistance, -1);

        var queue = new int[SectorCount];
        var order = new int[SectorCount];
        var sigma = new int[SectorCount];
        var delta = new float[SectorCount];
        var visited = new bool[SectorCount];

        for (var s = 0; s < SectorCount; s++)
        {
            var rowOffset = s * SectorCount;

            // 1. Unweighted BFS for hop distances, deterministic next hops, and exact shortest-path counts.
            Array.Clear(sigma);
            Array.Clear(delta);
            HopDistances[rowOffset + s] = 0;
            NextHopByHops[rowOffset + s] = s;
            sigma[s] = 1;

            var head = 0;
            var tail = 0;
            var orderCount = 0;
            queue[tail++] = s;

            while (head < tail)
            {
                var u = queue[head++];
                order[orderCount++] = u;
                var nextDist = HopDistances[rowOffset + u] + 1;

                var start = NeighborOffsets[u];
                var end = NeighborOffsets[u + 1];
                for (var e = start; e < end; e++)
                {
                    var v = NeighborIds[e].Value;
                    var candidateFirst = u == s ? v : NextHopByHops[rowOffset + u];
                    var existingDist = HopDistances[rowOffset + v];

                    if (existingDist < 0)
                    {
                        HopDistances[rowOffset + v] = nextDist;
                        NextHopByHops[rowOffset + v] = candidateFirst;
                        sigma[v] = sigma[u];
                        queue[tail++] = v;
                    }
                    else if (existingDist == nextDist)
                    {
                        sigma[v] += sigma[u];
                        if (candidateFirst < NextHopByHops[rowOffset + v])
                            NextHopByHops[rowOffset + v] = candidateFirst;
                    }
                }
            }

            // Brandes dependency accumulation over BFS DAG.
            for (var i = orderCount - 1; i >= 0; i--)
            {
                var w = order[i];
                var distW = HopDistances[rowOffset + w];
                var start = NeighborOffsets[w];
                var end = NeighborOffsets[w + 1];

                for (var e = start; e < end; e++)
                {
                    var v = NeighborIds[e].Value;
                    if (HopDistances[rowOffset + v] == distW - 1 && sigma[w] > 0)
                        delta[v] += (sigma[v] / (float)sigma[w]) * (1f + delta[w]);
                }

                if (w != s)
                    centrality[w] += delta[w];
            }

            // 2. Deterministic O(V^2) Dijkstra for physical map travel distances.
            Array.Clear(visited);
            TravelDistances[rowOffset + s] = 0f;
            NextHopByDistance[rowOffset + s] = s;

            for (var step = 0; step < SectorCount; step++)
            {
                var u = -1;
                var bestDist = float.PositiveInfinity;
                for (var i = 0; i < SectorCount; i++)
                {
                    if (!visited[i] && TravelDistances[rowOffset + i] < bestDist)
                    {
                        bestDist = TravelDistances[rowOffset + i];
                        u = i;
                    }
                }

                if (u < 0)
                    break;

                visited[u] = true;
                var start = NeighborOffsets[u];
                var end = NeighborOffsets[u + 1];
                for (var e = start; e < end; e++)
                {
                    var v = NeighborIds[e].Value;
                    if (visited[v])
                        continue;

                    var alt = bestDist + NeighborLaneLengths[e];
                    var candidateFirst = u == s ? v : NextHopByDistance[rowOffset + u];
                    var current = TravelDistances[rowOffset + v];

                    if (alt < current - TieEpsilon)
                    {
                        TravelDistances[rowOffset + v] = alt;
                        NextHopByDistance[rowOffset + v] = candidateFirst;
                    }
                    else if (MathF.Abs(alt - current) <= TieEpsilon && candidateFirst < NextHopByDistance[rowOffset + v])
                    {
                        NextHopByDistance[rowOffset + v] = candidateFirst;
                    }
                }
            }
        }

        // Normalize Brandes centrality to [0, 1] and assemble per-sector strategic summaries.
        var centralityNorm = (SectorCount - 1) * (SectorCount - 2);
        StrategicMetricsTable = new SectorStrategicMetrics[SectorCount];
        for (var s = 0; s < SectorCount; s++)
        {
            var spec = SectorList[s];
            var normCentrality = centralityNorm > 0 ? centrality[s] / centralityNorm : 0f;
            var deg = degree[s];
            var env = BiomeEnvironment(spec.Biome);
            var resourceValue = (BasePrice(spec.Ore) + 0.38f * BasePrice(spec.Trace)) / env.MiningDifficulty;

            StrategicMetricsTable[s] = new SectorStrategicMetrics(
                Sector: new(s),
                Degree: deg,
                HopsFromHome: HopDistances[Home.Value * SectorCount + s],
                DistanceFromHome: TravelDistances[Home.Value * SectorCount + s],
                BetweennessCentrality: normCentrality,
                IsChokepoint: deg >= 3 && normCentrality >= 0.14f,
                ResourceValueIndex: resourceValue,
                Environment: env);
        }

        // Precompute material proximity tables for pricing and AI logistics.
        MaterialCount = CanonicalMaterials.Length;
        var tableSize = SectorCount * MaterialCount;
        MinHopsToPrimaryMaterial = new int[tableSize];
        MinHopsToAnyMaterial = new int[tableSize];
        NearestPrimarySectorForMaterial = new int[tableSize];
        NearestAnySectorForMaterial = new int[tableSize];
        Array.Fill(MinHopsToPrimaryMaterial, -1);
        Array.Fill(MinHopsToAnyMaterial, -1);
        Array.Fill(NearestPrimarySectorForMaterial, -1);
        Array.Fill(NearestAnySectorForMaterial, -1);

        for (var s = 0; s < SectorCount; s++)
        {
            for (var mIdx = 0; mIdx < MaterialCount; mIdx++)
            {
                var mat = CanonicalMaterials[mIdx];
                var bestPrimaryHops = int.MaxValue;
                var bestPrimaryDist = float.PositiveInfinity;
                var bestPrimarySector = -1;

                var bestAnyHops = int.MaxValue;
                var bestAnyDist = float.PositiveInfinity;
                var bestAnySector = -1;

                for (var t = 0; t < SectorCount; t++)
                {
                    var hops = HopDistances[s * SectorCount + t];
                    if (hops < 0)
                        continue;

                    var dist = TravelDistances[s * SectorCount + t];
                    var candidate = SectorList[t];

                    if (candidate.Ore == mat)
                    {
                        if (hops < bestPrimaryHops || (hops == bestPrimaryHops && dist < bestPrimaryDist - TieEpsilon))
                        {
                            bestPrimaryHops = hops;
                            bestPrimaryDist = dist;
                            bestPrimarySector = t;
                        }
                    }

                    if (candidate.Ore == mat || candidate.Trace == mat)
                    {
                        if (hops < bestAnyHops || (hops == bestAnyHops && dist < bestAnyDist - TieEpsilon))
                        {
                            bestAnyHops = hops;
                            bestAnyDist = dist;
                            bestAnySector = t;
                        }
                    }
                }

                var cell = s * MaterialCount + mIdx;
                if (bestPrimarySector >= 0)
                {
                    MinHopsToPrimaryMaterial[cell] = bestPrimaryHops;
                    NearestPrimarySectorForMaterial[cell] = bestPrimarySector;
                }

                if (bestAnySector >= 0)
                {
                    MinHopsToAnyMaterial[cell] = bestAnyHops;
                    NearestAnySectorForMaterial[cell] = bestAnySector;
                }
            }
        }
    }

    public static ModuleSpec Part(Module module)
    {
        var index = (int)module;
        if ((uint)index >= (uint)Parts.Length)
            throw new ArgumentOutOfRangeException(nameof(module), module, "Unknown module.");
        return Parts[index];
    }

    // Gimbal half-angle in radians: how far a gun mount slews off the bow to meet a locked target's lead point.
    // Long-range lances stay nearly bow-fixed; close-range and utility mounts swing wider. Non-guns return 0.
    public static float Gimbal(Module gun) => gun switch
    {
        Module.Coilgun => 4f * MathF.PI / 180f,
        Module.ArcLance => 1.5f * MathF.PI / 180f,
        Module.Scattergun => 6f * MathF.PI / 180f,
        Module.PrismDriver => 3f * MathF.PI / 180f,
        Module.StasisOrb => 8f * MathF.PI / 180f,
        Module.ShieldLeech => 5f * MathF.PI / 180f,
        _ => 0f
    };

    public static HullSpec Ship(Hull hull)
    {
        var index = (int)hull;
        if ((uint)index >= (uint)HullList.Length)
            throw new ArgumentOutOfRangeException(nameof(hull), hull, "Unknown hull.");
        return Ships[index];
    }

    public static FacilitySpec Station(Facility facility)
    {
        var index = (int)facility;
        if ((uint)index >= (uint)FacilityList.Length)
            throw new ArgumentOutOfRangeException(nameof(facility), facility, "Unknown facility.");
        return FacilityList[index];
    }

    public static BannerSpec Faction(Banner banner)
    {
        var index = (int)banner;
        if ((uint)index >= (uint)BannerList.Length)
            throw new ArgumentOutOfRangeException(nameof(banner), banner, "Unknown banner.");
        return BannerList[index];
    }

    public static SectorSpec Sector(SectorId id)
    {
        var index = id.Value;
        if ((uint)index >= (uint)SectorList.Length)
            throw new ArgumentOutOfRangeException(nameof(id), id, "SectorId out of range.");
        return SectorList[index];
    }

    public static bool TryPart(Module module, out ModuleSpec? spec)
    {
        var index = (int)module;
        if ((uint)index < (uint)Parts.Length)
        {
            spec = Parts[index];
            return true;
        }

        spec = null;
        return false;
    }

    public static bool TryShip(Hull hull, out HullSpec? spec)
    {
        var index = (int)hull;
        if ((uint)index < (uint)HullList.Length)
        {
            spec = Ships[index];
            return true;
        }

        spec = null;
        return false;
    }

    public static bool TryStation(Facility facility, out FacilitySpec? spec)
    {
        var index = (int)facility;
        if ((uint)index < (uint)FacilityList.Length)
        {
            spec = FacilityList[index];
            return true;
        }

        spec = null;
        return false;
    }

    public static bool TryFaction(Banner banner, out BannerSpec? spec)
    {
        var index = (int)banner;
        if ((uint)index < (uint)BannerList.Length)
        {
            spec = BannerList[index];
            return true;
        }

        spec = null;
        return false;
    }

    public static bool IsValidSector(SectorId id) => (uint)id.Value < (uint)SectorList.Length;

    public static bool TrySector(SectorId id, out SectorSpec? spec)
    {
        var index = id.Value;
        if ((uint)index < (uint)SectorList.Length)
        {
            spec = SectorList[index];
            return true;
        }

        spec = null;
        return false;
    }

    public static bool TryParseSectorMark(ReadOnlySpan<char> mark, out SectorId id)
    {
        var trimmed = mark.Trim();
        if (!trimmed.IsEmpty)
        {
            for (var i = 0; i < SectorList.Length; i++)
            {
                if (trimmed.Equals(SectorList[i].Mark.AsSpan(), StringComparison.OrdinalIgnoreCase))
                {
                    id = new(i);
                    return true;
                }
            }
        }

        id = default;
        return false;
    }

    public static int BasePrice(Material material) => ActivePack?.Prices.TryGetValue(material, out var price) == true ? price : material switch
    {
        Material.Ore => 15,
        Material.Silica => 20,
        Material.Ice => 12,
        Material.Alloy => 39,
        Material.Cells => 26,
        Material.Relics => 68,
        _ => throw new ArgumentOutOfRangeException(nameof(material))
    };

    public static Facilities Flag(Facility facility)
    {
        var index = (int)facility;
        if ((uint)index >= (uint)FacilityList.Length)
            throw new ArgumentOutOfRangeException(nameof(facility), facility, "Unknown facility.");
        return (Facilities)(1 << index);
    }

    public static bool HasFacility(Facilities mask, Facility facility)
    {
        var index = (int)facility;
        if ((uint)index >= (uint)FacilityList.Length)
            return false;
        return ((int)mask & (1 << index)) != 0;
    }

    public static int CountFacilities(Facilities mask)
    {
        var validBits = (1 << FacilityList.Length) - 1;
        return BitOperations.PopCount((uint)((int)mask & validBits));
    }

    public static Facilities CombineFacilities(ReadOnlySpan<Facility> facilities)
    {
        var bits = 0;
        for (var i = 0; i < facilities.Length; i++)
        {
            var index = (int)facilities[i];
            if ((uint)index < (uint)FacilityList.Length)
                bits |= 1 << index;
        }

        return (Facilities)bits;
    }

    public static ReadOnlySpan<Module> ModulesForSlot(Slot slot)
    {
        var s = (int)slot;
        if ((uint)s >= (uint)CanonicalSlots.Length)
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown slot.");

        if (packedSlots != null) return packedSlots[s];
        var start = SlotModuleOffsets[s];
        var count = SlotModuleOffsets[s + 1] - start;
        return ModulesBySlot.AsSpan(start, count);
    }

    // Save IDs are append-only. Licensing, career milestones and costs follow the
    // equivalent industrial class, independent of the position in the catalogue.
    internal static int HullTier(Hull hull) => hull switch
    {
        Hull.Surveyor => (int)Hull.Rig,
        Hull.Dredger => (int)Hull.Miner,
        Hull.Lighter => (int)Hull.Hauler,
        _ => (int)hull
    };

    public static Fitting DefaultFit(Hull hull) => hull switch
    {
        Hull.Surveyor => Standard with { Drive = Module.Torch, Scanner = Module.SurveyArray, Core = Module.HotCore },
        Hull.Dredger => Standard with { Beam = Module.DeepBeam, Core = Module.FluxCore },
        Hull.Lighter => Standard with { Drive = Module.Torch, Beam = Module.HaulBeam, Hold = Module.ExpandedRack, Core = Module.HotCore },
        Hull.Miner => Standard with { Beam = Module.SplitBeam, Core = Module.HotCore },
        Hull.Hauler => Standard with { Drive = Module.Torch, Hold = Module.ExpandedRack, Core = Module.HotCore },
        Hull.Escort => Standard with { Drive = Module.Torch, Gun = Module.Scattergun, Core = Module.HotCore },
        Hull.Frigate or Hull.Capital => Standard with
        {
            Drive = Module.VectorDrive,
            Core = Module.FluxCore,
            Gun = Module.ArcLance,
            Shield = Module.Bulwark
        },
        _ => Standard
    };

    public static int Mass(Hull hull, in Fitting fit)
    {
        long mass = Ship(hull).Mass + fit.AddedMass();
        var slots = CanonicalSlots;
        for (var i = 0; i < slots.Length; i++)
        {
            if (fit.At(slots[i]) is { } part)
                mass += Part(part).Mass;
        }

        return mass > int.MaxValue ? int.MaxValue : (int)mass;
    }

    public static int Draw(in Fitting fit)
    {
        long draw = fit.AddedDraw();
        var slots = CanonicalSlots;
        for (var i = 0; i < slots.Length; i++)
        {
            if (fit.At(slots[i]) is { } part)
                draw += Part(part).Draw;
        }

        return draw > int.MaxValue ? int.MaxValue : (int)draw;
    }

    public static int CoreCapacity(in Fitting fit) =>
        fit.At(Slot.Core) is { } core && TryPart(core, out var spec) && spec is { Slot: Slot.Core }
            ? Math.Max(0, spec.Rating)
            : 0;

    public static int CargoCapacity(Hull hull, in Fitting fit)
    {
        var hullSpec = Ship(hull);
        ModuleSpec? holdSpec = fit.At(Slot.Hold) is { } hold && TryPart(hold, out var spec) ? spec : null;
        return hullSpec.EffectiveCargoCapacity(holdSpec);
    }

    public static int NetHeat(in Fitting fit)
    {
        long heat = 0;
        var slots = CanonicalSlots;
        for (var i = 0; i < slots.Length; i++)
        {
            if (fit.At(slots[i]) is { } part)
                heat += Part(part).Heat;
        }

        return (int)Math.Clamp(heat, int.MinValue, int.MaxValue);
    }

    public static int TotalBuildPrice(Hull hull, in Fitting fit)
    {
        long total = Ship(hull).Price + fit.AddedPrice();
        var slots = CanonicalSlots;
        for (var i = 0; i < slots.Length; i++)
        {
            if (fit.At(slots[i]) is { } part)
                total += Part(part).Price;
        }

        return total > int.MaxValue ? int.MaxValue : (int)total;
    }

    public static BiomeProfile BiomeEnvironment(Biome biome)
    {
        for (var i = 0; i < BiomeProfiles.Length; i++)
        {
            if (BiomeProfiles[i].Biome == biome)
                return BiomeProfiles[i];
        }

        throw new ArgumentOutOfRangeException(nameof(biome), biome, "Unknown biome.");
    }

    public static BannerDoctrineProfile DoctrineProfile(Banner banner)
    {
        var index = (int)banner;
        if ((uint)index >= (uint)BannerList.Length)
            throw new ArgumentOutOfRangeException(nameof(banner), banner, "Unknown banner.");

        return index switch
        {
            0 => new(banner, TradeSpreadModifier: 0.90f, IndustrialYieldBonus: 1.06f, CombatAggression: 0.85f, SurveyReachBonus: 1.08f, RaidingPropensity: 0.20f, DefensePriority: 0.95f),
            1 => new(banner, TradeSpreadModifier: 0.78f, IndustrialYieldBonus: 1.14f, CombatAggression: 0.95f, SurveyReachBonus: 1.00f, RaidingPropensity: 0.12f, DefensePriority: 1.25f),
            2 => new(banner, TradeSpreadModifier: 1.18f, IndustrialYieldBonus: 1.08f, CombatAggression: 1.30f, SurveyReachBonus: 0.92f, RaidingPropensity: 0.85f, DefensePriority: 1.05f),
            3 => new(banner, TradeSpreadModifier: 1.02f, IndustrialYieldBonus: 0.98f, CombatAggression: 1.08f, SurveyReachBonus: 1.28f, RaidingPropensity: 0.32f, DefensePriority: 1.10f),
            _ => throw new ArgumentOutOfRangeException(nameof(banner), banner, "Unknown banner.")
        };
    }

    // Hysteresis-guarded thermal state machine prevents rapid threshold oscillation
    // when ships cruise or fire near thermal equilibrium boundaries.
    public static ThermalState StepThermalState(ThermalState current, float heatFraction)
    {
        var h = Math.Max(0f, CatalogMath.SanitizeFinite(heatFraction));
        return current switch
        {
            ThermalState.Nominal => h >= 0.96f ? ThermalState.Critical
                : h >= 0.80f ? ThermalState.Hot
                : h >= 0.55f ? ThermalState.Warm
                : ThermalState.Nominal,

            ThermalState.Warm => h >= 0.96f ? ThermalState.Critical
                : h >= 0.80f ? ThermalState.Hot
                : h <= 0.48f ? ThermalState.Nominal
                : ThermalState.Warm,

            ThermalState.Hot => h >= 0.96f ? ThermalState.Critical
                : h <= 0.48f ? ThermalState.Nominal
                : h <= 0.72f ? ThermalState.Warm
                : ThermalState.Hot,

            ThermalState.Critical => h <= 0.48f ? ThermalState.Nominal
                : h <= 0.72f ? ThermalState.Warm
                : h <= 0.88f ? ThermalState.Hot
                : ThermalState.Critical,

            _ => h >= 0.96f ? ThermalState.Critical
                : h >= 0.80f ? ThermalState.Hot
                : h >= 0.55f ? ThermalState.Warm
                : ThermalState.Nominal
        };
    }

    public static FitAudit AuditFit(Hull hull, Fitting fit, Biome? biome = null)
    {
        var profile = EvaluateShip(hull, fit, cargoMass: 0f, biome: biome);
        return profile.Audit;
    }

    // Coupled propulsion, power-sag, square-cube thermal dissipation, and combat/industrial model.
    public static ShipPerformanceProfile EvaluateShip(
        Hull hull,
        Fitting fit,
        float cargoMass = 0f,
        Biome? biome = null,
        float hullIntegrity = 1f,
        float heatFraction = 0f)
    {
        var hullSpec = Ship(hull);
        var env = biome.HasValue
            ? BiomeEnvironment(biome.Value)
            : new BiomeProfile(Biome.Shards, 0f, 1f, 1f, 1f, 0f, 1f, 1f);

        var flags = FitAuditFlags.None;
        long dryMassLong = hullSpec.Mass + fit.AddedMass();
        long drawLong = 0;
        var installedCount = 0;

        var driveRating = 0;
        var beamRating = 0;
        var holdRating = 0;
        var coreRating = 0;
        var scanRating = 0;
        var shieldRating = 0;
        var gunRating = 0;
        var gunVolleyCount = 0;
        var plantRating = 0;

        float idleHeat = 0f;
        float peakHeat = 0f;
        float activeCoolingUnits = 0f;
        float gunHeat = 0f;

        var slots = CanonicalSlots;
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            if (fit.At(slot) is not { } module)
                continue;

            installedCount++;
            if (!hullSpec.SupportsSlot(slot))
                flags |= FitAuditFlags.SlotLimitExceeded;

            var spec = Part(module);
            if (spec.Slot != slot)
                flags |= FitAuditFlags.SlotMismatch;

            dryMassLong += spec.Mass;
            drawLong += spec.Draw;

            if (spec.Heat < 0)
            {
                activeCoolingUnits += -spec.Heat;
            }
            else if (spec.Heat > 0)
            {
                peakHeat += spec.Heat;
                // Continuous baseline load excludes intermittent gun/beam bursts.
                if (slot != Slot.Gun && slot != Slot.Beam)
                    idleHeat += spec.Heat;
            }

            switch (slot)
            {
                case Slot.Drive:
                    driveRating = Math.Max(0, spec.Rating);
                    break;
                case Slot.Beam:
                    beamRating = Math.Max(0, spec.Rating);
                    break;
                case Slot.Hold:
                    holdRating = Math.Max(0, spec.Rating);
                    break;
                case Slot.Core:
                    coreRating = Math.Max(0, spec.Rating);
                    break;
                case Slot.Scanner:
                    scanRating = Math.Max(0, spec.Rating);
                    break;
                case Slot.Shield:
                    shieldRating = Math.Max(0, spec.Rating);
                    break;
                case Slot.Gun:
                    gunRating = Math.Max(0, spec.Rating);
                    gunVolleyCount = module == Module.Scattergun ? 3 : 1;
                    gunHeat = Math.Max(0, spec.Heat);
                    break;
                case Slot.Plant:
                    plantRating = Math.Max(0, spec.Rating);
                    break;
            }
        }

        var auxiliaryRating = 0f;
        if (fit.Frame.AuxiliaryGun is { } auxiliary && Fitting.Fits(Slot.Gun, auxiliary))
        {
            var weapon = Part(auxiliary);
            auxiliaryRating = weapon.Rating * (auxiliary == Module.Scattergun ? 3 : 1) * ShipFrame.AuxiliaryOutput;
            gunHeat += Math.Max(0, weapon.Heat);
            peakHeat += Math.Max(0, weapon.Heat);
        }
        if (fit.Frame.LayoutBlocker(hull, fit.HasPlant()) is not null)
            flags |= FitAuditFlags.SlotLimitExceeded;

        drawLong += fit.AddedDraw();
        activeCoolingUnits += fit.AddedCooling();
        if (!fit.Rigs.Valid(hull) || fit.Rigs.Calibration() > RigPair.Limit(hull)) flags |= FitAuditFlags.SlotLimitExceeded;
        if (installedCount > hullSpec.Slots)
            flags |= FitAuditFlags.SlotLimitExceeded;
        if (driveRating <= 0)
            flags |= FitAuditFlags.MissingDrive;
        if (coreRating <= 0)
            flags |= FitAuditFlags.MissingCore;
        if (shieldRating <= 0)
            flags |= FitAuditFlags.Unshielded;
        if (gunRating <= 0)
            flags |= FitAuditFlags.Unarmed;

        var dryMass = (int)Math.Clamp(dryMassLong, 1L, int.MaxValue);
        var powerDraw = (int)Math.Clamp(drawLong, 0L, int.MaxValue);
        var cargoCapacity = (int)Math.Clamp((long)Math.Max(0, hullSpec.Cargo) + holdRating, 0L, int.MaxValue);

        var clampedCargo = Math.Max(0f, CatalogMath.SanitizeFinite(cargoMass));
        var wetMass = MathF.Max(1f, dryMass + clampedCargo);
        var cargoLoadRatio = cargoCapacity > 0 ? clampedCargo / cargoCapacity : (clampedCargo > 0f ? float.PositiveInfinity : 0f);

        // Continuous power curve: full efficiency below 85% load, gentle capacitor sag up to 100%,
        // and steep non-linear brownout collapse beyond core capacity.
        float powerUtilization;
        float powerEfficiency;
        if (powerDraw <= 0)
        {
            powerUtilization = 0f;
            powerEfficiency = coreRating > 0 ? 1f : 0f;
        }
        else if (coreRating <= 0)
        {
            powerUtilization = float.PositiveInfinity;
            powerEfficiency = 0f;
            flags |= FitAuditFlags.PowerOverload;
        }
        else
        {
            powerUtilization = powerDraw / (float)coreRating;
            if (powerUtilization <= 0.85f)
            {
                powerEfficiency = 1f;
            }
            else if (powerUtilization <= 1.0f)
            {
                flags |= FitAuditFlags.PowerMarginTight;
                powerEfficiency = 1f - 0.06f * CatalogMath.SmoothStep(0.85f, 1.0f, powerUtilization);
            }
            else
            {
                flags |= FitAuditFlags.PowerOverload;
                powerEfficiency = 0.94f * MathF.Pow(coreRating / (float)powerDraw, 1.35f);
            }
        }

        // Thermodynamic equilibrium: square-cube hull radiator + powered active cooling vs biome heat sink.
        var passiveRadiator = hullSpec.BaseRadiatorCapacity() * env.RadiatorEfficiency;
        var activeCooling = activeCoolingUnits * 2.5f * powerEfficiency;
        var totalDissipation = MathF.Max(0.5f, passiveRadiator + activeCooling);
        var ambientLoad = MathF.Max(0f, env.AmbientHeatOffset) * passiveRadiator * 0.45f;
        var coldSinkBonus = MathF.Max(0f, -env.AmbientHeatOffset) * passiveRadiator * 0.25f;

        var effectiveDissipation = totalDissipation + coldSinkBonus;
        var effectiveIdleLoad = idleHeat + ambientLoad;
        var effectivePeakLoad = peakHeat + ambientLoad;
        var sustainedHeatMargin = effectiveDissipation - effectivePeakLoad;
        var idleHeatMargin = effectiveDissipation - effectiveIdleLoad;

        if (sustainedHeatMargin < 0f)
            flags |= FitAuditFlags.ThermalSustainedDeficit;
        if (idleHeatMargin < 0f)
            flags |= FitAuditFlags.ThermalIdleDeficit;

        var thermalCapacity = dryMass * 1.8f;
        var clampedHeat = Math.Clamp(CatalogMath.SanitizeFinite(heatFraction), 0f, 1.5f);
        float thermalThrottle;
        if (clampedHeat <= 0.72f)
            thermalThrottle = 1f;
        else if (clampedHeat <= 1.0f)
            thermalThrottle = 1f - 0.45f * CatalogMath.SmoothStep(0.72f, 1.0f, clampedHeat);
        else
            thermalThrottle = MathF.Max(0.20f, 0.55f - 0.70f * (clampedHeat - 1.0f));

        var netPeakRise = effectivePeakLoad - effectiveDissipation;
        var timeToOverheat = netPeakRise > 1e-3f
            ? MathF.Max(0f, (1f - MathF.Min(1f, clampedHeat)) * thermalCapacity / netPeakRise)
            : float.PositiveInfinity;

        // Structural damage limits safe acceleration and agility below 65% integrity.
        var integrity = CatalogMath.Clamp01(hullIntegrity);
        var integrityFactor = integrity >= 0.65f
            ? 1f
            : 0.45f + 0.55f * CatalogMath.SmoothStep(0f, 0.65f, integrity);

        // Propulsion & rotational inertia coupling (I scales with mass * characteristic radius^2).
        var thrustToWeight = driveRating * fit.Tune.Thrust() / wetMass;
        if (thrustToWeight < 0.65f)
            flags |= FitAuditFlags.LowThrustToWeight;

        var effectiveAccel = thrustToWeight * powerEfficiency * thermalThrottle * integrityFactor / env.NavigationDrag;
        var cruiseSpeed = effectiveAccel > 0f ? 120f * (effectiveAccel / (effectiveAccel + 1.6f)) : 0f;

        var radiusScale = MathF.Pow(MathF.Max(1f, hullSpec.Mass) / ReferenceHullMass, 2f / 3f);
        var inertiaProxy = wetMass * radiusScale;
        var turnRate = driveRating > 0
            ? 180f * (driveRating / (driveRating + 0.85f * inertiaProxy)) * powerEfficiency * integrityFactor
            : 0f;

        // Shield, survey, extraction, and weapon duty-cycle performance.
        var effectiveShields = shieldRating * powerEfficiency / env.ShieldLoadFactor;
        var effectiveScanRange = (scanRating > 0 ? fit.ScanRadius() : 0) * env.SensorMultiplier * powerEfficiency;
        var extractionRate = beamRating * Mounts(hull, fit).CuttingScale * fit.Cutting(false) * powerEfficiency * thermalThrottle / env.MiningDifficulty;

        var gunScaleFactor = hullSpec.GunScaleMultiplier();
        var burstDps = (gunRating * gunVolleyCount * gunScaleFactor + auxiliaryRating) * powerEfficiency * thermalThrottle;

        // Sustained weapon output accounts for thermal duty cycle while cruising + shielding.
        float sustainedDps;
        if (burstDps <= 0f)
        {
            sustainedDps = 0f;
        }
        else if (gunHeat <= 0f || effectiveDissipation >= effectiveIdleLoad + gunHeat)
        {
            sustainedDps = burstDps;
        }
        else
        {
            var availableWeaponBudget = MathF.Max(0f, effectiveDissipation - effectiveIdleLoad);
            var dutyCycle = Math.Clamp(availableWeaponBudget / gunHeat, 0.15f, 1f);
            sustainedDps = burstDps * dutyCycle;
        }

        // Composite role scores for AI fleet evaluation and player fitting comparisons.
        var survivability = hullSpec.HullPoints * integrity + effectiveShields * 1.45f;
        var combatRating = (sustainedDps * 2.2f + burstDps * 0.6f) * (0.75f + 0.25f * MathF.Min(2f, effectiveAccel))
            + survivability * 0.18f;
        var industrialRating = extractionRate * 3.0f + cargoCapacity * 0.9f + plantRating * 18f + effectiveScanRange * 0.025f;
        var logisticsRating = cargoCapacity * (0.5f + cruiseSpeed * 0.015f) * (0.85f + 0.15f * integrityFactor);

        var audit = new FitAudit(
            Flags: flags,
            InstalledModules: installedCount,
            SlotCapacity: hullSpec.Slots,
            PowerDraw: powerDraw,
            PowerCapacity: coreRating,
            SustainedThermalMargin: sustainedHeatMargin,
            ThrustToWeight: thrustToWeight);

        return new ShipPerformanceProfile(
            DryMass: dryMass,
            WetMass: wetMass,
            CargoCapacity: cargoCapacity,
            CargoLoadRatio: cargoLoadRatio,
            PowerDraw: powerDraw,
            PowerCapacity: coreRating,
            PowerUtilization: powerUtilization,
            PowerEfficiency: powerEfficiency,
            IdleHeatLoad: effectiveIdleLoad,
            PeakHeatLoad: effectivePeakLoad,
            RadiatorCapacity: passiveRadiator,
            ActiveCooling: activeCooling,
            SustainedHeatMargin: sustainedHeatMargin,
            ThermalCapacity: thermalCapacity,
            TimeToOverheatSeconds: timeToOverheat,
            ThermalThrottleFactor: thermalThrottle,
            ThrustToWeight: thrustToWeight,
            EffectiveAcceleration: effectiveAccel,
            CruiseSpeed: cruiseSpeed,
            TurnRateDegreesPerSec: turnRate,
            EffectiveShields: effectiveShields,
            EffectiveScanRange: effectiveScanRange,
            ExtractionRate: extractionRate,
            WeaponBurstDps: burstDps,
            WeaponSustainedDps: sustainedDps,
            CombatRating: combatRating,
            IndustrialRating: industrialRating,
            LogisticsRating: logisticsRating,
            Audit: audit);
    }

    public static bool TryGetRefiningRecipe(Material input, out RefiningRecipe recipe)
    {
        switch (input)
        {
            case Material.Ore:
                recipe = new(Material.Ore, 3, Material.Alloy, 1);
                return true;
            case Material.Ice:
                recipe = new(Material.Ice, 2, Material.Cells, 1);
                return true;
            default:
                recipe = default;
                return false;
        }
    }

    public static bool TryGetPlantRecipe(Module plantModule, out RefiningRecipe recipe)
    {
        var index = (int)plantModule;
        if (index == FieldSmelterIndex)
        {
            recipe = new(Material.Ore, 3, Material.Alloy, 1);
            return true;
        }

        if (index == IceFractionatorIndex)
        {
            recipe = new(Material.Ice, 2, Material.Cells, 1);
            return true;
        }

        recipe = default;
        return false;
    }

    // Station refineries owned by the Freehold also assemble sensor kits: 2 Silica + 1 Cell each,
    // one per 30 s at level I, stocked up to six per port. Each kit launches one scan probe.
    public const int SensorKitSilica = 2;
    public const int SensorKitCells = 1;
    public const int SensorKitCap = 6;
    public const int SensorKitSeconds = 30;

    // An Industrial hub with relay supply cuts every refinery batch time, sensor kits included, by a quarter.
    public const float IndustrialHubBatchTime = 0.75f;

    // Closed-loop refining conservation: ConsumedInput + RemainingInput == clampedInput,
    // and ProducedOutput * recipe.InputUnits == ConsumedInput * recipe.OutputUnits.
    public static RefiningResult RefineExact(Material input, int availableUnits, int maxBatches = int.MaxValue)
    {
        var safeAvailable = Math.Max(0, availableUnits);
        var safeBatchCap = Math.Max(0, maxBatches);
        if (safeAvailable == 0 || safeBatchCap == 0 || !TryGetRefiningRecipe(input, out var recipe))
            return new RefiningResult(input, input, 0, 0, safeAvailable);

        var batches = Math.Min(safeAvailable / recipe.InputUnits, safeBatchCap);
        var consumed = batches * recipe.InputUnits;
        var produced = batches * recipe.OutputUnits;
        var remainder = safeAvailable - consumed;
        return new RefiningResult(recipe.Input, recipe.Output, consumed, produced, remainder);
    }

    // Smooth, bounded market pricing with guaranteed closed-loop anti-arbitrage (1 <= BidPrice <= AskPrice).
    public static MarketQuote QuoteMarket(
        Material material,
        SectorId sector,
        float localStockRatio = 1f,
        Facilities stationFacilities = default,
        Banner? controllingBanner = null,
        float regionalDemand = 1f)
    {
        var basePrice = BasePrice(material);
        var spec = Sector(sector);

        var stock = Math.Clamp(CatalogMath.SanitizeFinite(localStockRatio, 1f), 0f, 100f);
        var demand = Math.Clamp(CatalogMath.SanitizeFinite(regionalDemand, 1f), 0.25f, 4.0f);

        var bits = (int)stationFacilities;
        var hasExchange = (bits & (1 << ExchangeFacilityIndex)) != 0;
        var hasRefinery = (bits & (1 << RefineryFacilityIndex)) != 0;
        var hasDepot = (bits & (1 << DepotFacilityIndex)) != 0;
        var hasShipyard = (bits & (1 << ShipyardFacilityIndex)) != 0;

        // Depot buffers local supply shocks by pulling effective stock ratio toward equilibrium.
        if (hasDepot)
            stock = stock + (1f - stock) * 0.25f;

        // Bounded hyperbolic scarcity curve: 1.90x at zero stock, 1.00x at stock=1.0, 0.55x asymptotic floor.
        var scarcity = 0.55f + 1.35f / (1f + 2f * stock);

        // Geographic supply/logistics factor.
        float geographyFactor;
        if (spec.Ore == material)
        {
            geographyFactor = 0.86f;
        }
        else if (spec.Trace == material)
        {
            geographyFactor = 0.94f;
        }
        else
        {
            var hopsToPrimary = MinHopsToMaterial(sector, material, primaryOnly: true);
            if (hopsToPrimary >= 0)
            {
                geographyFactor = 1f + 0.055f * Math.Min(hopsToPrimary, 5);
            }
            else
            {
                // Refined goods price in feedstock haul distance.
                var feedstock = material == Material.Alloy ? Material.Ore : Material.Ice;
                var feedstockHops = Math.Max(0, MinHopsToMaterial(sector, feedstock, primaryOnly: true));
                geographyFactor = 1f + 0.04f * Math.Min(feedstockHops, 5);
            }
        }

        // Industrial coupling with station facilities.
        var facilityFactor = 1f;
        if (hasRefinery)
        {
            if (material is Material.Ore or Material.Ice)
                facilityFactor *= 1.08f;
            else if (material is Material.Alloy or Material.Cells)
                facilityFactor *= 0.92f;
        }

        if (hasShipyard && material is Material.Alloy or Material.Cells)
            facilityFactor *= 1.12f;

        if (hasExchange && material == Material.Relics)
            facilityFactor *= 1.07f;

        var rawMid = basePrice * scarcity * geographyFactor * facilityFactor * demand;
        var midPrice = Math.Max(1, (int)MathF.Round(rawMid));

        // Bid-ask spread tightened by Exchange infrastructure and faction trade doctrine.
        var spreadRatio = 0.14f;
        if (hasExchange)
            spreadRatio *= 0.60f;
        if (controllingBanner.HasValue)
            spreadRatio *= DoctrineProfile(controllingBanner.Value).TradeSpreadModifier;

        spreadRatio = Math.Clamp(spreadRatio, 0.04f, 0.35f);
        var halfSpread = spreadRatio * 0.5f;

        var askPrice = Math.Max(1, (int)MathF.Ceiling(rawMid * (1f + halfSpread)));
        var bidPrice = Math.Clamp((int)MathF.Floor(rawMid * (1f - halfSpread)), 1, askPrice);

        return new MarketQuote(
            Material: material,
            BasePrice: basePrice,
            MidPrice: midPrice,
            BidPrice: bidPrice,
            AskPrice: askPrice,
            ScarcityMultiplier: scarcity,
            SpreadRatio: spreadRatio);
    }

    public static ReadOnlySpan<SectorId> Neighbors(SectorId id)
    {
        var index = id.Value;
        if ((uint)index >= SectorCount)
            throw new ArgumentOutOfRangeException(nameof(id), id, "SectorId out of range.");

        var start = NeighborOffsets[index];
        var count = NeighborOffsets[index + 1] - start;
        return NeighborIds.AsSpan(start, count);
    }

    public static bool AreConnected(SectorId a, SectorId b)
    {
        if (!IsValidSector(a) || !IsValidSector(b) || a.Value == b.Value)
            return false;

        var start = NeighborOffsets[a.Value];
        var end = NeighborOffsets[a.Value + 1];
        for (var i = start; i < end; i++)
        {
            if (NeighborIds[i].Value == b.Value)
                return true;
        }

        return false;
    }

    public static int HopDistance(SectorId from, SectorId to)
    {
        if (!IsValidSector(from))
            throw new ArgumentOutOfRangeException(nameof(from), from, "SectorId out of range.");
        if (!IsValidSector(to))
            throw new ArgumentOutOfRangeException(nameof(to), to, "SectorId out of range.");

        return HopDistances[from.Value * SectorCount + to.Value];
    }

    public static float TravelDistance(SectorId from, SectorId to)
    {
        if (!IsValidSector(from))
            throw new ArgumentOutOfRangeException(nameof(from), from, "SectorId out of range.");
        if (!IsValidSector(to))
            throw new ArgumentOutOfRangeException(nameof(to), to, "SectorId out of range.");

        return TravelDistances[from.Value * SectorCount + to.Value];
    }

    public static bool TryNextHop(SectorId from, SectorId to, out SectorId nextHop, bool preferShortestDistance = true)
    {
        if (!IsValidSector(from) || !IsValidSector(to))
        {
            nextHop = default;
            return false;
        }

        var raw = preferShortestDistance
            ? NextHopByDistance[from.Value * SectorCount + to.Value]
            : NextHopByHops[from.Value * SectorCount + to.Value];

        if (raw < 0)
        {
            nextHop = default;
            return false;
        }

        nextHop = new(raw);
        return true;
    }

    // Zero-allocation deterministic route reconstruction into caller-owned Span<SectorId>.
    public static bool TryTraceRoute(
        SectorId from,
        SectorId to,
        Span<SectorId> destination,
        out int length,
        bool preferShortestDistance = true)
    {
        length = 0;
        if (!IsValidSector(from) || !IsValidSector(to) || destination.IsEmpty)
            return false;

        var table = preferShortestDistance ? NextHopByDistance : NextHopByHops;
        var target = to.Value;
        var current = from.Value;
        if (table[current * SectorCount + target] < 0)
            return false;

        var count = 0;
        destination[count++] = new(current);

        while (current != target)
        {
            var next = table[current * SectorCount + target];
            if (next < 0 || next == current || count >= destination.Length || count > SectorCount)
            {
                length = 0;
                return false;
            }

            current = next;
            destination[count++] = new(current);
        }

        length = count;
        return true;
    }

    public static SectorStrategicMetrics SectorMetrics(SectorId id)
    {
        var index = id.Value;
        if ((uint)index >= SectorCount)
            throw new ArgumentOutOfRangeException(nameof(id), id, "SectorId out of range.");

        return StrategicMetricsTable[index];
    }

    public static int MinHopsToMaterial(SectorId from, Material material, bool primaryOnly = false)
    {
        if (!IsValidSector(from))
            throw new ArgumentOutOfRangeException(nameof(from), from, "SectorId out of range.");

        var mIdx = MaterialIndex(material);
        var cell = from.Value * MaterialCount + mIdx;
        return primaryOnly ? MinHopsToPrimaryMaterial[cell] : MinHopsToAnyMaterial[cell];
    }

    public static bool TryNearestMaterialSource(SectorId from, Material material, out SectorId sourceSector, bool primaryOnly = false)
    {
        if (!IsValidSector(from))
        {
            sourceSector = default;
            return false;
        }

        var mIdx = MaterialIndex(material);
        var cell = from.Value * MaterialCount + mIdx;
        var raw = primaryOnly ? NearestPrimarySectorForMaterial[cell] : NearestAnySectorForMaterial[cell];
        if (raw < 0)
        {
            sourceSector = default;
            return false;
        }

        sourceSector = new(raw);
        return true;
    }

    // Evaluates physical transit time, biome drag, thermal exposure, and hull hazard along a route.
    public static RouteSummary EvaluateRoute(
        SectorId from,
        SectorId to,
        Hull hull,
        Fitting fit,
        float cargoMass = 0f,
        float hullIntegrity = 1f,
        bool preferShortestDistance = true)
    {
        if (!IsValidSector(from))
            throw new ArgumentOutOfRangeException(nameof(from), from, "SectorId out of range.");
        if (!IsValidSector(to))
            throw new ArgumentOutOfRangeException(nameof(to), to, "SectorId out of range.");

        Span<SectorId> path = stackalloc SectorId[SectorCount];
        if (!TryTraceRoute(from, to, path, out var nodeCount, preferShortestDistance))
        {
            return new RouteSummary(
                From: from,
                To: to,
                IsReachable: false,
                CanComplete: false,
                Hops: -1,
                MapDistance: float.PositiveInfinity,
                EstimatedTransitSeconds: float.PositiveInfinity,
                CumulativeHazard: float.PositiveInfinity,
                AverageDrag: 1f,
                PeakAmbientHeatOffset: 0f);
        }

        var hops = nodeCount - 1;
        if (hops == 0)
        {
            var env = BiomeEnvironment(SectorList[from.Value].Biome);
            var perf = EvaluateShip(hull, fit, cargoMass, env.Biome, hullIntegrity);
            return new RouteSummary(
                From: from,
                To: to,
                IsReachable: true,
                CanComplete: perf.Audit.IsFlightCapable && perf.CruiseSpeed > 0f,
                Hops: 0,
                MapDistance: 0f,
                EstimatedTransitSeconds: 0f,
                CumulativeHazard: 0f,
                AverageDrag: env.NavigationDrag,
                PeakAmbientHeatOffset: env.AmbientHeatOffset);
        }

        const float MapUnitToWorldMeters = 1000f;
        float totalDistance = 0f;
        float totalSeconds = 0f;
        float totalHazard = 0f;
        float weightedDrag = 0f;
        var peakAmbientHeat = float.NegativeInfinity;
        var canComplete = true;

        for (var i = 0; i < hops; i++)
        {
            var a = SectorList[path[i].Value];
            var b = SectorList[path[i + 1].Value];
            var segLen = Vector2.Distance(a.Map, b.Map);
            if (!float.IsFinite(segLen) || segLen < 0f)
                segLen = 0f;

            var envA = BiomeEnvironment(a.Biome);
            var envB = BiomeEnvironment(b.Biome);
            var segDrag = 0.5f * (envA.NavigationDrag + envB.NavigationDrag);
            var segAttrition = 0.5f * (envA.HullAttritionPerUnit + envB.HullAttritionPerUnit);
            var segPeakHeat = MathF.Max(envA.AmbientHeatOffset, envB.AmbientHeatOffset);
            if (segPeakHeat > peakAmbientHeat)
                peakAmbientHeat = segPeakHeat;

            // Evaluate ship cruise capability in the more taxing endpoint biome of this leg.
            var limitingBiome = envA.NavigationDrag >= envB.NavigationDrag ? envA.Biome : envB.Biome;
            var perf = EvaluateShip(hull, fit, cargoMass, limitingBiome, hullIntegrity);
            if (!perf.Audit.IsFlightCapable || perf.CruiseSpeed <= 1e-3f)
            {
                canComplete = false;
                totalSeconds = float.PositiveInfinity;
            }
            else if (float.IsFinite(totalSeconds))
            {
                var adjustedSpeed = perf.CruiseSpeed * (BiomeEnvironment(limitingBiome).NavigationDrag / segDrag);
                totalSeconds += (segLen * MapUnitToWorldMeters) / MathF.Max(1e-3f, adjustedSpeed);
            }

            // Shields absorb part of environmental micrometeoroid/radiation attrition along the lane.
            var shieldMitigation = 1f / (1f + perf.EffectiveShields * 0.015f);
            totalHazard += segLen * segAttrition * shieldMitigation;
            weightedDrag += segLen * segDrag;
            totalDistance += segLen;
        }

        var avgDrag = totalDistance > 1e-5f ? weightedDrag / totalDistance : 1f;
        return new RouteSummary(
            From: from,
            To: to,
            IsReachable: true,
            CanComplete: canComplete,
            Hops: hops,
            MapDistance: totalDistance,
            EstimatedTransitSeconds: totalSeconds,
            CumulativeHazard: totalHazard,
            AverageDrag: avgDrag,
            PeakAmbientHeatOffset: float.IsFinite(peakAmbientHeat) ? peakAmbientHeat : 0f);
    }

    private static int MaterialIndex(Material material)
    {
        for (var i = 0; i < CanonicalMaterials.Length; i++)
        {
            if (CanonicalMaterials[i] == material)
                return i;
        }

        throw new ArgumentOutOfRangeException(nameof(material), material, "Unknown material.");
    }
}
