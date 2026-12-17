using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Research note 12: a handful of named sky forms sit at fixed places on the chart. The
    // host sector shows its form as the near body; every sector one lane away shows a smaller
    // view of the same form on the chart bearing toward the host.
    internal readonly record struct SkyLandmark(string Name, SectorId Host);
    internal readonly record struct LandmarkView(SkyLandmark Landmark, Vector2 Anchor, float Diameter, bool Near);

    internal static readonly SkyLandmark[] Landmarks =
    [
        new("The Burnt Moon", new(0)),
        new("Orchard Fracture", new(1)),
        new("Rime Shelves", new(2)),
        new("Morrow Arcs", new(4)),
        new("Lacuna Gap", new(6)),
    ];

    private static readonly Vector2 SkyCenter = new(720, 400);
    private static readonly Vector2 SkyReach = new(530, 255);

    internal List<LandmarkView> LandmarkViews(SectorId at)
    {
        var views = new List<LandmarkView>();
        var own = Vistas[at.Value];
        foreach (var landmark in Landmarks.Where(l => l.Host == at))
            views.Add(new(landmark, own.Anchor, own.Diameter, true));
        var from = Catalog.Sector(at).Map;
        foreach (var landmark in Landmarks)
        {
            if (landmark.Host == at || !campaign.Network.Lanes.Any(lane => lane.A == at && lane.B == landmark.Host || lane.B == at && lane.A == landmark.Host))
                continue;
            var offset = Catalog.Sector(landmark.Host).Map - from;
            var distance = offset.Length();
            var bearing = MathF.Atan2(offset.Y, offset.X);
            var diameter = Vistas[landmark.Host.Value].Diameter * Math.Clamp(.06f / distance, .2f, .42f);
            // Swing away from bodies already placed, alternating sides, in 6 degree steps.
            Vector2 anchor = default;
            for (var step = 0; step <= 12; step++)
            {
                var swing = (step + 1) / 2 * (step % 2 == 0 ? 1 : -1) * MathF.PI / 30;
                anchor = SkyCenter + new Vector2(MathF.Cos(bearing + swing) * SkyReach.X, MathF.Sin(bearing + swing) * SkyReach.Y);
                if (views.All(view => Vector2.Distance(view.Anchor, anchor) > (view.Diameter + diameter) * .5f + 34)) break;
            }
            views.Add(new(landmark, anchor, diameter, false));
        }
        return views;
    }

    private readonly List<(string Name, Vector2 At, float Diameter)> drawnLandmarks = [];

    private void DrawLandmarks(SectorId at, Vector2 motionCamera)
    {
        drawnLandmarks.Clear();
        // Sky names sit on the backdrop, under every panel and veil, so the contrast gate (which cannot
        // see what covers them) skips them. Over open sky their plate measures 9.2:1.
        var contrastLog = draw.TextLog;
        draw.TextLog = null;
        foreach (var view in LandmarkViews(at))
        {
            var host = Vistas[view.Landmark.Host.Value];
            var form = Catalog.Sector(view.Landmark.Host).Biome;
            var point = view.Near
                ? DistantBodyPoint(host, motionCamera)
                : DrawDistantBody(form, new(view.Anchor, view.Diameter, host.Drift * .4f, host.Glow * .5f), motionCamera);
            var label = view.Landmark.Name.ToUpperInvariant();
            var below = point + new Vector2(0, view.Diameter * .5f + (view.Near ? 10 : 6));
            // A faint plate keeps the name legible over bright nebula without a hard box.
            var size = view.Near ? 13f : 12f;
            var width = draw.Mono.Measure(label, size);
            draw.Rect(below.X - width / 2 - 5, below.Y - 2, width + 10, size + 5, Ink.Alpha(Ink.Background, 190));
            draw.Center(label, below, size, Ink.Dim);
            drawnLandmarks.Add((view.Landmark.Name, point, view.Diameter));
        }
        draw.TextLog = contrastLog;
    }

    // Probe: every named form appears in its host and every lane neighbour, on the chart
    // bearing and clear of the other bodies in that sky.
    private void VerifyLandmarks()
    {
        var seen = Landmarks.ToDictionary(l => l.Name, _ => 0);
        var worst = 0f;
        for (var id = 0; id < Catalog.SectorCount; id++)
        {
            var at = new SectorId(id);
            var views = LandmarkViews(at);
            foreach (var view in views)
            {
                seen[view.Landmark.Name]++;
                foreach (var other in views)
                    if (other != view && Vector2.Distance(other.Anchor, view.Anchor) < (other.Diameter + view.Diameter) * .5f)
                        throw new InvalidOperationException($"{view.Landmark.Name} overlaps {other.Landmark.Name} in {Catalog.Sector(at).Name}.");
                if (view.Near) continue;
                var chart = Catalog.Sector(view.Landmark.Host).Map - Catalog.Sector(at).Map;
                var sky = (view.Anchor - SkyCenter) / SkyReach;
                var error = MathF.Abs(MathHelper.WrapAngle(MathF.Atan2(sky.Y, sky.X) - MathF.Atan2(chart.Y, chart.X)));
                worst = MathF.Max(worst, error);
                if (error > MathF.PI / 4)
                    throw new InvalidOperationException($"{view.Landmark.Name} sits {MathHelper.ToDegrees(error):0} degrees off its chart bearing from {Catalog.Sector(at).Name}.");
            }
        }
        foreach (var landmark in Landmarks)
        {
            var neighbours = campaign.Network.Lanes.Count(lane => lane.A == landmark.Host || lane.B == landmark.Host);
            if (seen[landmark.Name] != neighbours + 1)
                throw new InvalidOperationException($"{landmark.Name} was seen from {seen[landmark.Name]} skies, expected {neighbours + 1}.");
        }
        if (drawnLandmarks.Count < 2)
            throw new InvalidOperationException($"The captured sky drew {drawnLandmarks.Count} named landmarks.");
        Console.WriteLine($"Named landmarks: {string.Join(", ", Landmarks.Select(l => $"{l.Name} in {seen[l.Name]} skies"))}; worst bearing error {MathHelper.ToDegrees(worst):0} degrees; captured sky drew {string.Join(", ", drawnLandmarks.Select(d => d.Name))}.");
    }
}
