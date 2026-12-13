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
        var rock = AimedRock();
        if (rock is not { Scanned: true } || !available || (!input.Pulse && State.PulseTarget != rock.Id))
        {
            ClearPulse();
            return;
        }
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
                Emit(NoticeKind.Beam, ship.Position, rock.Position, ship.Banner, rock.Material);
        }
        else State.PulseEnergy = Math.Max(0, State.PulseEnergy - 34 * StepTime);

        if (State.PulseEnergy >= 100)
        {
            var lost = Math.Min(rock.Units, 4);
            rock.Units -= lost;
            State.Progress.Residue += lost;
            rock.NotchTicks = 0;
            FlightDynamics.AddHeat(ship, 24);
            Report($"Core vented · {lost} t lost. Brake while pulsing to steady the cutter.", NoticeKind.Alert);
            Emit(NoticeKind.Break, rock.Position, ship.Position, ship.Banner, rock.Material);
            if (rock.Units == 0) sector.Rocks.Remove(rock);
            ClearPulse();
            return;
        }
        if (State.PulseEnergy <= 0) { ClearPulse(); return; }
        if (State.PulseEnergy < low || State.PulseEnergy > high) return;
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
            rock.NotchTicks = 0;
            rock.Fracture = 0;
            ReleaseCut(ship, sector, rock, tons, trace, 0);
            State.Progress.CoresSplit++;
            ClearPulse();
            if (rock.Units > 0)
            {
                rock.Radius = Math.Max(12, rock.Radius * 3 / 4);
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

    private void ReleaseCut(Ship ship, Sector sector, Rock rock, int tons, int trace, int residue)
    {
        rock.Units -= tons + residue;
        rock.TraceRemaining -= trace;
        State.Progress.HandMined += tons;
        State.Progress.Residue += residue;
        State.Progress.Assayed += trace;
        var toShip = ship.Position - rock.Position;
        var direction = toShip.LengthSquared() > 0.1f ? Vector2.Normalize(toShip) : -Unit(ship.Heading);
        var origin = rock.Position + direction * rock.Radius * 0.8f;
        var velocity = direction * 40 + Unit(Range(6284) / 1000f) * 12;
        var harvested = trace > 0 ? Catalog.Sector(sector.Id).Trace : rock.Material;
        if (trace > 0) AddDebris(sector, origin, velocity, harvested, trace);
        if (tons > trace) AddDebris(sector, origin, trace > 0 ? velocity * .85f : velocity, rock.Material, tons - trace);
        Emit(NoticeKind.Break, rock.Position, ship.Position, ship.Banner, harvested);
        if (rock.Units == 0) sector.Rocks.Remove(rock);
    }
}
