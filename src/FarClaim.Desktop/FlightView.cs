using FarClaim.Core;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle DockControl = new(1040, 814, 340, 38);
    private Rectangle DockAction => new(DockControl.X, DockControl.Y + FlightHudOffset, DockControl.Width, DockControl.Height);
    private const int BerthRingBounds = Campaign.BerthRadius + 3;
    private const int BerthBeaconBounds = 24;
    private bool berthRangePresented;
    private const float JumpStreakSeconds = .38f;
    private const float JumpStreakCameraShare = .28f;
    private const float ShockwaveSeconds = .55f;
    private const float HitStopSeconds = .040f;
    private static readonly Rectangle ToolMenuButton = new(1206, 16, 201, 50);
    private static readonly (string Name, string Label)[] CutModeNames =
    [
        ("BULK", "Bulk Cut"), ("TRACE", "Precision Trace"), ("STRIP", "Strip"), ("PULSE", "Core Pulse"), ("SKIM", "Skim")
    ];
    private int cutMode;
    private bool radialPinned;
    private bool radialHeld;
    private bool radialSelectedThisHold;
    private float radialHoldSeconds;
    private float charterPulseLeft;
    private bool saleObserved;
    private int observedCoresSplit;
    private float hitStopLeft;
    private float shockwaveLeft;
    private Numerics shockwaveCenter;
    private Numerics recentBreakPoint;
    private Vector2 helmShake;
    private Vector2 helmShakeVelocity;
    private Numerics jumpStreak;
    private float jumpStreakLeft;
    private readonly Dictionary<(RockBody Body, int Cell), (float Time, float Work)> scarHeat = [];
    private Rock? seismographRock;
    private int seismographTrace;
    private float seismographEnergy;

    private bool FirstSaleComplete => campaign.State.Progress.Sold >= Campaign.FirstSaleTons;
    private bool SecondHullReady => campaign.State.Progress.Commissioned > 0 ||
        campaign.State.Ships.Any(ship => ship.Banner == Banner.Freehold && ship.Alive && ship.Id != campaign.Flagship.Id);
    private bool TutorialLocksActive => settings.OnboardingEnabled && (probeDirectory is null || settings.GuidedCampaign);
    private string? CharterLockReason => TutorialLocksActive && !FirstSaleComplete
        ? "Complete the first Exchange sale to unlock Charters."
        : null;
    private string? FleetLockReason => !TutorialLocksActive
        ? null
        : !FirstSaleComplete
            ? "Complete the first Exchange sale to unlock Fleet."
            : !SecondHullReady ? "Commission or crew a second hull to unlock Fleet." : null;
    private bool RadialOpen => radialPinned || radialHeld;
    private static Vector2 RadialCenter => new(Width / 2f, 420f);

    private string ScanKey => controllerActive ? FlightKey(Buttons.X) : Shortcut(Bind.Scan);
    private bool MouseFlightHints => !controllerActive && mouseSteering && mouseMovedInCockpit &&
        bindings.SchemeId == ControlScheme.KeyboardMouse.Id;
    private string CutKey => controllerActive ? FlightKey(Buttons.LeftTrigger) :
        MouseFlightHints ? "LMB" : Shortcut(Bind.Cut);
    private string BrakeKey => controllerActive ? FlightKey(Buttons.LeftShoulder) : Shortcut(Bind.Brake);
    private string DockKey => controllerActive ? FlightKey(Buttons.A) : Shortcut(Bind.Dock);
    private string AimStick => bindings.SwapFlightSticks ? "LS" : "RS";
    private string StationKey => controllerActive ? FlightKey(Buttons.RightShoulder) : Shortcut(Bind.Station);
    private string CharterKey => controllerActive
        ? campaign.Flagship.Docked ? BrakeKey : ""
        : Shortcut(Bind.Charters);
    private string MoveStick => bindings.SwapFlightSticks ? "RS" : "LS";
    private string ThrustKey => controllerActive
        ? MoveStick + (!settings.ShipRelativeMovement ? "" : settings.InvertThrust ? " down" : " up")
        : Shortcut(Bind.Thrust);
    private string TurnHint => controllerActive ? $"{AimStick} aim" : MouseFlightHints ? "Mouse steers" :
        $"{Shortcut(Bind.TurnLeft)}/{Shortcut(Bind.TurnRight)} turn";
    private string MovementHint => controllerActive && !settings.ShipRelativeMovement
        ? $"{MoveStick} steer · {AimStick} guns · {BrakeKey} brake"
        : $"{TurnHint} · {ThrustKey} thrust · {BrakeKey} brake";
    private bool GuidingReturn => settings.OnboardingEnabled && !FirstSaleComplete && TonsToLoad == 0;
    private int TonsToLoad => Math.Max(0, Campaign.FirstSaleTons - campaign.State.Progress.Sold - campaign.Flagship.Payload);

    private bool CheckoutDone(int step)
    {
        var progress = campaign.State.Progress;
        return step switch
        {
            1 => progress.Surveyed > 0 || progress.Sold > 0 || campaign.Flagship.Payload > 0 || campaign.Local.Rocks.Any(rock => rock.Scanned),
            2 => progress.Collected > 0 || campaign.Flagship.Payload > 0 || progress.Sold > 0,
            3 => TonsToLoad == 0,
            4 => FirstSaleComplete,
            5 => SecondHullReady,
            _ => true
        };
    }

    private int CheckoutStep
    {
        get
        {
            for (var step = 1; step <= 5; step++)
                if (!CheckoutDone(step)) return step;
            return 6;
        }
    }

    private void SelectCutMode(int mode)
    {
        cutMode = Math.Clamp(mode, 0, CutModeNames.Length - 1);
        radialPinned = false;
        radialSelectedThisHold = true;
        radialHoldSeconds = 0;
    }

    private void CycleCutMode(int change) =>
        SelectCutMode((cutMode + change + CutModeNames.Length * 4) % CutModeNames.Length);

    private Rock? guidedSeam;

    private Rock? GuidedSeam(Ship ship, Sector sector)
    {
        if (!settings.GuidedCampaign || practice != null || FirstSaleComplete || TonsToLoad == 0) return null;
        if (guidedSeam is not { Scanned: true, Units: > 0 } || !sector.Rocks.Contains(guidedSeam))
            guidedSeam = sector.Rocks.Where(r => r.Scanned && r.Units > 0)
                .MinBy(r => Numerics.Distance(ship.Position, r.Position) - r.Bounds);
        return guidedSeam;
    }

    private void ResetFlightTracking()
    {
        guidedSeam = null;
        heldCutMode = null;
        observedCut = null;
        cutterHeld = skimHeld = false;
        observedCoresSplit = campaign.State.Progress.CoresSplit;
        saleObserved = FirstSaleComplete;
        charterPulseLeft = 0;
        recentBreakPoint = default;
        hitStopLeft = 0;
        shockwaveLeft = 0;
        helmShake = Vector2.Zero;
        helmShakeVelocity = Vector2.Zero;
        incomingHits.Clear();
        jumpStreakLeft = 0;
        skyEaseLeft = 0;
        presentedDrive = default;
        presentedDriveShip = default;
        scarHeat.Clear();
    }

    private void UpdateFlightJuice(float dt)
    {
        jumpStreakLeft = Math.Max(0, jumpStreakLeft - dt);
        skyEaseLeft = Math.Max(0, skyEaseLeft - dt);
        UpdateDrivePresentation(dt);
        shockwaveLeft = Math.Max(0, shockwaveLeft - dt);
        charterPulseLeft = Math.Max(0, charterPulseLeft - dt);
        var progress = campaign.State.Progress;
        if (progress.CoresSplit > observedCoresSplit)
        {
            observedCoresSplit = progress.CoresSplit;
            if (!reducedMotion)
            {
                hitStopLeft = HitStopSeconds;
                shockwaveCenter = recentBreakPoint;
                shockwaveLeft = ShockwaveSeconds;
                var away = shockwaveCenter - campaign.Flagship.Position;
                away = away.LengthSquared() > 1 ? Numerics.Normalize(away) : new Numerics(0, 1);
                AddHelmVibration(X(away) * 4f);
            }
        }
        else if (progress.CoresSplit < observedCoresSplit)
            observedCoresSplit = progress.CoresSplit;
        if (!saleObserved && FirstSaleComplete)
        {
            saleObserved = true;
            if (settings.OnboardingEnabled) charterPulseLeft = 8f;
        }
        else if (saleObserved && !FirstSaleComplete)
            saleObserved = false;
        UpdateHelmVibration(dt);
        UpdateRumble(dt);
    }

    private void UpdateDrivePresentation(float dt)
    {
        var target = campaign.Flagship.DriveOutput;
        if (presentedDriveShip != campaign.Flagship.Id || reducedMotion || dt <= 0f)
        {
            presentedDriveShip = campaign.Flagship.Id;
            presentedDrive = target;
            return;
        }
        var keep = MathF.Exp(-dt / DriveReleaseTau);
        static float Ease(float current, float next, float decay) =>
            MathF.Abs(next) >= MathF.Abs(current) || current * next < 0f ? next : next + (current - next) * decay;
        presentedDrive = new(Ease(presentedDrive.Thrust, target.Thrust, keep), Ease(presentedDrive.Brake, target.Brake, keep),
            Ease(presentedDrive.Reverse, target.Reverse, keep), Ease(presentedDrive.Strafe, target.Strafe, keep),
            target.Boosting);
    }

    private void RecordSignalJuice(Signal signal, bool playerHit)
    {
        if (reducedMotion) return;
        switch (signal.Kind)
        {
            case NoticeKind.Break:
                recentBreakPoint = signal.From;
                break;
            case NoticeKind.Shot when signal.Source == campaign.Flagship.Id:
                AddHelmVibration(-X(signal.Direction()) * 2.4f);
                break;
            case NoticeKind.Hit when playerHit && signal.Impact == ImpactOutcome.Scrape:
                AddHelmVibration(X(signal.Direction()) * 3.2f);
                break;
            case NoticeKind.Hit when playerHit && signal.Impact is ImpactOutcome.Hull or ImpactOutcome.ShieldBreak:
                // Big hits nudge the view away from the shooter; the spring clamp keeps it within 4 px.
                AddHelmVibration(X(signal.Direction()) * (signal.Impact == ImpactOutcome.Hull ? ImpactKick : ImpactKick * .75f));
                break;
            case NoticeKind.Jump:
                AddHelmVibration(new Vector2(3f, -1.5f));
                skyEaseLeft = SkyEaseSeconds;
                break;
        }
    }

    private void AddHelmVibration(Vector2 impulse)
    {
        if (reducedMotion) return;
        helmShakeVelocity += impulse * 34f;
    }

    private void UpdateHelmVibration(float dt)
    {
        if (reducedMotion)
        {
            helmShake = Vector2.Zero;
            helmShakeVelocity = Vector2.Zero;
            return;
        }
        var ship = campaign.Flagship;
        var step = MathF.Min(Math.Max(dt, 0), .02f);
        if (step <= 0) return;
        if (deck == Deck.Cockpit && !ship.Docked && ship.TravelTicks > 8 && ship.TravelTicks < Campaign.TravelSpool)
        {
            var dir = X(Campaign.Unit(ship.Heading));
            var side = new Vector2(-dir.Y, dir.X);
            var wobble = MathF.Sin(worldTime * 53f) * 26f + MathF.Sin(worldTime * 91f) * 10f;
            helmShakeVelocity += side * (wobble * step);
        }
        const float stiffness = 160f;
        const float damping = 20f;
        helmShakeVelocity += (-stiffness * helmShake - damping * helmShakeVelocity) * step;
        helmShake += helmShakeVelocity * step;
        if (helmShake.LengthSquared() > 16f) helmShake = Vector2.Normalize(helmShake) * 4f;
    }

    private Vector2 JumpStreakCameraOffset()
    {
        if (reducedMotion || jumpStreakLeft <= 0) return Vector2.Zero;
        return X(jumpStreak * (jumpStreakLeft / JumpStreakSeconds * JumpStreakCameraShare));
    }

    private readonly (Vector2 Point, byte Tone, byte Layer)[] stars = MakeStars();
    // Presentation-only drive envelope: engage with the resolved output in the same
    // frame, ease released thrust/brake/strafe components down over ~120 ms.
    private DriveSample presentedDrive;
    private ShipId presentedDriveShip;
    private const float DriveReleaseTau = .04f;
    private const float SkyEaseSeconds = .16f;
    private float skyEaseLeft;
    private readonly record struct SectorVista(Vector2 Anchor, float Diameter, float Drift, float Glow);
    private readonly record struct HullSockets(Vector2 Scanner, Vector2 Cargo);
    private static readonly Vector2 PlantSocket = new(-.105f, .151f);
    private bool driftVectorShown;

    private SectorVista VistaFor(SectorId id)
    {
        var variant = campaign.State.Config?.Geography is null ? id.Value :
            (int)(campaign.Spec(id).Map.X * 1000) + (int)(campaign.Spec(id).Map.Y * 1000);
        return Vistas[variant % Vistas.Length];
    }

    private static readonly SectorVista[] Vistas =
    [
        new(new(305, 350), 345, .062f, .26f), // Needle's Wake, burnt moon
        new(new(1136, 281), 264, .048f, .28f), // Glass Orchard, fractured moon
        new(new(283, 412), 298, .057f, .17f),
        new(new(1131, 396), 306, .058f, .27f),
        new(new(1129, 393), 376, .044f, .32f),
        new(new(278, 411), 274, .072f, .29f),
        new(new(1082, 444), 146, .035f, .12f),
        new(new(1150, 335), 288, .048f, .20f),
        new(new(289, 341), 386, .051f, .29f),
        new(new(1132, 320), 183, .055f, .14f),
        new(new(327, 342), 252, .064f, .26f),
        new(new(267, 458), 232, .045f, .16f)
    ];

    private static (Vector2 Point, byte Tone, byte Layer)[] MakeStars()
    {
        var random = new Random(25001);
        // 780 seeded points across four depth layers, the target density in note 12.
        var stars = new (Vector2 Point, byte Tone, byte Layer)[780];
        for (var i = 0; i < stars.Length; i++)
        {
            var magnitude = random.NextSingle();
            stars[i] = (new(random.NextSingle() * (Width + 160), random.NextSingle() * (Height + 160)),
                (byte)(20 + 166 * magnitude * magnitude), (byte)(i % 4));
        }
        return stars;
    }

    private void DrawSky()
    {
        var id = campaign.Flagship.Sector;
        var sector = campaign.Spec(id);
        var vista = VistaFor(id);
        var motionCamera = reducedMotion ? Vector2.Zero : camera;
        draw.Begin();
        var skyDrift = Vector2.Clamp(motionCamera * .024f, new(-94, -66), new(94, 66));
        draw.Sprite(art.Sky(sector.Biome), new Vector2(Width / 2f, canvasHeight / 2f) - skyDrift,
            Width + 204, canvasHeight + 144, 0, Color.White);
        var nebula = sector.Biome switch
        {
            Biome.Veil => new Color(194, 120, 255, 176),
            Biome.Gas => new Color(74, 235, 216, 174),
            Biome.Shards => new Color(82, 186, 255, 178),
            Biome.Dark => new Color(176, 137, 224, 93),
            _ => new Color(255, 173, 218, 165)
        };
        var field = Math.Max(Width + 120, (canvasHeight + 90) * 2);
        var center = new Vector2(Width / 2f, canvasHeight / 2f) - skyDrift * .54f;
        // A stable orientation per system lets the same gas sheet cross the sky
        // at different angles. Wider plates keep the transparent edges off screen.
        var tilt = (id.Value * 73 % 113 - 56) * .012f;
        var scale = 1f + .32f * MathF.Abs(tilt);
        draw.Sprite(NebulaArt, center, field * scale, field * scale / 2f, id.Value % 2 * MathF.PI + tilt, nebula);
        // Separate the playable plane from the nebula without dimming stars, ships or debris.
        if (deck == Deck.Cockpit)
            draw.Rect(0, 0, Width, canvasHeight, Ink.Alpha(Ink.Background, settings.FieldLegibility ? 152 : 80));
        var showStarHalos = zoom >= .8f && !settings.LowFlash && !settings.FieldLegibility;
        foreach (var star in stars)
        {
            var depth = star.Layer * .046f + .018f;
            var x = Loop(star.Point.X + id.Value * 113 - motionCamera.X * depth, Width + 160) - 80;
            var y = Loop(star.Point.Y * (canvasHeight + 160f) / (Height + 160) + id.Value * 69 - motionCamera.Y * depth,
                canvasHeight + 160) - 80;
            var clr = star.Layer == 0 ? new Color(238, 200, 152, (int)star.Tone) : new Color(171, 202, 230, (int)star.Tone);
            var side = star.Layer >= 2 && star.Tone > 125 ? 1.65f : 1f;
            draw.Rect(x, y, side, side, clr);
            if (showStarHalos && star.Layer == 3 && star.Tone > 166)
            {
                draw.Glow(new(x, y), 15, Ink.Alpha(clr, 62));
                if (star.Tone > 190)
                {
                    draw.Rect(x - 5, y, 11, 1, Ink.Alpha(clr, 80));
                    draw.Rect(x, y - 3, 1, 7, Ink.Alpha(clr, 93));
                }
            }
        }
        DrawDistantBody(sector.Biome, vista, motionCamera);
        DrawLandmarks(id, motionCamera);
        if (laneRevealLeft > 0 && !reducedMotion && !settings.LowFlash)
            draw.Rect(0, 0, Width, canvasHeight, Ink.Alpha(Ink.Background,
                (int)(114 * MathHelper.SmoothStep(0, 1, laneRevealLeft / LaneRevealSeconds))));
        if (skyEaseLeft > 0 && !reducedMotion)
        {
            var t = 1f - Math.Clamp(skyEaseLeft / SkyEaseSeconds, 0, 1);
            draw.Rect(0, 0, Width, canvasHeight,
                Ink.Alpha(Ink.Background, (int)MathF.Round(255f * (1f - MathHelper.SmoothStep(0, 1, t)))));
        }
        DrawJumpStreak();
        draw.Vignette(Width, canvasHeight, Color.White);
        draw.End();
    }

    private void DrawJumpStreak()
    {
        if (reducedMotion || settings.LowFlash || jumpStreakLeft <= 0) return;
        var speed = jumpStreak.Length();
        var direction = speed > .1f
            ? new Vector2(jumpStreak.X, jumpStreak.Y) / speed
            : new Vector2(MathF.Cos(campaign.Flagship.Heading), MathF.Sin(campaign.Flagship.Heading));
        var t = Math.Clamp(jumpStreakLeft / JumpStreakSeconds, 0, 1);
        var alpha = (int)(132 * t);
        var center = new Vector2(Width / 2f, canvasHeight / 2f);
        var side = new Vector2(-direction.Y, direction.X);
        for (var i = -6; i <= 6; i++)
        {
            var offset = side * (i * 46f + MathF.Sin(i * 2.1f + worldTime * 23f) * 26f);
            var start = center + offset - direction * (240f + 80f * MathF.Abs(i));
            var end = center + offset + direction * (300f + 160f * (6 - MathF.Abs(i)) / 6f);
            draw.Line(start, end, Ink.Alpha(i % 3 == 0 ? Ink.Amber : Ink.Text, alpha), i % 3 == 0 ? 2f : 1.2f);
        }
    }

    private Vector2 DistantBodyPoint(SectorVista vista, Vector2 motionCamera)
    {
        var margin = vista.Diameter * .5f + 10;
        var anchor = new Vector2(vista.Anchor.X, vista.Anchor.Y * FlightHeight / Height);
        return Vector2.Clamp(anchor - motionCamera * vista.Drift,
            new(FlightSafe.Left + margin, FlightSafe.Top + margin),
            new(FlightSafe.Right - margin, FlightSafe.Bottom - margin));
    }

    private Vector2 DrawDistantBody(Biome biome, SectorVista vista, Vector2 motionCamera)
    {
        var at = DistantBodyPoint(vista, motionCamera);
        var haloScale = settings.LowFlash || settings.FieldLegibility ? .42f : Math.Clamp(zoom, .42f, 1f);
        draw.Glow(at, vista.Diameter * 1.30f, Ink.Alpha(Procedural.Biomes[(int)biome], (int)(vista.Glow * 110 * haloScale)));
        draw.Sprite(art.Planet(biome), at, vista.Diameter, vista.Diameter, 0, Color.White);
        return at;
    }

    private static float Loop(float point, float cycle) => point - MathF.Floor(point / cycle) * cycle;

    private void DrawBerthClamps()
    {
        var remaining = Math.Clamp(clampLeft / ClampSeconds, 0, 1);
        float distance;
        if (reducedMotion) distance = clamping ? 0 : 1;
        else if (clamping)
        {
            var t = 1 - remaining;
            var close = t * t * (3 - 2 * t);
            var snap = t > .72f ? MathF.Sin((t - .72f) / .28f * MathF.PI * 2f) * .07f * (1 - (t - .72f) / .28f) : 0;
            distance = Math.Clamp(1 - close + snap, -.12f, 1.25f);
        }
        else distance = 1 - remaining;
        var latch = reducedMotion ? clamping ? 1f : 0f : clamping ? MathHelper.SmoothStep(0, 1, 1 - remaining) : 1 - remaining;
        var pilot = campaign.Flagship;
        var center = clamping ? new Vector2(Width / 2, 115) : Project(pilot.Position);
        var span = clamping ? (Math.Clamp((int)draw.Mono.Measure(toast, 17) + 54, 282, 1240) / 2f) + 3 :
            Campaign.ShipRadius(pilot) * FlightZoom + 13;
        var depth = clamping ? 19 : span * .74f;
        var edges = new Vector2(span + distance * 17, depth);
        if (!clamping && (!FlightSafe.Contains((center - edges).ToPoint()) || !FlightSafe.Contains((center + edges).ToPoint()))) return;
        var ink = Ink.Alpha(clamping ? Ink.Mint : Ink.Amber, reducedMotion ? 216 : (int)(216 * Math.Min(1, remaining * 4)));
        for (var side = -1; side <= 1; side += 2)
        {
            var rail = center + new Vector2(side * edges.X, 0);
            var upper = rail - new Vector2(0, edges.Y);
            var lower = rail + new Vector2(0, edges.Y);
            draw.Line(upper, lower, ink, 2.4f);
            draw.Line(upper, upper - new Vector2(side * 12, 0), ink, 2.4f);
            draw.Line(lower, lower - new Vector2(side * 12, 0), ink, 2.4f);
        }
        if (latch > .02f)
        {
            var latchInk = Ink.Alpha(clamping ? Ink.Mint : Ink.Amber, reducedMotion ? 190 : (int)(190 * latch));
            var tooth = 5 + latch * 12;
            for (var side = -1; side <= 1; side += 2)
            {
                var railX = center.X + side * edges.X;
                var top = center.Y - edges.Y + 2;
                var bottom = center.Y + edges.Y - 2;
                draw.Line(new Vector2(railX, top), new Vector2(railX - side * tooth, top), latchInk, 2.2f);
                draw.Line(new Vector2(railX, bottom), new Vector2(railX - side * tooth, bottom), latchInk, 2.2f);
                if (!clamping && latch > .7f)
                    draw.Circle(new Vector2(railX - side * tooth, center.Y), 2.4f, latchInk, 1.4f, 8);
            }
        }
    }

    private Rectangle SceneryBounds => new(0, 84, Width, FlightSafe.Bottom - 84);
    private readonly List<(Rock Rock, FragmentVisual Visual)> flightRocks = [];
    private readonly List<(Flotsam Debris, FragmentVisual? Visual)> flightFlotsam = [];

    // Updating a texture after submitting the sky can stall DesktopGL until the
    // preceding draws finish. Upload in painter order before starting the scene.
    private void PrepareFlightFragments()
    {
        // Reloading the same chart can reuse prepared pixels. FragmentTile still
        // checks the complete silhouette, even for a different save with this seed.
        if (preparedSeed != campaign.State.Seed) PrepareBelts();
        flightRocks.Clear();
        flightFlotsam.Clear();
        var current = campaign.Local;
        var biome = campaign.Spec(current.Id).Biome;
        var bounds = SceneryBounds;
        foreach (var rock in current.Rocks)
        {
            // Keep partial silhouettes even when one edge extends behind the cockpit.
            if (bounds.Intersects(WorldBox(rock.Position, rock.Bounds + Campaign.CloudRadius + 65)))
                flightRocks.Add((rock, FragmentTile(rock.Shape, biome, rock.Material)));
        }
        foreach (var debris in current.Flotsam)
        {
            if (bounds.Intersects(WorldBox(debris.Position, debris.Body?.Extent ?? 24)))
                flightFlotsam.Add((debris, debris.Body is { } piece ? FragmentTile(piece, biome, debris.Material) : null));
        }
    }

    private void DrawFlight()
    {
        var current = campaign.Local;
        var ship = campaign.Flagship;
        var spec = campaign.Spec(current.Id);
        driftVectorShown = false;
        berthRangePresented = false;
        ResetCombatPresentation();
        seismographRock = null;
        seismographTrace = 0;
        seismographEnergy = 0;
        mining = AssessMiningJob(ship, current);
        PrepareFlightLayout(current, ship);
        var sceneryBounds = SceneryBounds;
        draw.UseWorldPrimitives(fragmentAtlas.WorldPrimitives(GraphicsDevice));
        GraphicsDevice.ScissorRectangle = ScenePixels(sceneryBounds);
        draw.Begin(RenderWorldMatrix, scissor: true);
        var gridAlpha = compressedContacts || FlightZoom < .85f ? 24 : 8;
        for (var n = -2200; n <= 2200; n += 220)
        {
            draw.Line(new(n, -2200), new(n, 2200), Ink.Alpha(Ink.Faint, gridAlpha), 0.62f);
            draw.Line(new(-2200, n), new(2200, n), Ink.Alpha(Ink.Faint, gridAlpha), 0.62f);
        }
        if (campaign.Current is { } stream) DrawStream(stream);
        draw.Circle(Vector2.Zero, Campaign.Radius, Ink.Alpha(Ink.Dim, 72), 2.3f, 96);
        if (current.Port is { } port)
        {
            var radius = VisibleStationRadius(port, current, ship);
            berthCuePresented = radius > 0;
            // The projecting slip extends beyond the station's main label exclusion.
            var extent = port.Build is null ? StationRadius(port) : Math.Max(StationRadius(port), (218 + port.Level * 25) * 1.1f);
            if (sceneryBounds.Intersects(WorldBox(Numerics.Zero, extent)))
            {
                DrawStationModel(port, current);
                DrawBerthApproach(ship, current);
            }
        }
        else berthCuePresented = false;
        DrawDrillWellhead(current);
        if (campaign.TowedCargo is { } tow)
            draw.Dash(X(ship.Position), X(tow.Position), Ink.Amber, 9, 1.5f);
        foreach (var at in campaign.PilotGateDestinations(current.Id))
        {
            var point = campaign.GatePosition(current.Id, at);
            if (!ClearFlightBounds(point, 211)) continue;
            var color = at == selectedJump ? Ink.Amber : Ink.Faint;
            var center = X(point);
            var locked = laneLocked && at == selectedJump;
            var express = campaign.HasJumpGateLink(current.Id, at);
            draw.Circle(center, locked ? Campaign.JumpRadius : Campaign.JumpRadius * .79f,
                Ink.Alpha(color, locked ? 205 : 118), locked ? 2.8f : 1.6f);
            draw.Circle(center, 62, Ink.Alpha(color, 100), 3, 24);
            draw.Glow(center, 380, Ink.Alpha(color, 38));
            draw.Dash(center - Vector2.Normalize(center) * 210, center, Ink.Alpha(color, 120), 19, 1.6f);
            var gateLabel = locked ? $"JUMP ENVELOPE / {campaign.Spec(at).Mark}" : $"{(express ? "JUMP GATE" : "LANE")} / {campaign.Spec(at).Mark}";
            // Backplate: over a bright nebula and the gate glow the label measured 3.1:1 without one.
            var gateWidth = draw.Mono.Measure(gateLabel, 18);
            draw.Box(new((int)(center.X - gateWidth / 2 - 6), (int)(center.Y - 25), (int)MathF.Ceiling(gateWidth) + 12,
                (int)MathF.Ceiling(18 * draw.UiScale) + 8), Ink.Alpha(Ink.Background, 190));
            draw.Center(gateLabel, center + new Vector2(0, -22), 18, color);
        }
        foreach (var (rock, visual) in flightRocks)
        {
            var point = X(rock.Position);
            var radius = rock.Bounds;
            var tint = rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint;
            if (rock is { Scanned: true, Material: Material.Ice } && !compressedContacts)
                DrawVapor(rock);
            DrawStone(spec.Biome, rock, point, radius * 2.45f, 1 / FlightZoom, visual);
            if (rock.Body != null && !compressedContacts && Numerics.DistanceSquared(ship.Position, rock.Position) < 640 * 640)
                DrawOpening(rock, current, point);
            var resonating = rock.NotchTicks > 0 || campaign.State.PulseTarget == rock.Id;
            if (resonating)
            {
                DrawFaultGrid(rock, point, radius * 2.45f);
                if (Campaign.CanResonate(ship, rock))
                {
                    seismographRock = rock;
                    seismographTrace = campaign.ResonanceTrace(rock).Length;
                    seismographEnergy = campaign.State.PulseTarget == rock.Id ? campaign.State.PulseEnergy : 0;
                }
            }
            if (!rock.Scanned) continue;
            if (!resonating && !compressedContacts && radius * FlightZoom >= 13 &&
                Numerics.DistanceSquared(ship.Position, rock.Position) < 640 * 640)
                DrawAssayedSeam(rock, point, tint);
            if (compressedContacts || Numerics.DistanceSquared(ship.Position, rock.Position) >= 640 * 640) continue;
            if (!ClearFlightBounds(rock.Position, radius + 6)) continue;
            draw.Dash(point + new Vector2(radius + 5, -radius + 9), point + new Vector2(radius + 5, radius - 3),
                Ink.Alpha(tint, 120), 9, 1.15f);
        }
        if (campaign.State.Tender is { } trip && trip.Sector == current.Id)
        {
            var destination = trip.Bay == LaunchBay.Pod ? Numerics.Zero : campaign.Find(trip.Carrier)?.Position ?? trip.Start;
            var progress = (float)(campaign.State.Tick - trip.Departed) / trip.Duration;
            var location = Numerics.Lerp(trip.Start, destination, trip.Target == null ? progress : 1 - progress);
            var point = X(location);
            draw.Circle(point, 9, Ink.Amber, 2, 6);
            draw.Line(point, point + new Vector2(4, 0), Procedural.Materials[(int)trip.Material], 4);
        }
        foreach (var (debris, visual) in flightFlotsam)
        {
            var point = X(debris.Position);
            var color = Procedural.Materials[(int)debris.Material];
            if (debris.Body is { } piece)
            {
                var weight = Math.Min(4, MathF.Sqrt(debris.Units));
                draw.Glow(point, 2 * piece.Extent + 12 + weight * 4, Ink.Alpha(color, settings.LowFlash ? 45 : 98));
                DrawPiece(spec.Biome, debris.Material, point, piece, 1, 1 / FlightZoom, visual);
                if (!compressedContacts)
                {
                    var facet = new Vector2(MathF.Cos(piece.Angle), MathF.Sin(piece.Angle)) * (1 + weight);
                    draw.Line(point - facet, point + facet, color, 2.5f);
                    draw.Line(point, point + facet, Ink.Mix(color, Ink.Text, .64f), 1.3f);
                }
                continue;
            }
            DrawLooseMaterial(debris, point, color);
        }
        foreach (var (contact, _) in detailContacts) DrawShipModel(contact, false);
        DrawShipModel(ship, true);
        var shotsDrawn = 0;
        var shotLimit = compressedContacts ? 18 : 240;
        foreach (var shot in campaign.State.Shots)
        {
            if (shotsDrawn >= shotLimit) break;
            if (!ClearFlightBounds(shot.Position, 48)) continue;
            if (compressedContacts && Numerics.DistanceSquared(shot.Position, ship.Position) > 470 * 470) continue;
            shotsDrawn++;
            DrawProjectile(shot, compressedContacts);
        }
        DrawFlak();
        effects.DrawWreckage(draw, RenderWorldMatrix, FlightSafe);
        draw.End();
        DrawEmissiveBloom();
        draw.Begin(RenderWorldMatrix, BlendState.Additive);
        effects.Draw(draw, RenderWorldMatrix, FlightSafe, compressedContacts, ship.Id, CutterTipDistance(ship));
        DrawShockwaveRing();
        draw.End();
        draw.UseWorldPrimitives(null);
        if (deck != Deck.Cockpit) return;
        sortieTargetPresented = false;
        anchorRangePresented = false;
        lockedGateCuePresented = false;
        draw.Begin();
        if (!promoProbe && !ExpandedCommands && practice == null)
            draw.GradRect(0, 0, Width, 94, Ink.Alpha(Ink.Background, 236), Color.Transparent);
        DrawCheckoutHud(ship, current);
        DrawContactMarkers();
        DrawHelm();
        DrawWingOrder(ship);
        DrawDriftWarning(ship);
        DrawStreamReport(ship);
        var sortie = SortieTaskFor(ship, current);
        var needsCourseCue = claimCourse is not null || constructionAnchor == current.Id;
        if (needsCourseCue) DrawWaypoint(ship, current, sortie);
        DrawBerthRange(ship, current);
        if (!needsCourseCue) DrawWaypoint(ship, current, sortie);
        if (ExpandedCommands || ship.Docked || ShowDockAction(ship, current) ||
            !CombatInterrupt(ship) && mining == null) DrawStationCallout(current);
        if (!compressedContacts) DrawDriftVector(ship);
        DrawGimbalLock(ship);
        DrawLocalInstruments(ship);
        if (sortie == SortieTask.Complete) DrawFlightLabels(ship, current);
        DrawCheckoutCallouts(ship, current);
        DrawWorldOverviewContact(ship);
        DrawLandmarkNames();
        DrawQuickCutRadial();
        draw.End();
    }

    private Matrix RenderWorldMatrix => WorldMatrix * Matrix.CreateTranslation(helmShake.X, helmShake.Y, 0);

    private void DrawDriftVector(Ship ship)
    {
        var velocity = X(ship.Velocity);
        var speed = velocity.Length();
        if (ship.Docked || speed < 8f) return;
        var axis = velocity / speed;
        var side = new Vector2(-axis.Y, axis.X);
        var center = Project(ship.Position);
        var start = center + axis * (Math.Max(pilotHit.Width, pilotHit.Height) * .52f + 4);
        var finish = start + axis * Math.Clamp(speed * .34f, 18, 77);
        if (!FlightSafe.Contains(start.ToPoint()) || !Reserve(Around(finish, 12), 4)) return;
        draw.Dash(start, finish, Ink.Background, 8, 4);
        draw.Dash(start, finish, Cyan, 8, 1.8f);
        draw.Line(finish - axis * 8 - side * 4, finish, Cyan, 2);
        draw.Line(finish - axis * 8 + side * 4, finish, Cyan, 2);
        driftVectorShown = true;
    }

    private void DrawLooseMaterial(Flotsam debris, Vector2 point, Color tint)
    {
        // Raw chips keep their own facets. Packed loads have dark straps
        // across a light face. Neither uses the projectile trail vocabulary.
        var span = 4f + Math.Min(4f, MathF.Sqrt(debris.Units));
        var axis = debris.Material switch
        {
            Material.Ice => new Vector2(.45f, -.89f),
            Material.Silica => new Vector2(.87f, .5f),
            _ => new Vector2(.96f, -.28f)
        };
        var raw = debris.Material is Material.Ore or Material.Ice or Material.Silica;
        var along = axis * (debris.Material == Material.Ice ? span * 1.25f : span);
        var side = new Vector2(-axis.Y, axis.X) * (span * .63f);
        var light = Ink.Mix(tint, Ink.Text, .56f);
        draw.Glow(point, span * 5, Ink.Alpha(tint, settings.LowFlash ? 32 : 80));
        draw.Line(point - along, point + along, Ink.Background, span * 1.65f);
        draw.Line(point - along * .84f, point + along * .84f, Ink.Mix(Ink.Background, tint, .53f), span * 1.2f);
        draw.Line(point - along * .84f, point + along * .57f, tint, span * .68f);
        if (compressedContacts) return;
        draw.Line(point - along * .74f - side * .74f, point + along * .44f - side * .74f, light, 1.3f);
        if (raw)
        {
            draw.Line(point - along * .36f - side * .74f, point + along * .29f + side * .53f, light, 1.2f);
            draw.Line(point + along * .44f - side * .74f, point + along, tint, 1.4f);
        }
        else
        {
            draw.Line(point - along * .45f - side, point - along * .45f + side, Ink.Background, 1.6f);
            draw.Line(point + along * .45f - side, point + along * .45f + side, Ink.Background, 1.6f);
        }
    }

    private void DrawAssayedSeam(Rock rock, Vector2 point, Color tint)
    {
        // Sample the parent's grid so flecks turn with the rock and disappear
        // when their material is cut away. Never draw across a tunnel or void.
        var body = rock.Shape;
        var seed = body.Source * .67f;
        var edge = Ink.Mix(tint, Ink.Text, rock.TraceRemaining > 0 ? .54f : .18f);
        for (var x = 3; x < RockBody.Size - 3; x++)
        {
            var vein = 12 + 2.8f * MathF.Sin(seed + x * .43f) + MathF.Sin(x * 1.3f);
            var y = (int)vein;
            if (!body.Solid(x, y)) continue;
            var a = point + X(body.Offset(new(x + .04f, y + .74f)));
            var b = point + X(body.Offset(new(x + .90f, y + .24f)));
            draw.Line(a, b, Ink.Alpha(Ink.Background, 160), body.Pitch * .69f);
            draw.Line(a, b, Ink.Alpha(tint, 178), body.Pitch * .39f);
            if ((x + y) % 3 != 0) continue;
            draw.Line(a, Vector2.Lerp(a, b, .64f), edge, body.Pitch * .28f);
            if (!settings.LowFlash)
                draw.Glow(a, body.Pitch * 3, Ink.Alpha(tint, 42 + (int)Math.Min(64, rock.Fracture * 7)));
        }
    }

    private void DrawProjectile(Projectile shot, bool sparse)
    {
        var point = X(shot.Position);
        var velocity = X(shot.Velocity);
        var speedSquared = velocity.LengthSquared();
        if (!(speedSquared > 0) || !float.IsFinite(speedSquared)) return;
        var axis = velocity / MathF.Sqrt(speedSquared);
        var across = new Vector2(-axis.Y, axis.X);
        var banner = Procedural.Banners[(int)shot.Banner];
        var accent = FlightEffects.ToolColor(shot.Emitter, banner);
        var quiet = settings.LowFlash || reducedMotion;
        var core = Ink.Mix(accent, Ink.Text, quiet ? .34f : .66f);
        var stroke = Math.Clamp(1f / FlightZoom, 1f, 1.75f);

        if (!quiet && !sparse && !settings.FieldLegibility)
        {
            var trail = Math.Clamp(MathF.Sqrt(speedSquared) * .04f, 16, 42);
            draw.Line(point - axis * trail, point, Ink.Alpha(accent, 42), stroke * 3.8f);
            draw.Line(point - axis * trail * .68f, point, Ink.Alpha(accent, 126), stroke);
            draw.Glow(point, 16, Ink.Alpha(accent, 102));
        }
        // The trailing mark identifies the faction by shape, including the compressed contact view.
        var tail = point - axis * 17;
        var shoulder = point - axis * 11;
        var wake = Ink.Alpha(banner, sparse ? 204 : 156);
        switch (shot.Banner)
        {
            case Banner.Meridian:
                draw.Line(tail + across * 2, shoulder + across * 2, wake, stroke);
                draw.Line(tail - across * 2, shoulder - across * 2, wake, stroke);
                break;
            case Banner.Cinder:
                draw.Line(tail + across * 3.5f, shoulder, wake, 1.5f * stroke);
                draw.Line(tail - across * 3.5f, shoulder, wake, 1.5f * stroke);
                break;
            case Banner.Vesper:
                var bearing = MathF.Atan2(axis.Y, axis.X);
                draw.Arc(tail, 4, bearing - 1f, 2f, wake, 1.25f * stroke, 5);
                break;
            default:
                draw.Line(tail, shoulder, wake, 1.6f * stroke);
                break;
        }

        switch (shot.Emitter)
        {
            case Module.ArcLance:
                // Long, narrow rails guide the eye to the hot needle at the front.
                var throat = point - axis * 4;
                var rear = point - axis * (sparse ? 10 : 13);
                draw.Line(rear + across * 2.2f, throat + across * .85f, accent, stroke);
                draw.Line(rear - across * 2.2f, throat - across * .85f, accent, stroke);
                draw.Line(throat, point, core, 2.2f * stroke);
                break;
            case Module.Scattergun:
                // Each pellet has its own short, wide tracer, keeping the real dispersion visible.
                draw.Line(point - axis * 9, point - axis * 3, accent, 2.3f * stroke);
                draw.Line(point - axis * 3, point, core, 3f * stroke);
                break;
            case Module.PrismDriver:
                var waist = point - axis * 4;
                draw.Polyline([point, waist + across * 3.8f, point - axis * 12, waist - across * 3.8f],
                    accent, 1.2f * stroke, closed: true);
                draw.Line(waist, point, core, 1.5f * stroke);
                break;
            case Module.StasisOrb:
                var center = point - axis * 4;
                draw.Circle(center, 4.8f, accent, 1.4f * stroke, 10);
                draw.Line(center - axis * 2, point, core, 1.5f * stroke);
                break;
            case Module.ShieldLeech:
                var angle = MathF.Atan2(axis.Y, axis.X);
                draw.Arc(point - axis * 3, 5, angle + 1.72f, 2.85f, accent, 1.5f * stroke, 8);
                draw.Line(point - axis * 5, point, core, 2f * stroke);
                break;
            default:
                // Kinetic rounds carry a narrow body and a contrasting leading cap.
                var neck = point - axis * 7;
                draw.Line(neck, point, accent, 3.5f * stroke);
                draw.Line(point - axis * 4, point, core, 1.5f * stroke);
                break;
        }
    }

    private void DrawFlightLabels(Ship ship, Sector sector)
    {
        if (compressedContacts) return;
        var shown = 0;
        foreach (var rock in sector.Rocks)
        {
            if (!rock.Scanned || Numerics.DistanceSquared(ship.Position, rock.Position) > 640 * 640 ||
                !ClearFlightBounds(rock.Position, rock.Bounds * 1.85f)) continue;
            var label = rock.TraceRemaining == 0 ? $"{rock.Units:00} t {ShortMaterial(rock.Material)}" :
                $"{rock.Units:00} t {ShortMaterial(rock.Material)} · TRACE";
            var at = Project(rock.Position);
            var width = (int)Math.Ceiling(draw.Mono.Measure(label, 14)) + 12;
            var box = new Rectangle((int)at.X - width / 2, (int)(at.Y + rock.Bounds * 1.44f * FlightZoom + 10), width, 21);
            if (!Reserve(box, 4)) continue;
            draw.Box(box, Ink.Alpha(Ink.Background, 198));
            draw.Center(label, new(box.Center.X, box.Top + 3), 14, Procedural.Materials[(int)rock.Material]);
            if (++shown == 8) break;
        }
    }

    private static float StationRadius(Port port) => Math.Max((218 + port.Level * 25) * .72f, Campaign.BerthRadius + 32);
    private float StationAngle => reducedMotion ? 0 : worldTime * .075f;

    private float VisibleStationRadius(Port port, Sector sector, Ship ship)
    {
        var fullRadius = StationRadius(port);
        if (ClearFlightBounds(Numerics.Zero, fullRadius)) return fullRadius;
        if (!ShowDockAction(ship, sector)) return 0;
        if (ClearFlightBounds(Numerics.Zero, BerthRingBounds)) return BerthRingBounds;
        return ClearFlightBounds(Numerics.Zero, BerthBeaconBounds) ? BerthBeaconBounds : 0;
    }

    private void DrawStationModel(Port port, Sector current)
    {
        const float berth = Campaign.BerthRadius;
        var paint = Procedural.Banners[(int)port.Owner];
        var size = 218 + port.Level * 25;
        var accessible = campaign.Accessible(campaign.Flagship.Banner, current.Id);
        var beacon = accessible ? Cyan : Ink.Red;
        draw.Circle(Vector2.Zero, berth, Ink.Alpha(beacon, 112), 1.3f, 64);
        if (ClearFlightBounds(Numerics.Zero, 224)) draw.Glow(Vector2.Zero, 445, Ink.Alpha(paint, 26));

        var original = port.FrameOrigin ?? port.Owner;
        var frame = Procedural.Frame(current.Id, port);
        var home = frame == Procedural.PortFrame.Exchange;
        var rotation = home ? 0 : StationAngle;
        var enabled = port.Integrity > 0;
        var tileSize = size * .32f;
        var statusTint = enabled ? Color.White : new Color(121, 119, 119);
        var recentRefining = enabled && port.Processing.LastRefinedAt >= 0 &&
            campaign.State.Tick - port.Processing.LastRefinedAt < Campaign.TicksPerSecond;
        foreach (var facility in Catalog.Facilities)
        {
            if (!port.Has(facility)) continue;
            var angle = (int)facility * MathF.PI / 3 + rotation;
            var axis = X(Campaign.Unit(angle));
            var cross = new Vector2(-axis.Y, axis.X);
            var mount = axis * (size * .47f);
            draw.Sprite(art.PortModule(original, facility), mount, tileSize, tileSize, angle, statusTint);
            if (facility == Facility.Refinery && recentRefining)
            {
                // LastRefinedAt records actual output. Both outlet housings share the hot manifold.
                var light = new Color(231, 168, 104);
                var age = (campaign.State.Tick - port.Processing.LastRefinedAt) / (float)Campaign.TicksPerSecond;
                for (var side = -1; side <= 1; side += 2)
                {
                    var outlet = mount + (axis * .67f + cross * (.465f * side)) * (tileSize * .5f);
                    draw.Line(outlet - cross * 2, outlet + cross * 2, Ink.Alpha(light, 195), 1.8f);
                    if (!settings.LowFlash)
                        draw.Glow(outlet, 22, Ink.Alpha(light, reducedMotion ? 83 : (int)(112 - age * 59)));
                }
            }
        }

        // The main frame covers the inner portions of the facility joints.
        draw.Sprite(art.Station(original, frame),
            Vector2.Zero, size, size, rotation, statusTint);

        if (port.Build != null && port.Has(Facility.Shipyard))
        {
            var yardAngle = (int)Facility.Shipyard * MathF.PI / 3 + rotation;
            DrawBuildSite(port, current, X(Campaign.Unit(yardAngle)), yardAngle, size, paint);
        }

        // Floating berth markers sit on the real acceptance envelope. Their local
        // open/closed shapes repeat around it so they do not select a single approach.
        var berthMark = Ink.Alpha(beacon, accessible ? 149 : 201);
        var shadow = new Color(17, 22, 29, 210);
        for (var i = 0; i < 12; i++)
        {
            var radial = X(Campaign.Unit((i + .5f) * MathF.Tau / 12));
            var tangent = new Vector2(-radial.Y, radial.X);
            var point = radial * (berth + 4);
            var left = point - tangent * 6;
            var right = point + tangent * 6;
            draw.Line(left, right, shadow, 6);
            draw.Line(left, left - radial * 5 + tangent * 1.5f, berthMark, 1.8f);
            draw.Line(right, right - radial * 5 - tangent * 1.5f, berthMark, 1.8f);
            if (!accessible) draw.Line(left - radial * 3, right - radial * 3, berthMark, 2.1f);
            else draw.Line(left + tangent * 3, right - tangent * 3, berthMark, 1.4f);
        }

        if (original != port.Owner)
        {
            // The registry bands carry the current banner over the builder's original frame.
            for (var i = 0; i < 6; i++)
            {
                var radial = X(Campaign.Unit(i * MathF.PI / 3 + rotation));
                var tangent = new Vector2(-radial.Y, radial.X);
                var point = radial * (size * .423f);
                draw.Line(point - tangent * 5, point + tangent * 5, shadow, 5);
                draw.Line(point - tangent * 4, point + tangent * 4, paint, 2.5f);
            }
        }
        if (current.HostileSeconds > 0)
        {
            for (var i = 0; i < 6; i++)
                draw.Arc(Vector2.Zero, berth + 28, i * MathF.PI / 3 + .34f, .38f, Ink.Alpha(Ink.Red, 132), 2.3f, 6);
        }
    }

    private void DrawBerthApproach(Ship ship, Sector sector)
    {
        var distanceSquared = ship.Position.LengthSquared();
        if (ship.Docked || distanceSquared < 1 || !ShowDockAction(ship, sector) ||
            !campaign.Accessible(ship.Banner, sector.Id)) return;
        var angle = MathF.Atan2(ship.Position.Y, ship.Position.X);
        if (Campaign.PredictBerth(ship.Position, ship.Velocity) is { Seconds: <= 12 } intercept)
        {
            var crossing = X(intercept.Position);
            var driftTint = intercept.SafeSpeed ? Ink.Mint : Ink.Amber;
            draw.Dash(X(ship.Position), crossing, Ink.Alpha(driftTint, 156), 12, 1.5f);
            draw.Circle(crossing, 8, driftTint, 2, 16);
        }

        const float halfArc = .20f;
        const float radius = Campaign.BerthRadius;
        var ready = distanceSquared <= radius * radius &&
            ship.Velocity.LengthSquared() <= Campaign.MaximumDockSpeed * Campaign.MaximumDockSpeed;
        var tint = ready ? Ink.Mint : Ink.Amber;
        draw.Arc(Vector2.Zero, radius, angle - halfArc, halfArc * 2, new Color(15, 22, 29, 224), 5.4f, 14);
        draw.Arc(Vector2.Zero, radius, angle - halfArc, halfArc * 2, Ink.Alpha(tint, 227), 2.4f, 14);
        for (var i = -2; i <= 2; i++)
        {
            var axis = X(Campaign.Unit(angle + i * halfArc * .4f));
            draw.Line(axis * (radius + 3), axis * (radius + (i == 0 ? 9 : 6)), Ink.Alpha(tint, 202), 1.8f);
        }
    }

    private void DrawBerthRange(Ship ship, Sector sector)
    {
        var distance = ship.Position.Length();
        if (sector.Port is not { } port || ship.Docked || distance < 1 || !ShowDockAction(ship, sector) ||
            !campaign.Accessible(ship.Banner, sector.Id)) return;
        var edge = Project(ship.Position * (Campaign.BerthRadius / distance));
        if (!BerthMarkerOnscreen(edge)) return;

        var gap = GapToBerthRing(distance);
        var speed = ship.Velocity.Length();
        var needsBrake = speed > Campaign.MaximumDockSpeed;
        var label = gap > 0 && Campaign.PredictBerth(ship.Position, ship.Velocity) is { Seconds: <= 12 } drift
            ? $"DRIFT {drift.Seconds:0.0} S · {(needsBrake ? "BRAKE" : "ON VECTOR")}"
            : gap > 0 ? $"{gap} U TO BERTH RING" : needsBrake ? $"BRAKE · {MathF.Ceiling(speed):0} U/S" : "DOCK READY";
        var tint = gap > 0 || needsBrake ? Ink.Amber : Ink.Mint;
        var width = (int)MathF.Ceiling(draw.Mono.Measure(label, 17)) + 22;
        var radial = X(ship.Position) / distance;
        var cross = new Vector2(radial.Y, -radial.X);
        var pilot = Project(ship.Position);
        var mid = Vector2.Lerp(edge, pilot, .5f);
        var right = (int)MathF.Round(pilot.X + width * .38f);
        var station = WorldBox(Numerics.Zero, StationRadius(port));
        var nearEdge = edge + radial * (37 + MathF.Abs(radial.X) * width * .5f);
        ReadOnlySpan<Vector2> points = [nearEdge + cross * 33, nearEdge - cross * 33, mid + cross * 60, mid - cross * 60,
            edge + radial * (55 + MathF.Abs(radial.X) * width * .5f),
            edge + cross * (40 + MathF.Abs(cross.X) * width * .5f),
            edge - cross * (40 + MathF.Abs(cross.X) * width * .5f), new(right, pilotHit.Top - 43),
            new(right, pilotHit.Bottom + 43), new(pilotHit.Right + width / 2 + 32, pilot.Y - 42),
            new(pilotHit.Left - width / 2 - 32, pilot.Y - 42), new(station.Center.X, station.Top - 47),
            new(station.Center.X, station.Bottom + 47), new(station.Right + width / 2 + 44, station.Center.Y),
            new(station.Left - width / 2 - 44, station.Center.Y)];
        foreach (var point in points)
        {
            var rect = new Rectangle((int)MathF.Round(point.X) - width / 2, (int)MathF.Round(point.Y) - 13, width, 26);
            if (!Reserve(rect, 6)) continue;
            var end = new Vector2(Math.Clamp(edge.X, rect.Left, rect.Right), Math.Clamp(edge.Y, rect.Top, rect.Bottom));
            var lead = end - edge;
            if (lead.LengthSquared() > 36 && !pilotHit.Contains(edge.ToPoint()))
            {
                draw.Circle(edge, 3, tint, 1.6f, 12);
                draw.Line(edge + Vector2.Normalize(lead) * 4, end, Ink.Alpha(tint, 150), 1.4f);
            }
            CutFill(rect, 5, Instrument);
            CutOutline(rect, 5, Ink.Alpha(tint, 155));
            draw.Center(label, new(rect.Center.X, rect.Top + 4), 17, tint);
            berthRangePresented = true;
            break;
        }
    }

    private static int GapToBerthRing(float distance) => Math.Max(0, (int)MathF.Ceiling(distance - Campaign.BerthRadius));

    private bool BerthMarkerOnscreen(Vector2 point) =>
        point.X is >= 4 and < Width - 4 && point.Y >= FlightSafe.Top + 4 && point.Y < FlightSafe.Bottom - 4;

    private void DrawStationCallout(Sector sector)
    {
        if (sector.Port is not { } port) return;
        var radius = StationRadius(port);
        var position = Project(Numerics.Zero);
        if (!FlightSafe.Contains(position.ToPoint())) return;
        var compact = !ExpandedCommands && !campaign.Flagship.Docked && !ShowDockAction(campaign.Flagship, sector);
        ReadOnlySpan<Vector2> sides = [new(1, 0), new(-1, 0), new(0, 1)];
        var name = PortName(sector.Id);
        var range = campaign.Flagship.Position.Length();
        var width = Math.Max(204, (int)MathF.Ceiling(draw.Display.Measure(name, 23)) + 51);
        foreach (var offset in sides)
        {
            var height = compact ? 52 : 70;
            var extent = offset.X == 0 ? height / 2f : width / 2f;
            var center = position + offset * (radius * FlightZoom + extent + 35);
            var card = new Rectangle((int)center.X - width / 2, (int)center.Y - height / 2, width, height);
            var aim = position + offset * (radius * FlightZoom + 2);
            if (!FlightSafe.Contains(aim.ToPoint()) || !Reserve(card, 7)) continue;
            var tint = Procedural.Banners[(int)port.Owner];
            var edge = center - offset * extent;
            if (Vector2.Dot(edge - aim, offset) > 16f)
            {
                draw.Line(aim + offset * 4, edge, Ink.Alpha(tint, 159));
                draw.Circle(aim, 3, tint, 1.3f, 12);
            }
            draw.Rect(card.X, card.Y, card.Width, card.Height, Instrument);
            draw.Rect(card.X, card.Y, 2, card.Height, tint);
            Glyph(port.Owner, new(card.Left + 20, card.Top + 18), 7, tint);
            draw.Head(name, card.Left + 35, card.Top + 3, 23, Ink.Text);
            DrawTrimmed($"DIST {range:0} U", card.Left + 35, card.Top + 28, width - 42, 17, tint);
            if (!compact) DrawTrimmed($"BERTH {port.Level} · {port.Integrity}/{port.MaximumIntegrity}", card.Left + 15, card.Top + 50, width - 30, 13, Ink.Dim);
            break;
        }
    }

    private void DrawShipModel(Ship ship, bool player)
    {
        var position = X(ship.Position);
        var aim = X(Campaign.Unit(ship.Heading));
        var tint = Procedural.Banners[(int)ship.Banner];
        var size = player ? FlagshipHullScale(ship) : Campaign.ShipRadius(ship) * 2.7f;
        if (!player && ShowsHullGlyph(ship, size))
        {
            DrawHullGlyph(ship, position, aim, tint);
            return;
        }
        if (!ship.Docked && !ship.Lost(HullSection.Engines) && (!compressedContacts || player) && ClearFlightBounds(ship.Position, size * 1.56f))
            DrawDrive(ship, position, aim, size, Procedural.Pigment(ship.Fit.Paintwork.Trail, tint), player);
        DrawShipAssembly(ship, position, size, ship.Heading, player || !compressedContacts,
            sectorLight: player || !compressedContacts ? campaign.Spec(ship.Sector).Biome : null, live: true);
        if (player && ship is { Banner: Banner.Freehold, Hull: Hull.Rig } && !ship.Fit.Frame.Layout.Custom)
            DrawWorkLamps(ship, position, size);
        if (ship.ShieldDelay > 164 && ship.Shield > 0 && (!compressedContacts || player))
        {
            var alpha = Math.Min(settings.LowFlash || settings.FieldLegibility ? 58 : 170, (ship.ShieldDelay - 164) * 5);
            var energy = Ink.Alpha(Ink.Mix(Cyan, tint, .24f), alpha);
            if (ship.Fit.Frame.Layout.Custom)
                draw.Circle(position, size * .57f, energy, 2, 24);
            else
            {
                var hull = art.Model(ship);
                draw.Sprite(art.HullRim(hull).Shield(GraphicsDevice), position, size * 1.09f, size * 1.09f, ship.Heading, energy);
            }
        }
        if (player)
        {
            var across = new Vector2(-aim.Y, aim.X);
            draw.Circle(position, size * .63f, Ink.Alpha(tint, 113), 1.3f, 36);
            draw.Arc(position, size * .63f, ship.Heading - .56f, 1.12f, tint, 2);
            var carat = position + aim * (size * .83f);
            draw.Polyline([carat - aim * 7 + across * 6, carat, carat - aim * 7 - across * 6], Ink.Background, 5);
            draw.Polyline([carat - aim * 7 + across * 6, carat, carat - aim * 7 - across * 6], tint, 2);
        }
    }

    private void DrawShipAssembly(Ship ship, Vector2 center, float size, float heading, bool detail,
        bool engineering = false, Fitting? proposedFit = null, Biome? sectorLight = null, bool live = false)
    {
        if (ship.Fit.Frame.Layout.Custom)
            DrawModularHull(ship, center, size, heading);
        else
        {
            var texture = art.Model(ship);
            draw.Sprite(texture, center, size, size, heading, Color.White);
            if (sectorLight is { } biome && !engineering)
                DrawSectorRim(art.HullRim(texture), center, size, heading, biome, 50);
        }
        var axis = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var forward = axis * size;
        var across = new Vector2(-forward.Y, forward.X);
        if (!ship.Lost(HullSection.Engines)) DrawDriveHardware(ship, center, axis, size);
        var fit = proposedFit ?? ship.Fit;
        if (ship.Fit.Frame != default && !ship.Fit.Frame.Layout.Custom)
            DrawFramePlates(ship, center, forward, across, size);
        if (ship.Fit.Paintwork != default) DrawLivery(ship, center, forward, across, size);
        if (ship.Fit.Paintwork.Details != default)
            DrawHullDetails(ship, center, forward, across, size);
        if (ship.Banner == Banner.Freehold && campaign.WingCrest(ship.Id) is var crest && crest != Insignia.None)
            DrawBadge(crest, center + forward * .20f, forward, across, size, Ink.Amber);
        if (fit.Rigs != default)
        {
            if (fit.Rigs.Dorsal != RigKit.Empty)
                DrawUtilityMount(fit.Rigs.Dorsal, center, forward, across, size, fit.Rigs.DorsalOffline,
                    ship.Heat >= 60, ship, dorsal: true);
            if (!ship.Lost(HullSection.Port))
                DrawUtilityMount(fit.Rigs.Port, center, forward, -across, size, fit.Rigs.PortOffline, ship.Heat >= 60, ship);
            if (!ship.Lost(HullSection.Starboard))
                DrawUtilityMount(fit.Rigs.Starboard, center, forward, across, size, fit.Rigs.StarboardOffline, ship.Heat >= 60, ship);
        }
        DrawDeckEquipment(ship, fit, center, forward, across, size, heading, engineering);
        DrawShipWeapons(ship, fit, center, forward, across, size, detail, live);
    }

    private static HullSockets EquipmentSockets(Ship ship)
    {
        if (ship.Fit.Frame.Layout.Custom)
            return new(new(-.145f, -.126f), new(-.14f, .134f));
        return ship.Hull switch
        {
            Hull.Lighter or Hull.Hauler => new(new(-.14f, -.17f), new(-.14f, .145f)),
            Hull.Surveyor => new(new(-.11f, -.14f), new(-.14f, .15f)),
            _ => new(new(-.12f, -.195f), new(-.14f, .211f))
        };
    }

    private void DrawDeckEquipment(Ship ship, Fitting fit, Vector2 center, Vector2 forward, Vector2 across,
        float size, float heading, bool engineering)
    {
        var sockets = EquipmentSockets(ship);
        var trim = Procedural.Pigment(fit.Paintwork.Trim, Procedural.Banners[(int)ship.Banner]);
        Vector2 At(Vector2 point) => center + forward * point.X + across * point.Y;
        void Panel(DeckPart part, Vector2 point, float length, float width, Color color) =>
            draw.Sprite(art.ModularDeck, point, size * length, size * width, heading, color, Procedural.DeckRegion(part));
        void Arm(Vector2 point, float distance)
        {
            var root = point - across * distance;
            draw.Line(root, point, MountShadow, size * .066f);
            draw.Line(root, point, MountSteel, size * .043f);
            draw.Line(root - forward * .015f, point - forward * .015f, MountEdge, size * .009f);
        }

        if (fit.Scanner == Module.SurveyArray)
        {
            var mount = At(sockets.Scanner);
            var antenna = mount - across * .093f;
            Arm(mount, sockets.Scanner.Y + .046f);
            Arm(antenna, -.093f);
            Panel(DeckPart.Service, mount, .119f, .112f, Color.White);
            Panel(DeckPart.FramePlate, antenna, .180f, .062f, Color.White);
            for (var i = -1; i <= 1; i++)
            {
                var lens = antenna + forward * (i * .044f) - across * .016f;
                draw.Line(lens - forward * .016f, lens + forward * .016f, Ink.Mint, size * .013f);
            }
        }
        else
        {
            var sensor = At(new(-.12f, -.052f));
            Panel(DeckPart.FramePlate, sensor, .087f, .039f, Color.White);
            draw.Line(sensor - forward * .026f, sensor + forward * .026f, Ink.Mint, size * .011f);
        }
        if (fit.Hold != Module.Rack || ship.Cargo.Total > ship.Capacity / 2)
        {
            var rack = At(sockets.Cargo);
            Arm(rack - forward * .064f, sockets.Cargo.Y - .055f);
            Arm(rack + forward * .064f, sockets.Cargo.Y - .055f);
            Panel(fit.Hold == Module.ShieldedRack ? DeckPart.Armor : DeckPart.Cargo, rack, .265f, .114f, Color.White);
            draw.Line(rack - forward * .085f + across * .035f, rack + forward * .085f + across * .035f,
                trim, .012f * size);
        }
        if (!Catalog.Ship(ship.Hull).SupportsSlot(Slot.Plant) || !engineering && !fit.Plant.HasValue) return;
        var bay = At(PlantSocket);
        if (ship.Fit.Frame.Layout.Custom) Arm(bay, .110f);
        Panel(DeckPart.Service, bay, .159f, .115f, new Color(161, 174, 182));
        if (fit.Plant is not { } plant) return;
        for (var i = -1; i <= 1; i++)
        {
            var vat = bay + forward * (.047f * i);
            draw.Line(vat - across * .035f, vat + across * .035f, MountShadow, size * .044f);
            draw.Line(vat - across * .028f, vat + across * .028f, plant == Module.Fractionator ? Cyan : MountCopper, size * .032f);
            draw.Line(vat - across * .021f - forward * .006f, vat + across * .013f - forward * .006f,
                MountEdge, size * .008f);
        }
    }

    private enum SortieTask { Complete, Survey, Cut, Collect, Berth, Sell, Depart, FindExchange }

    private SortieTask SortieTaskFor(Ship ship, Sector sector)
    {
        var sold = campaign.State.Progress.Sold;
        if (sold >= Campaign.FirstSaleTons || compressedContacts) return SortieTask.Complete;
        var canSellHere = sector.Port is { } port && port.Has(Facility.Exchange) && campaign.Accessible(ship.Banner, sector.Id);
        if (canSellHere && ship.Payload > 0)
            canSellHere = HasSellableCargo(sector.Id, ship) ||
                ship.Packed.Total > 0 && Catalog.Materials.Any(material => ship.Packed[material] > 0 &&
                    campaign.QuoteBuyer(sector.Id, material, 1).ExecutableUnits > 0);
        if (ship.Docked)
            return ship.Payload == 0 ? SortieTask.Depart : canSellHere ? SortieTask.Sell : SortieTask.FindExchange;
        if (ship.Payload > 0 && (sold + ship.Payload >= Campaign.FirstSaleTons || ship.Cargo.Total == ship.Capacity))
            return canSellHere ? SortieTask.Berth : SortieTask.FindExchange;
        if (LooseSample(ship, sector) is not null) return SortieTask.Collect;
        return sector.Rocks.Any(rock => rock.Scanned) ? SortieTask.Cut : SortieTask.Survey;
    }

    private static Flotsam? LooseSample(Ship ship, Sector sector)
    {
        if (ship.Cargo.Total >= ship.Capacity) return null;
        var nearest = sector.Flotsam.Where(f => ship.Fit.CargoGear.Intake(ship, f.Material) > 0).MinBy(sample => Numerics.DistanceSquared(sample.Position, ship.Position));
        return nearest is not null && Numerics.DistanceSquared(nearest.Position, ship.Position) < 350 * 350 ? nearest : null;
    }

    private Rock? LessonRock(int lesson)
    {
        var ship = campaign.Flagship;
        if (lesson == 16 && campaign.AimedRock() is { Scanned: true } aimed) return aimed;
        if (lesson == 17 && campaign.NearbyCloud() is { } inside) return inside;
        // A fast fragment can outrun a pilot braking to skim. Prefer a steady
        // target, but keep a moving cloud available if it is the last one.
        return campaign.Local.Rocks.Where(r => r.Units > 0 && (lesson == 16 || r.Material == Material.Ice))
            .MinBy(r => (r.Body?.Velocity.LengthSquared() > Campaign.SkimSpeed * Campaign.SkimSpeed,
                Numerics.Distance(ship.Position, r.Position) - r.Bounds));
    }

    private Sector? NextBelt(int lesson) => campaign.State.Sectors.FirstOrDefault(s => campaign.Charted(s.Id) &&
        s.Rocks.Any(r => r.Units > 0 && (lesson == 16 || r.Material == Material.Ice)) &&
        campaign.FindLane(campaign.Flagship.Sector, s.Id, Banner.Freehold, false, out _, out _));

    private void DrawWaypoint(Ship ship, Sector sector, SortieTask sortie)
    {
        if (ClaimCourseInterrupted) return;
        if (constructionAnchor == sector.Id && sector.Port is null)
        {
            anchorRangePresented = DrawWaypointMarker(ship, Numerics.Zero, "ORBITAL ANCHOR", 16, true,
                Campaign.AnchorRange, showRangeAtTarget: true);
            return;
        }
        if (LockedGate(ship) is { } gate)
        {
            lockedGateCuePresented = DrawWaypointMarker(ship, gate, campaign.Spec(selectedJump).Name, 211, false,
                Campaign.JumpRadius, showRangeAtTarget: claimCourse is not null);
            DrawBearing(ship, gate, Numerics.DistanceSquared(ship.Position, gate) <= Campaign.JumpRadius * Campaign.JumpRadius ? Ink.Mint : Ink.Amber);
            return;
        }
        if (!ship.Docked && settings.GuidedCampaign && practice == null && FirstSaleComplete &&
            CurrentLesson() is var lesson && lesson is 16 or 17 && LessonRock(lesson) is { } target)
        {
            var cloud = lesson == 17 && target.Scanned;
            var point = cloud ? campaign.VaporCenter(target) : target.Position;
            if (cloud ? campaign.NearbyCloud() == null : campaign.AimedRock() != target)
                DrawBearing(ship, point, Ink.Amber, guide: true);
            var label = cloud ? "ICE VAPOR" : target.Scanned ? "CORE" : ScanAvailable(ship) ? $"{ScanKey} SURVEY" : "SURVEY";
            DrawWaypointMarker(ship, point, label, cloud ? Campaign.CloudRadius : target.Bounds, true,
                seam: cloud ? null : target);
            return;
        }
        if (sortie is SortieTask.Cut or SortieTask.Complete && ship.Cargo.Total < ship.Capacity &&
            sector.Rocks.Find(r => r.Priority) is { } marked)
        {
            DrawWaypointMarker(ship, marked.Position, $"PROBE #{marked.Id.Value}", marked.Bounds, true, seam: marked);
            return;
        }
        if (sortie == SortieTask.Survey)
        {
            var candidate = sector.Rocks.MinBy(rock => Numerics.DistanceSquared(ship.Position, rock.Position));
            if (candidate is not null)
            {
                DrawBearing(ship, candidate.Position, Ink.Amber, guide: true);
                DrawWaypointMarker(ship, candidate.Position, "SEAM", candidate.Radius, true);
            }
            return;
        }
        if (sortie == SortieTask.Cut)
        {
            var aimed = CutterTarget;
            var rock = aimed is { Scanned: true } ? aimed : GuidedSeam(ship, sector) ?? sector.Rocks.Where(rock => rock.Scanned)
                .MinBy(rock => Numerics.DistanceSquared(ship.Position, rock.Position));
            if (rock is not null)
            {
                if (ControllerApproach(sortie, ship) && mining is (MiningJob.WaitingForRange, 0))
                    DrawCutterBearing(ship);
                if (settings.GuidedCampaign && aimed == null)
                    DrawBearing(ship, rock.Position, Ink.Amber, guide: true);
                var label = aimed == rock ? "CUTTER ON SEAM" : "SURVEYED SEAM";
                DrawWaypointMarker(ship, rock.Position, label, rock.Bounds, true, seam: rock);
            }
            return;
        }
        if (sortie == SortieTask.Collect)
        {
            if (LooseSample(ship, sector) is { } sample)
                DrawWaypointMarker(ship, sample.Position, "LOOSE ORE", 18, true);
            return;
        }
        if (sortie == SortieTask.Berth)
        {
            if (berthRangePresented) sortieTargetPresented = true;
            else DrawWaypointMarker(ship, Numerics.Zero, "BERTH RING", Campaign.BerthRadius, !berthCuePresented,
                Campaign.BerthRadius, rangeBeforeLabel: true);
            return;
        }
        if (sortie == SortieTask.FindExchange && settings.OnboardingEnabled && !ship.Docked &&
            campaign.FindOpeningSaleLead() is { Hops: > 0 } lead)
        {
            var next = campaign.GatePosition(ship.Sector, lead.NextHop);
            DrawWaypointMarker(ship, next, $"EXCHANGE VIA {campaign.Spec(lead.NextHop).Mark}", 211, true,
                Campaign.JumpRadius, showRangeAtTarget: true);
            return;
        }
        if (sortie != SortieTask.Complete) return;
        if (sector.Port is not null && !berthCuePresented && !berthRangePresented)
            DrawWaypointMarker(ship, Numerics.Zero, "BERTH RING", Campaign.BerthRadius, true, Campaign.BerthRadius,
                rangeBeforeLabel: true);
        else if (sector.Port is not null && ship.Position.LengthSquared() > 670 * 670)
            DrawWaypointMarker(ship, Numerics.Zero, "ANCHOR", 212, false);
        else if (selectedJump != sector.Id && campaign.CanPilotJump(sector.Id, selectedJump))
            DrawWaypointMarker(ship, campaign.GatePosition(sector.Id, selectedJump), campaign.Spec(selectedJump).Mark, 211, false);
    }

    // The gold arrow points to the rock. The dashes show the fixed cutter's centre line
    // only while the rock is close enough but no cutter ray actually hits a face.
    private void DrawCutterBearing(Ship ship)
    {
        var forward = new Numerics(MathF.Cos(ship.Heading), MathF.Sin(ship.Heading));
        var origin = Project(ship.Position + forward * 13);
        var end = Project(ship.Position + forward * (13 + ship.Fit.Tune.Reach(ship.Fit.Beam)));
        var length = Math.Min(105, Vector2.Distance(origin, end));
        if (length < 8) return;
        var axis = Vector2.Normalize(end - origin);
        for (var d = 0; d + 7 <= length; d += 14)
        {
            var a = origin + axis * d;
            var b = a + axis * 7;
            draw.Line(a, b, Ink.Background, 4);
            draw.Line(a, b, Ink.Text, 2);
        }
    }

    private void DrawBearing(Ship ship, Numerics target, Color tint, bool guide = false)
    {
        var origin = Project(ship.Position);
        var offset = Project(target) - origin;
        var distance = offset.Length();
        if (!(distance > 20)) return;
        var direction = offset / distance;
        var point = origin + direction * 101;
        if (!Reserve(Around(point, 23), 3))
        {
            // The cockpit reserves the area around the pilot for its own instruments.
            // Keep the seam bearing on that ring even when a station occupies the approach.
            if (!guide) return;
            point = origin + direction * 75;
            if (!FlightSafe.Contains(Around(point, 17))) return;
        }
        var cross = new Vector2(-direction.Y, direction.X);
        var ahead = point + direction * 9;
        var back = point - direction * 10;
        draw.Line(back - cross * 9, ahead, Ink.Background, 5);
        draw.Line(back + cross * 9, ahead, Ink.Background, 5);
        draw.Line(back - cross * 9, ahead, tint, 2.5f);
        draw.Line(back + cross * 9, ahead, tint, 2.5f);
        draw.Line(back, point, tint, 2);
        if (guide)
        {
            var tail = back - direction * 17;
            draw.Line(tail, ahead, Ink.Background, 7);
            draw.Line(tail, ahead, tint, 3.5f);
            draw.Line(back - cross * 9, ahead, tint, 4);
            draw.Line(back + cross * 9, ahead, tint, 4);
        }
    }

    private Numerics? LockedGate(Ship ship) => laneLocked && !ship.Docked && campaign.CanPilotJump(ship.Sector, selectedJump)
        ? campaign.GatePosition(ship.Sector, selectedJump) : null;

    private bool DrawWaypointMarker(Ship ship, Numerics target, string label, float targetRadius, bool markVisible,
        float arrivalRadius = 0, Rock? seam = null, bool showRangeAtTarget = false, bool rangeBeforeLabel = false)
    {
        ProbeWaypoint(label, target, markVisible || showRangeAtTarget);
        var pt = Project(target);
        // At close range the whole survey bracket may not fit. Keep the
        // centre unobscured so the pilot can see the fracture propagation.
        if (seam != null && targetRadius * FlightZoom > FlightSafe.Height * .30f && FlightSafe.Contains(pt))
        {
            sortieTargetPresented = true;
            return true;
        }
        var visible = (markVisible || showRangeAtTarget) && ClearFlightBounds(target, targetRadius * 1.24f + 8);
        var radius = (targetRadius * 1.24f + 6) * FlightZoom;
        if (visible && markVisible)
        {
            var aligned = seam is not null && ActiveTool != 4 && CutterTarget == seam;
            var bracket = aligned && !CutterBlocked ? Ink.Mint : Ink.Amber;
            ReadOnlySpan<Vector2> corners = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
            foreach (var corner in corners)
            {
                var edge = pt + corner * radius;
                var arm = MathF.Min(aligned ? 18 : 11, radius / 2);
                if (aligned)
                {
                    draw.Line(edge, edge - new Vector2(corner.X * arm, 0), Ink.Background, 6);
                    draw.Line(edge, edge - new Vector2(0, corner.Y * arm), Ink.Background, 6);
                }
                draw.Line(edge, edge - new Vector2(corner.X * arm, 0), bracket, aligned ? 3 : 1.6f);
                draw.Line(edge, edge - new Vector2(0, corner.Y * arm), bracket, aligned ? 3 : 1.6f);
            }
            if (seam is { Scanned: true })
            {
                if (aligned) DrawSeamTelemetry(pt, radius, seam, bracket);
                var artColor = Procedural.Materials[(int)seam.Material];
                DrawMark(CommodityMarks[(int)seam.Material], pt + new Vector2(-radius + 9, -radius + 8), 6, artColor);
                if (seam.TraceRemaining > 0)
                    DrawMark(Mark.Relics, pt + new Vector2(radius - 9, -radius + 8), 5, Ink.Mint);
                var sweep = Campaign.SpallProgress(seam) * MathHelper.PiOver2;
                draw.Arc(pt, radius - 1, MathHelper.PiOver4, sweep, artColor, 2.3f, 14);
            }
            sortieTargetPresented = true;
            if (!showRangeAtTarget) return true;
        }
        if (!markVisible && !showRangeAtTarget && ClearFlightBounds(target, targetRadius)) return true;

        var origin = Project(ship.Position);
        var delta = pt - origin;
        if (!visible && delta.LengthSquared() < 1) return false;
        var direction = delta.LengthSquared() >= 1 ? Vector2.Normalize(delta) : new Vector2(0, -1);
        var distance = Numerics.Distance(target, ship.Position);
        var range = arrivalRadius > 0 ? MathF.Max(0, MathF.Ceiling(distance - arrivalRadius)) : distance;
        var labelText = rangeBeforeLabel ? $"{range:0} U TO {label}" :
            showRangeAtTarget ? $"{label} · {range:0} U" : $"{label} {range:0} u";
        var emphasized = !visible && (settings.FieldLegibility || markVisible || LockedGate(ship) != null && !CombatInterrupt(ship));
        var labelSize = emphasized ? 20 : 15;
        var textLeft = emphasized ? 38 : 29;
        var cueHeight = emphasized ? 46 : 33;
        var width = Math.Min(FlightSafe.Width - 28, (int)MathF.Ceiling(draw.Mono.Measure(labelText, labelSize)) + textLeft + 10);
        var margin = new Vector2(width / 2f + 10, 27);
        var min = new Vector2(FlightSafe.Left, FlightSafe.Top) + margin;
        var max = new Vector2(FlightSafe.Right, FlightSafe.Bottom) - margin;
        var pin = visible ? pt : Vector2.Clamp(origin + direction * 500, min, max);
        var edgeOffset = radius + 28;
        var nearX = Math.Clamp(pt.X, FlightSafe.Left + width / 2f, FlightSafe.Right - width / 2f) - pt.X;
        var across = new Vector2(-direction.Y, direction.X);
        ReadOnlySpan<Vector2> shifts = visible
            ? [new(nearX, -edgeOffset), new(nearX, edgeOffset), new(-width / 2f - edgeOffset, 0), new(width / 2f + edgeOffset, 0)]
            : [Vector2.Zero, -across * 52, across * 52, -direction * 116, direction * 116,
                -across * 104, across * 104, -direction * 220, -direction * 220 - across * 52, -direction * 220 + across * 52];
        foreach (var shift in shifts)
        {
            var at = visible ? pin + shift : Vector2.Clamp(pin + shift, min, max);
            var box = new Rectangle((int)at.X - width / 2, (int)at.Y - cueHeight / 2, width, cueHeight);
            if (!Reserve(box, 8)) continue;
            if (visible)
            {
                var edge = Vector2.Clamp(pt, new(box.Left, box.Top), new(box.Right, box.Bottom));
                var marker = pt + Vector2.Normalize(edge - pt) * radius;
                draw.Line(marker, edge, Ink.Alpha(Ink.Amber, 140), 1.25f);
            }
            draw.Rect(box.X, box.Y, box.Width, box.Height, Instrument);
            draw.Rect(box.X, box.Y, 2, box.Height, Ink.Amber);
            var tip = new Vector2(box.Left + (emphasized ? 22 : 15), box.Center.Y);
            var normal = new Vector2(-direction.Y, direction.X);
            var arm = emphasized ? 10 : 7;
            var half = emphasized ? 7 : 5;
            var stroke = emphasized ? 2.8f : 1.65f;
            draw.Line(tip - direction * arm + normal * half, tip, Ink.Amber, stroke);
            draw.Line(tip - direction * arm - normal * half, tip, Ink.Amber, stroke);
            DrawTrimmed(labelText, box.Left + textLeft, box.Center.Y - labelSize * draw.UiScale / 2,
                box.Width - textLeft - 7, labelSize, emphasized ? Ink.Text : Ink.Amber);
            sortieTargetPresented = markVisible;
            return true;
        }
        return false;
    }

    private static readonly float ThermalRedline = (Enumerable.Range(0, 101)
        .First(heat => FlightPerformance.ThrustOutput(heat) < 1f) - 1) / 100f;

    private bool ControllerApproach(SortieTask task, Ship ship) =>
        controllerActive && settings.OnboardingEnabled && !FirstSaleComplete && practice == null &&
        task == SortieTask.Cut && mining?.Job == MiningJob.WaitingForRange && !CutterBlocked &&
        !CombatInterrupt(ship) && ActiveTool == 0 && !ExpandedCommands && !showHelm;

    private void DrawCockpit()
    {
        var ship = campaign.Flagship;
        var sector = campaign.Local;
        var detailed = ExpandedCommands || showHelm;
        var scoop = !GuidingReturn && campaign.State.PulseTarget == null ? SkimTarget() : null;
        var task = SortieTaskFor(ship, sector);
        var dockAction = ShowDockAction(ship, sector);
        var gateTarget = LockedGate(ship);
        var freeFlight = gateTarget == null && !dockAction && constructionAnchor != sector.Id;
        var core = CutterTarget is { Scanned: true } aimed &&
            (campaign.State.PulseTarget != null || freeFlight && task is SortieTask.Cut or SortieTask.Complete)
            ? aimed : null;
        var survey = freeFlight && scoop == null && core == null && task == SortieTask.Survey &&
            !compressedContacts && !CombatInterrupt(ship);
        if (detailed) DrawDetailedInstruments(ship, sector);
        else DrawFlightDials(ship, sector);
        draw.Rect(997, 733, 411, 138, Instrument);
        draw.Rect(997, 733, 3, 138, CutterBlocked ? Ink.Amber : Cyan);
        var workDial = core != null && mining?.Job == MiningJob.Extracting &&
            ship.Heat < 80 && !detailed && !GuidingReturn && campaign.State.PulseTarget == null &&
            (controllerActive || settings.OnboardingEnabled && !FirstSaleComplete) &&
            !(core.AnchorCell != null && core.NotchTicks >= Campaign.SplitTicks / 2);
        if (!workDial && scoop == null && (!GuidingReturn || ship.Cargo.Total >= ship.Capacity)) DrawMiningJobStrip(ship);
        var output = FlightPerformance.ThrustOutput(ship.Heat);
        if (output < .995f)
        {
            var warning = new Rectangle(750, 841, 209, 23);
            CutFill(warning, 5, Ink.Red);
            DrawMark(Mark.Warning, new(764, 852), 7, Ink.Background);
            draw.Text($"THRUST LIMITED  {output:0%}", 781, 845, 14, Ink.Background);
        }

        // The strip under the shield gauge shows one thing: a subsystem fault, then a brownout, then overheat.
        if (ship.Fault != Subsystem.None) DrawFaultReadout(ship);
        else if (DrawPowerWarning(ship)) { }
        else if (ship.OverheatMask != 0 || ship.RepairPaste > 0)
            draw.Text($"OVH {Convert.ToString(ship.OverheatMask, 2)}  PASTE {ship.RepairPaste}", 503, 843, 11, ship.OverheatMask != 0 ? Ink.Red : Ink.Dim);

        if (scoop is { } cloud && freeFlight) DrawScoop(ship, cloud);
        else if (workDial) DrawExtractionDial(core!);
        else if (core != null) DrawCoreReadout(core);
        else if (gateTarget is { } gate) DrawGateCard(ship, gate);
        else if (dockAction) DrawDockAction(ship, sector);
        else if (constructionAnchor == sector.Id && campaign.AssessAnchor(sector.Id) is { } anchor) DrawAnchorCard(ship, anchor);
        else if (survey) DrawSurveyAction(ship, sector, detailed);
        else
        {
            var instruction = FlightInstruction(ship, sector);
            var topic = !CombatInterrupt(ship) && (task is SortieTask.Survey or SortieTask.Cut or SortieTask.Collect)
                ? $"FIRST SORTIE · {TonsToLoad} T TO LOAD"
                : instruction.Topic;
            if (ControllerApproach(task, ship))
            {
                Section($"LOAD {TonsToLoad} T MORE", 1015, 748, Ink.Amber, Mark.Mine);
                var missed = mining is (MiningJob.WaitingForRange, 0);
                var aimStick = settings.ShipRelativeMovement ? AimStick : MoveStick;
                var advice = missed ? $"{aimStick} turn until brackets go green" : MovementHint;
                draw.Head(missed ? "Line up the dashed sight" : instruction.Action, 1015, 773, 32, Ink.Text);
                draw.Center(advice, new(1201, 821), TextSizeInside(draw.Mono, advice, 17, 376, 20), Ink.Text);
                var cutting = missed ? $"{BrakeKey} brake · Hold {CutKey} when ready" : $"Follow gold arrow · Hold {CutKey} to cut";
                draw.Center(cutting, new(1201, 848), TextSizeInside(draw.Mono, cutting, 17, 376, 20), Cyan);
            }
            else
            {
                Section(topic, 1015, 750, Ink.Amber, Mark.Charter);
                draw.Head(instruction.Action, 1015, 777, 30, Ink.Text);
                DrawFlightHint(instruction.Hint);
            }
        }
        DrawRadioAlert(sector);
    }

    private string DriveMode(Ship ship) =>
        ship.Docked ? "BERTHED" : ship.VentTicks > 0 ? "VENT" : drifting ? "DRIFT" : ship.DriveOutput.Brake > 0 ? "BRAKE" :
            ship.DriveOutput.Boosting ? "BOOST" : ship.TravelTicks == Campaign.TravelSpool ? "TRAVEL" :
            ship.TravelTicks > 0 ? $"I {ship.TravelTicks * 100 / Campaign.TravelSpool}%" :
            ship.DriveOutput.Reverse > 0 ? "REVERSE" : ship.DriveOutput.Thrust > 0 ? "THRUST" :
            Math.Abs(ship.DriveOutput.Strafe) > .025f ? "STRAFE" : "COAST";

    private void DrawDetailedInstruments(Ship ship, Sector sector)
    {
        var tint = Procedural.Banners[(int)ship.Banner];
        Surface(new(32, 733, 953, 138));
        draw.Rect(230, 751, 1, 101, Ink.Line);
        DrawRadar(new(102, 802), sector, ship);
        draw.Text("SCOPE", 162, 760, 13, Cyan);
        draw.Head("2.6K", 162, 780, 23, Ink.Text);
        draw.Text("U RANGE", 162, 805, 10, Ink.Dim);
        if (!ship.Docked && !controllerActive)
        {
            var guide = Shortcut(Bind.HelpGuide);
            Keycap(guide, 160, 827, Cyan);
            if (KeyWidth(guide) <= 28) draw.Text("NAV", 190, 832, 13, Cyan);
        }

        var nameSize = Math.Clamp(31 * 126 / Math.Max(1, draw.Display.Measure(ship.Name, 31)), 19, 31);
        var fit = draw.Display.Fit(ship.Name, nameSize, 127);
        var callsign = fit == ship.Name.Length ? ship.Name : ship.Name[..Math.Max(0, fit - 2)] + "…";
        draw.Head(callsign, 253, 743, nameSize, Ink.Text);
        draw.Text(Trim(Catalog.Ship(ship.Hull).Name.ToUpperInvariant(), 122, 13), 254, 781, 13, tint);
        var mode = DriveMode(ship);
        if (!ship.Docked)
        {
            var assistKey = controllerActive ? "" : Shortcut(Bind.FlightAssist) + " ";
            DrawTrimmed($"{assistKey}{flightAssist.ToString().ToUpperInvariant()}", 321, 800, 63, 11, Cyan);
        }
        var modeTint = mode == "BRAKE" ? Ink.Amber : mode == "COAST" ? Ink.Dim : Ink.Mint;
        draw.Rect(254, 804, 6, 6, modeTint);
        draw.Text(mode, 267, 800, 12, modeTint);
        draw.Head($"{ship.Velocity.Length():000}", 253, 814, 34, Ink.Text);
        draw.Text("U/S", 328, 829, 12, Ink.Dim);
        DrawCompass(ship);
        var shed = Campaign.Suspended(ship);
        var powerKey = controllerActive ? "" : $"[{Shortcut(Bind.Power)}] ";
        draw.Text($"{powerKey}{ship.Fit.Tune.Power.ToString().ToUpperInvariant()}" +
            (shed == HeatGuard.Manual ? "" : $" · LIMIT {shed.ToString().ToUpperInvariant()}"), 253, 851, 11,
            shed == HeatGuard.Manual ? Ink.Mint : Ink.Red);
        draw.Rect(482, 754, 1, 94, Ink.Line);

        var hull = ship.HitPoints / ship.MaximumHull;
        var hullTint = hull < .30f || hudBump > .15f ? Ink.Red : hull < .65f ? Ink.Amber : Ink.Mint;
        Gauge("HULL", $"{ship.HitPoints:0}/{ship.MaximumHull}", 503, 751, hull, ImpactGaugeTint(ImpactOutcome.Hull, hullTint));
        Gauge("SHIELD", $"{ship.Shield:0}/{ship.MaximumShield}", 503, 805,
            ship.MaximumShield == 0 ? 0 : ship.Shield / ship.MaximumShield, ImpactGaugeTint(ImpactOutcome.Shield, Cyan));
        Gauge(ship.Packed.Total == 0 ? "HOLD" : $"HOLD +{ship.Packed.Total} V", $"{ship.Cargo.Total}/{ship.Capacity} T", 750, 751, 0, tint);
        DrawHoldBays(ship, 750, 771);
        DrawHeatGauge(ship, FlightPerformance.ThrustOutput(ship.Heat) < .995f, 750, 805);
        draw.Rect(750 + 209 * ThermalRedline, 822, 2, 17, Ink.Red);
    }

    private void DrawFlightHint(string hint)
    {
        const int width = 369;
        // Keep each key beside its action, including long bindings and enlarged text.
        var split = hint.LastIndexOf(" · ", StringComparison.Ordinal);
        if (split > 0 && draw.Mono.Measure(hint, 16) > width)
        {
            Line(hint[..split], 815);
            Line(hint[(split + 3)..], 839);
        }
        else Line(hint, 819);

        void Line(string text, int y) =>
            draw.Text(text, 1015, y, TextSizeInside(draw.Mono, text, 16, width, 21), Ink.Text);
    }

    private static int CompassDegrees(int degrees) => (degrees % 360 + 360) % 360;

    private void DrawAnchorCard(Ship ship, AnchorApproach anchor)
    {
        var bearing = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(MathF.Atan2(-ship.Position.Y, -ship.Position.X))));
        Section("CONSTRUCTION ANCHOR", 1015, 749, Cyan, Mark.Found);
        draw.Head("Deploy an orbital", 1015, 771, 28, Ink.Text);
        if (!anchor.InRange) draw.Right($"BRG {bearing:000} DEG", 1381, 776, 13, Cyan);
        draw.Text(anchor.InRange ? "WITHIN RANGE" : $"{anchor.Distance - Campaign.AnchorRange} U TO LIMIT",
            1015, 802, 13, anchor.InRange ? Ink.Mint : Ink.Amber);
        draw.Right($"DRIFT {anchor.Speed}/{Campaign.AnchorSpeed} U/S MAX", 1380, 802, 13,
            anchor.BelowSpeedLimit ? Ink.Mint : Ink.Amber);
        var label = anchor.Ready ? "OPEN FACILITIES" : !anchor.InRange ? "APPROACH ANCHOR" : "BRAKE AT ANCHOR";
        Control(new(1040, 826, 340, 30), label, OpenLocalStation, anchor.Ready, style: ControlStyle.Primary,
            glyph: Mark.Found, shortcut: anchor.Ready ? StationKey : null, yHitOffset: FlightHudOffset,
            disabledReason: anchor.Ready ? null : !anchor.InRange
                ? $"Approach within {Campaign.AnchorRange} u of the anchor."
                : $"Brake below {Campaign.AnchorSpeed} u/s to open local facilities.");
    }

    private void DrawCompass(Ship ship)
    {
        var center = new Vector2(427, 794);
        var speed = ship.Velocity.Length();
        var normal = Campaign.DescribeFlight(ship.Hull, ship.Fit, ship.Payload).MaximumSpeed;
        const float start = MathF.PI * .75f;
        const float span = MathF.PI * 1.5f;
        draw.Circle(center, 33, Ink.Background, 5);
        draw.Arc(center, 40, start, span, Ink.BorderBright, 4);
        draw.Arc(center, 40, start, span * Math.Min(1, speed / normal), speed > normal ? Ink.Amber : Cyan, 4);
        draw.Arc(center, 46, start, span * Math.Min(1, Campaign.MaximumDockSpeed / normal), Ink.Mint, 2, 20);
        for (var i = 0; i < 24; i++)
        {
            var axis = X(Campaign.Unit(i * MathHelper.Pi / 12));
            var major = i % 6 == 0;
            draw.Line(center + axis * (major ? 23 : 29), center + axis * 33, major ? Ink.Text : Ink.BorderBright, 2);
        }
        var bow = X(Campaign.Unit(ship.Heading));
        var across = new Vector2(-bow.Y, bow.X);
        draw.Polyline([center - bow * 11 - across * 10, center + bow * 18, center - bow * 11 + across * 10, center],
            Ink.Amber, 2, closed: true);
        if (speed > 1)
            draw.Circle(center + X(ship.Velocity) / speed * 24, 3, Cyan, 3, 12);
        var heading = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(ship.Heading)));
        draw.Center($"HDG {heading:000}", new(center.X, 840), 14, Ink.Text);
    }

    private void DrawGateCard(Ship ship, Numerics gate)
    {
        if (ClaimCourseInterrupted && claimCourse is { } blocked)
        {
            Section("CLAIM COURSE INTERRUPTED", 1015, 749, Ink.Amber, Mark.Warning);
            draw.Head(campaign.Spec(blocked.Destination).Name, 1015, 771, 28, Ink.Text);
            var reason = campaign.At(blocked.Destination).Port is { } port
                ? $"{Catalog.Faction(port.Owner).ShortName.ToUpperInvariant()} PORT OCCUPIES THE ANCHOR"
                : "ANCHOR NO LONGER AVAILABLE";
            DrawTrimmed(reason, 1015, 800, 365, 13, Ink.Amber);
            Control(DockControl, "REVIEW CLAIM", () => UpdateClaimCourse(blocked.Destination),
                style: ControlStyle.Primary, glyph: Mark.Atlas, shortcut: "P", yHitOffset: FlightHudOffset);
            return;
        }
        var target = campaign.Spec(selectedJump);
        var direction = gate - ship.Position;
        var remaining = Math.Max(0, MathF.Ceiling(direction.Length() - Campaign.JumpRadius));
        var bearing = ((int)MathF.Round(MathF.Atan2(direction.Y, direction.X) * 180 / MathF.PI) + 360) % 360;
        var ready = remaining == 0 && ship.JumpCooldown <= 0;
        var subject = claimCourse is { } course
            ? $"TO {campaign.Spec(course.Destination).Name.ToUpperInvariant()} · {course.Hops} {(course.Hops == 1 ? "HOP" : "HOPS")}"
            : $"{(campaign.HasJumpGateLink(ship.Sector, selectedJump) ? "PAIRED JUMP GATE" : "LOCKED GATE")} · {target.Mark}";
        if (CombatInterrupt(ship))
            Section("EVASION  /  GATE", 1015, 749, Ink.Red, Mark.Transit);
        else Section(Trim(subject, 333, 14), 1015, 749, Cyan, Mark.Relay);
        draw.Head(target.Name, 1015, 771, 28, Ink.Text);
        draw.Right($"BRG {bearing:000} DEG", 1381, 776, 13, Ink.Dim);
        Segments(1015, 807, 365, 4, 1 - remaining / 2200f, Cyan, 20);
        var label = remaining > 0 ? $"{remaining:0} U TO JUMP ENVELOPE" :
            ship.JumpCooldown > 0 ? $"CHARGING · {ship.JumpCooldown * Campaign.StepTime:0.0} S" : "JUMP READY [J]";
        var canDock = ship.Position.LengthSquared() <= Campaign.BerthRadius * Campaign.BerthRadius &&
            ship.Velocity.LengthSquared() <= Campaign.MaximumDockSpeed * Campaign.MaximumDockSpeed &&
            campaign.Accessible(ship.Banner, ship.Sector);
        var gateAction = DockControl;
        if (canDock)
        {
            gateAction.Width = 186;
            Control(new(DockControl.Right - 144, DockControl.Y, 144, DockControl.Height), "LOCAL DOCK", ToggleHelmBerth,
                shortcut: controllerActive ? FlightKey(Buttons.A) : Shortcut(Bind.Dock), yHitOffset: FlightHudOffset);
        }
        Control(gateAction, label, () => JumpFromHelm(), ready, style: ControlStyle.Primary, glyph: Mark.Transit, tint: Cyan,
            visible: ready ? "JUMP READY" : canDock && remaining > 0 ? $"{remaining:0} U TO JUMP" : null,
            shortcut: ready ? controllerActive ? FlightKey(Buttons.B) : Shortcut(Bind.Jump) : null, yHitOffset: FlightHudOffset,
            disabledReason: ready ? null : remaining > 0 ? $"{remaining:0} u to the jump envelope." : $"Jump drive ready in {ship.JumpCooldown * Campaign.StepTime:0.0} s.");
    }

    private void DrawDockAction(Ship ship, Sector sector)
    {
        var port = sector.Port;
        var tint = port is null ? Ink.Amber : Procedural.Banners[(int)port.Owner];
        if (port is not null) Glyph(port.Owner, new(1024, 759), 8, tint);
        draw.Text(ship.Docked ? "BERTH SECURE" : "BERTH CONTROL", 1041, 751, 13, tint);
        draw.Head(PortName(sector.Id), 1015, 771, 28, Ink.Text);
        if (port is not null)
        {
            draw.Right($"INTEGRITY {port.Integrity:0}", 1381, 751, 12, Ink.Dim);
            if (ship.Docked) Segments(1287, 776, 94, 5, port.Integrity / (float)port.MaximumIntegrity, tint, 9);
        }
        if (!ship.Docked)
        {
            var distance = ship.Position.Length();
            var speed = ship.Velocity.Length();
            var inRange = distance <= Campaign.BerthRadius;
            if (!inRange)
            {
                var bearing = ((int)MathF.Round(MathHelper.ToDegrees(MathF.Atan2(-ship.Position.Y, -ship.Position.X))) + 360) % 360;
                draw.Right($"BRG {bearing:000} DEG", 1380, 774, 14, tint);
            }
            draw.Text(inRange ? "IN BERTH RING" : $"{GapToBerthRing(distance)} U TO BERTH RING",
                1015, 795, 13, inRange ? Ink.Mint : Ink.Amber);
            draw.Right($"DRIFT {MathF.Ceiling(speed):0}/{Campaign.MaximumDockSpeed} U/S MAX", 1380, 795, 13,
                speed > Campaign.MaximumDockSpeed ? Ink.Amber : Ink.Mint);
        }
        if (ship.Docked)
        {
            draw.Right($"{DockKey} · DEPART", 1380, 795, 13, Ink.Text);
            Control(DockControl, "OPEN STATION SERVICES", OpenLocalStation,
                style: ControlStyle.Primary, glyph: Mark.Station, tint: tint, yHitOffset: FlightHudOffset,
                shortcut: StationKey);
        }
        else
        {
            var inRing = ship.Position.LengthSquared() <= Campaign.BerthRadius * Campaign.BerthRadius;
            var slowEnough = ship.Velocity.LengthSquared() <= Campaign.MaximumDockSpeed * Campaign.MaximumDockSpeed;
            var accessible = campaign.Accessible(ship.Banner, sector.Id);
            var canDock = inRing && slowEnough && accessible;
            var label = !accessible ? "BERTH CLOSED" : !inRing && !slowEnough ? "CLOSE AND BRAKE" :
                !inRing ? "APPROACH BERTH RING" : !slowEnough ? "SLOW FOR CLEARANCE" : "REQUEST DOCK";
            var box = accessible && !canDock ? new Rectangle(1015, 816, 365, 27) : DockControl;
            var dockReason = !accessible ? "Dock access denied for your banner." :
                !inRing ? $"Close within {Campaign.BerthRadius} u of the berth ring." :
                !slowEnough ? $"Brake below {Campaign.MaximumDockSpeed:0} u/s to dock." : null;
            Control(box, label, ToggleHelmBerth, canDock, style: ControlStyle.Primary, glyph: Mark.Station,
                tint: tint, shortcut: canDock ? DockKey : null, yHitOffset: FlightHudOffset, disabledReason: dockReason);
            if (accessible && !canDock) DrawTrimmed(MovementHint, 1015, 847, 365, 13, Ink.Text);
        }
    }

    private bool outlinerOpen = true;

    private void DrawOutliner()
    {
        var snap = campaign.GetOutlinerSnapshot();
        if (snap.Squadrons.Count == 0 && snap.Ships.Count == 0 && snap.Relays.Count <= 1) return;
        var x = 1144;
        var y = CommandAlertBottom;
        var w = 264;
        if (!outlinerOpen)
        {
            Button(new(x + w - 122, y, 122, 26), "OUTLINER [+]", () => outlinerOpen = true, true, false);
            return;
        }
        var rows = Math.Min(snap.Squadrons.Count, 3) + Math.Min(snap.Ships.Count, 4) + Math.Min(snap.Relays.Count, 3);
        var h = 44 + rows * 20 + (snap.Squadrons.Count > 0 ? 18 : 0) + (snap.Ships.Count > 0 ? 18 : 0) + (snap.Relays.Count > 0 ? 18 : 0);
        RectPanel(new(x, y, w, h));
        draw.Rect(x + 1, y + 1, w - 2, 2, Ink.Alpha(Ink.Amber, 120));
        draw.Text("OUTLINER", x + 12, y + 8, 13, Ink.Amber);
        Button(new(x + w - 42, y + 4, 34, 22), "[-]", () => outlinerOpen = false, true, false);
        var cy = y + 32;
        if (snap.Squadrons.Count > 0)
        {
            draw.SectionRule(x + 12, cy, w - 24, "SQUADRONS", Ink.Cyan);
            cy += 16;
            for (var i = 0; i < Math.Min(snap.Squadrons.Count, 3); i++)
            {
                var sq = snap.Squadrons[i];
                var q = sq.Queued > 0 ? $" +{sq.Queued}" : "";
                draw.Text($"{sq.Name}", x + 12, cy, 12, Ink.Text);
                draw.Right($"{sq.ActiveMembers}/{sq.TargetCount}{q}", x + w - 12, cy, 12, sq.ActiveMembers < sq.TargetCount ? Ink.Amber : Ink.Mint);
                cy += 20;
            }
        }
        if (snap.Ships.Count > 0)
        {
            draw.SectionRule(x + 12, cy, w - 24, "FLEET", Ink.Amber);
            cy += 16;
            for (var i = 0; i < Math.Min(snap.Ships.Count, 4); i++)
            {
                var sh = snap.Ships[i];
                draw.Text($"{sh.Name}", x + 12, cy, 12, sh.NeedsAttention ? Ink.Red : Ink.Text);
                draw.Right(sh.Duty.ToString().ToUpperInvariant(), x + w - 12, cy, 11, Ink.Dim);
                cy += 20;
            }
        }
        if (snap.Relays.Count > 0)
        {
            draw.SectionRule(x + 12, cy, w - 24, "RELAYS", Ink.Mint);
            cy += 16;
            for (var i = 0; i < Math.Min(snap.Relays.Count, 3); i++)
            {
                var r = snap.Relays[i];
                draw.Text(r.Name, x + 12, cy, 12, r.Critical ? Ink.Red : Ink.Text);
                draw.Right($"{r.SupplySeconds}s", x + w - 12, cy, 12, r.Critical ? Ink.Red : Ink.Mint);
                cy += 20;
            }
        }
    }

    private void DrawRadioAlert(Sector sector)
    {
        if (campaign.HasCriticalRelayReserve(sector.Id) && sector.Port is { } port)
        {
            var status = port.SupplySeconds > 0 ? $"relay has {port.SupplySeconds}s of reserve" : "relay is offline";
            DrawRadioLine("RELAY", $"{campaign.Spec(sector.Id).Name} {status}. Deliver flux cells to its depot.");
        }
    }

    private void DrawRadioLine(string label, string message)
    {
        var tint = label == "RELAY" ? Ink.Amber : Ink.Red;
        CutFill(new(32, 874, 1376, 25), 6, Instrument);
        draw.Rect(33, 875, 3, 16, tint);
        DrawMark(Mark.Radio, new(49, 885), 6, tint);
        draw.Text(label, 64, 877, 13, tint);
        DrawTrimmed(message, 125, 876, 1253, 15, Ink.Text);
    }

    private (string Topic, string Action, string Hint) FlightInstruction(Ship ship, Sector sector)
    {
        if (LockedGate(ship) is { } gate)
        {
            var direction = gate - ship.Position;
            var bearing = ((int)MathF.Round(MathF.Atan2(direction.Y, direction.X) * 180 / MathF.PI) + 360) % 360;
            var remaining = MathF.Ceiling(direction.Length() - Campaign.JumpRadius);
            var hint = remaining > 0 ? $"{remaining:0} U TO GATE · BEARING {bearing:000}" : "IN RANGE · J JUMPS";
            return ("LOCKED GATE", campaign.Spec(selectedJump).Name, hint);
        }
        if (CombatInterrupt(ship)) return ("COMBAT", "Gun offline", "Evade until the mount recovers");
        if (compressedContacts) return ("TACTICAL VIEW", "Fleet contacts", "Wheel up for local detail · TAB atlas");
        var atlas = controllerActive ? PadLabel(Buttons.Back) : Shortcut(Bind.Atlas);
        return SortieTaskFor(ship, sector) switch
        {
            SortieTask.Survey => ("FIRST SORTIE", "Scan nearby rocks", $"{ScanKey} · Survey nearby rocks"),
            SortieTask.Cut when mining?.Job == MiningJob.Survey => ("PULSE", "Survey the seam", $"{ScanKey} · Scan before pulsing"),
            SortieTask.Cut when CutterBlocked => ("CUTTER", CutterLabel, CutterAdvice),
            SortieTask.Cut when ActiveTool == 4 => ("SKIM", "Find a fuel ice cloud", MovementHint),
            SortieTask.Cut when mining is (MiningJob.WaitingForRange, var gap) =>
                ("FIRST SORTIE", gap > 0 ? $"Move {gap} u closer" : "Aim at solid rock", MovementHint),
            SortieTask.Cut => ("FIRST SORTIE", "Cut a surveyed seam", $"Hold {CutKey} to cut · {BrakeKey} to brake"),
            SortieTask.Collect => ("FIRST SORTIE", "Collect loose ore", MovementHint),
            SortieTask.Berth => ("FIRST SALE", "Return to the exchange", $"{BrakeKey} brake · {DockKey} dock"),
            SortieTask.Sell when ship.Packed.Total > 0 => ("FIRST SALE", "Unpack and sell", "Exchange · Unpack"),
            SortieTask.Sell => ("FIRST SALE", "Sell your cargo", "Open Exchange · Sell Hold"),
            SortieTask.Depart => ("FIRST SORTIE", "Leave the berth", $"{DockKey} · release clamps"),
            SortieTask.FindExchange when settings.OnboardingEnabled &&
                campaign.FindOpeningSaleLead() is { Hops: > 0 } lead =>
                ("FIRST SALE", campaign.Spec(lead.Buyer).Name,
                    $"{lead.Units} T {ShortMaterial(lead.Material)} BID · VIA {campaign.Spec(lead.NextHop).Mark}"),
            SortieTask.FindExchange => ("FIRST SALE", "Find an open exchange",
                ship.Docked ? $"{DockKey} depart · {atlas} markets" : $"{atlas} · check markets"),
            SortieTask.Complete when sector.Port is null => ("UNCHARTED SECTOR", "Plan an orbital", "F4 · construction requirements"),
            _ => ship.Docked
                ? ("BERTH SECURE", "Station services", "F4 for market, fitting, and yard")
                : ("FLIGHT CONTROLS", campaign.Spec(ship.Sector).Name, controllerActive
                    ? $"{atlas} atlas · {FlightKey(Buttons.DPadUp)} gate · {FlightKey(Buttons.B)} jump"
                    : $"{atlas} atlas · {Shortcut(Bind.Gate)} gate · {Shortcut(Bind.Jump)} jump")
        };
    }

    private const float RadarUnitsPerPixel = 52f;

    private void DrawRadar(Vector2 center, Sector sector, Ship ship)
    {
        const float reachRadius = 50f;
        Vector2 Offset(Numerics position) => X(position - ship.Position) / RadarUnitsPerPixel;
        draw.Glow(center, 121, Ink.Alpha(Cyan, 82));
        draw.Circle(center, reachRadius + 4, Ink.Alpha(Cyan, 96), 1.5f);
        draw.Circle(center, 37, Ink.Alpha(Cyan, 58), 1.1f, 24);
        draw.Circle(center, 19, Ink.Alpha(Cyan, 70), 1.1f, 18);
        draw.Line(center - new Vector2(46, 0), center + new Vector2(46, 0), Ink.Alpha(Cyan, 28));
        draw.Line(center - new Vector2(0, 46), center + new Vector2(0, 46), Ink.Alpha(Cyan, 28));
        for (var i = 0; i < 24; i++)
        {
            var angle = i * MathF.Tau / 24;
            var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            draw.Line(center + axis * (i % 6 == 0 ? 46 : 50), center + axis * 54, Ink.Alpha(Cyan, 130));
        }
        if (!reducedMotion)
        {
            var angle = worldTime * 1.2f;
            draw.Line(center, center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reachRadius, Ink.Alpha(Cyan, 76));
        }
        foreach (var rock in sector.Rocks)
        {
            var offset = Offset(rock.Position);
            if (offset.LengthSquared() > reachRadius * reachRadius) continue;
            var point = center + offset;
            draw.Rect(point.X, point.Y, 1.6f, 1.6f, rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint);
        }
        if (campaign.Current is { } stream)
            for (var x = -Slipstream.End; x <= Slipstream.End; x += 150)
            {
                var point = Offset(new(x, stream.Center(x)));
                if (point.LengthSquared() < reachRadius * reachRadius)
                    draw.Rect(center.X + point.X, center.Y + point.Y, 2, 2, stream.Turbulence(x) > 0 ? Ink.Red : Cyan);
            }
        var berth = Offset(Numerics.Zero);
        Span<Vector2> pips = stackalloc Vector2[20];
        var occupied = 0;
        foreach (var (contact, _, _, _) in contacts)
        {
            var offset = Offset(contact.Position);
            var reach = offset.LengthSquared();
            if (reach > reachRadius * reachRadius) offset *= reachRadius / MathF.Sqrt(reach);
            var pip = center + offset;
            if (offset.LengthSquared() < 9 * 9 ||
                sector.Port is not null && Vector2.DistanceSquared(offset, berth) < 8 * 8) continue;

            var separated = true;
            foreach (var previous in pips[..occupied])
                if (Vector2.DistanceSquared(pip, previous) < 6 * 6) { separated = false; break; }
            if (!separated) continue;

            Glyph(contact.Banner, pip, 3f, Procedural.Banners[(int)contact.Banner]);
            pips[occupied++] = pip;
            if (occupied == pips.Length) break;
        }
        if (sector.Port is { } port && berth.LengthSquared() is >= 81 and <= reachRadius * reachRadius)
            Glyph(port.Owner, center + berth, 5, Procedural.Banners[(int)port.Owner]);
        var heading = X(Campaign.Unit(ship.Heading));
        var left = new Vector2(-heading.Y, heading.X);
        draw.Polyline([center - heading * 3 + left * 4, center + heading * 9, center - heading * 3 - left * 4],
            Ink.Text, 1.6f, closed: true);
        if (LockedGate(ship) is { } gate)
        {
            var delta = X(gate - ship.Position);
            if (delta.LengthSquared() > 1)
                DrawMark(Mark.Transit, center + Vector2.Normalize(delta) * reachRadius, 4, Ink.Amber);
        }
    }

    private void Gauge(string label, string readout, float x, float y, float amount, Color color)
    {
        if (probeDirectory is not null && draw.Mono.Measure(label, 14) + draw.Mono.Measure(readout, 15) > 203)
            throw new InvalidOperationException($"The cockpit gauge {label} could not fit its reading {readout}.");
        draw.Text(label, x, y, 14, color == Ink.Red ? Ink.Red : Ink.Text);
        draw.Right(readout, x + 209, y, 15, color == Ink.Red ? Ink.Red : Ink.Text);
        Segments(x, y + 20, 209, 11, amount, color);
    }

    private void Bar(float x, float y, float width, float height, float fraction, Color tint)
    {
        draw.Rect(x, y, width, height, Ink.Line);
        draw.Rect(x, y, width * Math.Clamp(fraction, 0, 1), height, tint);
    }

    private string PortName(SectorId id) => id == Catalog.Home ? "Wake Exchange" : campaign.Spec(id).Name + " Orbital";
    // Replays compare saved crew status and command results byte for byte.
    // Translate the historical name only at the display boundary.
    private const string FuelIce = "Fuel ice";
    private static string MaterialLabel(Material material) =>
        material == Material.Ice ? FuelIce : Campaign.MaterialName(material);
    private static string DisplayStatus(string text) =>
        text.Replace(Campaign.MaterialName(Material.Ice), FuelIce, StringComparison.Ordinal);

    private static string ShortMaterial(Material material) => material switch
    {
        Material.Ice => "FUEL ICE", Material.Alloy => "ALLOY", Material.Cells => "CELLS",
        Material.Relics => "RELIC", Material.Silica => "SILICA", _ => "ORE"
    };

    private bool showHelmLessonStrip;

    private void DrawCheckoutHud(Ship ship, Sector sector)
    {
        showHelmLessonStrip = settings.GuidedCampaign && FirstSaleComplete && settings.OnboardingEnabled && practice == null;
        if (promoProbe || showHelm || compressedContacts || deck != Deck.Cockpit) return;
        if (!ExpandedCommands && practice == null)
        {
            draw.Rect(ToolMenuButton.Left, 26, 1, 30, Ink.BorderBright);
            Control(ToolMenuButton, "QUICK-CUT RADIAL", () => radialPinned = !radialPinned,
                selected: RadialOpen, style: ControlStyle.Tab, glyph: Mark.Mine,
                visible: RadialOpen ? "CLOSE TOOLS" : $"{ToolLabel}  /  TOOLS",
                accessibleText: $"Cutter tools · {CutModeNames[ActiveTool].Label} · {(RadialOpen ? "close" : "open")}");
        }
        DrawSeismograph();
        if (CombatInterrupt(ship) || CutterBlocked && SortieTaskFor(ship, sector) == SortieTask.Cut) return;
        if (!settings.OnboardingEnabled || practice != null) return;
        if (!ship.Docked && ship.Cargo.Ice > 0 && fuelTipShownFor == campaign.State.Progress && fuelTipSeconds > 0 &&
            !ShowDockAction(ship, sector) && LockedGate(ship) == null &&
            !(controllerActive && (mining is (MiningJob.WaitingForRange, 0) ||
                ship.Velocity.LengthSquared() >= 8 * 8 && campaign.PredictDrift().Contact != null)))
        {
            var tip = new Rectangle(420, 152, 616, settings.UiScalePercent == 100 ? 86 : 101);
            if (Reserve(tip, 6))
            {
                CutFill(tip, 8, Instrument);
                CutOutline(tip, 8, Cyan);
                Section("FUEL ICE COLLECTED", 434, 162, Cyan, Mark.Ice);
                DrawTrimmed($"Keep it to sell, or convert 2 t into {campaign.IceFuelYield} fuel.", 434, 188, 588, 16, Ink.Text);
                DrawTrimmed($"{OperationsKey} · Fuel options    Keep flying to keep your cargo", 434, 211, 588, 14, Ink.Dim);
                return;
            }
        }
        var sortie = SortieTaskFor(ship, sector);
        var step = sortie switch
        {
            SortieTask.Survey => 1,
            SortieTask.Berth or SortieTask.Sell or SortieTask.FindExchange or SortieTask.Depart => 4,
            _ => CheckoutStep
        };
        if (settings.GuidedCampaign && FirstSaleComplete && practice == null)
        {
            var index = CurrentLesson();
            var card = new Rectangle(420, 152, 616, 91);
            if (Reserve(card, 6))
            {
                showHelmLessonStrip = false;
                CutFill(card, 8, Instrument);
                CutOutline(card, 8, Cyan);
                Section((index == 23 ? CurrentLessonTitle(index) : Lessons[index]).ToUpperInvariant(), 434, 161, Ink.Amber, Mark.Pilot);
                DrawTrimmed(MissionStep(index), 434, 186, 588, 15, Ink.Text);
                var hint = controllerActive ? $"{PadLabel(Buttons.Start)} then {PadLabel(Buttons.Y)}" : $"{Shortcut(Bind.Back)} then Tutorial";
                DrawTrimmed($"{MissionProgress(index)}   ·   {hint} for details", 434, 214, 588, 14, Ink.Dim);
            }
            return;
        }
        if (step > 5) return;
        // The controller shows the approach and the next input together on the work card.
        if (ControllerApproach(sortie, ship)) return;
        if (step <= 3 && (sortie == SortieTask.Survey || sortie == SortieTask.Cut &&
            CutterTarget is { Scanned: true } && ActiveTool != 4)) return;
        var box = new Rectangle(420, 152, 616, settings.UiScalePercent == 100 ? 86 : 101);
        if (!Reserve(box, 6)) return;
        CutFill(box, 8, Instrument);
        CutOutline(box, 8, Ink.Alpha(Ink.Amber, 185));
        Section("WAKE CHECK-OUT", box.X + 14, box.Y + 9, Ink.Amber, Mark.Charter);
        draw.Right($"STEP {step} / 5", box.Right - 14, box.Y + 9, 13, Ink.Text);
        var pipX = box.X + 243;
        for (var i = 1; i <= 5; i++)
            draw.Rect(pipX + (i - 1) * 20, box.Y + 15, 16, 4,
                i == step ? Ink.Amber : CheckoutDone(i) ? Ink.Mint : Ink.Line);
        var progress = campaign.State.Progress;
        string heading;
        string action;
        string detail;
        string promptKey;
        OpeningSaleLead? saleLead = null;
        switch (step)
        {
            case 1:
                heading = "SURVEY THE BELT";
                action = $"Press {ScanKey} to reveal seams. Bring {Campaign.FirstSaleTons} t back to the Exchange.";
                detail = MovementHint;
                promptKey = ScanKey;
                break;
            case 2:
            case 3:
                if (ActiveTool == 4 && SkimTarget() == null) return;
                if (SkimTarget() != null)
                {
                    heading = $"FUEL ICE · LOAD {TonsToLoad} T MORE";
                    promptKey = SkimKey;
                    action = $"Hold {SkimKey} in the cloud to skim fuel ice.";
                    detail = $"Brake with {BrakeKey} · Stay at {Campaign.SkimSpeed} u/s or less and below {Campaign.SkimHeat}% heat.";
                    break;
                }
                var collecting = sortie == SortieTask.Collect;
                heading = collecting ? "PICK UP LOOSE CARGO" : step == 2 ? "FIRST CUT" : $"LOAD {TonsToLoad} T MORE";
                promptKey = collecting ? ThrustKey : CutKey;
                action = collecting ? "Fly slowly past the loose pieces. Your tractor picks them up." :
                    settings.GuidedCampaign && cutMode == 0 && campaign.AimedRock() == null ?
                    $"Follow the gold arrow. Brake with {BrakeKey} near the rock." :
                    cutMode == 0 ? $"Aim at the rock. Hold {CutKey} when the brackets thicken." :
                    controllerActive ? $"{FlightKey(Buttons.DPadLeft)}/{FlightKey(Buttons.DPadRight)} to select Bulk · Hold {CutKey} to cut." :
                    $"Select Bulk above, then hold {CutKey} to cut.";
                detail = ship.Heat >= 80 ? $"HEAT {ship.Heat:0}% · Release the cutter and brake with {BrakeKey} to cool." :
                    MovementHint;
                break;
            case 4:
                heading = "BERTH & EXCHANGE SALE";
                var needed = Campaign.FirstSaleTons - progress.Sold;
                saleLead = sortie is SortieTask.FindExchange or SortieTask.Sell
                    ? campaign.FindOpeningSaleLead() : null;
                var stationHint = $"Station [{StationKey}]";
                action = sortie switch
                {
                    SortieTask.Sell when ship.Packed.Total > 0 => $"Open {stationHint}. Unpack cargo before choosing Sell Hold.",
                    SortieTask.Sell => $"Open {stationHint}. Choose Exchange, then Sell Hold.",
                    SortieTask.FindExchange when saleLead is { Hops: > 0 } lead =>
                        $"Track {campaign.Spec(lead.Buyer).Name}, then take the {campaign.Spec(lead.NextHop).Mark} gate.",
                    SortieTask.FindExchange => "Check Atlas for an open exchange that bids on your cargo.",
                    SortieTask.Depart => $"Release clamps with {DockKey} and collect {needed} t of saleable material.",
                    SortieTask.Berth => $"Inside the ring, brake with {BrakeKey} to {Campaign.MaximumDockSpeed} u/s or less. Press {DockKey} to dock.",
                    _ => $"Collect {Math.Max(0, needed - ship.Payload)} t more, then return to an exchange."
                };
                detail = saleLead is { } buyer
                    ? $"{buyer.Units} t {ShortMaterial(buyer.Material)} at current bid · {buyer.Value} cr · {needed} t left to sell."
                    : $"Sell {needed} t more to earn Cash at the Wake · {Campaign.Charters[Campaign.WakeAward].Reward} cr base.";
                promptKey = sortie switch
                {
                    SortieTask.Sell => StationKey,
                    SortieTask.FindExchange => controllerActive ? PadLabel(Buttons.Back) : Shortcut(Bind.Atlas),
                    _ => DockKey
                };
                break;
            default:
                heading = "FIRST SALE COMPLETE";
                var claimed = campaign.CharterRewardSettled(Campaign.WakeAward);
                action = claimed ? "Visit the Shipyard to commission a second ship." : "Open Charters to review Cash at the Wake.";
                detail = "Commission or crew a second ship to unlock Fleet.";
                promptKey = claimed
                    ? ship.Docked ? StationKey : DockKey
                    : CharterKey;
                break;
        }
        var keyWidth = KeyWidth(promptKey);
        var headingWidth = Math.Max(160, box.Width - 40 - keyWidth - 120);
        DrawTrimmed(heading, box.X + 16, box.Y + 29, headingWidth, 21, Ink.Text);
        if (sortie == SortieTask.FindExchange && saleLead is { Hops: > 0 } track)
            Control(new(box.Right - 166, box.Y + 26, 152, 23), "TRACK FIRST BUYER",
                () => RefreshCourse(new(track.Buyer, 0, false)), true, glyph: Mark.Atlas);
        else if (promptKey.Length > 0)
            Keycap(promptKey, box.Right - keyWidth - 14, box.Y + 30, Ink.Amber);
        var line = 13 * draw.UiScale;
        var actionSize = TextSizeInside(draw.Mono, action, 13, box.Width - 32, line);
        var detailSize = TextSizeInside(draw.Mono, detail, 13, box.Width - 32, line);
        draw.Text(action, box.X + 16, box.Y + 52, actionSize, step == 2 && ship.Heat >= 80 ? Ink.Amber : Ink.Text);
        draw.Text(detail, box.X + 16, box.Y + 54 + line, detailSize, Ink.Dim);
    }

    private void DrawQuickCutRadial()
    {
        if (promoProbe || deck != Deck.Cockpit || !RadialOpen) return;
        var center = RadialCenter;
        var wheel = new Rectangle((int)center.X - 229, (int)center.Y - 175, 458, 350);
        nextHotspots.RemoveAll(h => wheel.Intersects(h.Rect));
        draw.CoverText(wheel);
        CutFill(wheel, 54, Ink.Background);
        CutOutline(wheel, 54, Ink.BorderBright);
        draw.Glow(center, 360, Ink.Alpha(Cyan, 34));
        draw.Circle(center, 168, Ink.Alpha(Cyan, 72), 1.6f, 48);
        draw.Circle(center, 112, Ink.Alpha(Cyan, 112), 1.2f, 44);
        draw.Center(CutModeNames[cutMode].Label.ToUpperInvariant(), new Vector2(center.X, center.Y - 16), 17, Ink.Amber);
        var wheelKeys = Bind.CutModes.Select(bindings.Get).ToArray();
        var digits = wheelKeys.Select((key, i) => key == Keys.D1 + i).All(match => match) ? "1-5" :
            string.Join(" ", wheelKeys.Select(InputBindings.KeyLabel));
        draw.Center($"WHEEL / {digits} / CLICK", new Vector2(center.X, center.Y + 8), 12, Ink.Dim);
        for (var i = 0; i < CutModeNames.Length; i++)
        {
            var index = i;
            var angle = -MathF.PI / 2f + i * MathF.Tau / CutModeNames.Length;
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var at = center + dir * 139f;
            var rect = new Rectangle((int)MathF.Round(at.X - 76), (int)MathF.Round(at.Y - 21), 152, 42);
            draw.Line(center + dir * 62, center + dir * 96, Ink.Alpha(Cyan, 120), 1.3f);
            Control(rect, $"RADIAL MODE {CutModeNames[i].Name}", () => SelectCutMode(index), true, cutMode == i,
                cutMode == i ? ControlStyle.Primary : ControlStyle.Secondary, visible: CutModeNames[i].Label.ToUpperInvariant(),
                tint: Cyan);
        }
    }

    private void DrawCheckoutCallouts(Ship ship, Sector sector)
    {
        if (promoProbe || showHelm || compressedContacts || deck != Deck.Cockpit || !settings.OnboardingEnabled) return;
        var step = CheckoutStep;
        if (step > 5) return;
        if (CombatInterrupt(ship) || CutterBlocked) return;
        if (step == 1 && sector.Id == Catalog.Home)
        {
            var shown = 0;
            foreach (var rock in sector.Rocks)
            {
                if (shown >= 3) break;
                if (rock.Scanned) continue;
                var point = Project(rock.Position);
                var bonus = rock.TraceRemaining > 0 ? $"{Math.Min(rock.TraceRemaining, 4)} T TRACE" :
                    rock.Grade >= 3 ? "TRACE +4 T" : "4 T VS 2 T";
                var label = $"G{rock.Grade} {ShortMaterial(rock.Material)} · {bonus} · 1.22x CUT";
                var width = (int)MathF.Ceiling(draw.Mono.Measure(label, 12)) + 20;
                var box = new Rectangle((int)MathF.Round(point.X - width / 2f),
                    (int)MathF.Round(point.Y - rock.Bounds * FlightZoom - 28), width, 22);
                if (!Reserve(box, 4)) { shown++; continue; }
                CutFill(box, 4, Instrument);
                CutOutline(box, 4, Ink.Alpha(Ink.Amber, 165));
                draw.Center(label, new Vector2(box.Center.X, box.Y + 4), 12, Ink.Amber);
                shown++;
            }
        }
        if (step is 2 or 3 && ship.Heat >= 80 && mining?.Job != MiningJob.Extracting)
        {
            var box = new Rectangle(748, 666, 258, 25);
            if (Reserve(box, 4))
            {
                CutFill(box, 5, Instrument);
                CutOutline(box, 5, Ink.Alpha(Ink.Amber, 190));
                var output = FlightPerformance.ThrustOutput(ship.Heat);
                var cooling = controllerActive ? "COAST" : $"{Shortcut(Bind.Vent)} VENTS";
                draw.Center($"HEAT 80%+ · OUTPUT {output:0%} · {cooling}", new Vector2(box.Center.X, box.Y + 5), 13, Ink.Amber);
            }
        }
    }

    private void DrawSeismograph()
    {
        if (seismographRock is not { } rock) return;
        var box = new Rectangle(420, 250, 250, 64);
        if (!Reserve(box, 5))
        {
            box = new Rectangle(680, 250, 250, 64);
            if (!Reserve(box, 5)) return;
        }
        CutFill(box, 6, Instrument);
        CutOutline(box, 6, Ink.Alpha(Ink.Amber, 155));
        draw.Text("BORE RESONANCE", box.X + 12, box.Y + 6, 11, Ink.Amber);
        draw.Right($"G{rock.Grade} · {seismographTrace} CELLS", box.Right - 10, box.Y + 6, 11, Ink.Text);
        var midY = box.Y + 39;
        draw.Line(new Vector2(box.X + 12, midY), new Vector2(box.Right - 12, midY), Ink.Alpha(Ink.Faint, 120), 1f);
        var progress = Math.Clamp(rock.NotchTicks / (float)Campaign.SplitTicks, 0, 1);
        var pulse = campaign.State.PulseTarget == rock.Id ? Math.Clamp(seismographEnergy / 100f, 0, 1) : progress;
        var width = box.Width - 24;
        var prev = new Vector2(box.X + 12, midY);
        for (var i = 1; i <= 48; i++)
        {
            var t = i / 48f;
            var envelope = MathF.Sin(t * MathF.PI);
            var wave = MathF.Sin(t * 26f + worldTime * 17f) * .55f + MathF.Sin(t * 51f - worldTime * 29f) * .3f;
            var spike = MathF.Exp(-MathF.Pow((t - (.2f + progress * .6f)) * 12f, 2f)) * 1.6f;
            var amp = reducedMotion ? envelope * (4 + progress * 5) : envelope * (3 + pulse * 7);
            var current = new Vector2(box.X + 12 + width * t, midY + (wave + spike) * amp);
            draw.Line(prev, current, Ink.Mix(Ink.Amber, Ink.Mint, 1 - progress), 1.2f);
            prev = current;
        }
    }

    private void DrawShockwaveRing()
    {
        if (reducedMotion || shockwaveLeft <= 0) return;
        var t = Math.Clamp(1f - shockwaveLeft / ShockwaveSeconds, 0, 1);
        var expand = 1f - MathF.Pow(1f - t, 3f);
        var radius = 22f + expand * 310f;
        var center = X(shockwaveCenter);
        var fade = (int)((settings.LowFlash ? 105 : 225) * (1 - t));
        draw.Circle(center, radius, Ink.Alpha(Ink.Amber, fade), 3.4f - t * 1.4f, 48);
        if (settings.LowFlash) return;
        draw.Glow(center, radius * .9f, Ink.Alpha(Ink.Amber, fade / 4));
        draw.Circle(center, radius * .7f, Ink.Alpha(Ink.Text, fade / 2), 1.5f, 40);
    }

    private void DrawScarEmbers(Rock rock, Vector2 point, float scale)
    {
        var body = rock.Shape;
        foreach (var scar in body.Scars)
        {
            var key = (body, scar.Cell);
            if (!scarHeat.TryGetValue(key, out var state) || Math.Abs(state.Work - scar.Work) > .01f)
            {
                if (scarHeat.Count > 4096) scarHeat.Clear();
                state = (worldTime, scar.Work);
                scarHeat[key] = state;
            }
            var age = Math.Max(0, worldTime - state.Time);
            var temperature = 400f + 1400f * MathF.Exp(-age * .38f);
            var hot = Math.Clamp((temperature - 400f) / 1400f, 0, 1);
            var cell = new Numerics(scar.Cell % RockBody.Size + .5f, scar.Cell / RockBody.Size + .5f);
            var start = point + X(body.Offset(cell)) * scale;
            var direction = body.Center - cell;
            if (direction.LengthSquared() <= .01f) continue;
            direction = Numerics.Normalize(direction);
            var cross = new Numerics(-direction.Y, direction.X);
            var fraction = Math.Clamp(scar.Work / Campaign.Hardness(rock), 0, 1);
            var ember = EmberColor(temperature);
            var alpha = (int)MathHelper.Lerp(95, 235, hot);
            if (!settings.LowFlash) draw.Glow(start, (8 + 22 * hot) * scale, Ink.Alpha(ember, (int)(alpha * .35f)));
            var prev = start;
            for (var k = 1; k <= 1 + fraction * 6; k++)
            {
                var q = cell + direction * k + cross * (.55f * MathF.Sin(k * 2.3f + scar.Cell));
                if (!body.Solid((int)q.X, (int)q.Y)) break;
                var next = point + X(body.Offset(q)) * scale;
                draw.Line(prev, next, Ink.Alpha(Ink.Background, 160), 1.5f * scale + .5f);
                draw.Line(prev, next, Ink.Alpha(ember, alpha), .9f * scale + .4f);
                prev = next;
            }
        }
    }

    private static Color EmberColor(float kelvin)
    {
        var t = Math.Clamp((kelvin - 400f) / 1400f, 0f, 1f);
        if (t < .45f) return Ink.Mix(new Color(96, 24, 14), new Color(236, 82, 26), t / .45f);
        return Ink.Mix(new Color(236, 82, 26), new Color(255, 230, 174), (t - .45f) / .55f);
    }

    private void DrawFaultGrid(Rock rock, Vector2 point, float diameter)
    {
        if (!Campaign.CanResonate(campaign.Flagship, rock)) return;
        var body = rock.Shape;
        var scale = diameter / (2.45f * Math.Max(rock.Bounds, 1));
        var active = campaign.State.PulseTarget == rock.Id;
        var gridTint = Ink.Alpha(Cyan, active ? 54 : 26);
        for (var i = 0; i <= RockBody.Size; i++)
        {
            var a = point + X(body.Offset(new Numerics(i, 0))) * scale;
            var b = point + X(body.Offset(new Numerics(i, RockBody.Size))) * scale;
            draw.Line(a, b, gridTint, .65f);
            var c = point + X(body.Offset(new Numerics(0, i))) * scale;
            var d = point + X(body.Offset(new Numerics(RockBody.Size, i))) * scale;
            draw.Line(c, d, gridTint, .65f);
        }
        var path = campaign.ResonanceTrace(rock);
        if (path.Length == 0) return;
        var cellSize = body.Pitch * scale;
        for (var i = 0; i < path.Length; i++)
        {
            var id = path[i];
            var cell = new Numerics(id % RockBody.Size + .5f, id / RockBody.Size + .5f);
            var at = point + X(body.Offset(cell)) * scale;
            draw.Rect(at.X - cellSize * .5f, at.Y - cellSize * .5f, cellSize, cellSize, Ink.Alpha(Ink.Amber, 85));
            if ((i & 1) == 0) draw.Glow(at, cellSize * 2.2f, Ink.Alpha(Ink.Mint, 95));
            if (i == 0) continue;
            var previous = path[i - 1];
            if (Math.Abs(id % RockBody.Size - previous % RockBody.Size) +
                Math.Abs(id / RockBody.Size - previous / RockBody.Size) != 1) continue;
            var pCell = new Numerics(previous % RockBody.Size + .5f, previous / RockBody.Size + .5f);
            var p = point + X(body.Offset(pCell)) * scale;
            draw.Line(p, at, Ink.Alpha(Ink.Mint, 175), 1.35f);
        }
    }
}
