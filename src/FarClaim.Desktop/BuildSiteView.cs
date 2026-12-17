using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    internal readonly record struct BuildPod(Material Material, int Delivered, int Required);
    internal readonly record struct BuildSiteFrame(YardProjectId Project, float Progress, BuildPod[] Pods);

    // The last build site drawn in flight, for the probe.
    private BuildSiteFrame? drawnBuildSite;

    // Research note 03: a yard project shows a construction frame and material pods at the
    // build site beyond the shipyard module. Pods fill by delivered over required stock and
    // the cradle ribs and hull ghost fill with assembly work.
    private void DrawBuildSite(Port port, Sector current, Vector2 axis, float angle, float size, Color paint)
    {
        if (port.Build is not { } project) return;
        var assessment = campaign.AssessYard(current.Id);
        var pods = new List<BuildPod>();
        foreach (var material in Catalog.Materials)
        {
            var required = project.Materials[material];
            if (required <= 0) continue;
            var delivered = project.Phase == YardPhase.AwaitingFunding
                ? Math.Clamp(required - assessment.Missing[material], 0, required) : required;
            pods.Add(new(material, delivered, required));
        }
        var progress = project.Phase switch
        {
            YardPhase.ReadyToLaunch => 1f,
            YardPhase.Building => project.WorkTarget > 0 ? Math.Clamp(project.Work / (float)project.WorkTarget, 0, 1) : 0,
            _ => 0f,
        };
        drawnBuildSite = new(project.Id, progress, [.. pods]);

        var side = new Vector2(-axis.Y, axis.X);
        var length = size * .46f;
        var width = size * .26f;
        var center = axis * (size * .47f + size * .16f + length * .5f);
        var inner = center - axis * (length * .5f);
        var outer = center + axis * (length * .5f);
        var stalled = assessment.Condition is not (YardCondition.Working or YardCondition.Idle);
        var frame = Ink.Alpha(Color.Lerp(paint, Ink.Text, .35f), 190);

        // Tether to the shipyard module, then the cradle: two rails, open at the launch end.
        draw.Dash(axis * (size * .47f + size * .1f), inner, Ink.Alpha(frame, 140), 7, 1.4f);
        for (var sign = -1; sign <= 1; sign += 2)
            draw.Line(inner + side * (sign * width * .5f), outer + side * (sign * width * .5f), frame, 2.2f);
        const int Ribs = 6;
        for (var rib = 0; rib < Ribs; rib++)
        {
            var at = rib / (Ribs - 1f);
            var point = Vector2.Lerp(inner, outer, at * .82f);
            var built = progress >= (rib + .5f) / Ribs;
            draw.Line(point - side * (width * .5f), point + side * (width * .5f),
                built ? Ink.Alpha(paint, 225) : Ink.Alpha(frame, 85), built ? 2.6f : 1.2f);
        }

        // Hull ghost on the slipway: an outline until work starts, solid when ready to launch.
        var hullSize = (project.Hull switch { Hull.Capital => Campaign.MaximumShipRadius, Hull.Frigate => 33f, Hull.Hauler => 27f, _ => 20f }) * 2.7f;
        var hull = art.Ship(project.Buyer, project.Hull);
        draw.Sprite(hull, center, hullSize, hullSize, angle, Ink.Alpha(Color.White, (int)(75 + 180 * progress)));
        if (progress is > 0 and < 1)
        {
            var weld = Vector2.Lerp(inner, outer, progress * .82f);
            draw.Glow(weld, 34, Ink.Alpha(Ink.Amber, reducedMotion ? 120 : (int)(110 + 60 * MathF.Sin(campaign.State.Tick * .25f))));
        }

        // Material pods along the near rail, each a capsule filled from its base.
        for (var i = 0; i < pods.Count; i++)
        {
            var pod = pods[i];
            var along = Vector2.Lerp(inner, outer, (i + .5f) / Math.Max(pods.Count, 3) * .9f);
            var spot = along - side * (width * .5f + 15);
            var tint = Procedural.Materials[(int)pod.Material];
            var bottom = spot - axis * 11;
            var top = spot + axis * 11;
            draw.Line(bottom - axis * 2, top + axis * 2, Ink.Alpha(Ink.Background, 230), 14);
            draw.Line(bottom - axis * 2, top + axis * 2, Ink.Alpha(tint, 120), 1.2f);
            var fill = pod.Delivered / (float)pod.Required;
            if (fill > 0) draw.Line(bottom, Vector2.Lerp(bottom, top, fill), tint, 10);
            if (fill < 1 && stalled) draw.Circle(spot - side * 12, 2.5f, Ink.Amber, 1.6f, 8);
        }
    }

    // A hauler order at the home yard with half its alloy staged and nothing else delivered.
    private void StageBuildSite()
    {
        campaign = Campaign.New();
        effects.Clear();
        toastSeconds = 0;
        SelectShip(campaign.Flagship);
        Navigate(Deck.Cockpit);
        flightClock.Reset();
        var port = campaign.Local.Port!;
        if (!port.Has(Facility.Shipyard)) throw new InvalidOperationException("The home port has no shipyard for the build site probe.");
        port.Stock = default;
        port.Build = new YardProject(new(campaign.State.NextYardProject++), Banner.Freehold, Hull.Hauler,
            new Load(Alloy: 20, Cells: 8, Silica: 6), 900, 600, 0, YardPhase.AwaitingFunding) { StagedInputs = new(Alloy: 10) };
        var yard = Campaign.Unit((int)Facility.Shipyard * MathF.PI / 3 + StationAngle) * 180;
        campaign.Flagship.Docked = false;
        campaign.Flagship.Position = yard * 1.9f;
        campaign.Flagship.Velocity = default;
        camera = X(yard * 1.25f);
        zoom = desiredZoom = 1.5f;
        drawnBuildSite = null;
    }

    private void VerifyBuildSite()
    {
        if (drawnBuildSite is not { } site || site.Project != campaign.Local.Port!.Build!.Id)
            throw new InvalidOperationException("The yard project's build site was not drawn in flight.");
        var pods = site.Pods.ToDictionary(pod => pod.Material);
        if (site.Progress != 0 || pods.Count != 3 || pods[Material.Alloy] != new BuildPod(Material.Alloy, 10, 20) ||
            pods[Material.Cells].Delivered != 0 || pods[Material.Silica].Delivered != 0)
            throw new InvalidOperationException($"Build site pods did not match delivered stock: {string.Join(", ", site.Pods)}.");
        var port = campaign.Local.Port!;
        port.Build = port.Build! with { Phase = YardPhase.Building, Work = 300, StagedInputs = default };
        drawnBuildSite = null;
    }
}
