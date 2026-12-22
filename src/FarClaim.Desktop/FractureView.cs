using System.Diagnostics;
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // The visible belt can change in one frame on a jump. Shade the starting
    // rocks ahead of time on one worker, without touching live simulation or GL.
    // 512 tiles of 100 x 100 RGBA pixels cap this cache at 19.6 MiB of pixels.
    private const int MaxPreparedRocks = 512;
    private readonly record struct StoneKey(Biome Biome, Material Material, int Source);
    private sealed record StonePixels(uint[] Rows, Color[] Pixels);
    private sealed class StoneJob(StoneKey key, Rock rock)
    {
        private readonly Func<int, int, Color> sample = Procedural.RockShader(key.Biome, key.Source);
        private readonly Color tint = Procedural.Materials[(int)key.Material];
        public volatile StonePixels? Result;

        public void Prepare()
        {
            var body = rock.Shape;
            Result = new(body.Rows, ShadeFragment(body, key.Biome, key.Material, sample, tint, parallel: false, intact: rock.Body is null));
        }
    }

    private int? preparedSeed;
    private readonly Dictionary<StoneKey, StoneJob> preparedRocks = [];
    private CancellationTokenSource? preparing;

    private void ClearPreparedRocks()
    {
        preparing?.Cancel();
        preparing?.Dispose();
        preparing = null;
        preparedSeed = null;
        preparedRocks.Clear();
    }

    private void PrepareBelts()
    {
        ClearPreparedRocks();
        preparedSeed = campaign.State.Seed;
        if (Environment.ProcessorCount == 1) return;
        foreach (var sector in campaign.State.Sectors)
        {
            var biome = campaign.Spec(sector.Id).Biome;
            foreach (var rock in sector.Rocks)
            {
                var key = new StoneKey(biome, rock.Material, rock.Body?.Source ?? rock.Id.Value);
                // A detached shell can lazily generate its geometry on the worker.
                // Existing bodies only contribute their immutable rows and source.
                var snapshot = new Rock { Id = rock.Id, Radius = rock.Radius, Body = rock.Body };
                preparedRocks.TryAdd(key, new(key, snapshot));
                if (preparedRocks.Count == MaxPreparedRocks) break;
            }
            if (preparedRocks.Count == MaxPreparedRocks) break;
        }
        var jobs = preparedRocks.Values.ToArray();
        preparing = new();
        var token = preparing.Token;
        _ = Task.Run(() =>
        {
            foreach (var job in jobs)
            {
                if (token.IsCancellationRequested) return;
                job.Prepare();
            }
        });
    }

    // Retire atlas tiles between batches as before. Only close-up cut pieces need outlines.
    private sealed class FragmentVisual(FragmentAtlas.Tile tile, byte[] opacity)
    {
        public readonly FragmentAtlas.Tile Tile = tile;
        public readonly DirectionalRim Rim = new(FragmentBakeSize, opacity);
        private Vector2[][]? contour;
        public Vector2[][] Contour => contour ??= RockContour.Trace(opacity, FragmentBakeSize);
    }

    private readonly Dictionary<RockBody, FragmentVisual> fragments = [];
    private readonly FragmentAtlas fragmentAtlas = new();
    private readonly HashSet<RockBody> visibleFragments = [];

    private void ClearFragmentTextures()
    {
        ClearPreparedRocks();
        foreach (var visual in fragments.Values) visual.Rim.Dispose();
        fragmentAtlas.Dispose();
        fragments.Clear();
        visibleFragments.Clear();
    }

    private void RetireFragments()
    {
        openingFrame++;
        drawnOpenings.Clear();
        contourSegments = 0;
        if (visibleFragments.Count != fragments.Count)
        {
            foreach (var pair in fragments)
                if (!visibleFragments.Contains(pair.Key))
                {
                    pair.Value.Tile.Release();
                    pair.Value.Rim.Dispose();
                    fragments.Remove(pair.Key);
                }
        }
        visibleFragments.Clear();
    }

    private FragmentVisual FragmentTile(RockBody body, Biome biome, Material material)
    {
        visibleFragments.Add(body);
        if (fragments.TryGetValue(body, out var visual)) return visual;
        var began = driveProbe ? Stopwatch.GetTimestamp() : 0;
        // Two pieces of the same parent can have different cuts. Match every row.
        var shaded = preparedRocks.TryGetValue(new(biome, material, body.Source), out var job) &&
            job.Result is { } result && body.Rows.AsSpan().SequenceEqual(result.Rows)
            ? result.Pixels : BakeFragment(body, biome, material);
        var opacity = new byte[shaded.Length];
        for (var index = 0; index < shaded.Length; index++) opacity[index] = shaded[index].A;
        visual = new(fragmentAtlas.Add(GraphicsDevice, shaded), opacity);
        fragments.Add(body, visual);
        if (driveProbe) fragmentSamples.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
        return visual;
    }

    private const int FragmentBakeScale = 4;
    private const int FragmentBakeSize = RockBody.Size * FragmentBakeScale;

    private static Color[] BakeFragment(RockBody body, Biome biome, Material material) =>
        ShadeFragment(body, biome, material, Procedural.RockShader(biome, body.Source),
            Procedural.Materials[(int)material], parallel: true);

    private static Color[] ShadeFragment(RockBody body, Biome biome, Material material,
        Func<int, int, Color> sample, Color tint, bool parallel, bool intact = false)
    {
        var angle = -body.Source * .67f;
        var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var side = new Vector2(-axis.Y, axis.X);
        const int scale = FragmentBakeScale;
        const int size = FragmentBakeSize;
        float Fill(int x, int y) => body.Solid(x, y) ? 1 : 0;
        // Only missing cells from the original parent expose a mineral face. A
        // rescaled or detached piece still uses its parent's grid and source.
        var parent = intact ? null : RockBody.Whole(new Rock { Id = new(body.Source), Radius = 1 });
        var exposed = new uint[RockBody.Size];
        if (parent != null)
            for (var y = 0; y < RockBody.Size; y++)
            {
                var removed = parent.Rows[y] & ~body.Rows[y];
                exposed[y] |= (removed << 1) | (removed >> 1);
                if (y > 0) exposed[y - 1] |= removed;
                if (y + 1 < RockBody.Size) exposed[y + 1] |= removed;
            }
        var averaged = new float[RockBody.Size * RockBody.Size];
        for (var y = 0; y < RockBody.Size; y++)
        for (var x = 0; x < RockBody.Size; x++)
        {
            var sum = 0f;
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                sum += Fill(x + dx, y + dy);
            averaged[y * RockBody.Size + x] = sum / 25;
        }
        float Average(int x, int y) => (uint)x < RockBody.Size && (uint)y < RockBody.Size ? averaged[y * RockBody.Size + x] : 0;
        Color Shade(int x, int y)
        {
            // Interpolate just the rim of the physical mask. The texture stays in
            // parent coordinates, so the two sides of a break share matching facets.
            float u = (x + .5f) / scale - .5f, v = (y + .5f) / scale - .5f;
            int i = (int)MathF.Floor(u), j = (int)MathF.Floor(v);
            var a = MathHelper.Lerp(Fill(i, j), Fill(i + 1, j), u - i);
            var b = MathHelper.Lerp(Fill(i, j + 1), Fill(i + 1, j + 1), u - i);
            var coverage = MathHelper.Lerp(a, b, v - j);
            if (coverage < .33f) return Color.Transparent;
            // The biome profile carves the rim inward where the averaged mask falls below its
            // threshold; it never adds stone outside the collision cells.
            var e = MathHelper.Lerp(Average(i, j), Average(i + 1, j), u - i);
            var f = MathHelper.Lerp(Average(i, j + 1), Average(i + 1, j + 1), u - i);
            var held = MathHelper.Lerp(e, f, v - j) - Procedural.RimThreshold(biome, Vector2.Dot(new(u, v), axis), Vector2.Dot(new(u, v), side), body.Source);
            coverage = MathF.Min(coverage, .33f + .67f * Math.Clamp(held / .1f + .5f, 0, 1));
            var uv = (axis * (x + .5f - size / 2) + side * (y + .5f - size / 2)) / size;
            var tx = (int)((.5f + .68f * uv.X) * Procedural.RockTextureSize);
            var ty = (int)((.5f + .68f * uv.Y) * Procedural.RockTextureSize);
            var shade = sample(tx, ty);
            if (shade.A < 245) shade = Color.Lerp(new Color(47, 40, 43), tint, .15f);
            if (material == Material.Ice)
            {
                // Cut glass planes stay in the parent texture frame as shards separate.
                var along = uv.X * 8 + uv.Y * 3;
                var across = uv.Y * 6 - uv.X * 2;
                var facet = MathF.Floor(along) * 31 + MathF.Floor(across) * 7 + body.Source;
                var split = (along - MathF.Floor(along)) + (across - MathF.Floor(across)) - 1;
                var light = .31f + .28f * MathF.Sin(facet + (split < 0 ? 0 : 2)) + .46f * (shade.G / 255f);
                if (MathF.Abs(split) < .045f && light > .48f) light = 1;
                var glass = Color.Lerp(new Color(12, 43, 90), new Color(176, 251, 255), light);
                shade = Color.Lerp(shade, glass, .81f);
            }
            // Keep mineral bands on the remaining side of a cut. Light
            // catches the lip, then falls off into the dark of the kerf.
            if ((exposed[y / scale] & (1u << (x / scale))) != 0)
            {
                var depth = MathHelper.Lerp(e, f, v - j);
                var grain = ((x * 17 ^ y * 29 ^ body.Source) & 15) / 15f;
                var stratum = MathF.Sin(uv.X * 103 + uv.Y * 57 + grain * .75f);
                var lip = Math.Clamp(1 - MathF.Abs(depth - .54f) * 12, 0, 1);
                var core = Color.Lerp(new Color(28, 25, 33), tint, .22f + .14f * stratum + grain * .16f);
                shade = Color.Lerp(shade, Color.Lerp(core, tint, lip * .74f), .86f);
            }
            if (coverage < 1)
            {
                var bevel = Math.Clamp(.35f + .45f * (b - a) + .1f * MathF.Sin(x * 3 + y * 7), 0, 1);
                var fresh = Color.Lerp(new Color(27, 23, 31), tint, bevel);
                shade = Color.Lerp(shade, fresh, .8f * (1 - coverage) + .32f);
            }
            return shade * Math.Clamp((coverage - .33f) * 3.5f, 0, 1);
        }
        var shaded = new Color[size * size];
        void Row(int y)
        {
            for (var x = 0; x < size; x++) shaded[y * size + x] = Shade(x, y);
        }
        if (parallel) Parallel.For(0, size, Row);
        else for (var y = 0; y < size; y++) Row(y);
        return shaded;
    }

    private void DrawStone(Biome biome, Rock rock, Vector2 point, float diameter, float pixel = 0, FragmentVisual? visual = null)
    {
        var body = rock.Shape;
        var scale = diameter / (2.45f * Math.Max(rock.Bounds, 1));
        DrawPiece(biome, rock.Material, point, body, scale, rock.Body != null ? pixel : 0, visual);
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
        if (body.Scars.Count > 0) DrawScarEmbers(rock, point, scale);
    }

    // Research note 28: tell the pilot whether a cut opening admits the hull. The
    // judgement uses the remnants' instantaneous solids, so it is refreshed while they drift.
    private readonly Dictionary<RockBody, (int Frame, float Clearance, RockOpening? Opening)> openingGlyphs = [];
    private int openingFrame;
    internal readonly List<(RockId Rock, OpeningKind Kind)> drawnOpenings = [];

    private RockOpening? CutOpening(Rock rock, Sector sector, float clearance)
    {
        if (rock.Body is not { } body) return null;
        if (openingGlyphs.TryGetValue(body, out var known) && known.Clearance == clearance && openingFrame - known.Frame < 8)
            return known.Opening;
        if (openingGlyphs.Count > 64) openingGlyphs.Clear();
        var intact = RockBody.Whole(new Rock { Id = new(body.Source), Radius = rock.Radius }).Rows;
        var carved = new uint[RockBody.Size];
        var any = false;
        for (var y = 0; y < RockBody.Size; y++) any |= (carved[y] = intact[y] & ~body.Rows[y]) != 0;
        RockOpening? best = null;
        if (any)
        {
            var reach = body.Extent + clearance * 2 + 40;
            var siblings = sector.Rocks.Where(other => other != rock && other.Body is { } part && part.Source == body.Source &&
                    Numerics.Distance(other.Position, rock.Position) < reach + part.Extent)
                .Select(other => (other.Body!, other.Position));
            best = body.ClassifyOpenings(rock.Position, siblings, clearance).Where(o => o.Overlaps(carved))
                .OrderByDescending(o => o.Kind).ThenByDescending(o => o.Cells).FirstOrDefault();
        }
        openingGlyphs[body] = (openingFrame, clearance, best);
        return best;
    }

    private void DrawOpening(Rock rock, Sector sector, Vector2 point)
    {
        var clearance = Campaign.PilotClearance(campaign.Flagship);
        if (CutOpening(rock, sector, clearance) is not { } opening) return;
        drawnOpenings.Add((rock.Id, opening.Kind));
        var body = rock.Body!;
        var px = 1 / Math.Max(.05f, FlightZoom);
        Vector2 At(Numerics cell) => point + X(body.Offset(cell));
        var center = At(opening.Centroid);
        var (color, label) = opening.Kind switch
        {
            OpeningKind.Passage => (Ink.Mint, "FLY-THROUGH"),
            OpeningKind.Recess => (Ink.Amber, "RECESS · HULL FITS"),
            OpeningKind.Tight => (Ink.Mix(Ink.Red, Ink.Text, .2f), "HULL WON'T FIT"),
            _ => (Ink.Faint, "SEALED"),
        };
        if (opening.Kind == OpeningKind.Passage && opening.Mouths.Length >= 2)
        {
            Vector2 a = At(opening.Mouths[0]), b = At(opening.Mouths[1]);
            var axis = b - a;
            if (axis.LengthSquared() > 1)
            {
                axis.Normalize();
                var side = new Vector2(-axis.Y, axis.X);
                draw.Dash(a, b, Ink.Alpha(color, 170), 10 * px, 1.6f * px);
                foreach (var (tip, dir) in new[] { (b, axis), (a, -axis) })
                {
                    draw.Line(tip, tip - dir * 9 * px + side * 6 * px, color, 2 * px);
                    draw.Line(tip, tip - dir * 9 * px - side * 6 * px, color, 2 * px);
                }
            }
        }
        else if (opening.Kind == OpeningKind.Recess && opening.Mouths.Length > 0)
        {
            var mouth = At(opening.Mouths[0]);
            var inward = center - mouth;
            if (inward.LengthSquared() > 1)
            {
                inward.Normalize();
                draw.Arc(center, 9 * px, MathF.Atan2(inward.Y, inward.X) - MathF.PI / 2, MathF.PI, color, 2 * px, 12);
                draw.Line(mouth, center, Ink.Alpha(color, 150), 1.4f * px);
            }
        }
        else if (opening.Kind == OpeningKind.Tight)
        {
            draw.Line(center + new Vector2(-6, -6) * px, center + new Vector2(6, 6) * px, color, 2.2f * px);
            draw.Line(center + new Vector2(-6, 6) * px, center + new Vector2(6, -6) * px, color, 2.2f * px);
        }
        else draw.Circle(center, 8 * px, color, 1.4f * px, 10);
        // Keep the clearance cross, but leave small starter cuts visible for the next shot.
        if (opening.Kind == OpeningKind.Tight && settings.OnboardingEnabled && !FirstSaleComplete &&
            rock.Bounds * FlightZoom < 64) return;
        // A plate, not a drop shadow: the label lands on bright rock as often as on dark space.
        var labelAt = center + new Vector2(0, 13) * px;
        var labelWidth = draw.Body.Measure(label, 13 * px);
        var screen = Vector2.Transform(labelAt, WorldMatrix);
        var half = (int)Math.Ceiling(labelWidth * FlightZoom / 2) + 5;
        // Keep the cut marker in world space, but never tuck its caption under the cockpit rails.
        if (!FlightSafe.Contains(new Rectangle((int)screen.X - half, (int)screen.Y - 3, half * 2, 20))) return;
        draw.Rect(labelAt.X - labelWidth / 2 - 4 * px, labelAt.Y - 2 * px, labelWidth + 8 * px, 17 * px, Ink.Alpha(Ink.Background, 215));
        draw.Center(label, labelAt, 13 * px, color);
    }

    // A pixel size above zero marks a cut piece in the flight world, which also gets its contour.
    private void DrawPiece(Biome biome, Material material, Vector2 point, RockBody body, float scale, float pixel, FragmentVisual? visual)
    {
        var center = point + X(body.Offset(new Numerics(RockBody.Size * .5f))) * scale;
        var span = RockBody.Size * body.Pitch * scale;
        visual ??= FragmentTile(body, biome, material);
        var tile = visual.Tile;
        draw.Sprite(tile.Texture, center, span, span, body.Angle, Color.White, tile.Region);
        if (!compressedContacts && span * FlightZoom >= 56f)
            DrawSectorRim(visual.Rim, center, span, body.Angle, biome, 52);
        if (pixel > 0 && !compressedContacts && span / pixel >= ContourMinimumSpan)
            DrawContour(visual.Contour, center, span, body.Angle, biome, material, pixel);
    }

    // Below this on-screen size the grid steps are smaller than the line itself.
    private const float ContourMinimumSpan = 120;
    private int contourSegments;

    private void DrawContour(Vector2[][] contour, Vector2 center, float span, float angle, Biome biome, Material material, float pixel)
    {
        var light = SectorLights[Math.Clamp((int)biome, 0, SectorLights.Length - 1)];
        var tint = Ink.ColorblindMode == 0 ? light.Tint : Ink.Mix(Procedural.Biomes[(int)biome], Ink.Text, .75f);
        var (sin, cos) = MathF.SinCos(angle);
        var unit = span / FragmentBakeSize;
        Vector2 Place(Vector2 texel)
        {
            var local = (texel - new Vector2(FragmentBakeSize * .5f)) * unit;
            return center + new Vector2(local.X * cos - local.Y * sin, local.X * sin + local.Y * cos);
        }
        var fresh = Color.Lerp(new Color(27, 23, 31), Procedural.Materials[(int)material], .35f);
        foreach (var loop in contour)
        {
            var from = Place(loop[^1]);
            foreach (var texel in loop)
            {
                var to = Place(texel);
                var along = to - from;
                if (along.LengthSquared() > 1e-6f)
                {
                    // Solid lies to the left of travel, so the outward normal is on the right.
                    var outward = Vector2.Normalize(new Vector2(-along.Y, along.X));
                    var lit = Math.Clamp(Vector2.Dot(outward, light.Direction), 0, 1);
                    draw.Line(from, to, Ink.Alpha(Color.Lerp(fresh, tint, lit * .8f), (int)(120 + 100 * lit)), 1.3f * pixel);
                    contourSegments++;
                }
                from = to;
            }
        }
    }
}
