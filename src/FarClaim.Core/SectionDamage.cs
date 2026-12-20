using System.Numerics;
using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Localized hull damage. Every hull hit lands on one of the five sections (Keel, Port, Starboard, Engines,
// Bridge) chosen by where it struck the hull. Wear builds with the damage that reached the hull, scaled by the
// weapon's damage type, the impact speed relative to the target and the angle of incidence. A section worn
// through breaks off and drifts away with the ship's own momentum; its function goes with it. The keel is the
// spine: when it fails, or the hull itself runs out, the remaining sections drift apart instead of exploding.
public sealed partial class Ship
{
    private byte severed;
    private float[]? wear;

    // Accumulated wear per section, 0..1, indexed by HullSection. Null on a sound hull.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float[]? Wear { get => wear; set => wear = value; }

    // Sections that broke off, one bit per HullSection.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public byte Severed { get => severed; set { severed = value; capacity = -1; } }

    public bool Lost(HullSection section) => (severed & (1 << (int)section)) != 0;

    public float WearOf(HullSection section) =>
        Lost(section) ? 1f : wear is { Length: Campaign.SectionCount } w ? w[(int)section] : 0f;

    // Each lost flank takes a quarter of the hold with it.
    private int SectionCapacity(int capacity) =>
        severed == 0 ? capacity : capacity * (4 - (Lost(HullSection.Port) ? 1 : 0) - (Lost(HullSection.Starboard) ? 1 : 0)) / 4;
}

public readonly record struct SectionHit(HullSection Section, float Wear, bool Severed);

public sealed partial class Campaign
{
    public const int SectionCount = 5;
    public const byte AllSections = (1 << SectionCount) - 1;
    // Share of the hull's rated points each section can absorb before it is worn through.
    private static float SectionStrength(HullSection section) => section switch
    {
        HullSection.Keel => 1.1f,
        HullSection.Port or HullSection.Starboard => .4f,
        HullSection.Engines => .36f,
        _ => .32f
    };

    // Kinetic rounds punch through plating; thermal weapons melt into it; EM mostly upsets systems.
    private static float SectionBite(DamageType type) => type switch
    {
        DamageType.Kinetic => 1.25f,
        DamageType.Thermal => .85f,
        _ => .3f
    };

    // Ship-local impact coordinates in hull radii: X toward the prow, Y toward starboard.
    public static Vector2 LocalImpact(Ship ship, Vector2 point)
    {
        var d = point - ship.Position;
        var f = ship.Forward;
        var radius = MathF.Max(1f, ShipRadius(ship));
        return new Vector2(d.X * f.X + d.Y * f.Y, -d.X * f.Y + d.Y * f.X) / radius;
    }

    // The aft third carries the drive, the outer flanks the side castings, the prow and spine belong to the
    // keel and the forward centre is the bridge. A blow to a section that is already gone lands on the keel.
    public static HullSection SectionAt(Ship ship, Vector2 point)
    {
        var local = LocalImpact(ship, point);
        var section = local.X < -.42f ? HullSection.Engines :
            MathF.Abs(local.Y) > .36f ? local.Y < 0 ? HullSection.Port : HullSection.Starboard :
            local.X is > .1f and < .52f ? HullSection.Bridge : HullSection.Keel;
        return ship.Lost(section) ? HullSection.Keel : section;
    }

    // Kinetic energy at contact scales with the square of the closing speed, so the blow is weighed against
    // the weapon's own muzzle speed: a head-on pass hits harder than a stern chase. A grazing hit spends
    // less of itself in the plating than one square to the surface.
    public static float ImpactSeverity(Ship ship, Vector2 point, Vector2 relativeVelocity, float referenceSpeed)
    {
        var speed = relativeVelocity.Length();
        var energy = referenceSpeed > 1f ? Math.Clamp(speed * speed / (referenceSpeed * referenceSpeed), .45f, 2.2f) : 1f;
        var normal = point - ship.Position;
        var incidence = 1f;
        if (speed > 1e-3f && normal.LengthSquared() > 1e-3f)
            incidence = .4f + .6f * MathF.Abs(Vector2.Dot(Vector2.Normalize(normal), relativeVelocity / speed));
        return energy * incidence;
    }

    // Adds wear from one hull hit and breaks the section off when it is worn through. Returns the section hit.
    internal SectionHit WearSection(Ship ship, Vector2 point, float hullDamage, DamageType type, float severity,
        Vector2 push = default)
    {
        var section = SectionAt(ship, point);
        if (hullDamage <= 0 || ship.Docked) return new(section, ship.WearOf(section), false);
        var amount = hullDamage * SectionBite(type) * severity / MathF.Max(1f, ship.MaximumHull * SectionStrength(section));
        var wear = ship.Wear ??= new float[SectionCount];
        wear[(int)section] = MathF.Min(1f, wear[(int)section] + amount);
        if (wear[(int)section] < 1f || !ship.Alive) return new(section, wear[(int)section], false);
        if (section == HullSection.Keel)
        {
            // A broken spine leaves nothing to hold the hull together.
            ship.HitPoints = 0;
            return new(section, 1f, true);
        }
        Sever(ship, section, point, push);
        return new(section, 1f, true);
    }

    // Breaks one section off a live hull. The piece leaves with the ship's velocity plus the turn at its lever
    // arm and the push of the blow; the hull keeps the opposite share of that push.
    private void Sever(Ship ship, HullSection section, Vector2 point, Vector2 push)
    {
        ship.Severed |= (byte)(1 << (int)section);
        var sector = At(ship.Sector);
        var arm = SectionOffset(ship, section);
        var drift = PieceVelocity(ship, arm) + push * .5f;
        ship.Velocity -= push * .12f;
        if (ship.Sector == Flagship.Sector)
            Emit(NoticeKind.Break, ship.Position + arm, ship.Position + arm + drift, ship.Banner, Material.Alloy,
                subject: ship.Id, sections: (byte)(1 << (int)section));
        SpillSection(ship, sector, section, ship.Position + arm, drift);
        if (section == HullSection.Engines && ship.Fault == Subsystem.Drive) ClearFault(ship);
        if (ship.Id == State.Flagship)
            Report($"{SectionName(section)} torn away. {SectionLoss(section)}", NoticeKind.Alert);
    }

    // World offset from the hull centre to the middle of a section.
    public static Vector2 SectionOffset(Ship ship, HullSection section)
    {
        var f = ship.Forward;
        var across = new Vector2(-f.Y, f.X);
        var r = ShipRadius(ship);
        return section switch
        {
            HullSection.Engines => f * (-.62f * r),
            HullSection.Port => across * (-.55f * r) - f * (.08f * r),
            HullSection.Starboard => across * (.55f * r) - f * (.08f * r),
            HullSection.Bridge => f * (.3f * r),
            _ => f * (.12f * r)
        };
    }

    // A rigid piece leaving a turning hull keeps v + ω × r.
    public static Vector2 PieceVelocity(Ship ship, Vector2 arm) =>
        ship.Velocity + new Vector2(-arm.Y, arm.X) * ship.TurnSpeed;

    // A torn-away section carries its share of the hull's salvage and any cargo its hold can no longer keep.
    private void SpillSection(Ship ship, Sector sector, HullSection section, Vector2 at, Vector2 drift)
    {
        var salvage = WreckRecovery(ship);
        foreach (var material in Catalog.Materials)
        {
            var units = SectionSalvage(salvage[material], section);
            if (units <= 0) continue;
            AddDebris(sector, at, drift, material, units);
            RecordEconomy(EconomyEntryKind.WreckRecovery, sector.Id, ship.Banner, EconomyAccount.Industry,
                EconomyAccount.Debris, material: material, units: units, ship: ship.Id);
        }
        // Loose cargo goes first; contracted freight only once nothing else is left to lose.
        var excess = ship.Payload - ship.Capacity;
        var contracted = ship.Freight is { Phase: FreightPhase.Loaded } held ? held.Terms.Material : (Material?)null;
        foreach (var material in Catalog.Materials.OrderBy(m => m == contracted))
        {
            if (excess <= 0) break;
            var units = Math.Min(excess, ship.Cargo[material]);
            if (units <= 0) continue;
            ship.Cargo = ship.Cargo.WithAmount(material, ship.Cargo[material] - units);
            excess -= units;
            AddDebris(sector, at, drift, material, units);
            RecordEconomy(EconomyEntryKind.Destruction, sector.Id, ship.Banner, EconomyAccount.Vessel,
                EconomyAccount.Debris, material: material, units: units, ship: ship.Id);
            TrackProofDischarge(ship, ship.Sector, material, units, intoDepot: false);
        }
        if (ship.Freight is { Phase: FreightPhase.Loaded } job && ship.Cargo[job.Terms.Material] < job.Terms.Units)
            ReleaseFreight(ship, job, FreightOutcome.CargoLost);
    }

    // Whole units of one material a torn-away section carries off. The final wreck pays only what remains.
    private static int SectionSalvage(int salvage, HullSection section) => (int)(salvage * (SectionStrength(section) / 2.6f));

    public static Load RemainingWreckRecovery(Ship ship)
    {
        var salvage = WreckRecovery(ship);
        if (ship.Severed == 0) return salvage;
        var remaining = salvage;
        foreach (var material in Catalog.Materials)
        {
            var left = salvage[material];
            foreach (var section in HullSections.Slots)
                if (ship.Lost(section)) left -= SectionSalvage(salvage[material], section);
            remaining = remaining.WithAmount(material, Math.Max(0, left));
        }
        return remaining;
    }

    // Output left in a subsystem by the sections that carry it.
    public static float SectionOutput(Ship ship, Subsystem system)
    {
        if (ship.Severed == 0 && ship.Wear is null) return 1f;
        return system switch
        {
            Subsystem.Drive => ship.Lost(HullSection.Engines) ? .3f : 1f - .3f * ship.WearOf(HullSection.Engines),
            Subsystem.Sensors => ship.Lost(HullSection.Bridge) ? .5f : 1f - .25f * ship.WearOf(HullSection.Bridge),
            Subsystem.Gun => 1f - (ship.Lost(HullSection.Port) ? .3f : 0f) - (ship.Lost(HullSection.Starboard) ? .3f : 0f),
            _ => 1f
        };
    }

    // The system a heavy hit on a section can knock offline.
    private static Subsystem SectionSystem(HullSection section) => section switch
    {
        HullSection.Engines => Subsystem.Drive,
        HullSection.Bridge => Subsystem.Sensors,
        HullSection.Port or HullSection.Starboard => Subsystem.Gun,
        _ => Subsystem.Shield
    };

    public static string SectionName(HullSection section) => section switch
    {
        HullSection.Port => "Port flank",
        HullSection.Starboard => "Starboard flank",
        HullSection.Engines => "Engine section",
        HullSection.Bridge => "Bridge",
        _ => "Keel"
    };

    private static string SectionLoss(HullSection section) => section switch
    {
        HullSection.Engines => "Steering on manoeuvring thrusters until repaired at a port.",
        HullSection.Bridge => "Sensors cut to half range until repaired at a port.",
        _ => "Hold and side guns reduced until repaired at a port."
    };

    public const int SectionRefitCost = 45;

    // Worn plating is replated by the point; a torn-away section is rebuilt from the frame at a flat fee on top.
    public static int SectionRepairCost(Ship ship)
    {
        if (ship.Wear is null) return 0;
        var cost = 0f;
        for (var i = 0; i < SectionCount; i++)
        {
            var section = (HullSection)i;
            cost += ship.WearOf(section) * ship.MaximumHull * SectionStrength(section) * .35f;
            if (ship.Lost(section)) cost += SectionRefitCost;
        }
        return (int)MathF.Ceiling(cost);
    }

    private static void RestoreSections(Ship ship)
    {
        ship.Wear = null;
        ship.Severed = 0;
    }
}
