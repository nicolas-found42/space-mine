using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    internal readonly record struct BuildPod(Material Material, int Delivered, int Required);
    internal readonly record struct BuildSiteFrame(YardProjectId Project, float Progress, BuildPod[] Pods);

    // The last build site drawn in flight, for the probe.
    private BuildSiteFrame? drawnBuildSite;

    // A slipway fixed to the shipyard rails. The exposed ribs fill with assembly
    // work, and the pod windows show exactly how much usable stock has arrived.
    private void DrawBuildSite(Port port, Sector current, Vector2 axis, float angle, float size, Color paint)
    {
        if (port.Build is not { } project) return;
        var work = campaign.GetYardWorkStatus(current.Id);
        var assessment = work.Assessment;
        Span<BuildPod> pods = stackalloc BuildPod[Catalog.Materials.Length];
        var count = 0;
        foreach (var material in Catalog.Materials)
        {
            var required = project.Materials[material];
            if (required <= 0) continue;
            var delivered = project.Phase == YardPhase.AwaitingFunding
                ? Math.Clamp(required - assessment.Missing[material], 0, required) : required;
            pods[count++] = new(material, delivered, required);
        }
        var progress = project.Phase switch
        {
            YardPhase.ReadyToLaunch => 1f,
            YardPhase.Building => work.WorkFraction,
            _ => 0f,
        };
        if (probeDirectory is not null) drawnBuildSite = new(project.Id, progress, pods[..count].ToArray());

        var cross = new Vector2(-axis.Y, axis.X);
        var length = size * .46f;
        var inner = axis * (size * .585f);
        var halfWidth = size * .087f;
        var outerWidth = halfWidth + size * .033f;
        var footing = new Color(15, 21, 28);
        var girder = new Color(58, 68, 75);
        var steel = new Color(129, 137, 132);
        var edge = new Color(172, 171, 151);
        var panel = Ink.Mix(girder, paint, .44f);
        var stalled = assessment.Condition is not (YardCondition.Working or YardCondition.Idle);
        var exitLamp = stalled ? Ink.Amber : project.Phase == YardPhase.ReadyToLaunch ? Ink.Mint : Ink.Mix(Ink.Faint, panel, .45f);

        Vector2 Slip(float along, float across = 0) => inner + axis * (length * along) + cross * across;

        // Exposed cross girders underneath the workpiece. Unbuilt girders retain
        // the outline of the rig and completed ones carry the manufactured deck.
        const int Ribs = 8;
        for (var rib = 0; rib < Ribs; rib++)
        {
            var along = (rib + .4f) * .9f / Ribs;
            var built = progress >= (rib + .5f) / Ribs;
            var start = Slip(along, -halfWidth);
            var end = Slip(along, halfWidth);
            draw.Line(start, end, footing, built ? 7.8f : 4);
            draw.Line(start, end, built ? steel : girder, built ? 5.2f : 2.1f);
            if (built) draw.Line(start - axis * 1.8f, end - axis * 1.8f, edge, .9f);
        }

        var hullSize = Math.Min(length * .88f, (project.Hull switch
        {
            Hull.Capital => Campaign.MaximumShipRadius,
            Hull.Frigate => 33f,
            Hull.Hauler or Hull.Lighter => 27f,
            _ => 20f,
        }) * 2.7f);
        var hullCenter = Slip(.47f);
        var hull = project.Design is { } design ? art.Model(project.Buyer, project.Hull, design) : art.Ship(project.Buyer, project.Hull);
        if (progress < 1)
            draw.Sprite(hull, hullCenter, hullSize, hullSize, angle,
                Ink.Alpha(new Color(182, 199, 201), 116));
        if (progress > 0)
        {
            var builtPixels = Math.Clamp((int)MathF.Ceiling(hull.Width * progress), 1, hull.Width);
            var builtWidth = hullSize * builtPixels / hull.Width;
            draw.Sprite(hull, hullCenter + axis * ((builtWidth - hullSize) * .5f), builtWidth, hullSize,
                angle, Color.White, new Rectangle(0, 0, builtPixels, hull.Height));
        }

        // Two raised trusses extend directly from the module's factory rails.
        for (var side = -1; side <= 1; side += 2)
        {
            var rail = halfWidth * side;
            var service = outerWidth * side;
            draw.Line(Slip(0, rail), Slip(.99f, rail), footing, 13);
            draw.Line(Slip(.06f, service), Slip(.94f, service), footing, 6.5f);
            for (var brace = 0; brace < 5; brace++)
            {
                var along = .055f + brace * .176f;
                var root = Slip(along, rail);
                var end = Slip(along + .12f, service);
                draw.Line(root, end, footing, 5);
                draw.Line(root, end, girder, 3);
            }
            draw.Line(Slip(.06f, service), Slip(.94f, service), steel, 2.1f);
            draw.Line(Slip(0, rail), Slip(.99f, rail), girder, 8.5f);
            draw.Line(Slip(.045f, rail - side * 2), Slip(.95f, rail - side * 2), edge, 1.6f);
            ReadOnlySpan<float> collars = [.05f, .34f, .65f, .93f];
            foreach (var along in collars)
            {
                draw.Line(Slip(along - .035f, rail), Slip(along + .035f, rail), footing, 15);
                draw.Line(Slip(along - .025f, rail), Slip(along + .025f, rail), panel, 11);
                draw.Line(Slip(along - .018f, rail - side * 4), Slip(along + .018f, rail - side * 4), steel, 1.8f);
            }
            draw.Line(Slip(.922f, rail), Slip(.953f, rail), exitLamp, 3.2f);
        }

        if (work.ToolsRunning)
        {
            var along = .085f + progress * .76f;
            var contact = Slip(along);
            for (var side = -1; side <= 1; side += 2)
            {
                var carriage = Slip(along, halfWidth * side);
                var tip = Slip(along + .035f, 5 * side);
                draw.Line(carriage, tip, footing, 7);
                draw.Line(carriage, tip, edge, 3.4f);
                draw.Line(tip, contact, Ink.Alpha(Ink.Amber, 207), 1.65f);
            }
            if (!settings.LowFlash) draw.Glow(contact, 26, Ink.Alpha(Ink.Amber, 104));
        }

        for (var i = 0; i < count; i++)
        {
            var pod = pods[i];
            var along = .06f + (i + .5f) * .88f / Math.Max(count, 3);
            var bracket = Slip(along, -outerWidth);
            var spot = bracket - cross * 12;
            var tint = Procedural.Materials[(int)pod.Material];
            var halfPod = Math.Min(12, length * .33f / Math.Max(count, 3));
            var bottom = spot - axis * halfPod;
            var top = spot + axis * halfPod;
            draw.Line(bracket, spot, footing, 9);
            draw.Line(bracket, spot, steel, 5.5f);
            draw.Line(bottom - axis * 2, top + axis * 2, footing, 16);
            draw.Line(bottom - axis, top + axis, steel, 12);
            draw.Line(bottom, top, footing, 8.5f);
            var fill = pod.Delivered / (float)pod.Required;
            if (fill > 0)
            {
                var head = Vector2.Lerp(bottom, top, fill);
                draw.Line(bottom, head, tint, 7);
                draw.Line(bottom + cross * 2, head + cross * 2, Ink.Mix(tint, Ink.Text, .4f), 1.5f);
            }
            draw.Line(bottom - cross * 5, bottom + cross * 5, tint, 2);
            if (fill < 1 && stalled)
                draw.Line(top - cross * 3, top + cross * 3, Ink.Amber, 2.1f);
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
        var yard = Campaign.Unit((int)Facility.Shipyard * MathF.PI / 3) * 180;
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
