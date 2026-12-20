using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FlightEffects
{
    // Hull sections that broke away. A lost ship does not explode: each section it still carried separates
    // and drifts on as a dark, unpowered piece of the same hull, and a section torn off a live ship leaves the
    // same way. Every piece starts from the hull's own motion (v + ω × r) plus a gentle push away from the
    // keel, spins slowly, glows briefly along the torn seam and fades out after it has drifted clear.
    private struct Hulk
    {
        public Texture2D Image;
        public Vector2 Position, Velocity, Center;
        public float Angle, Spin, Size, Life, Total;
    }

    private struct Ember
    {
        public Vector2 Position, Velocity;
        public float Life, Total;
    }

    private const int HulkLimit = 48;
    private const int EmberLimit = 96;
    private const float HulkDrag = .05f;            // 1/s: a torn section keeps nearly all of the hull's momentum
    private const float HulkLife = 16f;             // s
    private const float HulkFade = 3f;              // s at the end of its life
    private const float SeparationSpeed = 11f;      // u/s pushed away from the keel
    private readonly Hulk[] hulks = new Hulk[HulkLimit];
    private readonly Ember[] embers = new Ember[EmberLimit];
    private int hulkCount;
    private int emberCount;

    public int Hulks => hulkCount;
    public int Embers => emberCount;

    public Vector2 HulkCentroid()
    {
        if (hulkCount == 0) return Vector2.Zero;
        var sum = Vector2.Zero;
        for (var i = 0; i < hulkCount; i++) sum += hulks[i].Position;
        return sum / hulkCount;
    }

    public float MaxHulkSpin()
    {
        var spin = 0f;
        for (var i = 0; i < hulkCount; i++) spin = MathF.Max(spin, MathF.Abs(hulks[i].Spin));
        return spin;
    }

    // Widest gap between any two pieces, to prove they separate.
    public float HulkSpread()
    {
        var spread = 0f;
        for (var i = 0; i < hulkCount; i++)
            for (var j = i + 1; j < hulkCount; j++)
                spread = MathF.Max(spread, Vector2.Distance(hulks[i].Position, hulks[j].Position));
        return spread;
    }

    private void ClearWreckage()
    {
        hulkCount = 0;
        emberCount = 0;
    }

    // One section leaving its hull. `center` is the section's centre of area in hull-size fractions (X toward
    // the prow, Y toward starboard), `hull` the hull centre, `heading` and `turn` its pose and turn rate.
    public void Separate(Texture2D image, Vector2 center, Vector2 hull, float heading, Vector2 hullVelocity, float turn,
        float size, bool reduced)
    {
        if (image is null || !float.IsFinite(hull.X) || !float.IsFinite(hull.Y) || !float.IsFinite(hullVelocity.X) ||
            !float.IsFinite(hullVelocity.Y) || !float.IsFinite(heading) || !float.IsFinite(size)) return;
        if (hulkCount == HulkLimit) Array.Copy(hulks, 1, hulks, 0, --hulkCount);
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var across = new Vector2(-forward.Y, forward.X);
        var arm = (forward * center.X + across * center.Y) * size;
        var outward = arm.LengthSquared() > 1e-3f ? Vector2.Normalize(arm) : forward;
        turn = float.IsFinite(turn) ? turn : 0;
        hulks[hulkCount++] = new()
        {
            Image = image,
            Center = center,
            Position = hull + arm,
            Velocity = hullVelocity + new Vector2(-arm.Y, arm.X) * turn + outward * (reduced ? SeparationSpeed * .5f : SeparationSpeed),
            Angle = heading,
            // Pieces keep the hull's turn; a light piece far from the keel picks up a little more.
            Spin = turn + (reduced ? 0f : (random.NextSingle() - .5f) * .5f),
            Size = size,
            Life = HulkLife,
            Total = HulkLife,
        };
        var seam = hull + arm * .45f;
        var sparks = reduced ? 2 : 6;
        for (var i = 0; i < sparks && emberCount < EmberLimit; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var total = .5f + random.NextSingle() * .6f;
            embers[emberCount++] = new()
            {
                Position = seam + across * ((random.NextSingle() - .5f) * size * .25f),
                Velocity = hullVelocity + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (8f + 16f * random.NextSingle()),
                Life = total,
                Total = total,
            };
        }
    }

    private void UpdateWreckage(float dt)
    {
        var keep = MathF.Exp(-HulkDrag * dt);
        var glide = (1f - keep) / HulkDrag;
        for (var i = hulkCount - 1; i >= 0; i--)
        {
            ref var hulk = ref hulks[i];
            hulk.Life -= dt;
            if (hulk.Life <= 0)
            {
                hulk = hulks[--hulkCount];
                continue;
            }
            hulk.Position += hulk.Velocity * glide;
            hulk.Velocity *= keep;
            hulk.Angle += hulk.Spin * dt;
        }
        for (var i = emberCount - 1; i >= 0; i--)
        {
            ref var ember = ref embers[i];
            ember.Life -= dt;
            if (ember.Life <= 0)
            {
                ember = embers[--emberCount];
                continue;
            }
            ember.Position += ember.Velocity * dt;
        }
    }

    // Drawn in the alpha-blended world pass, under live hulls.
    public void DrawWreckage(Drawing draw, Matrix projection, Rectangle safe)
    {
        if (hulkCount == 0 && emberCount == 0) return;
        var zoom = projection.M11;
        for (var i = 0; i < hulkCount; i++)
        {
            ref readonly var hulk = ref hulks[i];
            var reveal = RevealProjected(hulk.Position, projection, safe, hulk.Size, zoom);
            if (reveal <= 0f) continue;
            var fade = MathF.Min(1f, hulk.Life / HulkFade) * reveal;
            var forward = new Vector2(MathF.Cos(hulk.Angle), MathF.Sin(hulk.Angle));
            var across = new Vector2(-forward.Y, forward.X);
            // The texture spans the whole hull; place its middle so the section sits on its own centre.
            var middle = hulk.Position - (forward * hulk.Center.X + across * hulk.Center.Y) * hulk.Size;
            draw.Sprite(hulk.Image, middle, hulk.Size, hulk.Size, hulk.Angle, Color.White * fade);
        }
        for (var i = 0; i < emberCount; i++)
        {
            ref readonly var ember = ref embers[i];
            var heat = ember.Life / ember.Total;
            draw.Glow(ember.Position, 3f + 3f * heat, Ink.Alpha(Color.Lerp(Ink.Amber, Color.White, heat * .3f), (int)(170 * heat)));
        }
    }
}
