using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Interpolation is off in probes so captures stay frame-exact; this opts in, drives a 144 Hz frame
    // cadence, and checks that the drawn hull moves evenly, that shots trail by the unspent fraction of a
    // step, that a jump is not smeared, and that the simulation matches a copy stepped without it.
    private void ProbeRenderInterpolation()
    {
        var ship = campaign.Flagship;
        var twin = Campaign.Deserialize(campaign.Serialize());
        interpolateRender = true;
        flightClock.Reset();
        try
        {
            ship.Velocity = new(240, 0);
            ship.TurnSpeed = 0;
            twin.Flagship.Velocity = ship.Velocity;
            twin.Flagship.TurnSpeed = 0;
            const double frame = 1.0 / 144;
            var smooth = new List<float>();
            var raw = new List<float>();
            float? lastSmooth = null, lastRaw = null;
            var ticksBefore = campaign.State.Tick;
            for (var i = 0; i < 156; i++)
            {
                RunTicks(frame, default);
                BeginRenderPoses();
                var drawn = ship.Position.X;
                EndRenderPoses();
                // The first few frames have no previous step recorded yet.
                if (i < 12) continue;
                if (lastSmooth is { } a) smooth.Add(drawn - a);
                if (lastRaw is { } b) raw.Add(ship.Position.X - b);
                lastSmooth = drawn;
                lastRaw = ship.Position.X;
            }
            var ticks = (int)(campaign.State.Tick - ticksBefore);
            for (var i = 0; i < ticks; i++) twin.Step(default);
            if (twin.Digest() != campaign.Digest())
                throw new InvalidOperationException("Render interpolation changed the simulation: digests differ from a copy stepped without it.");
            static float Spread(List<float> steps) => steps.Max() - steps.Min();
            var mean = smooth.Average();
            if (Spread(smooth) > mean * .35f || Spread(raw) < mean)
                throw new InvalidOperationException($"Interpolated motion was not even: drawn spread {Spread(smooth):0.00}, raw spread {Spread(raw):0.00}, mean {mean:0.00}.");

            RunTicks(Campaign.StepTime * .5, default);
            var alpha = RenderAlpha;
            var before = poseBefore[ship.Id].Position;
            var shot = new Projectile { Owner = ship.Id, Banner = ship.Banner, Position = ship.Position + new Numerics(60, 0),
                Velocity = new(900, 0), Damage = 0, TicksLeft = 2 };
            campaign.State.Shots.Add(shot);
            var digest = campaign.Digest();
            var live = (ship.Position, ship.Heading, Shot: shot.Position);
            BeginRenderPoses();
            var hull = ship.Position;
            var bolt = shot.Position;
            EndRenderPoses();
            campaign.State.Shots.Remove(shot);
            if (alpha is < .3f or > .99f || Numerics.Distance(hull, Numerics.Lerp(before, live.Position, alpha)) > .01f ||
                Numerics.Distance(bolt, live.Shot - shot.Velocity * (1 - alpha) * Campaign.StepTime) > .01f)
                throw new InvalidOperationException($"Drawn poses were not between steps at alpha {alpha}: hull {hull}, shot {bolt}.");
            if (ship.Position != live.Position || ship.Heading != live.Heading || shot.Position != live.Shot)
                throw new InvalidOperationException("Drawing did not restore the live poses.");
            campaign.State.Shots.Add(shot);
            if (campaign.Digest() != digest) throw new InvalidOperationException("The draw pass left the campaign changed.");
            campaign.State.Shots.Remove(shot);

            RunTicks(Campaign.StepTime, default);
            ship.Position += new Numerics(5000, 0);
            RecordPoses(poseAfter);
            BeginRenderPoses();
            var jumped = ship.Position;
            EndRenderPoses();
            ship.Position -= new Numerics(5000, 0);
            if (jumped != ship.Position + new Numerics(5000, 0))
                throw new InvalidOperationException("A jump between steps was smeared across the gap.");
            Console.WriteLine($"Render interpolation: at 144 Hz the drawn hull moved {smooth.Min():0.00}-{smooth.Max():0.00} per frame (raw {raw.Min():0.00}-{raw.Max():0.00}); {ticks} ticks matched an uninterpolated copy.");
        }
        finally
        {
            interpolateRender = false;
            ship.Velocity = default;
            flightClock.Reset();
        }
    }
}
