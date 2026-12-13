using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // A topology is immutable. Moving or rotating it requires no GPU uploads. Retire
    // obsolete textures at the start of a frame, outside the preceding sprite batch.
    private readonly Dictionary<RockBody, Texture2D> fragments = [];
    private readonly HashSet<RockBody> visibleFragments = [];
    private readonly Dictionary<Texture2D, Color[]> stonePixels = [];

    private void RetireFragments()
    {
        if (visibleFragments.Count != fragments.Count)
        {
            foreach (var pair in fragments)
                if (!visibleFragments.Contains(pair.Key))
                {
                    pair.Value.Dispose();
                    fragments.Remove(pair.Key);
                }
        }
        visibleFragments.Clear();
    }

    private Texture2D FragmentTile(RockBody body, Biome biome, Material material)
    {
        visibleFragments.Add(body);
        if (fragments.TryGetValue(body, out var tile)) return tile;
        var texture = art.Rock(biome, body.Source);
        if (!stonePixels.TryGetValue(texture, out var pixels))
        {
            pixels = new Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            stonePixels.Add(texture, pixels);
        }
        var tint = Procedural.Materials[(int)material];
        var angle = -body.Source * .67f;
        var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var side = new Vector2(-axis.Y, axis.X);
        const int scale = 4;
        const int size = RockBody.Size * scale;
        float Fill(int x, int y) => body.Solid(x, y) ? 1 : 0;
        tile = Procedural.Texture(GraphicsDevice, size, size, (x, y) =>
        {
            // Interpolate just the rim of the physical mask. The texture stays in
            // parent coordinates, so the two sides of a break share matching facets.
            float u = (x + .5f) / scale - .5f, v = (y + .5f) / scale - .5f;
            int i = (int)MathF.Floor(u), j = (int)MathF.Floor(v);
            var a = MathHelper.Lerp(Fill(i, j), Fill(i + 1, j), u - i);
            var b = MathHelper.Lerp(Fill(i, j + 1), Fill(i + 1, j + 1), u - i);
            var coverage = MathHelper.Lerp(a, b, v - j);
            if (coverage < .33f) return Color.Transparent;
            var uv = (axis * (x + .5f - size / 2) + side * (y + .5f - size / 2)) / size;
            var tx = (int)((.5f + .68f * uv.X) * texture.Width);
            var ty = (int)((.5f + .68f * uv.Y) * texture.Height);
            var shade = pixels[ty * texture.Width + tx];
            if (shade.A < 245) shade = Color.Lerp(new Color(47, 40, 43), tint, .15f);
            if (coverage < 1)
            {
                var bevel = Math.Clamp(.35f + .45f * (b - a) + .1f * MathF.Sin(x * 3 + y * 7), 0, 1);
                var fresh = Color.Lerp(new Color(27, 23, 31), tint, bevel);
                shade = Color.Lerp(shade, fresh, .8f * (1 - coverage) + .32f);
            }
            return shade * Math.Clamp((coverage - .33f) * 3.5f, 0, 1);
        });
        fragments.Add(body, tile);
        return tile;
    }

    private void DrawStone(Biome biome, Rock rock, Vector2 point, float diameter)
    {
        var body = rock.Shape;
        var scale = diameter / (2.45f * Math.Max(rock.Bounds, 1));
        DrawPiece(biome, rock.Material, point, body, scale);
        if (rock.NotchTicks > 0)
        {
            var path = campaign.ResonanceTrace(rock);
            var pitch = body.Pitch * scale;
            Vector2 CrackPoint(int id)
            {
                var cell = new Numerics(id % RockBody.Size + .5f, id / RockBody.Size + .5f);
                var jitter = new Numerics(MathF.Cos(43 * id), MathF.Sin(71 * id)) * .26f;
                return point + X(body.Offset(cell + jitter)) * scale;
            }
            // Connect each new cell to the first loaded neighbour. Edges form
            // a branching crack that stays attached when the rock rotates.
            for (int i = 1; i < path.Length; i++)
            {
                var id = path[i];
                var p = CrackPoint(id);
                for (int j = 0; j < i; j++)
                {
                    int neighbor = path[j];
                    if (Math.Abs(id % RockBody.Size - neighbor % RockBody.Size) +
                        Math.Abs(id / RockBody.Size - neighbor / RockBody.Size) != 1) continue;
                    var q = CrackPoint(neighbor);
                    draw.Glow(p, pitch * 2, Ink.Alpha(Ink.Amber, 75));
                    draw.Line(q, p, Ink.Background, pitch * .32f);
                    draw.Line(q, p, Ink.Amber, pitch * .095f);
                    break;
                }
            }
        }
        if (rock.AnchorCell is { } anchor)
        {
            var cell = new Numerics(anchor % RockBody.Size + .5f, anchor / RockBody.Size + .5f);
            var contact = point + X(body.Offset(cell)) * scale;
            draw.Circle(contact, 3.5f * scale, Ink.Mint, .85f * scale, 6);
            if (rock.NotchTicks >= Campaign.SplitTicks / 2)
                draw.Circle(contact, 5.2f * scale, Ink.Amber, .7f * scale, 6);
        }
        foreach (var scar in body.Scars)
        {
            var cell = new Numerics(scar.Cell % RockBody.Size + .5f, scar.Cell / RockBody.Size + .5f);
            var start = point + X(body.Offset(cell)) * scale;
            var fraction = Math.Clamp(scar.Work / Campaign.Hardness(rock), 0, 1);
            var direction = body.Center - cell;
            if (direction.LengthSquared() <= .01f) continue;
            direction = Numerics.Normalize(direction);
            var cross = new Numerics(-direction.Y, direction.X);
            draw.Glow(start, (6 + fraction * 18) * scale, Ink.Alpha(Ink.Amber, 110));
            var prev = start;
            for (var k = 1; k <= 1 + fraction * 8; k++)
            {
                var q = cell + direction * k + cross * (.7f * MathF.Sin(k * 2.3f + scar.Cell));
                if (!body.Solid((int)q.X, (int)q.Y)) break;
                var next = point + X(body.Offset(q)) * scale;
                draw.Line(prev, next, Ink.Alpha(Ink.Background, 210), 1.85f * scale);
                draw.Line(prev, next, Ink.Mix(Ink.Amber, Ink.Text, fraction), .78f * scale);
                prev = next;
            }
        }
    }

    private void DrawPiece(Biome biome, Material material, Vector2 point, RockBody body, float scale)
    {
        var center = point + X(body.Offset(new Numerics(RockBody.Size * .5f))) * scale;
        var span = RockBody.Size * body.Pitch * scale;
        draw.Sprite(FragmentTile(body, biome, material), center, span, span, body.Angle, Color.White);
    }
}
