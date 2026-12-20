// Scenario autopilot, replay recorder and resume checker for the flagship.
// Shallow before: FlyTo braked on a fixed "42 + 0.24*speed" line with a 38 u/s floor that ignored the requested
//   arrival speed, coasted through the arrival circle at 24-38 u/s, braked away speed that was carrying it to the
//   target, and timed out without saying why. FileAll could spin forever; ConfirmResume only said "diverged".
// Now: FlyTo identifies the brake from its own flight. Each braked step gives decel = shed/dt at mean speed
//   path/dt (exact for decel = a + b*v); a ridge fit anchored on the old constant (a=0, b=1/GlidePrior) yields
//   a,b, refitted only when a braking manoeuvre ends so a plan never moves under the ship. Stopping distance is
//   s(v) = v/b - a/b^2*ln(1 + b*v/a) (v/b or v^2/2a at the limits). Brake when distance < Standoff + s(v) +
//   v*Period while v > speed + ApproachSurplus (the approach floor), or when inside the arrival radius
//   but too fast (terminal capture), or when the off-target velocity component exceeds TurnSpeed while the nose
//   is outside TurnCone (held until inside ThrustCone). Fine throttle only tops closing speed up to the approach
//   floor. A watchdog counts non-closing steps since the last best distance and arrests the ship to recover.
// Constants live in FlightLaw with units; the priors reproduce the old numbers (42 u, 0.24 s, 38 and 48 u/s).
// Behaviour changes: flight paths, tick counts and therefore replays/digests differ (usually earlier arrival;
//   Dock and gate approaches keep more speed); invalid FlyTo arguments, non-finite ship state and negative tick
//   counts fail at once instead of after 3080 ticks or silently; orbits that used to time out can recover; Mine
//   rejects quantity <= 0 before undocking and re-approaches a rock that moved; Travel re-approaches a gate it
//   drifted from during cooldown; FileAll fails instead of looping when a claim changes nothing; failure
//   messages carry the numbers; ConfirmResume passes/fails exactly as before but reports the first bad window.
// Left out (needs other files): thrust/turn-rate limits and jump/dock/laser ranges from Core, replay self-check.
using FarClaim.Core;
using System.Numerics;

namespace FarClaim.Scenarios;

internal sealed partial class Pilot(int seed, bool recordProof = false, CampaignConfig? chart = null)
{
    private static class FlightLaw
    {
        public const float TicksPerSecond = 60;             // simulation rate assumed by the Mark clock
        public const int StepTicks = 7;                     // ticks per guidance decision
        public const int MaxSteps = 440;                    // decisions before a flight is abandoned (3080 ticks)
        public const float Period = StepTicks / TicksPerSecond; // s between decisions; also the reaction delay
        public const float NearLead = 0.17f;                // s of velocity lead on final approach
        public const float FarLead = 0.35f;                 // s of velocity lead in cruise
        public const float LeadBlendStart = 85;             // u; lead blends linearly up to LeadBlendStart + Span
        public const float LeadBlendSpan = 30;              // u; centred on the former hard switch at 100 u
        public const float AimDeadzone = 1e-6f;             // u^2; below this the aim point is on the ship
        public const float Standoff = 42;                   // u kept in hand beyond the predicted stopping point
        public const float GlidePrior = 0.24f - Period;     // s; old 0.24 s brake line less one reaction period
        public const float ApproachSurplus = 14;            // u/s above arrival speed one braked step can shed
        public const float TurnSpeed = 48;                  // u/s of off-target velocity worth braking away
        public const float TurnRelease = 36;                // u/s; turn brake lets go below this (hysteresis)
        public const float TurnCone = 0.85f;                // rad off the aim point that counts as facing away
        public const float ThrustCone = 0.58f;              // rad off the aim point within which thrust is useful
        public const float FineRange = 70;                  // u from the target inside which throttle is trimmed
        public const float FineThrottle = 0.54f;            // throttle fraction used inside FineRange
        public const int StallSteps = 40;                   // non-closing decisions tolerated since the best range
        public const float StallProgress = 0.5f;            // u a new best range must improve by to count
        public const float ArrestFraction = 0.5f;           // stall recovery brakes to this share of arrival speed
        public const float SampleSpeed = 8;                 // u/s; slower braked steps tell nothing about the brake
        public const float RestSpeed = 1;                   // u/s; a step ending slower may have stopped part-way
        public const float PriorLow = 40;                   // u/s; the prior brake line is pinned at two speeds
        public const float PriorHigh = 160;                 // u/s
        public const float PriorWeight = 6;                 // braked steps each prior pin is worth
        public const double Forgetting = 0.97;              // per-sample decay, so a reloaded hold is relearned
        public const float AuthorityBand = 4;               // fit may differ from the prior by at most this factor
        public const float DockRadius = 38;                 // u from the dock approach point
        public const float DockSpeed = 75;                  // u/s limit for the dock approach
        public const float GateRadius = 125;                // u from the gate at which a jump is attempted
        public const float GateSpeed = 128;                 // u/s limit when entering the gate
        public const float MiningStandoff = 37;             // u between the rock surface and the mining position
        public const float MiningArrival = 16;              // u tolerance on the mining position
        public const int MiningApproaches = 3;              // flights allowed to settle beside a moving rock
        public const int MiningBatches = 85;                // laser bursts before giving up
        public const int MiningBatchTicks = 12;             // ticks per laser burst
        public const int ResumeProbes = 32;                 // digest comparisons spread across a resume window
        public const int MaxClaims = 1024;                  // contract filings before FileAll gives up
        public static readonly Vector2 DockPoint = new(0, 104); // approach point in front of the station
    }

    private sealed class BrakeModel
    {
        private double weight, sumSpeed, sumDecel, sumSpeedSquared, sumSpeedDecel;
        private double friction;
        private double viscous = 1 / FlightLaw.GlidePrior;

        public float Glide => (float)(1 / (viscous + friction / FlightLaw.PriorHigh));

        public void Observe(float before, float after, float path, float seconds)
        {
            var shed = before - after;
            if (!(before > FlightLaw.SampleSpeed) || !(after > FlightLaw.RestSpeed) || !(shed > 0) || !float.IsFinite(path)) return;
            double speed = path / seconds, decel = shed / seconds;
            weight = weight * FlightLaw.Forgetting + 1;
            sumSpeed = sumSpeed * FlightLaw.Forgetting + speed;
            sumDecel = sumDecel * FlightLaw.Forgetting + decel;
            sumSpeedSquared = sumSpeedSquared * FlightLaw.Forgetting + speed * speed;
            sumSpeedDecel = sumSpeedDecel * FlightLaw.Forgetting + speed * decel;
        }

        public void Refit()
        {
            const double low = FlightLaw.PriorLow, high = FlightLaw.PriorHigh, pin = FlightLaw.PriorWeight;
            const double rate = 1 / FlightLaw.GlidePrior;
            var w = weight + 2 * pin;
            var sv = sumSpeed + pin * (low + high);
            var sd = sumDecel + pin * rate * (low + high);
            var svv = sumSpeedSquared + pin * (low * low + high * high);
            var svd = sumSpeedDecel + pin * rate * (low * low + high * high);
            var determinant = w * svv - sv * sv;
            var b = (w * svd - sv * sd) / determinant;
            var a = (sd - b * sv) / w;
            if (a < 0) { a = 0; b = svd / svv; }
            if (b < 0) { b = 0; a = sd / w; }
            var authority = (a + b * high) / (rate * high);
            if (!(authority > 0) || double.IsInfinity(authority)) { a = 0; b = rate; authority = 1; }
            var bounded = Math.Clamp(authority, 1 / FlightLaw.AuthorityBand, FlightLaw.AuthorityBand);
            friction = a * bounded / authority;
            viscous = b * bounded / authority;
        }

        public float StoppingDistance(float speed)
        {
            if (!(speed > 0)) return 0;
            var drag = viscous * speed;
            if (drag <= 1e-4 * friction) return (float)(speed * (double)speed / (2 * friction));
            if (friction <= 1e-4 * drag) return (float)(speed / viscous);
            return (float)(speed / viscous - friction / (viscous * viscous) * Math.Log(1 + drag / friction));
        }
    }

    private readonly BrakeModel brakeModel = new();

    // Schedule small blocks for load balancing. Check the replay against the pilot
    // every eight blocks as well as at every named checkpoint and at the finish.
    private const int ProofBlock = 64;
    private const int CheckInterval = 8 * ProofBlock;
    private readonly List<ulong>? witnesses = recordProof ? [] : null;
    private int proofTicks;

    public bool PlayerCommands { get; set; }

    public Campaign Game { get; } = chart == null ? Campaign.New(seed) : Campaign.NewConfigured(chart);
    public List<ReplaySegment> Segments { get; } = [];
    public Ship Ship => Game.Flagship;

    public void Command(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = TryCommand(command);
        Check.That(result.Ok, $"{command}: {result.Message}");
    }

    public ActionResult TryCommand(Command command)
    {
        var result = Game.Execute(command);
        Segments.Add(new(0, default, [command], Results: [result]));
        ObserveRoute();
        return result;
    }

    public ActionResult TryAvailable(Command command)
    {
        var estimate = Campaign.Deserialize(Game.Serialize()).Execute(command);
        return estimate.Ok ? TryCommand(command) : estimate;
    }

    public void Tick(int count, FlightInput input = default, Action<Signal>? observe = null)
    {
        if (count == 0) return;
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), count, "A replay cannot run backwards; tick counts must not be negative.");
        var total = count;
        if (MeasureRoute)
        {
            while (count > 0)
            {
                var step = Math.Min(count, Campaign.TicksPerSecond - (int)(Game.State.Tick % Campaign.TicksPerSecond));
                Check.Tick(Game, step, input, observe);
                count -= step;
                ObserveRoute();
            }
            count = total;
        }
        else if (witnesses is null) Check.Tick(Game, count, input, observe);
        else
            for (var tick = 0; tick < count; tick++)
            {
                Check.Tick(Game, 1, input, observe);
                if (++proofTicks % CheckInterval == 0) witnesses.Add(Game.ReplayHash());
            }
        ObserveRoute();
        if (Segments.Count > 0 && Segments[^1] is { Commands.Length: 0, Capture: null } previous && previous.Input == input &&
            previous.Ticks <= int.MaxValue - count)
            Segments[^1] = previous with { Ticks = previous.Ticks + count };
        else Segments.Add(new(count, input, []));
    }

    public void ConfirmResume(int ticks, FlightInput input = default, string context = "late war", Action? validate = null)
    {
        if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks), ticks, "A resume window cannot run backwards; tick counts must not be negative.");
        var restored = Campaign.Deserialize(Game.Serialize());
        var identical = restored.Digest() == Game.Digest();
        var cleanRestore = identical;
        var firstBad = identical ? -1 : 0;
        var lastGood = 0;
        if (ticks == 0) Check.Tick(restored, ticks, input);
        var stride = ticks / FlightLaw.ResumeProbes + 1;
        for (var done = 0; done < ticks;)
        {
            var step = Math.Min(stride, ticks - done);
            Check.Tick(restored, step, input);
            Tick(step, input);
            validate?.Invoke();
            done += step;
            identical = restored.Digest() == Game.Digest();
            if (identical && firstBad < 0) lastGood = done;
            else if (firstBad < 0) firstBad = done;
        }
        Check.That(firstBad < 0, $"Reopened campaign diverged during {context}. " + (cleanRestore
                ? $"Digests last matched {lastGood} ticks in and first differed by tick {firstBad} of {ticks}; campaign tick is now {Game.State.Tick}."
                : $"The restored state already differed before the first of {ticks} ticks; campaign tick is now {Game.State.Tick}."));
        Console.WriteLine($"    resumed identical {context} state across {ticks} ticks");
    }

    public void Mark(string caption)
    {
        RecordRouteMarker(caption);
        Segments.Add(new(0, default, [], caption, Checkpoint: ReplayCheckpoint.Snapshot(Game)));
        Console.WriteLine($"  {Game.State.Tick / FlightLaw.TicksPerSecond,7:0.0}s  {caption,-28} {Game.Credits,6}c  fleet={Game.State.Ships.Count(ship => ship.Banner == Banner.Freehold)}");
    }

    public void FlyTo(Vector2 target, float radius = 22, float speed = 24)
    {
        if (!float.IsFinite(target.X) || !float.IsFinite(target.Y) || !(radius > 0) || !(speed > 0))
            throw new InvalidOperationException($"Autopilot cannot fly to {target} within {radius} at under {speed}: the destination must be finite and the arrival radius and speed positive.");
        var originSector = Ship.Sector;
        var floor = speed + FlightLaw.ApproachSurplus;
        var closest = float.PositiveInfinity;
        var best = float.PositiveInfinity;
        var lastDistance = float.PositiveInfinity;
        var lastPosition = Ship.Position;
        var lastSpeed = 0f;
        var stale = 0;
        var recoveries = 0;
        bool braking = false, turning = false, arresting = false;
        for (var attempt = 0; attempt < FlightLaw.MaxSteps; attempt++)
        {
            Check.That(Ship.Sector == originSector && !Ship.Docked,
                $"Flight to {target} was interrupted in {Game.Spec(Ship.Sector).Name}: {Ship.Name}, hull {Ship.HitPoints:0}.");
            var position = Ship.Position;
            var drift = Ship.Velocity;
            var delta = target - position;
            var distance = delta.Length();
            var velocity = drift.Length();
            if (!float.IsFinite(distance) || !float.IsFinite(velocity))
                throw new InvalidOperationException($"Autopilot lost the ship at {position}, dest {target}, velocity {drift}: flight state is not finite.");
            if (braking) brakeModel.Observe(lastSpeed, velocity, Vector2.Distance(lastPosition, position), FlightLaw.Period);
            if (distance < radius && velocity < speed)
            {
                if (braking) brakeModel.Refit();
                return;
            }

            if (distance < closest) closest = distance;
            if (distance < best - FlightLaw.StallProgress)
            {
                best = distance;
                stale = 0;
            }
            else if (distance >= lastDistance) stale++;
            if (!arresting && stale >= FlightLaw.StallSteps)
            {
                arresting = true;
                recoveries++;
            }
            if (arresting && velocity < speed * FlightLaw.ArrestFraction)
            {
                arresting = false;
                stale = 0;
                best = distance;
            }

            var lead = FlightLaw.NearLead + (FlightLaw.FarLead - FlightLaw.NearLead) *
                Math.Clamp((distance - FlightLaw.LeadBlendStart) / FlightLaw.LeadBlendSpan, 0f, 1f);
            var aim = target - drift * lead;
            var offset = aim - position;
            var bearing = offset.LengthSquared() > FlightLaw.AimDeadzone ? Campaign.Wrap(Campaign.Angle(offset) - Ship.Heading) : 0;
            var closing = distance > 0 ? Vector2.Dot(drift, delta) / distance : 0;
            var wasted = closing > 0 ? MathF.Sqrt(MathF.Max(0, velocity * velocity - closing * closing)) : velocity;

            var envelope = FlightLaw.Standoff + brakeModel.StoppingDistance(velocity) + velocity * FlightLaw.Period;
            var holding = velocity > floor && distance < envelope;
            turning = wasted > (turning ? FlightLaw.TurnRelease : FlightLaw.TurnSpeed) &&
                Math.Abs(bearing) > (turning ? FlightLaw.ThrustCone : FlightLaw.TurnCone);
            var brake = distance < radius || holding || turning || arresting;
            var throttle = brake || !(Math.Abs(bearing) < FlightLaw.ThrustCone) ? 0 :
                distance >= FlightLaw.FineRange ? 1 : closing < floor ? FlightLaw.FineThrottle : 0;

            if (braking && !brake) brakeModel.Refit();
            braking = brake;
            lastSpeed = velocity;
            lastPosition = position;
            lastDistance = distance;
            Tick(FlightLaw.StepTicks, new(0, throttle, brake, false, false, false, aim));
        }
        if (braking) brakeModel.Refit();
        throw new InvalidOperationException($"Autopilot timeout at {Ship.Position}, dest {target}, speed {Ship.Velocity.Length():F1}. " +
            $"Needed within {radius:F1} at under {speed:F1}; closest approach {closest:F1} in {FlightLaw.MaxSteps * FlightLaw.StepTicks} ticks, " +
            $"{recoveries} stall recoveries, measured brake glide {brakeModel.Glide:F3}s.");
    }

    public void Dock()
    {
        if (Ship.Docked) return;
        FlyTo(FlightLaw.DockPoint, FlightLaw.DockRadius, FlightLaw.DockSpeed);
        Command(new Dock());
        // Keep the relief carrier fit for the next sortie. A damaged core can
        // drop the shield or fractionator even while the ship still flies.
        if (Ship.HitPoints < .5f * Ship.MaximumHull && Game.QuoteRepair(Ship) is { Blocker: null } quote &&
            Game.Credits >= quote.Price + 75)
            Command(new Repair(Ship.Id, quote.Price, quote.Alloy));
    }

    public void Undock()
    {
        if (Ship.Docked) Command(new Dock());
    }

    public void Travel(SectorId at)
    {
        Undock();
        var jumps = 0;
        for (var pass = 0; pass < Catalog.SectorCount && Ship.Sector != at; pass++)
        {
            Check.That(Game.FindLane(Ship.Sector, at, Banner.Freehold, true, out var next, out _),
                $"Autopilot cannot route to destination. No Freehold lane from {Ship.Sector} to {at} after {jumps} jumps.");
            var gate = Game.GatePosition(Ship.Sector, next);
            FlyTo(gate, FlightLaw.GateRadius, FlightLaw.GateSpeed);
            if (Ship.JumpCooldown > 0)
            {
                Tick(Ship.JumpCooldown, new(0, 0, true, false, false, false));
                if (!(Vector2.Distance(Ship.Position, gate) < FlightLaw.GateRadius)) FlyTo(gate, FlightLaw.GateRadius, FlightLaw.GateSpeed);
            }
            Command(new Jump(next));
            jumps++;
        }
        Check.That(Ship.Sector == at, $"Autopilot missed destination. In {Ship.Sector}, wanted {at}, after {jumps} jumps of at most {Catalog.SectorCount}.");
    }

    public void Mine(Rock rock, int quantity, bool assay = false, Material? material = null)
    {
        Check.That(quantity > 0, $"No ore collected at {rock.Position}. Asked for {quantity}; a mining order needs a positive quantity.");
        Undock();
        var reach = rock.Radius + FlightLaw.MiningStandoff;
        for (var approach = 0; approach < FlightLaw.MiningApproaches; approach++)
        {
            var direction = rock.Position - Ship.Position;
            if (approach > 0 && MathF.Abs(direction.Length() - reach) <= FlightLaw.MiningArrival + 1) break;
            var ahead = direction.LengthSquared() < 100 ? Vector2.UnitX : Vector2.Normalize(direction);
            FlyTo(rock.Position - ahead * reach, FlightLaw.MiningArrival);
        }
        int Held() => material is { } kind ? Ship.Cargo[kind] : Ship.Cargo.Total;
        var initial = Held();
        var source = rock.Shape.Source;
        var batches = 0;
        for (; batches < FlightLaw.MiningBatches && Held() - initial < quantity && Ship.Cargo.Total < Ship.Capacity; batches++)
        {
            // A bore channel lets the beam pass through the rock and can sever it.
            // Re-aim at the nearest remaining piece each burst, as a pilot would.
            var piece = Game.Local.Rocks.Where(r => r == rock || r.Body?.Source == source)
                .OrderBy(r => Vector2.DistanceSquared(r.Position, Ship.Position)).FirstOrDefault();
            if (piece == null && Game.Local.Flotsam.Count == 0) break;
            var aim = piece?.Shape.AimPoint(piece.Position, Ship.Position) ?? rock.Position;
            Tick(FlightLaw.MiningBatchTicks, new(0, 0, true, batches == 0, !assay, false, aim, Assay: assay));
        }
        if (material is not null) return;
        Check.That(Held() > initial,
            $"No ore collected at {rock.Position}. Hold {Ship.Cargo.Total}/{Ship.Capacity}, wanted {quantity}, after {batches} bursts of {FlightLaw.MiningBatchTicks} ticks.");
    }

    public void FileAll()
    {
        for (var filed = 0; (Game.State.Progress.Earned & ~Game.State.Progress.Settled) != 0; filed++)
        {
            var owed = Game.State.Progress.Earned & ~Game.State.Progress.Settled;
            Check.That(filed < FlightLaw.MaxClaims, $"Contract filing did not finish: {owed} still unsettled after {filed} claims.");
            if (PlayerCommands)
            {
                var award = BitOperations.TrailingZeroCount(owed);
                var offers = Game.QuoteCharterRewards(award);
                var available = offers.Where(offer => offer.Blocker is null).OrderByDescending(offer => offer.Cash).ToArray();
                if (available.Length == 0) return;
                var offer = available[0];
                Command(new ChooseCharterReward(award, offer.Kind, offer.Cash));
            }
            else Command(new ClaimContract());
            Check.That((Game.State.Progress.Earned & ~Game.State.Progress.Settled) != owed,
                $"Contract filing stalled: claim {filed + 1} changed nothing and {owed} is still unsettled.");
        }
    }

    private byte[] BuildTickProof(List<ulong> expected)
    {
        // Replaying inputs is cheap compared with serializing the world. Each worker owns
        // its campaign and claims consecutive blocks in increasing order, so it never
        // rewinds or needs a save per block. Only the owner writes a block's output.
        var bytes = new byte[checked(proofTicks * ReplayRecording.ProofSize)];
        var blocks = (proofTicks + ProofBlock - 1) / ProofBlock;
        var workers = Math.Min(blocks, Math.Min(Environment.ProcessorCount, 18));
        var next = -1;
        Parallel.For(0, workers, _ =>
        {
            var block = Interlocked.Increment(ref next);
            var index = 0;
            VerifyRouteReplay(replay =>
            {
                var tick = index++;
                if (tick / ProofBlock != block) return;
                var hash = replay.ReplayHash();
                System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(
                    bytes.AsSpan(tick * ReplayRecording.ProofSize), hash);
                if (index % ProofBlock != 0) return;
                if (index % CheckInterval == 0)
                    Check.That(hash == expected[index / CheckInterval - 1], $"Proof diverged from the pilot at tick {index}.");
                block = Interlocked.Increment(ref next);
            });
            Check.That(index == proofTicks, $"Expected {proofTicks} proof ticks, replayed {index}.");
        });
        return bytes;
    }

    internal ReplayRecording Recording() =>
        new(Game.State.Seed, Segments.ToArray(), Game.Digest(), ReplayRecording.CurrentVersion,
            witnesses is null ? null : BuildTickProof(witnesses));

    public void Write(string output)
    {
        Directory.CreateDirectory(output);
        Recording().Write(Path.Combine(output, "campaign.replay.json"));
    }
}
