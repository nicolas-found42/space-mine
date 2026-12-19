using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // The two recessed optic faces are stamped at these coordinates in the Wren tile.
    internal static readonly Color WorkLamp = new(254, 222, 171);
    internal static readonly Vector2 WorkLampSocket = new(.16f, .215f); // fractions of the full sprite
    private Texture2D? workLampCone;

    private readonly List<(Vector2 Lamp, Vector2 Pool)> drawnWorkLamps = [];

    internal static (Vector2 Lamp, Vector2 Pool) WorkLampAt(Vector2 center, float heading, float size, int side)
    {
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var across = new Vector2(-forward.Y, forward.X);
        var lamp = center + forward * (WorkLampSocket.X * size) + across * (side * WorkLampSocket.Y * size);
        // The pools converge a little ahead of the cutter lip, where the rig works the rock.
        var pool = lamp + forward * (size * .62f) - across * (side * size * .08f);
        return (lamp, pool);
    }

    private void DrawWorkLamps(Ship ship, Vector2 center, float size)
    {
        drawnWorkLamps.Clear();
        var strength = settings.LowFlash || settings.FieldLegibility ? .54f : 1f;
        var cone = workLampCone ??= Procedural.Texture(GraphicsDevice, 64, 32, (x, y) =>
        {
            var along = (x + .5f) / 64f;
            var across = Math.Abs((y + .5f) / 16f - 1f);
            var spread = .19f + along * .75f;
            var edge = Math.Clamp(1f - across / spread, 0f, 1f);
            var falloff = 1f - along;
            return new Color(255, 255, 255, (int)(255f * edge * edge * falloff));
        });
        for (var side = -1; side <= 1; side += 2)
        {
            var (lamp, pool) = WorkLampAt(center, ship.Heading, size, side);
            var aim = pool - lamp;
            draw.Sprite(cone, lamp + aim * .5f, aim.Length(), size * .32f, MathF.Atan2(aim.Y, aim.X),
                Ink.Alpha(WorkLamp, (int)(95 * strength)));
            draw.Glow(lamp, size * .095f, Ink.Alpha(WorkLamp, (int)(120 * strength)));
            drawnWorkLamps.Add((lamp, pool));
        }
    }

    // Probe: the lamps stay on the rail sockets and cast ahead through four headings.
    private void VerifyWorkLamps(float heading)
    {
        var ship = campaign.Flagship;
        var size = Campaign.ShipRadius(ship) * 3.55f;
        var center = X(ship.Position);
        if (drawnWorkLamps.Count != 2) throw new InvalidOperationException($"The Wren drew {drawnWorkLamps.Count} work lamps.");
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        for (var side = -1; side <= 1; side += 2)
        {
            var expected = center + Vector2.Transform(new Vector2(WorkLampSocket.X, side * WorkLampSocket.Y) * size, Matrix.CreateRotationZ(heading));
            var (lamp, pool) = drawnWorkLamps[(side + 1) / 2];
            if (Vector2.Distance(lamp, expected) > .5f)
                throw new InvalidOperationException($"A work lamp left its rail socket at heading {MathHelper.ToDegrees(heading):0}: {lamp} vs {expected}.");
            if (Vector2.Dot(pool - lamp, forward) < size * .5f)
                throw new InvalidOperationException($"A work lamp pool did not fall ahead of the rig at heading {MathHelper.ToDegrees(heading):0}.");
        }
    }
}
