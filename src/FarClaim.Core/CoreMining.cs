using System.Numerics;

namespace FarClaim.Core;

public sealed partial class Campaign
{
    public const int SplitTicks = 90;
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
            if (State.Tick % 3 == 0)
                Emit(NoticeKind.Beam, ship.Position, hit.Point, ship.Banner, rock.Material);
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
            Emit(NoticeKind.Break, hit.Point, ship.Position, ship.Banner, rock.Material);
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
            var chord = rock.Body.Offset(RockBody.Cell(rock.AnchorCell.Value)) - rock.Body.Offset(RockBody.Cell(hit.Cell));
            var across = chord.LengthSquared() > 16 * rock.Body.Pitch * rock.Body.Pitch;
            if (across) hit = hit with { Axis = Vector2.Normalize(chord) };
            rock.NotchTicks = 0;
            rock.AnchorCell = null;
            rock.Fracture = 0;
            ReleaseCut(ship, sector, hit, tons, trace, 0, across ? .32f : 4.5f);
            State.Progress.CoresSplit++;
            ClearPulse();
            if (rock.Units > 0)
            {
                rock.Grade = Math.Max(1, rock.Grade - 1);
            }
            Report($"Core split · {tons} t loose · {trace} t trace · {rock.Units} t left to cut.", NoticeKind.Break);
        }
    }

    private void ClearPulse()
    {
        State.PulseEnergy = 0;
        State.PulseTarget = null;
    }

    private void ReleaseCut(Ship ship, Sector sector, RockHit hit, int tons, int trace, int residue, float width)
    {
        var rock = hit.Rock;
        rock.TraceRemaining -= trace;
        State.Progress.HandMined += tons;
        State.Progress.Residue += residue;
        State.Progress.Assayed += trace;
        var velocity = -hit.Axis * (ship.Fit.Beam == Module.DeepBeam ? 53 : 24) + Unit(Range(6284) / 1000f) * 5;
        var chunk = Excavate(sector, hit, tons + residue, width, velocity);
        var harvested = trace > 0 ? Catalog.Sector(sector.Id).Trace : rock.Material;
        if (trace > 0) AddDebris(sector, chunk.Position, chunk.Body.Velocity, harvested, trace,
            tons == trace ? chunk.Body : null);
        if (tons > trace) AddDebris(sector, chunk.Position, chunk.Body.Velocity, rock.Material, tons - trace, chunk.Body);
        Emit(NoticeKind.Break, hit.Point, ship.Position, ship.Banner, harvested);
    }
}
