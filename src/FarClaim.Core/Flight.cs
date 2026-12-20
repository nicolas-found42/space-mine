// Flight.cs: flight, heat, survey, mining, salvage, docking and lane transit. Depth pass; every signature kept.
// SHALLOW: step heat thresholds, a hard speed clip (sign-flipped if the cap went negative), mass-blind turn slew with
//   an overshooting P-aim, flat cooling and shield regen, see-through scans, range-blind beams, a world-frame spring
//   tractor, and ore deleted outright at the debris cap.
// NOW, with heat as the hub: efficiency(h) = 1 - 0.38*smoothstep((h-80)/20) scales thrust, beam flux, shield regen
//   and scan range, and drive/beam heat scales with delivered output. Radiator = cooling*(T/T80)^4, T = 1 + 0.25h/100
//   (legacy rate at h = 80, more when hotter). Shield rate = base*(0.5 + 1.2564*(1-fill))*efficiency (same 0->full
//   time when cool), costing 0.2 heat per point. Prograde thrust fades by (1-s^2)/(1-0.7^2) above 70% of top speed;
//   overspeed decays with tau 0.5 s. Turn slew = 12*224/mass in [6,18] rad/s^2; aim rate = min(max, 2.1*max*|e|,
//   sqrt(slew*|e|)). Rock hits: Coulomb friction 0.3; damage = (v/19)*(mass/224)*(v/200), i.e. kinetic energy.
//   Scans need line of sight: a nearer rock that fully eclipses a seam masks it. Beam flux = 1.25/(1+(d/reach)^2).
//   Tractor: critically damped pull (4/s) in the ship frame, capped at 384 u/s^2 and by 1/mass above 4 t.
// OBSERVABLE CHANGES: top speed is approached asymptotically (floor 40 u/s); thrust derates from heat 80 (0.70 at 94,
//   0.62 at 100); cooling is faster hot, slower cold (hot cores idle warm) and Cool caps heat at 100; shields refill
//   fast-then-slow; heavy hulls start and stop turns slower and aim no longer overshoots; rock damage falls for light
//   or slow hulls, rises for heavy or fast ones (none below 1 point), and scrapes shed sideways speed; scans can miss
//   eclipsed or heat-faded seams and say so; mining rate varies with standoff and heat, so breaks (and the timing, not
//   the count, of Range draws) shift; debris tracks a moving ship, merges at the cap, and zero-unit lumps are purged;
//   docking and jumping zero spin; jumps keep entry speed within [105, top]; dock/jump rejections carry numbers.
// LEFT OUT (needs other files): latched overheat lockout and fracture cooling (new saved fields), weapon heat gating.
using System.Collections.Generic;
using System.Numerics;

namespace FarClaim.Core;

public enum CutterState { Available, Cooling, Suspended, BurnedOut }

public readonly record struct FlightPerformance(float LoadedMass, float ColdAcceleration, float TurnRate, float MaximumSpeed,
    float BrakeRetention, float ThrustHeatPerSecond)
{
    public float BrakeSeconds => Campaign.StepTime * MathF.Log(.1f) / MathF.Log(BrakeRetention);

    public static float ThrustOutput(float heat) => Campaign.FlightThrustOutput(heat);
}

public sealed partial class Campaign
{
    public const int CutterHeatLimit = 94;

    public static CutterState CutterStatus(Ship ship) =>
        IsModuleBurnedOut(ship, Slot.Beam) ? CutterState.BurnedOut :
        Suspended(ship) == HeatGuard.Cutters ? CutterState.Suspended :
        ship.Heat < CutterHeatLimit ? CutterState.Available : CutterState.Cooling;

    public const int TravelSpool = 45;
    public const int DashRecharge = 150;
    public const int VentDuration = 90;
    public const float DashImpulse = 170f;
    public const float DashShieldCost = 14f;
    private const float DashHeat = 12f;
    private const float VentCooling = 70f;
    public const int MaximumDockSpeed = 105;
    private const int FlightCooling = 15;
    private const float ReverseJet = .68f;
    private const float SideJet = .55f;
    private const float CoastRetention = .9985f;
    private const float BrakeRetention = .943f;

    // Constants for maximum speed calculation
    private const float BaseSpeed = 330f;
    private const float ThrustMultiplier = 0.85f;
    private const float MassPenalty = 0.25f;

    public static FlightPerformance DescribeFlight(Hull hull, Fitting fitting, int cargoTons)
    {
        var mass = FlightDynamics.Mass(hull, fitting, cargoTons);
        var drive = Catalog.Part(fitting.Drive);
        var rating = drive.Rating * fitting.Tune.Thrust();
        return new(mass, rating * 128 / mass, TurnRate(mass) * fitting.Tune.Turn(), FlightDynamics.TopSpeed(rating, mass),
            fitting.Rigs.Brake(BrakeRetention), drive.Heat * fitting.Tune.DriveHeat() + Catalog.Part(fitting.Core).Heat - (FlightCooling + fitting.AddedCooling()) * FlightDynamics.RadiatorFlux(0));
    }

    internal static float FlightThrustOutput(float heat) => FlightDynamics.Efficiency(heat);

    private static float TurnRate(float mass) => Math.Clamp(4.8f - mass / 115, 1.6f, 4.1f);

    private static bool DriveModuleOperational(Ship ship) =>
        Suspended(ship) != HeatGuard.Drive && !IsModuleBurnedOut(ship, Slot.Drive);

    private void Fly(Ship ship, FlightInput input)
    {
        input = input.Sanitized();
        ship.DriveOutput = default;
        if (ship.FireCooldown > 0) ship.FireCooldown--;
        if (ship.AuxiliaryCooldown > 0) ship.AuxiliaryCooldown--;
        if (ship.ScanCooldown > 0) ship.ScanCooldown--;
        if (ship.JumpCooldown > 0) ship.JumpCooldown--;
        if (ship.DashCooldown > 0) ship.DashCooldown--;
        Cool(ship, ship.Docked ? 38 : FlightCooling);
        if (ship.Docked) { ship.TravelTicks = 0; ship.VentTicks = 0; ClearPulse(); return; }
        if (input.Vent && ship.VentTicks == 0 && ship.Heat > 0)
        {
            // Venting routes heat through the shield emitters, so the shield drops and stays down while it runs.
            ship.VentTicks = VentDuration;
            ship.Shield = 0;
        }
        var venting = ship.VentTicks > 0;
        if (venting)
        {
            ship.VentTicks--;
            ship.Heat -= VentCooling * StepTime;
            ship.ShieldDelay = Math.Max(ship.ShieldDelay, ship.VentTicks + 1);
            input = input with { Fire = false, Mine = false, Assay = false, Pulse = false, Strip = false, Skim = false,
                Boost = false, Travel = false, Dash = false };
        }
        // Drift kills the drive: velocity is kept exactly and the nose turns freely.
        if (input.Drift)
            input = input with { Thrust = 0, Strafe = 0, Brake = false, Retro = false, Boost = false, Travel = false,
                Dash = false, Assist = FlightAssist.Free };
        if (ship.ToolsStowed) input = input with { Mine = false, Assay = false, Pulse = false, Strip = false, Skim = false };
        var tow = TowedCargo;
        var highPower = tow == null && !input.Brake && !input.Retro && (input.ScreenRelative || input.Thrust >= 0) && !input.Mine && !input.Assay &&
            !input.Pulse && !input.Strip && !input.Skim && !input.Fire && ship.Heat < 92 && DriveModuleOperational(ship);
        ship.TravelTicks = input.Travel && highPower ? Math.Min(TravelSpool, ship.TravelTicks + 1) : 0;
        var cruising = ship.TravelTicks == TravelSpool;
        const float burstCost = BoostShieldPerSecond * StepTime;
        var boost = input.Boost && highPower && !cruising && ship.Shield >= burstCost && !SubsystemOffline(ship, Subsystem.Drive);
        if (boost)
        {
            ship.Shield -= burstCost;
            ship.ShieldDelay = Math.Max(ship.ShieldDelay, TicksPerSecond);
        }
        if (input.Retro && input.Turn == 0 && !input.Brake)
            input = ship.Velocity.LengthSquared() < 16 ? input with { Brake = true, Thrust = 0 } :
                input with { Aim = ship.Position - ship.Velocity * 3, Thrust = 0 };
        var headingError = input.Aim is { } aim && Vector2.DistanceSquared(aim, ship.Position) > 64 ?
            Wrap(Angle(aim - ship.Position) - ship.Heading) : 0;
        var mass = ManeuveringMass(ship);
        var tune = ship.Fit.Tune;
        var turnRate = TurnRate(mass) * tune.Turn();
        var turnSlew = FlightDynamics.TurnSlew(mass) * tune.Slew();
        if (ship.ToolsStowed)
        {
            turnRate *= 1.18f;
            turnSlew *= 1.25f;
        }
        if (cruising)
        {
            turnRate *= .23f;
            turnSlew *= .4f;
        }
        else if (input.Drift)
        {
            turnRate *= 1.15f;
            turnSlew *= 1.3f;
        }
        var turnTarget = input.Turn != 0 ? input.Turn * turnRate :
            FlightDynamics.AimRate(headingError, turnRate, turnSlew);
        ship.TurnSpeed = Approach(ship.TurnSpeed, turnTarget, StepTime * turnSlew);
        ship.Heading = Wrap(ship.Heading + ship.TurnSpeed * StepTime);
        var thrust = Catalog.Part(ship.Fit.Drive);
        var rating = DriveRating(ship);
        var maximumSpeed = FlightDynamics.TopSpeed(rating, mass);
        var forward = Unit(ship.Heading);
        var right = new Vector2(-forward.Y, forward.X);
        if (input.ScreenRelative && !boost && !cruising && !input.Retro)
        {
            // Resolve after turning on every tick. Compensate for weaker side and reverse
            // jets so they limit acceleration without rotating the requested direction.
            var move = new Vector2(input.Strafe, -input.Thrust);
            var along = Vector2.Dot(move, forward);
            var jets = new Vector2(along < 0 ? along / ReverseJet : along, Vector2.Dot(move, right) / SideJet);
            if (jets.LengthSquared() > 0)
            {
                jets = Vector2.Normalize(jets) * Math.Min(1, move.Length());
                input = input with { Thrust = jets.X, Strafe = jets.Y, Assist = input.Assist == FlightAssist.Course ? FlightAssist.Coast : input.Assist };
            }
        }
        var authority = rating * 128 / mass;
        if (boost || cruising)
        {
            maximumSpeed *= cruising ? 2.3f : BoostSpeedScale;
            authority *= cruising ? 2.1f : BoostAuthorityScale;
            input = input with { Thrust = 1, Strafe = 0, Assist = FlightAssist.Coast };
            FlightDynamics.AddHeat(ship, (boost ? BoostHeatPerSecond : 10) * StepTime);
        }
        var efficiency = FlightDynamics.Efficiency(ship.Heat);
        if (input.Dash && ship.DashCooldown == 0 && !cruising && ship.Shield >= DashShieldCost && DriveModuleOperational(ship))
        {
            var lateral = Math.Sign(input.Strafe);
            var direction = lateral != 0 ? right * lateral : input.Thrust < 0 ? -forward : forward;
            ship.Velocity += direction * (DashImpulse * efficiency);
            ship.Shield -= DashShieldCost;
            ship.ShieldDelay = Math.Max(ship.ShieldDelay, TicksPerSecond);
            FlightDynamics.AddHeat(ship, DashHeat);
            ship.DashCooldown = DashRecharge;
        }
        if (input.Retro && input.Turn == 0 && !input.Brake && Math.Abs(headingError) < .14f)
            input = input with { Thrust = Math.Min(1, ship.Velocity.Length() / (authority * efficiency * StepTime)) };
        var side = input.Strafe;
        if (input.Assist == FlightAssist.Course && side == 0 && !input.Brake)
            side = Math.Clamp(-Vector2.Dot(right, ship.Velocity) / (authority * efficiency * SideJet * StepTime), -1, 1);
        var demand = new Vector2(input.Thrust, side);
        if (demand.LengthSquared() > 1) demand = Vector2.Normalize(demand);
        var delivered = Vector2.Zero;
        if (demand != default)
        {
            var axial = demand.X < 0 ? demand.X * ReverseJet : demand.X;
            var acceleration = (forward * axial + right * (demand.Y * SideJet)) * (authority * efficiency);
            delivered = FlightDynamics.Saturate(acceleration, ship.Velocity, maximumSpeed);
            ship.Velocity += delivered * StepTime;
            FlightDynamics.AddHeat(ship, thrust.Heat * tune.DriveHeat() * demand.Length() * efficiency * StepTime);
        }
        var brake = input.Brake ? Math.Clamp(ship.Velocity.Length() / MaximumDockSpeed, 0f, 1f) : 0;
        var output = delivered.Length() / authority;
        ship.DriveOutput = new(Math.Max(0, demand.X) * output, brake, Math.Max(0, -demand.X) * output, demand.Y * output, boost);
        if (input.Brake) ship.Velocity *= ship.Fit.Rigs.Brake(BrakeRetention);
        else if (input.Assist != FlightAssist.Free) ship.Velocity *= CoastRetention;
        // Bleed overspeed back toward the maximum speed set by ship stats and constants
        ship.Velocity = FlightDynamics.Govern(ship.Velocity, maximumSpeed);
        if (!input.Brake) RideCurrent(ship);
        ship.Position += ship.Velocity * StepTime;
        Constrain(ship);
        var sector = At(ship.Sector);
        CollideRock(ship, sector);
        if (input.Scan && ship.ScanCooldown == 0 && !PowerShed(ship, Slot.Scanner)) Scan(ship, sector);
        var available = CutterStatus(ship) == CutterState.Available;
        var bulk = input.Mine && !input.Assay && !input.Pulse && !input.Strip;
        var cloud = input.Skim ? NearbyCloud() : bulk ? BulkCloud() : null;
        if (input.Skim || cloud != null)
        {
            ClearPulse();
            if (cloud != null) SkimVapor(ship, cloud);
        }
        else if (input.Pulse || (State.PulseTarget != null && !input.Mine && !input.Assay && !input.Strip))
            WorkCore(ship, sector, input, available);
        else if (input.Mine || input.Assay || input.Strip)
        {
            ClearPulse();
            if (available && ship.Cargo.Total < ship.Capacity) Mine(ship, sector, input.Assay, input.Strip);
        }
        if (input.Fire && MountReady(ship) && ship.Heat < 92) Fire(ship, bearing: input.WeaponBearing);
    }

    private static float Approach(float from, float to, float rate) => from + Math.Clamp(to - from, -rate, rate);

    private static void Cool(Ship ship, int cooling)
    {
        ref var heatRef = ref ship.HeatRef;
        ref var shieldRef = ref ship.ShieldRef;
        var heat = FlightDynamics.BoundHeat(heatRef);
        var rejected = (cooling + ship.AddedCoolingStat) * FlightDynamics.RadiatorFlux(heat);
        heat = FlightDynamics.BoundHeat(heat + ((float)ship.CoreHeatStat - rejected) * StepTime);
        if (ship.ShieldDelay > 0) ship.ShieldDelay--;
        else
        {
            var maximum = (float)ship.MaximumShield;
            var shield = shieldRef;
            if (maximum > 0 && shield < maximum &&
                (heatRef < HeatGuardThreshold || ship.ShedGuard != HeatGuard.Shields))
            {
                var charge = FlightDynamics.ShieldTrickle +
                    FlightDynamics.ShieldSurge * (1 - Math.Max(0, shield / maximum));
                var rate = (ship.Docked ? 16 : 5.6f) * charge * FlightDynamics.Efficiency(heat);
                var shieldOutput = ship.Brownout == 0 && ship.ModuleWear is null && ship.OverheatMask == 0
                    ? 1f : OverheatOutputMultiplier(ship, Slot.Shield);
                var shieldSub = ship.Fault == Subsystem.Shield ? SubsystemOutput(ship, Subsystem.Shield) : 1f;
                var gain = Math.Min(maximum - shield, rate * ship.ShieldRechargeScale *
                    shieldOutput * shieldSub * StepTime);
                shieldRef = Math.Min(maximum, shield + gain);
                heat = FlightDynamics.BoundHeat(heat + gain * FlightDynamics.ShieldHeatPerPoint);
            }
            else
            {
                var clamped = Math.Min(maximum, shield);
                if (clamped != shield) shieldRef = clamped;
            }
        }
        heatRef = heat;
    }

    private static void Constrain(Ship ship)
    {
        ref var position = ref ship.PositionRef;
        if (position.LengthSquared() <= Radius * Radius) return;
        var normal = Vector2.Normalize(position);
        position = normal * Radius;
        ship.VelocityRef -= normal * (1.25f * Math.Max(0, Vector2.Dot(normal, ship.VelocityRef)));
    }

    private void Scan(Ship ship, Sector sector)
    {
        ship.ScanCooldown = ship.Fit.Tune.ScanTicks();
        var max = SurveyReach;
        var facing = Unit(ship.Heading);
        var range = max * FlightDynamics.Efficiency((float)ship.Heat);
        var count = 0;
        var masked = 0;
        var faded = 0;
        foreach (var rock in sector.Rocks)
        {
            if (rock.Scanned) continue;
            var offset = rock.Position - ship.Position;
            var squared = offset.LengthSquared();
            if (squared > max * max) continue;
            if (State.DirectionalScan && Vector2.Dot(offset, facing) < MathF.Sqrt(squared) * MathF.Cos(ScanHalfAngle)) continue;
            if (squared > range * range) faded++;
            else if (FlightDynamics.Eclipsed(sector, rock, ship.Position, offset, squared)) masked++;
            else
            {
                rock.Scanned = true;
                count++;
            }
        }
        State.Progress.Surveyed += count;
        if (count != 0) State.Progress.SurveyMask = State.Progress.SurveyMask.With(sector.Id.Value);
        Emit(NoticeKind.Scan, ship.Position, new(range, 0), ship.Banner, scanHeading: State.DirectionalScan ? ship.Heading : null);
        var report = count > 0 ? $"Survey returned {count} new seams." :
            masked + faded > 0 ? "Survey returned no new seams." : "Survey clear. Approach an uncharted belt.";
        if (masked > 0) report += $" {masked} eclipsed by nearer rock: change your angle.";
        if (faded > 0) report += $" {faded} beyond heat-cut range ({range:0} of {max} u): cool down.";
        Report(report, NoticeKind.Scan);
    }

    private readonly record struct CutterPattern(int Count, float Spacing)
    {
        public float Offset(int index) => (index - (Count - 1) * .5f) * Spacing;
    }

    private static CutterPattern Pattern(Ship ship, bool centerOnly)
    {
        if (centerOnly || ship.Fit.Beam is Module.HaulBeam or Module.VeinSieve) return new(1, 0);
        if (ship.Fit.Beam == Module.ForkCutter) return new(2, 20);
        return new(Catalog.Mounts(ship).Cutters, HullMounts.CutterSpacing);
    }

    private void Mine(Ship ship, Sector sector, bool assay, bool strip)
    {
        var forward = Unit(ship.Heading);
        var origin = ship.Position + forward * 13;
        var pattern = Pattern(ship, assay || strip);
        var output = FlightDynamics.Efficiency(ship.Heat) / pattern.Count;
        // Resolve each cut before tracing the next through the newly exposed geometry.
        for (var i = 0; i < pattern.Count; i++)
        {
            var offset = pattern.Offset(i);
            var lane = offset < 0 ? BeamLane.Port : offset > 0 ? BeamLane.Starboard : BeamLane.Center;
            CutRay(ship, sector, origin + RockBody.Perp(forward) * offset, forward, output, assay, strip, lane);
        }
    }

    private readonly record struct CutterHit(float Distance, RockHit? Face, Ship? Hull, Flotsam? Cargo);

    private CutterHit TraceCutter(Ship ship, Sector sector, Vector2 origin, Vector2 forward, bool haul)
    {
        var reach = ship.Fit.Tune.Reach(ship.Fit.Beam);
        var face = CastRocks(sector, origin, forward, reach);
        var distance = face?.Distance ?? reach;
        var hull = CutterBlocker(ship, origin, forward, ref distance);
        // Chips returning through a focused cut must not interrupt it. The haul
        // tool deliberately selects the first loose cargo in front of any face.
        if ((haul || hull != null || face == null) && CastCargo(sector, origin, forward, ref distance) is { } cargo)
            return new(distance, null, null, cargo);
        return new(distance, hull == null ? face : null, hull, null);
    }

    private void CutRay(Ship ship, Sector sector, Vector2 origin, Vector2 forward, float output, bool assay, bool strip,
        BeamLane lane)
    {
        var tool = ship.Fit.Beam;
        var beam = Catalog.Part(tool);
        var reach = ship.Fit.Tune.Reach(tool);
        var haul = tool == Module.HaulBeam && !assay && !strip;
        var (distance, contact, hull, loose) = TraceCutter(ship, sector, origin, forward, haul);
        if (haul && loose is { } cargo)
        {
            // Steer into the existing intake. The normal collector still checks
            // capacity, sight lines and material filters before taking ownership.
            var pull = ship.Position - cargo.Position;
            var desired = pull * 1.4f + ship.Velocity - cargo.Velocity;
            var limit = 210 * output * ship.Fit.Tune.Pull() * StepTime / MathF.Sqrt(cargo.Units);
            var change = desired * Math.Min(1, limit / Math.Max(.001f, desired.Length()));
            PushCargo(cargo, origin + forward * distance, change * cargo.Units * Density(cargo.Material));
            Emit(NoticeKind.Beam, origin, origin + forward * distance, ship.Banner, cargo.Material,
                source: ship.Id, emitter: tool, beam: BeamOutcome.CargoPull, lane: lane);
            FlightDynamics.AddHeat(ship, beam.Heat * ship.Fit.Tune.CutHeat() * output * StepTime);
            return;
        }
        if (contact is not { } hit)
        {
            var point = origin + forward * distance;
            var workRate = beam.Rating * ship.Fit.Cutting(false) * output * StepTime *
                OverheatOutputMultiplier(ship, Slot.Beam) * FlightDynamics.BeamFocus(distance, reach);
            var outcome = BeamOutcome.OpenRay;
            if (loose != null)
            {
                outcome = BeamOutcome.CargoStop;
                // Do not fight the intake when it already has a clear hold on a sample.
                if (ship.Fit.CargoGear.Intake(ship, loose.Material) == 0 ||
                    Vector2.Distance(ship.Position, loose.Position) >= ship.Fit.TractorRadius())
                {
                    PushCargo(loose, point, forward * (workRate * 38));
                    outcome = BeamOutcome.CargoPush;
                }
            }
            else if (hull != null)
            {
                hull.Velocity += forward * (workRate * 80 / FlightDynamics.Mass(hull));
                FlightDynamics.AddHeat(hull, workRate * 1.6f);
                outcome = BeamOutcome.HullStop;
            }
            Emit(NoticeKind.Beam, origin, point, ship.Banner, loose?.Material ?? Material.Ore,
                source: ship.Id, emitter: tool, beam: outcome, lane: lane);
            FlightDynamics.AddHeat(ship, beam.Heat * ship.Fit.Tune.CutHeat() * StepTime * 0.55f * output);
            return;
        }
        var rock = hit.Rock;
        strip &= rock.Scanned && !assay;
        // A scanned Grade 3-4 relic face can be worked by a precision tool even when its
        // trace reserve is spent; lower grades and unscanned faces remain bulk cuts.
        var relicSeam = rock.Scanned && rock.Grade >= 3 && rock.Material == Material.Relics;
        var precision = (assay || tool == Module.VeinSieve && !strip) && rock.Scanned &&
            (rock.TraceRemaining > 0 || relicSeam);
        Emit(NoticeKind.Beam, origin, hit.Point, ship.Banner, rock.Material, source: ship.Id, emitter: tool,
            beam: precision ? BeamOutcome.PrecisionCut : strip ? BeamOutcome.StripCut : BeamOutcome.RockCut, lane: lane);
        FlightDynamics.AddHeat(ship, beam.Heat * ship.Fit.Tune.CutHeat() * StepTime * (precision ? 1.31f : strip ? 1.45f : 1) * output);
        var standoff = hit.Distance;
        var flux = beam.Rating * ship.Fit.Cutting(precision) * OverheatOutputMultiplier(ship, Slot.Beam) *
            CompanyExtractionMultiplier(ship) * Catalog.Mounts(ship).CuttingScale * output * FlightDynamics.BeamFocus(standoff, reach);
        var body = rock.Body ??= rock.Shape;
        var work = flux * StepTime * (precision ? .79f : rock.Scanned ? 1.22f : .83f);
        body.Push(forward * work * 3, hit.Point - rock.Position, RockMass(rock));
        var fork = tool == Module.ForkCutter && !assay && !strip;
        var bulk = rock.Scanned ? 4 : 2;
        // Tons removed per Hardness of work. A strip pass also wastes three in ten.
        var yield = precision ? 3 : strip ? 10 : fork ? bulk / 2f : bulk;
        var width = strip ? 3.4f : precision ? .47f : ship.Fit.Beam switch
        {
            Module.DeepBeam => .09f, Module.SplitBeam => 2.8f, Module.ForkCutter => .52f,
            Module.HaulBeam => 2.2f, Module.VeinSieve => .76f, _ => 1.85f
        };
        // A broad head takes a row of cells across the bore at once. A needle
        // beam takes a single cell and drives a narrow, deep channel.
        var bite = Math.Clamp((int)MathF.Round(width * 1.6f), 1, 6);
        var eject = -forward * (tool == Module.DeepBeam ? 53 : 24) + Unit(Range(6284) / 1000f) * 5;
        if (Bore(sector, hit, work, yield, bite, width, eject) is not { Tons: > 0 } spall) return;
        // Account for each freed ton in order against the campaign's running total.
        // A strip pass wastes three tons in every ten; a precision tool lifts its
        // trace share of every three as it goes.
        int residue = 0, trace = 0;
        var lifted = State.Progress.HandMined + State.Progress.Residue;
        for (var k = 0; k < spall.Tons; k++)
        {
            if (strip && (lifted + k) % 10 < 3) residue++;
            else if (precision && trace < rock.TraceRemaining &&
                (State.Progress.HandMined + k) % 3 < (tool == Module.VeinSieve ? 2 : 1)) trace++;
        }
        var (paidTrace, ore) = Account(sector, rock, spall.Tons - residue, trace, residue, precision, false);
        Payout(ship, sector, hit, paidTrace, ore, spall.Chip, false);
    }

    private RockHit? CutterContact()
    {
        var ship = Flagship;
        var forward = Unit(ship.Heading);
        return TraceCutter(ship, Local, ship.Position + forward * 13, forward, false).Face;
    }

    public Rock? AimedRock(bool centerOnly = false) => CutterAim(centerOnly).Target;

    public (Rock? Target, int Aligned, int Total) CutterAim(bool centerOnly = false)
    {
        var ship = Flagship;
        centerOnly |= State.PulseTarget != null;
        var pattern = Pattern(ship, centerOnly);
        var forward = Unit(ship.Heading);
        var haul = !centerOnly && ship.Fit.Beam == Module.HaulBeam;
        Span<RockId> faces = stackalloc RockId[pattern.Count];
        var count = 0;
        RockHit? best = null;
        for (var i = 0; i < pattern.Count; i++)
        {
            var origin = ship.Position + forward * 13 + RockBody.Perp(forward) * pattern.Offset(i);
            if (TraceCutter(ship, Local, origin, forward, haul).Face is not { } hit) continue;
            faces[count++] = hit.Rock.Id;
            if (best == null || hit.Distance < best.Value.Distance) best = hit;
        }
        var target = best?.Rock;
        return (target, target == null ? 0 : faces[..count].Count(target.Id), pattern.Count);
    }

    private void AddDebris(Sector sector, Vector2 position, Vector2 velocity, Material material, int units, RockBody? body = null)
    {
        if (units <= 0) return;
        var flotsam = sector.Flotsam;
        if (flotsam.Count >= MaximumDebris)
        {
            // At the cap, fold the new piece into an existing same-material pile when possible.
            var mergeHost = -1;
            for (var i = 0; i < flotsam.Count; i++)
            {
                var item = flotsam[i];
                if (item.Towed || item.Units <= 0 || item.Material != material) continue;
                mergeHost = i;
                break;
            }
            if (mergeHost >= 0)
            {
                var host = flotsam[mergeHost];
                host.Body = null;
                var totalUnits = host.Units + units;
                host.Velocity = (host.Velocity * host.Units + velocity * units) / totalUnits;
                host.Units = totalUnits;
                host.TicksLeft = FlightDynamics.DebrisLifetime;
                return;
            }
            if (flotsam.Count >= MaximumDebris)
            {
                var evict = -1;
                for (var i = 0; i < flotsam.Count; i++)
                    if (!flotsam[i].Towed) { evict = i; break; }
                if (evict >= 0)
                {
                    flotsam.RemoveAt(evict);
                    flotsamGridDirty = true;
                }
            }
        }
        flotsam.Add(new()
        {
            Position = position, Velocity = velocity, Material = material, Units = units, Body = body,
            TicksLeft = FlightDynamics.DebrisLifetime
        });
        var newRadius = body?.Extent ?? 5f;
        if (newRadius > flotsamGridMaxRadius) flotsamGridMaxRadius = newRadius;
        if (!flotsamGridDirty && flotsamGridSector == sector.Id.Value && flotsamGridCount <= flotsam.Count)
        {
            var radius = newRadius;
            var minX = FlotsamCellAt(position.X - radius);
            var maxX = FlotsamCellAt(position.X + radius);
            var minY = FlotsamCellAt(position.Y - radius);
            var maxY = FlotsamCellAt(position.Y + radius);
            for (var cy = minY; cy <= maxY; cy++)
            for (var cx = minX; cx <= maxX; cx++)
                flotsamRowMask[cy * FlotsamRowWords + (cx >> 6)] |= 1UL << (cx & 63);
        }
    }

    private void UpdateDebris(Sector sector, Ship ship)
    {
        if (sector.Flotsam.Count == 0) return;
        ref readonly var fit = ref ship.FitRef;
        var radius = fit.TractorRadius();
        var maxCaptureRadiusSq = 48f * 48f;
        var shipPosition = ship.Position;
        var shipVelocity = ship.Velocity;
        var maxSpeedSq = 0f;
        EnsureRockGrid(sector);
        var rockCountNow = rockGridCount;
        var rockGeneration = rockMaskGeneration;
        for (var i = sector.Flotsam.Count - 1; i >= 0; i--)
        {
            var item = sector.Flotsam[i];
            if (--item.TicksLeft <= 0 || item.Units <= 0)
            {
                sector.Flotsam.RemoveAt(i);
                flotsamGridDirty = true;
                continue;
            }
            ref var itemPos = ref item.PositionRef;
            ref var itemVel = ref item.VelocityRef;
            var cargoStart = itemPos;
            if (item.Towed && UpdateTow(ship, item))
            {
                itemPos += itemVel * StepTime;
                if (item.Body != null || (rockCountNow > 0 &&
                        rockDebrisMask[MaskCellAt(itemPos.Y) * MaskGridSide + MaskCellAt(itemPos.X)] == rockGeneration))
                    DriftDebris(sector, item, cargoStart);
                else if (Vector2.DistanceSquared(cargoStart, itemPos) > 4 * 4 * 4)
                    CatchFastCargo(sector, item, cargoStart);
                var towedSpeedSq = itemVel.LengthSquared();
                if (towedSpeedSq > maxSpeedSq) maxSpeedSq = towedSpeedSq;
                continue;
            }
            var offset = shipPosition - itemPos;
            var range = offset.LengthSquared();
            var inRange = range < radius * radius;
            var blocked = inRange && CargoLineBlocked(ship, item, range);
            var sleeping = false;
            if (inRange && !ship.Docked && !ship.ToolsStowed && !blocked && fit.CargoGear.Intake(ship, item.Material) > 0)
            {
                var pull = offset * (FlightDynamics.TractorRate * FlightDynamics.TractorRate) +
                    (shipVelocity - itemVel) * (2 * FlightDynamics.TractorRate);
                var limit = FlightDynamics.TractorAuthority * fit.Tune.Pull() *
                    Math.Min(1f, FlightDynamics.TractorRatedLoad / item.Units);
                var demand = pull.LengthSquared();
                if (demand > limit * limit) pull *= limit / MathF.Sqrt(demand);
                itemVel += pull * StepTime;
                itemPos += itemVel * StepTime;
            }
            else
            {
                var vx = itemVel.X;
                var vy = itemVel.Y;
                if (!item.Towed && item.Body == null && range >= maxCaptureRadiusSq && vx * vx + vy * vy < 1e-6f &&
                    !(rockCountNow > 0 && rockDebrisMask[MaskCellAt(itemPos.Y) * MaskGridSide + MaskCellAt(itemPos.X)] == rockGeneration))
                {
                    sleeping = true;
                }
                else
                {
                    itemPos += itemVel * StepTime;
                    itemVel *= item.Body == null ? .985f : .996f;
                }
            }
            if (!sleeping)
            {
                if (item.Body != null || (rockCountNow > 0 &&
                        rockDebrisMask[MaskCellAt(itemPos.Y) * MaskGridSide + MaskCellAt(itemPos.X)] == rockGeneration))
                    DriftDebris(sector, item, cargoStart);
                else if (Vector2.DistanceSquared(cargoStart, itemPos) > 4 * 4 * 4)
                    CatchFastCargo(sector, item, cargoStart);
            }
            var itemSpeedSq = itemVel.LengthSquared();
            if (itemSpeedSq > maxSpeedSq) maxSpeedSq = itemSpeedSq;
            if (blocked || ship.Docked || ship.ToolsStowed || range >= maxCaptureRadiusSq) continue;
            var mouth = fit.CargoGear.CaptureRadius(item.Units, Vector2.DistanceSquared(shipVelocity, itemVel));
            if (range >= mouth * mouth) continue;
            var gapAfterContact = Vector2.DistanceSquared(shipPosition, itemPos);
            if (gapAfterContact >= mouth * mouth || CargoLineBlocked(ship, item, gapAfterContact)) continue;
            var quantity = Math.Min(item.Units, fit.CargoGear.Intake(ship, item.Material));
            if (quantity <= 0) continue;
            ship.Cargo = ship.Cargo.Add(item.Material, quantity);
            State.Progress.Collected += quantity;
            item.Units -= quantity;
            if (item.Units > 0) item.Body = null;
            Emit(NoticeKind.Collect, itemPos, shipPosition, ship.Banner, item.Material);
            if (item.Units == 0)
            {
                sector.Flotsam.RemoveAt(i);
                flotsamGridDirty = true;
            }
        }
        if (maxSpeedSq > 0f) flotsamGridShift += MathF.Sqrt(maxSpeedSq) * StepTime;
    }

    private ActionResult ToggleDock()
    {
        var ship = Flagship;
        if (ship.Docked)
        {
            ship.Docked = false;
            ship.Position = Unit(ship.Heading) * (BerthRadius - 22);
            Emit(NoticeKind.Undock, ship.Position, default, ship.Banner);
            return ActionResult.Accept("Clamps clear. Fly safe.");
        }
        if (!Accessible(ship.Banner, ship.Sector)) return ActionResult.Reject("No accessible berth in this sector.");
        var distanceSquared = ship.Position.LengthSquared();
        if (distanceSquared > BerthRadius * BerthRadius)
            return ActionResult.Reject(
                $"Approach the berth ring. {MathF.Ceiling(MathF.Sqrt(distanceSquared) - BerthRadius):0} u to go.");
        var speedSquared = ship.Velocity.LengthSquared();
        if (speedSquared > MaximumDockSpeed * MaximumDockSpeed)
            return ActionResult.Reject(
                $"Brake below {MaximumDockSpeed} u/s to dock. Now at {MathF.Ceiling(MathF.Sqrt(speedSquared)):0} u/s.");
        if (OffloadTow(ship) is { } towIssue) return ActionResult.Reject(towIssue);
        ship.TravelTicks = 0;
        ship.Docked = true;
        StepPower(ship, 0);
        ship.Velocity = default;
        ship.TurnSpeed = 0;
        ship.Position = new(0, 95);
        Emit(NoticeKind.Dock, ship.Position, default, ship.Banner);
        return ActionResult.Accept("Clamps secure. Station services online.");
    }

    private ActionResult TryJump(SectorId destination, Departure departure)
    {
        var ship = Flagship;
        var fastGate = HasJumpGateLink(ship.Sector, destination);
        if (!fastGate && !Linked(ship.Sector, destination))
            return ActionResult.Reject("This drive needs a neighboring lane or an operational jump gate pair.");
        if (ship.Docked) return ActionResult.Reject("Reach the selected jump marker first. Clamps are still secure.");
        if (TowedCargo != null) return ActionResult.Reject("Offload or release the tow before jumping.");
        if (ship.JumpCooldown > 0)
            return ActionResult.Reject(
                $"Jump drive recharging: {MathF.Ceiling(ship.JumpCooldown * StepTime):0} s before the next lane.");
        var gap = Vector2.DistanceSquared(ship.Position, GatePosition(ship.Sector, destination));
        if (gap > JumpRadius * JumpRadius)
            return ActionResult.Reject(
                $"Reach the selected jump marker first. {MathF.Ceiling(MathF.Sqrt(gap) - JumpRadius):0} u to go.");
        if (PlanDeparture(departure, destination, out var arrivals) is { } rejection) return rejection;
        var from = ship.Sector;
        var tariff = ship.Payload > 0 ? MeridianTransitDuty(from, destination) : 0;
        if (tariff > Credits) return ActionResult.Reject($"Meridian customs requires {tariff} cr for this cargo crossing.");
        CollectMeridianTransitDuty(tariff, from);
        var top = FlightDynamics.TopSpeed(Catalog.Part(ship.Fit.Drive).Rating * ship.Fit.Tune.Thrust(), FlightDynamics.Mass(ship));
        var exit = FlightDynamics.LaneExitSpeed(ship.Velocity.Length(), top);
        ship.Sector = destination;
        ship.Next = destination;
        ship.Position = GatePosition(destination, from) * 0.93f;
        ship.Heading = Angle(-ship.Position);
        ship.TurnSpeed = 0;
        ship.Velocity = Unit(ship.Heading) * exit;
        ship.TravelTicks = 0;
        ship.JumpCooldown = fastGate ? JumpGateCooldownTicks : 160;
        if (State.Wing.Shape == WingShape.Hold) State.Wing = State.Wing with { Shape = WingShape.Loose, Anchor = default };
        if (arrivals != null)
            foreach (var (escort, point) in arrivals)
            {
                escort.Fuel--;
                escort.Next = escort.Sector = destination;
                escort.Position = point;
                escort.Velocity = ship.Velocity;
                escort.Heading = ship.Heading;
                escort.TurnSpeed = 0;
                escort.ActiveTicks = 0;
                escort.Voyage = Voyage.Working;
                escort.Status = $"Following {ship.Name}";
            }
        State.Shots.Clear();
        State.Progress.VisitedMask = State.Progress.VisitedMask.With(destination.Value);
        Emit(NoticeKind.Jump, ship.Position, default, ship.Banner);
        var crossing = fastGate ? "Jump gate clear" : "Lane clear";
        return ActionResult.Accept($"{crossing}. Entering {Spec(destination).Name}." +
            (tariff > 0 ? $" Paid {tariff} cr Meridian dues." : ""));
    }

    private static class FlightDynamics
    {
        public const float HeatLimit = 100f;            // gauge units; full scale of Ship.Heat
        public const float DerateOnset = 80f;           // gauge units; limiters start trimming output here
        public const float DerateFloor = 0.62f;         // output fraction at HeatLimit; the old overheated thrust factor
        public const float RadiatorSpan = 0.25f;        // fractional rise in radiator absolute temperature, cold to limit
        public const float RadiatorOnset = 1 + RadiatorSpan * DerateOnset / HeatLimit; // relative temperature at onset
        public const float RadiatorRated = RadiatorOnset * RadiatorOnset * RadiatorOnset * RadiatorOnset; // T^4 there
        public const float ShieldTrickle = 0.5f;        // regen multiplier at full charge (constant-voltage top-off)
        public const float ShieldSurge = 1.2564f;       // extra multiplier when empty; ln(1 + Surge/Trickle) = Surge
        public const float ShieldHeatPerPoint = 0.2f;   // gauge units per shield point; emitter losses
        public const float MinimumMass = 1f;            // mass units; divide guard for unfitted hulls
        public const float MinimumTopSpeed = 40f;       // u/s; steerage way for an overloaded hull
        public const float SaturationOnset = 0.7f;      // fraction of top speed where prograde thrust starts to fade
        public const float OverspeedRelaxation = 0.5f;  // s; time constant for bleeding speed above the maximum
        public const float ReferenceMass = 224f;        // mass units; where the turn-rate curve sits mid-band
        public const float ReferenceTurnSlew = 12f;     // rad/s^2; the old fixed slew, now true at ReferenceMass
        public const float MinimumTurnSlew = 6f;        // rad/s^2; heaviest hulls still answer the helm
        public const float MaximumTurnSlew = 18f;       // rad/s^2; gyro torque limit on the lightest hulls
        public const float AimGain = 2.1f;              // 1/rad; share of turn rate commanded per radian of error
        public const float AimBrakeShare = 0.5f;        // share of slew the aim plans to brake with; the rest is margin
        public const float RockRestitution = 0.36f;     // fraction of normal speed returned by a rock strike
        public const float RockFriction = 0.3f;         // Coulomb coefficient, hull plating on rock
        public const float ImpactThreshold = 66f;       // u/s; normal speed a hull shrugs off
        public const float ImpactMatchSpeed = 200f;     // u/s; a ReferenceMass hull takes the old damage here
        public const float ImpactSpeedPerDamage = 19f;  // u/s per damage point; the old linear scale
        public const float ImpactDamageCap = 9999f;     // damage points; keeps the integer cast in range
        public const float BeamFocusGain = 1.25f;       // flux multiplier at the emitter; unity at half reach
        public const float TractorRate = 4f;            // 1/s; natural frequency of the critically damped pull
        public const float TractorAuthority = 384f;     // u/s^2; the old peak pull (3/s^2 at 128 u)
        public const float TractorRatedLoad = 4f;       // cargo units; largest single break the emitter is sized for
        public const float LaneKick = 105f;             // u/s; lane exit speed from rest, equal to the docking limit
        public const int DebrisLifetime = 3600;         // ticks; unchanged debris decay

        public static float Mass(Ship ship) => Math.Max(MinimumMass, ship.DryMass + Math.Max(0, ship.Payload) / 2f);

        public static float Mass(Hull hull, in Fitting fitting, int cargoTons) =>
            Math.Max(MinimumMass, Catalog.Mass(hull, fitting) + Math.Max(0, cargoTons) / 2f);

        public static float TopSpeed(float rating, float mass) =>
            Math.Max(MinimumTopSpeed, BaseSpeed + rating * ThrustMultiplier - mass * MassPenalty);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static float BoundHeat(float heat) => heat >= 0 ? Math.Min(HeatLimit, heat) : 0;

        public static void AddHeat(Ship ship, float amount) => ship.Heat = BoundHeat((float)ship.Heat + amount);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static float Efficiency(float heat)
        {
            var t = Math.Clamp((heat - DerateOnset) / (HeatLimit - DerateOnset), 0, 1);
            return 1 - (1 - DerateFloor) * t * t * (3 - 2 * t);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static float RadiatorFlux(float heat)
        {
            var temperature = 1 + RadiatorSpan * heat / HeatLimit;
            var squared = temperature * temperature;
            return squared * squared / RadiatorRated;
        }

        public static float TurnSlew(float mass) =>
            Math.Clamp(ReferenceTurnSlew * ReferenceMass / mass, MinimumTurnSlew, MaximumTurnSlew);

        public static float AimRate(float error, float turnRate, float slew)
        {
            var magnitude = MathF.Abs(error);
            var braking = MathF.Sqrt(2 * AimBrakeShare * slew * magnitude);
            return MathF.CopySign(Math.Min(turnRate, Math.Min(magnitude * AimGain * turnRate, braking)), error);
        }

        public static Vector2 Saturate(Vector2 acceleration, Vector2 velocity, float maximumSpeed)
        {
            var speedSquared = velocity.LengthSquared();
            var prograde = Vector2.Dot(acceleration, velocity);
            if (prograde <= 0 || speedSquared < 0.0001f) return acceleration;
            var headroom = (1 - speedSquared / (maximumSpeed * maximumSpeed)) /
                (1 - SaturationOnset * SaturationOnset);
            return acceleration - velocity * (prograde / speedSquared * (1 - Math.Clamp(headroom, 0, 1)));
        }

        public static Vector2 Govern(Vector2 velocity, float maximumSpeed)
        {
            var speedSquared = velocity.LengthSquared();
            if (!float.IsFinite(speedSquared)) return Vector2.Zero;
            if (speedSquared <= maximumSpeed * maximumSpeed) return velocity;
            var speed = MathF.Sqrt(speedSquared);
            var governed = maximumSpeed + (speed - maximumSpeed) / (1 + StepTime / OverspeedRelaxation);
            return velocity * (governed / speed);
        }

        public static int ImpactDamage(float mass, float speed)
        {
            var damage = speed / ImpactSpeedPerDamage * (mass / ReferenceMass) * (speed / ImpactMatchSpeed);
            return damage >= 1 ? (int)Math.Min(ImpactDamageCap, damage) : 0;
        }

        public static float BeamFocus(float standoff, float reach)
        {
            var ratio = standoff / reach;
            return BeamFocusGain / (1 + ratio * ratio);
        }

        public static float LaneExitSpeed(float carried, float top) =>
            carried > LaneKick ? Math.Min(carried, Math.Max(LaneKick, top)) : LaneKick;

        public static bool Eclipsed(Sector sector, Rock target, Vector2 origin, Vector2 offset, float squared)
        {
            foreach (var other in sector.Rocks)
            {
                if (object.ReferenceEquals(other, target)) continue;
                var delta = other.Position - origin;
                var along = Vector2.Dot(delta, offset);
                if (along <= 0 || along >= squared) continue;
                var depth = along / squared;
                if ((delta - offset * depth).LengthSquared() > other.Bounds * other.Bounds) continue;
                var body = other.Shape;
                var range = MathF.Sqrt(squared);
                var axis = offset / range;
                var edge = RockBody.Perp(axis) * target.Radius;
                if (body.Cast(-delta, axis, range, out _, out _) &&
                    body.Cast(-delta, Vector2.Normalize(offset + edge), range, out _, out _) &&
                    body.Cast(-delta, Vector2.Normalize(offset - edge), range, out _, out _)) return true;
            }
            return false;
        }
    }
}
