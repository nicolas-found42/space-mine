using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Research note 12: the Wren carries work lamps of the same material as Wake Exchange's
    // berth lamps. The baked lamps sit at the front of the two cargo rails; the pools they
    // cast are a small local layer attached to those sockets and turned with the hull.
    internal static readonly Color WorkLamp = new(175, 232, 225);
    internal static readonly Vector2 WorkLampSocket = new(.32f, .43f); // hull tile units, half-size

    private readonly List<(Vector2 Lamp, Vector2 Pool)> drawnWorkLamps = [];

    internal static (Vector2 Lamp, Vector2 Pool) WorkLampAt(Vector2 center, float heading, float size, int side)
    {
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var across = new Vector2(-forward.Y, forward.X);
        var lamp = center + forward * (WorkLampSocket.X * size * .5f) + across * (side * WorkLampSocket.Y * size * .5f);
        // The pools converge a little ahead of the cutter lip, where the rig works the rock.
        var pool = lamp + forward * (size * .62f) - across * (side * size * .08f);
        return (lamp, pool);
    }

    private void DrawWorkLamps(Ship ship, Vector2 center, float size)
    {
        drawnWorkLamps.Clear();
        var strength = settings.LowFlash || settings.FieldLegibility ? .6f : 1f;
        for (var side = -1; side <= 1; side += 2)
        {
            var (lamp, pool) = WorkLampAt(center, ship.Heading, size, side);
            draw.Glow(pool, size * .7f, Ink.Alpha(WorkLamp, (int)(62 * strength)));
            draw.Glow(lamp, size * .17f, Ink.Alpha(WorkLamp, (int)(165 * strength)));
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
            var expected = center + Vector2.Transform(new Vector2(WorkLampSocket.X, side * WorkLampSocket.Y) * size * .5f, Matrix.CreateRotationZ(heading));
            var (lamp, pool) = drawnWorkLamps[(side + 1) / 2];
            if (Vector2.Distance(lamp, expected) > .5f)
                throw new InvalidOperationException($"A work lamp left its rail socket at heading {MathHelper.ToDegrees(heading):0}: {lamp} vs {expected}.");
            if (Vector2.Dot(pool - lamp, forward) < size * .5f)
                throw new InvalidOperationException($"A work lamp pool did not fall ahead of the rig at heading {MathHelper.ToDegrees(heading):0}.");
        }
    }
}
