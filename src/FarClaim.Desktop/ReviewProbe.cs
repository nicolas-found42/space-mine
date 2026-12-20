using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    internal static readonly Dictionary<string, string[]> CaptureGroups = new()
    {
        ["fleet"] = ["hulls", "assembly", "loadouts", "equipment"],
        ["stations"] = ["ports", "architecture", "frontier"],
        ["hardpoints"] = ["beam", "equipment", "loadouts"],
        ["mining"] = ["cutters"],
        ["combat"] = ["volley"],
        ["smoke"] = ["beam", "assembly", "hulls", "loadouts", "ports", "architecture", "frontier", "volley", "cutters"]
    };

    private readonly string? captureGroup;
    private int reviewIndex;
    private RenderTarget2D? reviewSheet;
    private bool loadoutPlate;

    private void RunReviewFrame(string group)
    {
        // DesktopGL can update twice before drawing. Advance only after saving the requested frame.
        if (++probeFrame == 1 || captureNext != null) return;
        var scenes = CaptureGroups[group];
        if (reviewIndex == scenes.Length)
        {
            using var output = File.Create(Path.Combine(probeDirectory!, group + "-sheet.png"));
            reviewSheet!.SaveAsPng(output, reviewSheet.Width, reviewSheet.Height);
            Console.WriteLine($"Verified {group} captures: {reviewIndex}.");
            Exit();
            return;
        }
        var scene = scenes[reviewIndex];
        worldTime = 0;
        // Match the legacy palette of the original hull fixtures. The generated
        // houses and equipment examples use the full probe's seeded expedition.
        campaign = scene is "hulls" or "assembly" or "beam" ? Campaign.Legacy() : Campaign.New(41702);
        captureLayer = CaptureLayer.Hulls;
        beamModPlate = scene == "beam";
        assemblyPlate = scene == "assembly";
        equipmentPlate = scene == "equipment";
        portPlate = scene == "ports";
        architecturePlate = scene == "architecture";
        loadoutPlate = scene == "loadouts";
        switch (scene)
        {
            case "assembly": art.VerifyPartConnections(); break;
            case "hulls": VerifyHullSilhouettes(); break;
            case "ports": art.VerifyStationFrames(); break;
            case "frontier":
                captureLayer = CaptureLayer.Scene;
                PrepareFrontierStation();
                break;
            case "cutters":
                captureLayer = CaptureLayer.Scene;
                Navigate(Deck.Cockpit);
                PrepareCutterBank();
                break;
            case "volley":
                PrepareDriveProbe();
                campaign.Flagship.Position = new(600, 0);
                campaign.Flagship.Heading = 0;
                campaign.Flagship.Velocity = default;
                camera = X(campaign.Flagship.Position);
                zoom = desiredZoom = 1.4f;
                SelectShip(campaign.Flagship);
                PrepareCapitalVolley();
                break;
        }
        draw.DrawnStrings = [];
        captureNext = scene;
    }

    private void VerifyReviewFrame(string scene)
    {
        var marker = scene switch
        {
            "beam" => "QUARTZ CUTTER  /  RELOADED",
            "assembly" => "Mixed assembly",
            "hulls" => "Faction hulls",
            "equipment" => "Fleet equipment",
            "loadouts" => "Stock and fitted",
            "ports" => "Houses of the frontier",
            "architecture" => "Station architecture",
            "frontier" when campaign.Local.Port != null => campaign.Spec(campaign.Flagship.Sector).Name,
            "volley" when campaign.Flagship.Hull == Hull.Capital => $"{campaign.Flagship.HitPoints:0}/{campaign.Flagship.MaximumHull}",
            "cutters" => "EXTRACTING",
            _ => throw new InvalidOperationException($"Unknown capture {scene}")
        };
        Expect(marker, $"Wrong scene for {scene}.");
        if (scene == "cutters") Expect("3/3 ON", "Missing aligned heads.");
        draw.DrawnStrings = null;
    }

    private void AddReviewFrame(Texture2D frameImage)
    {
        var count = CaptureGroups[captureGroup!].Length;
        var columns = count > 4 ? 3 : Math.Min(2, count);
        const int width = 600;
        var height = width * frameImage.Height / frameImage.Width;
        reviewSheet ??= new RenderTarget2D(GraphicsDevice, width * columns, height * ((count + columns - 1) / columns),
            false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        GraphicsDevice.SetRenderTarget(reviewSheet);
        if (reviewIndex == 0) GraphicsDevice.Clear(Ink.Background);
        draw.Begin(blend: BlendState.Opaque);
        draw.Sprite(frameImage, new((reviewIndex % columns + .5f) * width, (reviewIndex / columns + .5f) * height),
            width, height, 0, Color.White);
        draw.End();
        GraphicsDevice.SetRenderTarget(null);
        reviewIndex++;
    }

    private void DrawLoadoutPlate()
    {
        draw.Begin();
        draw.Head("Stock and fitted", 64, 43, 44, Ink.Text);
        Label("BARE HULL  /  STANDARD LOADOUT", 65, 99, Ink.Dim);
        Hull[] examples = [Hull.Frigate, Hull.Lighter, Hull.Dredger];
        for (var i = 0; i < examples.Length; i++)
        {
            var hull = examples[i];
            var x = 260 + i * 460;
            draw.Center(hull.ToString().ToUpperInvariant(), new(x, 155), 19, Ink.Mint);
            draw.Sprite(art.Ship(Banner.Freehold, hull), new(x, 317), 360, 360, 0, Color.White);
            yardModel.Banner = Banner.Freehold;
            yardModel.Hull = hull;
            yardModel.Fit = Catalog.DefaultFit(hull);
            DrawShipAssembly(yardModel, new(x, 660), 360, 0, true);
        }
        draw.End();
    }

    private void PrepareCutterBank()
    {
        campaign = Campaign.Legacy();
        var pilot = campaign.Flagship;
        SelectShip(pilot);
        effects.Clear();
        toastSeconds = 0;
        navCooldown = 0;
        flightClock.Reset();
        SetPlanningPause(false);
        pilot.Hull = Hull.Dredger;
        pilot.Fit = Catalog.DefaultFit(Hull.Dredger);
        pilot.Crew = pilot.RequiredCrew;
        pilot.HitPoints = pilot.MaximumHull;
        pilot.Shield = pilot.MaximumShield;
        UpdateRibbon(0);
        pilot.Position = new(600, 0);
        pilot.Heading = 0;
        pilot.Heat = 78;
        camera = X(pilot.Position);
        zoom = desiredZoom = 1.4f;
        cutMode = 0;
        campaign.Local.Rocks.Clear();
        campaign.Local.Rocks.Add(new Rock
        {
            Id = new(1), Position = new(803, 0), Units = 44, Radius = 42, Grade = 3, Scanned = true
        });
        ReadInput(1d / Campaign.TicksPerSecond, new KeyboardState(Keys.R), default, true);
        if (AssessMiningJob(pilot, campaign.Local)?.Job != MiningJob.Extracting ||
            campaign.CutterAim() is not { Aligned: 3, Total: 3 })
            throw new InvalidOperationException("Dredger sight failed to track three cutting lanes.");
    }

    private void PrepareCapitalVolley()
    {
        var pilot = campaign.Flagship;
        campaign.Local.Rocks.Clear();
        effects.Clear();
        pilot.Hull = Hull.Capital;
        pilot.Fit = Catalog.DefaultFit(pilot.Hull);
        pilot.HitPoints = pilot.MaximumHull;
        pilot.Crew = pilot.RequiredCrew;
        pilot.Shield = pilot.MaximumShield * .4f;
        pilot.ShieldDelay = 200;
        pilot.Heat = 0;
        RunTicks(5d / Campaign.TicksPerSecond, new() { Fire = true });
        if (campaign.State.Shots.Count(shot => shot.Owner == pilot.Id) < 4)
            throw new InvalidOperationException("Capital battery capture did not fire a full volley.");
    }

    private void PrepareFrontierStation()
    {
        var tender = campaign.State.Ships.First(s => s.Sector.Value >= 12 && s.Banner != Banner.Freehold);
        campaign.Flagship.Sector = campaign.Flagship.Next = tender.Sector;
        campaign.Flagship.Position = new(175, 55);
        effects.Clear();
        toastSeconds = 0;
        tender.Position = new(256, -84);
        tender.Heading = -.22f;
        SelectShip(campaign.Flagship);
        Navigate(Deck.Cockpit);
        zoom = desiredZoom = 1.63f;
        camera = new(79, 0);
    }
}
