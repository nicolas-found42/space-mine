using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FlightEffects
{
    // Hull fragments and smoke from a lost ship. Both start from the hull's own velocity, so a wreck keeps
    // travelling the way the ship was flying instead of popping in place. They live outside the spark pool
    // because they last seconds, coast with little drag, and smoke must be drawn with alpha, not added light.
    private struct Shard
    {
        public Vector2 Position, Velocity;
        public float Angle, Spin, Length, Width, Life, Total;
        public Color Color;
    }

    private struct Puff
    {
        public Vector2 Position, Velocity;
        public float Radius, Grow, Life, Total;
    }

    private const int ShardLimit = 160;
    private const int PuffLimit = 120;
    private const float WreckDrag = .32f;           // 1/s: fragments keep most of the hull's momentum for seconds
    private const float SmokeDrag = .9f;            // 1/s: smoke sheds the hull's momentum faster than metal
    private static readonly Color Smoke = new(74, 78, 86);
    private static readonly Color Scorch = new(46, 44, 46);
    private readonly Shard[] shards = new Shard[ShardLimit];
    private readonly Puff[] puffs = new Puff[PuffLimit];
    private int shardCount;
    private int puffCount;

    public int WreckShards => shardCount;
    public int SmokePuffs => puffCount;

    public Vector2 WreckCentroid()
    {
        if (shardCount == 0) return Vector2.Zero;
        var sum = Vector2.Zero;
        for (var i = 0; i < shardCount; i++) sum += shards[i].Position;
        return sum / shardCount;
    }

    public float MaxShardSpin()
    {
        var spin = 0f;
        for (var i = 0; i < shardCount; i++) spin = MathF.Max(spin, MathF.Abs(shards[i].Spin));
        return spin;
    }

    private void ClearWreckage()
    {
        shardCount = 0;
        puffCount = 0;
    }

    public void ShipKill(Vector2 at, Vector2 hullVelocity, float radius, Color tint, bool reduced)
    {
        if (!float.IsFinite(at.X) || !float.IsFinite(at.Y) || !float.IsFinite(hullVelocity.X) || !float.IsFinite(hullVelocity.Y)) return;
        radius = Math.Clamp(radius, 12f, 60f);
        var plate = Ink.Mix(tint, Scorch, .55f);
        var pieces = reduced ? 4 : 6 + (int)(radius / 5);
        for (var i = 0; i < pieces && shardCount < ShardLimit; i++)
        {
            var angle = MathF.Tau * (i + random.NextSingle() * .8f) / pieces;
            var out01 = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var mass = .5f + random.NextSingle();
            var total = 1.7f + random.NextSingle() * 1.3f;
            shards[shardCount++] = new()
            {
                Position = at + out01 * radius * (.2f + .35f * random.NextSingle()),
                // Light pieces leave fastest; every piece carries the hull's own drift.
                Velocity = hullVelocity + out01 * ((reduced ? 22f : 38f) + 52f * random.NextSingle()) / MathF.Sqrt(mass),
                Angle = random.NextSingle() * MathF.Tau,
                Spin = (random.NextSingle() - .5f) * (reduced ? 0f : 7f) / mass,
                Length = radius * (.22f + .3f * mass),
                Width = 2.2f + 1.6f * mass,
                Life = total,
                Total = total,
                Color = plate,
            };
        }
        var clouds = reduced ? 3 : 7;
        for (var i = 0; i < clouds && puffCount < PuffLimit; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var out01 = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var total = 2.1f + random.NextSingle() * 1.2f;
            puffs[puffCount++] = new()
            {
                Position = at + out01 * radius * .3f * random.NextSingle(),
                Velocity = hullVelocity * .7f + out01 * (8f + 22f * random.NextSingle()),
                Radius = radius * (.5f + .3f * random.NextSingle()),
                Grow = reduced ? 8f : 16f + 14f * random.NextSingle(),
                Life = total,
                Total = total,
            };
        }
    }

    private void UpdateWreckage(float dt)
    {
        var keep = MathF.Exp(-WreckDrag * dt);
        var glide = (1f - keep) / WreckDrag;
        for (var i = shardCount - 1; i >= 0; i--)
        {
            ref var shard = ref shards[i];
            shard.Life -= dt;
            if (shard.Life <= 0)
            {
                shard = shards[--shardCount];
                continue;
            }
            shard.Position += shard.Velocity * glide;
            shard.Velocity *= keep;
            shard.Angle += shard.Spin * dt;
        }
        var smokeKeep = MathF.Exp(-SmokeDrag * dt);
        var smokeGlide = (1f - smokeKeep) / SmokeDrag;
        for (var i = puffCount - 1; i >= 0; i--)
        {
            ref var puff = ref puffs[i];
            puff.Life -= dt;
            if (puff.Life <= 0)
            {
                puff = puffs[--puffCount];
                continue;
            }
            puff.Position += puff.Velocity * smokeGlide;
            puff.Velocity *= smokeKeep;
            puff.Radius += puff.Grow * dt;
        }
    }

    // Drawn in the alpha-blended world pass so smoke darkens what is behind it.
    public void DrawWreckage(Drawing draw, Matrix projection, Rectangle safe)
    {
        if (shardCount == 0 && puffCount == 0) return;
        var zoom = projection.M11;
        for (var i = 0; i < puffCount; i++)
        {
            ref readonly var puff = ref puffs[i];
            var reveal = RevealProjected(puff.Position, projection, safe, puff.Radius, zoom);
            if (reveal <= 0f) continue;
            var fraction = puff.Life / puff.Total;
            // Thickens quickly, then thins out as it spreads.
            var density = MathF.Min(1f, (1f - fraction) * 7f) * fraction;
            draw.Glow(puff.Position, puff.Radius * 2.4f, Ink.Alpha(Smoke, (int)(150 * density * reveal)));
        }
        for (var i = 0; i < shardCount; i++)
        {
            ref readonly var shard = ref shards[i];
            var reveal = RevealProjected(shard.Position, projection, safe, shard.Length, zoom);
            if (reveal <= 0f) continue;
            var fraction = shard.Life / shard.Total;
            var fade = MathF.Min(1f, fraction * 4f) * reveal;
            var along = new Vector2(MathF.Cos(shard.Angle), MathF.Sin(shard.Angle)) * (shard.Length * .5f);
            draw.Line(shard.Position - along, shard.Position + along, Ink.Alpha(shard.Color, (int)(235 * fade)), shard.Width);
            // The torn edge glows while hot and cools over the first part of the flight.
            var heat = MathF.Max(0f, fraction - .45f) / .55f;
            if (heat > 0f)
            {
                var edge = Color.Lerp(Ink.Amber, Color.White, heat * .4f);
                draw.AaLine(shard.Position - along * .8f, shard.Position + along * .8f, Ink.Alpha(edge, (int)(200 * heat * fade)), 1.2f);
            }
        }
    }
}
