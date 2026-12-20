using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    public const int SplitTicks = 90;
    public static bool CanResonate(Ship ship, Rock rock) =>
        ship.Fit.Beam == Module.DeepBeam && rock.Shape is { Pitch: >= 4, Count: >= 120 };
    public static int BandStart(Rock rock) => 30 + rock.Grade * 6;
    public static int BandEnd(Rock rock) => BandStart(rock) + 32 - 4 * rock.Grade;
    public static int CoreYield(Rock rock) => Math.Min(rock.Units, 8 + 2 * rock.Grade);

    private void WorkCore(Ship ship, Sector sector, FlightInput input, bool available)
    {
        var contact = CutterContact();
        var rock = contact?.Rock;
        if (rock is not { Scanned: true } || !available || (!input.Pulse && State.PulseTarget != rock.Id))
        {
            ClearPulse();
            return;
        }
        var hit = contact!.Value;
        if (State.PulseTarget != rock.Id) ClearPulse();
        State.PulseTarget = rock.Id;
        var low = BandStart(rock);
        var high = BandEnd(rock);
        if (input.Pulse)
        {
            var beam = Catalog.Part(ship.Fit.Beam);
            var power = ship.Fit.Cutting(false) * OverheatOutputMultiplier(ship, Slot.Beam);
            var gain = (32 + beam.Rating) * power * StepTime;
            // Brake doubles as a governor. A patient pilot can trade time for a stable notch.
            if (input.Brake) gain = Math.Clamp((low + high) / 2f - State.PulseEnergy, -gain, gain * .65f);
            State.PulseEnergy += gain;
            FlightDynamics.AddHeat(ship, beam.Heat * ship.Fit.Tune.CutHeat() * StepTime * .72f);
            Emit(NoticeKind.Beam, ship.Position + hit.Axis * 13, hit.Point, ship.Banner, rock.Material,
                source: ship.Id, emitter: ship.Fit.Beam, beam: BeamOutcome.CorePulse);
        }
        else State.PulseEnergy = Math.Max(0, State.PulseEnergy - 34 * StepTime);

        if (State.PulseEnergy >= 100)
        {
            var lost = Math.Min(rock.Units, 4);
            Excavate(sector, hit, lost, 2.6f, -hit.Axis * 14);
            State.Progress.Residue += lost;
            rock.NotchTicks = 0;
            rock.AnchorCell = null;
            FlightDynamics.AddHeat(ship, 24);
            Report($"Core vented · {lost} t lost. Brake while pulsing to steady the cutter.", NoticeKind.Alert);
            Emit(NoticeKind.Break, hit.Point, ship.Position, ship.Banner, rock.Material, source: ship.Id, emitter: ship.Fit.Beam);
            ClearPulse();
            return;
        }
        if (State.PulseEnergy <= 0) { ClearPulse(); return; }
        if (State.PulseEnergy < low || State.PulseEnergy > high) return;
        rock.Body ??= rock.Shape;
        rock.AnchorCell ??= hit.Cell;
        if (++rock.NotchTicks == SplitTicks / 2)
        {
            // The first anchor sinks into the shell. The second face starts cold.
            ClearPulse();
            Report("First anchor set · pulse the inner face.", NoticeKind.Scan);
        }
        else if (rock.NotchTicks >= SplitTicks)
        {
            var tons = CoreYield(rock);
            var trace = Math.Min(rock.TraceRemaining, tons);
            // Two different entry sites define a fault between them. Staying
            // on the first site prises a broad cap away instead.
            var axis = CoreAxis(hit, out var across);
            hit = hit with { Axis = axis };
            rock.NotchTicks = 0;
            rock.AnchorCell = null;
            rock.Fracture = 0;
            // A resonator can drive a secondary crack into a large aggregate.
            // Ordinary cutters still lift a cap or shear along the two anchors.
            var resonate = CanResonate(ship, rock);
            ReleaseCut(ship, sector, hit, tons, trace, 0, resonate ? ResonatorWidth : across ? .32f : 4.5f, resonate, coreSplit: true);
            State.Progress.CoresSplit++;
            ClearPulse();
            if (rock.Units > 0)
            {
                rock.Grade = Math.Max(1, rock.Grade - 1);
            }
            Report($"Core split · {tons} t loose · {trace} t trace · {rock.Units} t left to cut.", NoticeKind.Break);
        }
    }

    private const float ResonatorWidth = .055f;
    private static Vector2 CoreAxis(RockHit hit, out bool across)
    {
        var body = hit.Rock.Shape;
        var anchor = hit.Rock.AnchorCell ?? hit.Cell;
        var chord = body.Offset(RockBody.Cell(anchor)) - body.Offset(RockBody.Cell(hit.Cell));
        across = chord.LengthSquared() > 16 * body.Pitch * body.Pitch;
        return across ? Vector2.Normalize(chord) : hit.Axis;
    }

    // The pilot sees the same advancing front that will remove material. Cache
    // the ordering only while the contact and the local direction are unchanged.
    private (RockBody Body, int Cell, Vector2 Axis, float Angle)? preview;
    private int[] crack = [];
    public ReadOnlySpan<int> ResonanceTrace(Rock rock)
    {
        if (rock.NotchTicks == 0 || !CanResonate(Flagship, rock) ||
            CutterContact() is not { } hit || hit.Rock != rock) return [];
        var body = rock.Shape;
        var axis = CoreAxis(hit, out _);
        var key = (body, hit.Cell, axis, body.Angle);
        if (preview != key)
        {
            preview = key;
            crack = body.CutOrder(hit.Cell, axis, ResonatorWidth, body.Count, true).ToArray();
        }
        var count = (int)MathF.Round(body.Count * (CoreYield(rock) / (float)rock.Units));
        return crack.AsSpan(0, Math.Min(crack.Length, count * rock.NotchTicks / SplitTicks));
    }

    private void ClearPulse()
    {
        State.PulseEnergy = 0;
        State.PulseTarget = null;
    }

    private void ReleaseCut(Ship ship, Sector sector, RockHit hit, int tons, int trace, int residue, float width,
        bool resonate = false, bool precision = false, bool coreSplit = false)
    {
        // Relics (primary or trace) are gated behind a scanned Grade 3-4 face worked by a
        // precision assay, vein sieve, or two-anchor core split. Any other cut still removes
        // the rock mass, but the relic share is lost as waste instead of paying out.
        var (paidTrace, ore) = Account(sector, hit.Rock, tons, trace, residue, precision, coreSplit);
        var velocity = -hit.Axis * (ship.Fit.Beam == Module.DeepBeam ? 53 : 24) + Unit(Range(6284) / 1000f) * 5;
        var chunk = Excavate(sector, hit, tons + residue, width, velocity, resonate);
        Payout(ship, sector, hit, paidTrace, ore, chunk, resonate);
    }

    // Book the released tons and put the recoverable share in space as chips.
    private (int Trace, int Ore) Account(Sector sector, Rock rock, int tons, int trace, int residue, bool precision,
        bool coreSplit)
    {
        var spec = Spec(sector.Id);
        rock.TraceRemaining -= trace;
        var allowRelics = rock.Scanned && rock.Grade >= 3 && (precision || coreSplit);
        var paidTrace = trace;
        var ore = tons - trace;
        var wasted = 0;
        if (!allowRelics)
        {
            if (paidTrace > 0 && spec.Trace == Material.Relics) { wasted += paidTrace; paidTrace = 0; }
            if (ore > 0 && rock.Material == Material.Relics) { wasted += ore; ore = 0; }
        }
        State.Progress.HandMined += paidTrace + ore;
        State.Progress.Residue += residue + wasted;
        State.Progress.Assayed += paidTrace;
        return (paidTrace, ore);
    }

    private void Payout(Ship ship, Sector sector, RockHit hit, int paidTrace, int ore, Piece chunk, bool resonate)
    {
        var rock = hit.Rock;
        var spec = Spec(sector.Id);
        var harvested = paidTrace > 0 ? spec.Trace : rock.Material;
        if (paidTrace > 0) AddDebris(sector, chunk.Position, chunk.Body.Velocity, spec.Trace, paidTrace,
            ore == 0 ? chunk.Body : null);
        if (resonate && ore > 1)
        {
            var cells = chunk.Body.Count;
            var chips = chunk.Body.Crumble((ore + 1) / 2);
            for (int i = 0; i < chips.Length; i++)
            {
                var chip = chips[i];
                var share = Math.Clamp((int)MathF.Round((float)chip.Count * ore / cells), 1, ore - chips.Length + i + 1);
                var point = chunk.Position + chunk.Body.Offset(chip.Center);
                AddDebris(sector, point, chip.Velocity, rock.Material, share, chip);
                cells -= chip.Count;
                ore -= share;
            }
        }
        else if (ore > 0) AddDebris(sector, chunk.Position, chunk.Body.Velocity, rock.Material, ore, chunk.Body);
        Emit(NoticeKind.Break, hit.Point, ship.Position, ship.Banner, harvested, source: ship.Id, emitter: ship.Fit.Beam);
    }
}
