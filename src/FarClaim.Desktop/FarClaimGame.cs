// FarClaimGame.cs: window, input, fixed-step loop, saves and frame composition.
// Was shallow: zoom out (x0.88) was not the inverse of zoom in (x1.13), so wheel round trips drifted; autosave rewrote
// an unchanged campaign every 90 s while paused or unfocused; restore kept stale tick debt, scroll and focus; the
// gate lock announced a lane even when none existed; opening Fleet assumed the flagship was first in the list.
// Now: zoom out is x1/1.13; autosave is skipped unless State.Tick moved since the last one; restore clears transient
// loop state; a sector with no lane reports that; Fleet preselects the first hull that is not the flagship.
// Behaviour changes: zoom-out step 0.885 instead of 0.88; fewer autosave writes; one new failure toast.
// Render interpolation between ticks lives in RenderInterpolation.cs; it keeps its own previous-tick poses.
using FarClaim.Core;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal enum ProbeMode { None, Capture, Campaign, Opening, Benchmark, Promo }
internal enum SaveProtection { None, Unreadable, NewerVersion, ModMismatch }
internal enum Deck { Cockpit, Atlas, Fleet, Station, Charter, Command, Help, Settings, Recovery, Setup, Ending, FirstRun }
internal enum ChartLayer { Claims, Routes, Markets, Production }
internal enum ServicePage { Exchange, Facilities, Shipyard, Fittings }
internal sealed record Hotspot(Rectangle Rect, string Label, Action Activate, bool Enabled, bool PrimaryFocus = false,
    SectorId? ChartSector = null, string? DisabledReason = null, string? AccessibleText = null, bool Pending = false, bool RewardChoice = false)
{
    public bool Focusable => Enabled || !string.IsNullOrWhiteSpace(DisabledReason);
}

internal sealed partial class FarClaimGame : Game
{
    private const int Width = 1440;
    private const int Height = 900;
    private const int MaximumCanvasHeight = 1280;
    private const int FleetVisibleRows = 10;
    private readonly GraphicsDeviceManager graphics;
    private readonly string saveFile;
    private bool demoMode;
    private bool demoEnded;
    private readonly string? probeDirectory;
    private readonly bool driveProbe;
    private readonly bool openingProbe;
    private readonly bool promoProbe;
    private readonly bool compactProbe;
    private readonly List<Hotspot> hotspots = new(80);
    private readonly List<Hotspot> nextHotspots = new(80);
    private readonly Vector2 cursorInitial = new(-100, -100);
    private Campaign campaign = null!;
    private readonly bool captureScreens;
    private Drawing draw = null!;
    private Procedural art = null!;
    private RenderTarget2D frame = null!;
    private FlightEffects effects = null!;
    private FlightAudio audio = null!;
    private KeyboardState lastKeyboard;
    private MouseState lastMouse;
    private bool pointerActivation;
    private Vector2 cursor;
    private Rectangle viewport;
    private Rectangle atlasHeaderViewport;
    private Rectangle atlasBodyViewport;
    private Rectangle atlasOverviewViewport;
    private Rectangle atlasBodySource;
    private static readonly Rectangle AtlasChartSource = new(38, 218, 960, 625);
    private static readonly Rectangle AtlasDossierSource = new(1014, 218, 391, 625);
    private const int WideHandbookHeight = 660;
    private const int AtlasMastheadHeight = 204;
    private const float AtlasDossierMaxScale = 1.4f;
    private int canvasHeight = Height;
    private bool stackedAtlas;
    private bool atlasDossier;
    private bool planningPaused;
    private bool IsPlanningConsole => deck is Deck.Station or Deck.Fleet or Deck.Charter;
    private bool WideHandbook => deck == Deck.Help && canvasHeight == WideHandbookHeight;
    private int FlightHeight => deck == Deck.Cockpit ? canvasHeight : Height;
    private int FlightHudOffset => FlightHeight - Height;
    private float FlightZoom => zoom * Math.Clamp(1 + FlightHudOffset / 730f, .6f, 1f);
    private Vector2 camera;
    private float zoom = 1.06f;
    private float desiredZoom = 1.06f;
    // Cursor-anchored flight zoom keeps the world point under the pointer fixed
    // while the camera scale changes, then lets the camera ease back to the hull.
    private Vector2 zoomAnchorWorld;
    private Vector2 zoomAnchorScreen;
    private float zoomAnchorLeft;
    private float deckBlend = 1;
    private const float LaneRevealSeconds = .16f;
    private float laneRevealLeft;
    private const float ClampSeconds = .18f;
    private float clampLeft;
    private bool clamping;
    private float worldTime;
    private readonly FlightClock flightClock = new();
    private float toastSeconds;
    private int? lastRibbonCredits;
    private long creditDelta;
    private float creditDeltaSeconds;
    private Campaign? ribbonCampaign;
    private float corridorSampleIn;
    private int ribbonClaims;
    private float ribbonClaimLossSeconds;
    private float navCooldown;
    private bool pendingSurvey;
    private float autosave;
    private float hudBump;
    private bool reducedMotion;
    private FlightAssist flightAssist;
    private bool drifting;
    private bool boostLatched;
    private bool travelLatched;
    private bool cursorAimLatched;
    private bool mouseSteering = true;
    private bool mouseMovedInCockpit;
    private GameSettings settings = new();
    private InputBindings bindings = InputBindings.CreateDefault();
    private Deck settingsReturnDeck = Deck.Cockpit;
    private string? rebindingAction;
    private string bindingNotice = "";
    private GamePadState lastGamepad;
    private bool muted;
    private bool virtualWindowHidden;
    private SaveProtection saveProtection;
    private SectorId selectedSector = Catalog.Home;
    private SectorId selectedJump = new(1);
    private bool laneLocked;
    private SectorId? constructionAnchor;
    private ShipId selectedShip;
    private SectorId orderStart = Catalog.Home;
    private SectorId orderEnd = Catalog.Home;
    private Material commodity = Material.Ore;
    private Material orderMaterial = Material.Ore;
    private bool sellFleetCargo;
    private bool prospectNearby;
    private int deliveryStockTarget;
    private ShipId? orderWard;
    private Duty orderDuty = Duty.Mine;
    private Branch branch = Branch.Passage;
    private Deck deck = Deck.Cockpit;
    private ChartLayer layer = ChartLayer.Claims;
    private ServicePage service = ServicePage.Exchange;
    private Slot slot = Slot.Drive;
    private int focus = -1;
    private bool focusOrderAfterRecruit;
    private int fleetOffset;
    private int marketQuantity = 5;
    private string toast = "";
    private bool toastGood;
    private bool toastTrade;
    private Color ToastTint => !toastGood ? Ink.Red : toastTrade ? Ink.Amber : Cyan;
    private string? captureNext;
    private int probeFrame;
    public int ProbeExitCode { get; private set; }
    private long lastSavedTick = long.MinValue;
    private bool campaignDirty;

    public FarClaimGame(string? directory, ProbeMode mode, string? campaignSave = null, bool demo = false, string? group = null)
    {
        captureGroup = group;
        demoMode = demo;
        saveFile = directory is not null ? Path.Combine(directory, mode == ProbeMode.Benchmark ? "benchmark.save.json" : "probe.save.json") :
            campaignSave ?? Path.Combine(GameSettings.Folder, demo ? "demo.save.json" : "campaign.save.json");
        if (directory is null && ReadMods() is { } pack)
        {
            Catalog.SetDataPack(pack);
            saveFile += "." + pack.Id;
        }
        probeDirectory = directory;
        virtualPad = directory is null ? VirtualPad.FromEnvironment() : null;
        captureScreens = mode == ProbeMode.Capture;
        benchmarkProbe = mode == ProbeMode.Benchmark;
        interpolateRender = directory is null;
        hiddenBenchmark = benchmarkProbe && Environment.GetEnvironmentVariable("FAR_CLAIM_BENCHMARK_HIDDEN") == "1";
        openingProbe = mode == ProbeMode.Opening;
        promoProbe = mode == ProbeMode.Promo;
        driveProbe = mode is ProbeMode.Opening or ProbeMode.Campaign;
        var rasterProbe = mode is ProbeMode.Capture or ProbeMode.Benchmark;
        var captureSize = rasterProbe ? Environment.GetEnvironmentVariable("FAR_CLAIM_CAPTURE_SIZE") : null;
        compareStandardRaster = rasterProbe && Environment.GetEnvironmentVariable("FAR_CLAIM_CAPTURE_STANDARD_RASTER") == "1";
        var wideProbe = directory is not null && Environment.GetEnvironmentVariable("FAR_CLAIM_WIDE_CAPTURE") == "1";
        compactProbe = wideProbe || directory is not null && Environment.GetEnvironmentVariable("FAR_CLAIM_COMPACT_CAPTURE") == "1";
        var (captureWidth, captureHeight) = captureSize switch
        {
            "1280x720" => (1280, 720),
            "1920x1080" => (1920, 1080),
            "1280x560" => (1280, 560),
            "820x700" => (820, 700),
            "1440x810" => (1440, 810),
            "1920x1200" => (1920, 1200),
            "1920x900" => (1920, 900),
            "1600x1320" => (1600, 1320),
            _ => (wideProbe ? 1280 : compactProbe ? 1024 : Width, wideProbe ? 720 : compactProbe ? 640 : Height)
        };
        reducedMotion = directory is not null && Environment.GetEnvironmentVariable("FAR_CLAIM_REDUCED_CAPTURE") == "1";
        graphics = new(this)
        {
            PreferredBackBufferWidth = captureWidth,
            PreferredBackBufferHeight = captureHeight,
            GraphicsProfile = GraphicsProfile.Reach,
            SynchronizeWithVerticalRetrace = directory is null || (benchmarkProbe && !hiddenBenchmark)
        };
        Content.RootDirectory = "Content";
        Window.Title = "Far Claim";
        Window.AllowUserResizing = directory is null;
        IsMouseVisible = true;
        IsFixedTimeStep = false;
        InactiveSleepTime = TimeSpan.Zero;
    }

    protected override void LoadContent()
    {
        // Probes and moderated agent playtests run headless and muted.
        if (probeDirectory is not null && (!benchmarkProbe || hiddenBenchmark) || virtualPad is not null) ProbeWindow.Hide(Window.Handle);
        Window.TextInput += (_, e) => TypeLetter(e.Character);
        draw = new(GraphicsDevice);
        InitializeNativeBacking(probeDirectory is null && Environment.GetEnvironmentVariable("FAR_CLAIM_STANDARD_DPI") != "1");
        art = new(GraphicsDevice);
        frame = new(GraphicsDevice, Width, MaximumCanvasHeight, false, SurfaceFormat.Color, DepthFormat.None);
        effects = new();
        audio = new(probeDirectory is not null || virtualPad is not null);
        var showFirstRun = false;
        if (probeDirectory is null)
        {
            var firstLaunch = !File.Exists(GameSettings.SettingsPath);
            settings = GameSettings.Load(GameSettings.SettingsPath);
            if (ReviewWhatsNew(firstLaunch)) settings.Save(GameSettings.SettingsPath);
            var hadBindings = File.Exists(GameSettings.BindingsPath);
            showFirstRun = !settings.FirstRunCompleted && (firstLaunch || !hadBindings || !Campaign.HasSave(saveFile));
            bindings = InputBindings.Load(GameSettings.BindingsPath);
            if (ControlScheme.FromId(settings.KeyboardScheme) is { } scheme) ApplyKeyboardScheme(scheme);
            else ForkSchemeToCustom();
            ApplyPadPreset(PadPresetInfo.FromId(settings.PadPreset));
            if (!hadBindings) bindings.Save(GameSettings.BindingsPath);
            mouseSteering = settings.MouseSteering;
            reducedMotion |= settings.ReducedMotion;
        }
        else
        {
            settings = new GameSettings();
            bindings = InputBindings.CreateDefault();
        }
        ApplyRuntimeSettings();
        if (settings.DisplayMode != 0) ApplyDisplayMode();
        cursor = cursorInitial;
        if (probeDirectory is null && Campaign.HasSave(saveFile))
        {
            try
            {
                var loaded = Campaign.Open(saveFile);
                campaign = loaded.Campaign;
                Toast(RestoredMessage(loaded), true);
            }
            catch (Exception error) when (error is NewerCampaignSaveException or DataPackMismatchException)
            {
                campaign = Campaign.New();
                saveProtection = error is DataPackMismatchException ? SaveProtection.ModMismatch : SaveProtection.NewerVersion;
                Toast(error.Message, false, 20);
            }
            catch (InvalidDataException error)
            {
                campaign = Campaign.New();
                saveProtection = SaveProtection.Unreadable;
                Toast(error.Message + " F5 to replace with this campaign.", false, 20);
            }
        }
        else
        {
            // Keep screenshot comparisons on the same generated chart.
            campaign = captureScreens ? Campaign.New(41702) : Campaign.New();
            if (probeDirectory is null)
            {
                deck = showFirstRun ? Deck.FirstRun : Deck.Setup;
                if (!showFirstRun && settings.OfferTraining) OpenTraining(beforeLaunch: true);
            }
        }
        camera = X(campaign.Flagship.Position);
        selectedSector = campaign.Flagship.Sector;
        selectedJump = FirstLane(campaign.Flagship.Sector);
        selectedShip = campaign.Flagship.Id;
        if (probeDirectory is null) campaign.CaptureSave();
        if (modNotice.Length > 0 && saveProtection == SaveProtection.None) Toast(modNotice, false, 16);
        if (probeDirectory is not null) Directory.CreateDirectory(probeDirectory);
        OpenPendingRecovery();
        OpenPendingEnding();
        CheckDemoEnd();
        if (SeedPlaytestTeam()) return;
        StartDeepProbe();
    }

    protected override void Update(GameTime gameTime)
    {
#if FAR_CLAIM_PLAYTEST
        if (playtestSeeded) return;
#endif
        var updateBegan = Stopwatch.GetTimestamp();
        FitViewport();
        TrackBackingScale();
        ApplyAccessibilityPress();
        PumpSavePublisher();
        var elapsed = gameTime.ElapsedGameTime.TotalSeconds;
        // A scripted playtest controller holds the campaign still between its commands.
        if (probeDirectory is null && virtualPad is { } scripted)
        {
            // SDL shows the window when the run loop starts, after LoadContent hid it.
            if (!virtualWindowHidden)
            {
                ProbeWindow.Hide(Window.Handle);
                if (OperatingSystem.IsMacOS() && SdlCocoa.NSWindow(Window.Handle) is var window and not 0)
                {
                    ObjC.SendVoid(window, ObjC.Sel("setIgnoresMouseEvents:"), true);
                    ObjC.SendVoid(window, ObjC.Sel("orderOut:"), 0);
                }
                // A first "look" must show the pad before either input or simulation advances.
                lastGamepad = ReadControllers();
                controllerActive = true;
                virtualWindowHidden = true;
            }
            var running = scripted.Advance(elapsed);
            if (scripted.CaptureName is { } shot) captureNext ??= shot;
            if (!running)
            {
                if (scripted.Idle)
                {
                    SuppressDraw();
                    System.Threading.Thread.Sleep(16);
                }
                ProbeUpdate(updateBegan, elapsed);
                base.Update(gameTime);
                return;
            }
        }
        var dt = Math.Clamp((float)elapsed, 0, 0.1f);
        if (probeDirectory is not null && !benchmarkProbe) dt = 1f / 60;
        var hitStop = hitStopLeft > 0;
        hitStopLeft = Math.Max(0, hitStopLeft - dt);
        var visualDt = hitStop ? 0 : dt;
        worldTime += visualDt;
        toastSeconds = Math.Max(0, toastSeconds - dt);
        navCooldown = Math.Max(0, navCooldown - dt);
        hudBump = Math.Max(0, hudBump - dt * 3);
        deckBlend = Math.Min(1, deckBlend + dt * (reducedMotion ? 20 : 5.5f));
        laneRevealLeft = Math.Max(0, laneRevealLeft - dt);
        clampLeft = Math.Max(0, clampLeft - dt);
        // Age effects that existed at the start of the frame; signals presented by input below are
        // new this frame and must survive to their first draw even when a frame is slower than their life.
        effects.Update(visualDt);
        if (benchmarkProbe)
            RunBenchmarkFrame(elapsed);
        else if (probeDirectory is not null)
        {
            RunProbeFrame();
        }
        else
        {
            ReadInput(elapsed);
        }
        UpdateRibbon(dt);
        UpdateFlightJuice(dt);
        UpdateIncomingHits(dt);
        var ship = campaign.Flagship;
        UpdateFlightPresentation(dt);
        UpdateYardWorkCue();
        var target = X(RenderPosition(ship)) + (reducedMotion ? Vector2.Zero : X(ship.Velocity) * 0.21f) + JumpStreakCameraOffset();
        camera = Vector2.DistanceSquared(target, camera) > 1400 * 1400 ? target :
            Vector2.Lerp(camera, target, 1 - MathF.Exp(-9 * visualDt));
        zoom = MathHelper.Lerp(zoom, desiredZoom, 1 - MathF.Exp(-11 * visualDt));
        if (zoomAnchorLeft > 0 && deck == Deck.Cockpit)
        {
            zoomAnchorLeft = Math.Max(0, zoomAnchorLeft - dt);
            var hudScale = Math.Clamp(1 + FlightHudOffset / 730f, .6f, 1f);
            var anchorScale = zoom * hudScale;
            var anchorCenter = new Vector2(Width * .5f, FlightHeight * .53f + Math.Min(0, FlightHudOffset) * .145f);
            var anchored = (zoomAnchorWorld - camera) * anchorScale + anchorCenter;
            camera -= (zoomAnchorScreen - anchored) / MathF.Max(.05f, anchorScale);
        }
        KeepPilotInFrame(ship);
        if (CanAutosave)
        {
            autosave += dt;
            if (autosave >= 90)
            {
                autosave = 0;
                if (campaignDirty || campaign.State.Tick != lastSavedTick) Save(announce: false);
            }
        }
        ProbeUpdate(updateBegan, elapsed);
        base.Update(gameTime);
    }

    private void UpdateRibbon(float dt)
    {
        var credits = campaign.Credits;
        creditDeltaSeconds = Math.Max(0, creditDeltaSeconds - dt);
        ribbonClaimLossSeconds = Math.Max(0, ribbonClaimLossSeconds - dt);
        corridorSampleIn -= dt;
        var openedCampaign = ribbonCampaign != campaign;
        if (openedCampaign)
        {
            ribbonCampaign = campaign;
            lastRibbonCredits = credits;
            creditDeltaSeconds = 0;
            ribbonClaimLossSeconds = 0;
            corridorSampleIn = 0;
            ResetFlightTracking();
        }
        if (lastRibbonCredits is { } previous && previous != credits)
        {
            creditDelta = (long)credits - previous;
            creditDeltaSeconds = 2.2f;
        }
        lastRibbonCredits = credits;
        if (corridorSampleIn > 0 && deck is not (Deck.Atlas or Deck.Charter)) return;
        var linked = campaign.ConnectedClaims();
        if (!openedCampaign && linked < ribbonClaims) ribbonClaimLossSeconds = 6;
        ribbonClaims = linked;
        corridorSampleIn = .25f;
    }

    private void ReadInput(double elapsed)
    {
        // A moderated agent plays with the scripted controller only. The desktop keyboard and mouse stay with the user.
        if (virtualPad is not null)
            ReadInput(elapsed, default, new MouseState(-10_000, -10_000, 0, ButtonState.Released, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released), true);
        else
        {
            var keyboard = Keyboard.GetState();
            var mouse = Mouse.GetState();
            ProbeKeyboardMouse(keyboard, mouse, IsActive);
            ReadInput(elapsed, keyboard, mouse, IsActive);
        }
    }

    private void ReadInput(double elapsed, KeyboardState keyboard, MouseState mouse, bool active, GamePadState? gamepad = null)
    {
        manualGunBearing = null;
        var startedInCockpit = deck == Deck.Cockpit;
        var pad = gamepad ?? (probeDirectory is null ? ReadFlightPad() : default);
        var previousPad = gamepad is null && probeDirectory is null ? previousSlotState : lastGamepad;
        if (probeDirectory is null && pad.IsConnected != lastGamepad.IsConnected && deck == Deck.FirstRun) focus = -1;
        lastGamepad = pad;
        if (active) ObserveController(pad, previousPad, keyboard, mouse);
        else controllerDirection = Point.Zero;
        bool PadPressed(Buttons button) => GamepadPressed(pad, previousPad, button);
        var bounds = Window.ClientBounds;
        var offset = new Vector2(mouse.X * (float)GraphicsDevice.PresentationParameters.BackBufferWidth / Math.Max(1, bounds.Width),
            mouse.Y * (float)GraphicsDevice.PresentationParameters.BackBufferHeight / Math.Max(1, bounds.Height));
        var onCanvas = TryMapPointer(offset, out cursor);
        bool Press(Keys key) => key != Keys.None && keyboard.IsKeyDown(key) && lastKeyboard.IsKeyUp(key);
        bool Down(string action) => bindings.Get(action) is var key && key != Keys.None && keyboard.IsKeyDown(key);
        bool PressBind(string action) => Press(bindings.Get(action));
        if (!active)
        {
            menuPointer = null;
            cockpitPointerHold = 0;
            cockpitPointerActive = false;
            pendingSurvey = false;
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (deck == Deck.Cockpit && mouse.Position != lastMouse.Position) mouseMovedInCockpit = true;
        if ((Press(Keys.F9) || Press(Keys.F10) && settings.VoiceOverAnnouncements) &&
            (keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl)) &&
            (keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift)) && MacVoiceOver.Supported)
        {
            if (Press(Keys.F9)) ToggleVoiceOver();
            else QueueVoiceOverStatus(DescribeFlightStatus(), urgent: true);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (!ControllerPanelOpen && CanOpenDestinations && PadPressed(Buttons.RightStick))
        {
            SetControllerPanel(destinations: true);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (ControllerPanelOpen)
        {
            ReadControllerPanel(pad, previousPad, elapsed, keyboard, mouse, onCanvas);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (modMenu && (PressBind(Bind.Back) || PadPressed(Buttons.B)))
        {
            modMenu = false;
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (commandMenuOpen && (PressBind(Bind.Back) || PadPressed(Buttons.B)))
        {
            ToggleCommands();
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        // On a plotted practice course the flight binding owns Jump. Back still exits from Atlas.
        var flyingDrillCourse = practice is { Drill.Id: 16 } && deck == Deck.Cockpit && claimCourse != null;
        if (practice != null && (PressBind(Bind.Back) || !flyingDrillCourse && PadPressed(Buttons.B)))
        {
            EndDrill();
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (ReadCockpitPointer(pad, previousPad, elapsed) || ReadMenuPointer(pad, previousPad, elapsed))
        {
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (deck == Deck.Settings && !modMenu && saveHistory == null && pendingPadSwap == null &&
            rebindingAction == null && PadPressed(Buttons.Y))
        {
            OpenTraining();
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (trainingOpen && !trainingBeforeLaunch && CanReviewCompany &&
            (PadPressed(Buttons.X) || companyPlan && (PadPressed(Buttons.B) || PressBind(Bind.Back))))
        {
            ToggleCompanyPlan();
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (trainingOpen && !trainingBeforeLaunch && !companyPlan && (PadPressed(Buttons.Y) ||
            fieldNotes && (PadPressed(Buttons.B) || PressBind(Bind.Back))))
        {
            fieldNotes = !fieldNotes;
            focus = -1;
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (deck is Deck.FirstRun or Deck.Setup)
        {
            var direction = pad.IsConnected ? RepeatControllerDirection(pad, elapsed) : Point.Zero;
            if (PressBind(Bind.PrimaryFocus) || PadPressed(Buttons.RightShoulder))
            {
                if (trainingOpen && !trainingBeforeLaunch && !companyPlan) focus = hotspots.FindIndex(h => h.Label == LessonLink);
                else FocusPrimaryAction();
            }
            if (direction.Y != 0 || PressBind(Bind.FocusUp) || PressBind(Bind.FocusDown))
                MoveFocusVertically(direction.Y != 0 ? direction.Y : PressBind(Bind.FocusDown) ? 1 : -1);
            if (direction.X != 0 || PressBind(Bind.FocusLeft) || PressBind(Bind.FocusRight))
                MoveFocusAcross(direction.X != 0 ? direction.X : PressBind(Bind.FocusRight) ? 1 : -1);
            if (PressBind(Bind.Activate) || PadPressed(Buttons.A))
            {
                if (focus < 0 || focus >= hotspots.Count) FocusPrimaryAction();
                ActivateFocused();
            }
            else if (PressBind(Bind.Back) || PadPressed(Buttons.B))
            {
                if (trainingOpen) LeaveTraining(trainingBeforeLaunch);
                else if (deck == Deck.FirstRun) SkipFirstRun();
                else if (drillMenu) { drillMenu = false; Navigate(drillReturn); }
            }
            else if (onCanvas && mouse.LeftButton == ButtonState.Pressed && lastMouse.LeftButton == ButtonState.Released)
                ActivateAt(cursor);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (deck == Deck.Ending)
        {
            var direction = pad.IsConnected ? RepeatControllerDirection(pad, elapsed) : Point.Zero;
            if (direction.X != 0 || Press(Keys.Left) || Press(Keys.Right))
                MoveFocusAcross(direction.X != 0 ? direction.X : Press(Keys.Left) ? -1 : 1);
            if (Press(Keys.Escape) || PadPressed(Buttons.B)) ContinueAfterEnding();
            else if (Press(Keys.Enter) || PadPressed(Buttons.A))
            {
                if (focus < 0 || focus >= hotspots.Count) FocusPrimaryAction();
                ActivateFocused();
            }
            else if (onCanvas && mouse.LeftButton == ButtonState.Pressed && lastMouse.LeftButton == ButtonState.Released)
                ActivateAt(cursor);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (deck == Deck.Recovery)
        {
            if (PressBind(Bind.Activate) || PressBind(Bind.Back) || PadPressed(Buttons.A)) AcceptRecovery();
            else if (onCanvas && mouse.LeftButton == ButtonState.Pressed && lastMouse.LeftButton == ButtonState.Released)
                ActivateAt(cursor);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (naming != null)
        {
            EditControllerName(pad, previousPad, elapsed, keyboard);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        if (deck == Deck.Settings && rebindingAction is not null)
        {
            if (PadPressed(Buttons.B))
            {
                rebindingAction = null;
                bindingNotice = "REBIND CANCELLED";
            }
            else HandleBindingCapture(keyboard);
            lastKeyboard = keyboard;
            lastMouse = mouse;
            return;
        }
        var padCapture = deck == Deck.Settings && pendingPadSwap is not null && pad.IsConnected;
        if (padCapture) CaptureFlightButton(pendingPadSwap!.Value, pad, previousPad);
        var controllerOwnsFrame = padCapture || ReadControllerDeck(pad, previousPad, elapsed);
        if (deck == Deck.Cockpit && PressBind(Bind.Power))
            Apply(new RoutePower(campaign.Flagship.Id, NextEnum(campaign.Flagship.Fit.Tune.Power)));
        if (PressBind(Bind.Pilot)) Navigate(Deck.Cockpit);
        if (PressBind(Bind.Atlas) || PressBind(Bind.AtlasAlt)) Navigate(deck == Deck.Atlas ? Deck.Cockpit : Deck.Atlas);
        if (PressBind(Bind.Fleet))
        {
            if (FleetLockReason is { } reason) Toast(reason, false);
            else Navigate(Deck.Fleet);
        }
        if (PressBind(Bind.Charters))
        {
            if (CharterLockReason is { } reason) Toast(reason, false);
            else Navigate(Deck.Charter);
        }
        if (PressBind(Bind.Station)) OpenLocalStation();
        if (PressBind(Bind.AtlasOpen)) Navigate(Deck.Atlas);
        if (PressBind(Bind.DisplayToggle)) CycleDisplayMode();
        if (PressBind(Bind.Operations)) OpenMiningOperations();
        if (PressBind(Bind.Save)) Save(announce: true);
        if (PressBind(Bind.HomeDefence) && HomeDefenceAlert() is not null) OpenHomeDefence();
        if (PressBind(Bind.Restore) && !campaign.IsIronman) Restore();
        if (PressBind(Bind.Handbook)) Navigate(Deck.Help);
        if (deck == Deck.Help && PressBind(Bind.HelpGuide)) ToggleFlightGuide();
        if (PressBind(Bind.Pause))
        {
            if (deck == Deck.Cockpit && ClaimCourseInterrupted && claimCourse is { } interrupted)
                UpdateClaimCourse(interrupted.Destination);
            else if (deck == Deck.Atlas || planningPaused && IsPlanningConsole)
                TogglePlanningPause();
            else if (deck != Deck.Settings)
            {
                Navigate(Deck.Atlas);
                SetPlanningPause(true);
            }
        }
        if (PressBind(Bind.Back))
        {
            if (whatsNewOpen) CloseWhatsNew(false);
            else if (deck == Deck.Settings && saveHistory is not null) saveHistory = null;
            else if (deck == Deck.Settings) CloseSettings();
            else if (deck == Deck.Cockpit && radialPinned) radialPinned = false;
            else if (deck == Deck.Atlas && postureDraft is not null) postureDraft = null;
            else if (deck == Deck.Atlas && routeDraft is not null) CancelRouteDraft();
            else if (deck == Deck.Atlas && occupiedClaimReview is not null) occupiedClaimReview = null;
            else if (deck == Deck.Help) Navigate(Deck.Cockpit);
            else OpenSettings();
        }
        if (deck == Deck.Cockpit && PressBind(Bind.Dock)) ToggleHelmBerth(preselectSale: true);
        else if (deck == Deck.Station && PressBind(Bind.Dock) && campaign.Flagship.Docked)
        {
            if (Apply(new Dock()).Ok) Navigate(Deck.Cockpit);
        }
        if (deck == Deck.Cockpit && PressBind(Bind.Jump))
            JumpFromHelm(keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl) ? Departure.Ready :
                keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift) ? Departure.Together : Departure.Standard);
        if (deck == Deck.Cockpit && PressBind(Bind.Cutter)) Apply(new LaunchCutter());
        if (deck == Deck.Cockpit && PressBind(Bind.Tender)) Apply(new LaunchTender());
        if (deck == Deck.Cockpit && PressBind(Bind.Plant))
            Apply(new ServicePlant(campaign.Flagship.Fit.Plant == Module.Fractionator ? Material.Ice : Material.Ore));
        if (deck == Deck.Cockpit && PressBind(Bind.Gate)) ChooseNearestGate();
        if (deck == Deck.Atlas && routeDraft is null && postureDraft is null)
        {
            if (occupiedClaimReview is null && PressBind(Bind.AtlasWaypoint)) MarkWaypoint();
            else if (occupiedClaimReview is null && PressBind(Bind.AtlasPlot)) PlotFlight();
            else if (PressBind(Bind.LayerClaims)) ChooseAtlasLayer(ChartLayer.Claims);
            else if (PressBind(Bind.LayerRoutes)) ChooseAtlasLayer(ChartLayer.Routes);
            else if (PressBind(Bind.LayerMarkets)) ChooseAtlasLayer(ChartLayer.Markets);
            else if (PressBind(Bind.LayerProduction)) ChooseAtlasLayer(ChartLayer.Production);
        }
        if (PressBind(Bind.WorkspaceFocus)) FocusCommandWorkspace();
        // The wheel opens on the middle button so a held right button keeps firing.
        var middleDown = deck == Deck.Cockpit && navCooldown == 0 && mouse.MiddleButton == ButtonState.Pressed;
        if (!middleDown)
        {
            radialHoldSeconds = 0;
            radialSelectedThisHold = false;
        }
        else if (!radialSelectedThisHold)
            radialHoldSeconds += (float)(elapsed > 0 ? elapsed : 1d / 60d);
        radialHeld = middleDown && radialHoldSeconds >= .16f && !radialSelectedThisHold;
        if (deck == Deck.Cockpit && RadialOpen)
        {
            for (var i = 0; i < Bind.CutModes.Length; i++)
                if (PressBind(Bind.CutModes[i])) { SelectCutMode(i); break; }
        }
        if (onCanvas && mouse.ScrollWheelValue != lastMouse.ScrollWheelValue)
        {
            var change = Math.Sign(mouse.ScrollWheelValue - lastMouse.ScrollWheelValue);
            if (deck == Deck.Fleet)
                fleetOffset = Math.Clamp(fleetOffset - change, 0, Math.Max(0, OwnedFleet().Count(FleetMatches) - FleetVisibleRows));
            else if (deck == Deck.Station && service == ServicePage.Fittings && workshopShip is null)
                fittingPage = Math.Clamp(fittingPage - change, 0,
                    Math.Max(0, (Catalog.ModulesForSlot(slot).Length + FittingRows - 1) / FittingRows - 1));
            else if (deck == Deck.Cockpit)
            {
                if (RadialOpen) CycleCutMode(change);
                else if (desiredZoom < 0.47f && change < 0) Navigate(Deck.Atlas);
                else
                {
                    // Anchor the world point under the pointer so zooming keeps the
                    // same asteroid, ship or station at the cursor.
                    if (onCanvas && zoom >= 0.47f && cursor != cursorInitial)
                    {
                        var before = Unproject(cursor);
                        zoomAnchorWorld = before;
                        zoomAnchorScreen = cursor;
                        var candidate = Math.Clamp(desiredZoom * (change > 0 ? 1.13f : 1f / 1.13f), 0.44f, 2.1f);
                        if (reducedMotion)
                        {
                            zoom = candidate;
                            desiredZoom = candidate;
                            zoomAnchorLeft = 0f;
                            var hudScale = Math.Clamp(1 + FlightHudOffset / 730f, .6f, 1f);
                            var anchorScale = zoom * hudScale;
                            var anchorCenter = new Vector2(Width * .5f, FlightHeight * .53f + Math.Min(0, FlightHudOffset) * .145f);
                            var desiredCamera = before - (cursor - anchorCenter) / MathF.Max(.05f, anchorScale);
                            camera += desiredCamera - camera;
                        }
                        else
                        {
                            desiredZoom = candidate;
                            zoomAnchorLeft = .55f;
                        }
                    }
                    else desiredZoom = Math.Clamp(desiredZoom * (change > 0 ? 1.13f : 1f / 1.13f), 0.44f, 2.1f);
                }
            }
        }
        if (deck != Deck.Cockpit && (PressBind(Bind.FocusDown) || PressBind(Bind.FocusUp)))
            MoveDeckFocusVertically(PressBind(Bind.FocusDown) ? 1 : -1);
        if (deck != Deck.Cockpit && (PressBind(Bind.FocusRight) || PressBind(Bind.FocusLeft)))
        {
            var direction = PressBind(Bind.FocusRight) ? 1 : -1;
            var name = focus >= 0 && focus < hotspots.Count ? hotspots[focus].Label : null;
            var adjustLevel = (deck == Deck.Help || deck == Deck.Settings) &&
                (keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift));
            if (adjustLevel && IsMixerLabel(name)) AdjustSettingSlider(name!, direction * .05f);
            else if (!MoveChartFocus(direction, 0)) MoveFocusAcross(direction);
        }
        if (deck != Deck.Cockpit && PressBind(Bind.PrimaryFocus)) FocusPrimaryAction();
        if (deck != Deck.Cockpit && PressBind(Bind.Activate)) ActivateFocused();
        if (commandMenuOpen && onCanvas && cursor.Y >= 84 && mouse.LeftButton == ButtonState.Pressed &&
            lastMouse.LeftButton == ButtonState.Released) commandMenuOpen = false;
        var usedClick = onCanvas && mouse.LeftButton == ButtonState.Pressed && lastMouse.LeftButton == ButtonState.Released &&
            ActivateAt(cursor);
        bool FlightPressed(Buttons action) => FlightDown(pad, action) && !FlightDown(previousPad, action);
        var padFlight = pad.IsConnected && deck == Deck.Cockpit && !controllerOwnsFrame;
        var padThrust = 0f;
        var padStrafe = 0f;
        Numerics? padAim = null;
        var padMine = false;
        var padFire = false;
        var padScan = false;
        if (padFlight)
        {
            var movement = bindings.SwapFlightSticks ? pad.ThumbSticks.Right : pad.ThumbSticks.Left;
            var aimStick = bindings.SwapFlightSticks ? pad.ThumbSticks.Left : pad.ThumbSticks.Right;
            var move = new Numerics(movement.X, settings.InvertThrust ? movement.Y : -movement.Y);
            var sight = new Numerics(aimStick.X, settings.InvertAim ? aimStick.Y : -aimStick.Y);
            var steer = settings.ShipRelativeMovement ? sight : move;
            if (steer.LengthSquared() > stickDeadZone * stickDeadZone)
                padAim = campaign.Flagship.Position + Numerics.Normalize(steer) * 320f;
            if (settings.ShipRelativeMovement)
            {
                padThrust = ShapeResponse(ControllerAxis(-move.Y));
                padStrafe = ShapeResponse(ControllerAxis(move.X));
            }
            else
            {
                // The first quarter of active stick travel turns the hull in place.
                var power = Math.Max(0, (ControllerAxis(move.Length()) - .25f) / .75f);
                if (power > 0)
                {
                    var demand = Numerics.Normalize(move) * power;
                    var shaped = ShapeDemand(demand.X, demand.Y);
                    padThrust = -shaped.Y;
                    padStrafe = shaped.X;
                }
                if (sight.LengthSquared() > stickDeadZone * stickDeadZone && !campaign.Flagship.Docked)
                    manualGunBearing = MathF.Atan2(sight.Y, sight.X);
            }
            padMine = FlightDown(pad, Buttons.LeftTrigger);
            padFire = FlightDown(pad, Buttons.RightTrigger);
            padScan = FlightDown(pad, Buttons.X);
            // A menu consumes the press that closed it. Accept the next distinct
            // button edge even while held flight axes are still cooling down.
            if (FlightPressed(Buttons.A)) ToggleHelmBerth(preselectSale: true);
            else if (FlightPressed(Buttons.B))
            {
                if (radialPinned) radialPinned = false;
                else JumpFromHelm();
            }
            else if (FlightPressed(Buttons.RightShoulder) && (campaign.Flagship.Docked ||
                campaign.Local.Port == null && campaign.AssessAnchor(campaign.Flagship.Sector) is { Ready: true })) OpenLocalStation();
            else if (campaign.Flagship.Docked && CharterLockReason is null && FlightPressed(Buttons.LeftShoulder))
                Navigate(Deck.Charter);
            else if (ReadControllerWingOrder(FlightPressed, FlightDown(pad, Buttons.LeftShoulder))) { }
            else if (FlightPressed(Buttons.DPadUp)) ChooseNearestGate();
            else if (FlightPressed(Buttons.DPadDown)) ToggleFlightAssist();
            else if (FlightPressed(Buttons.DPadLeft)) CycleCutMode(-1);
            else if (FlightPressed(Buttons.DPadRight)) CycleCutMode(1);
        }
        var turn = (Down(Bind.TurnRight) || Down(Bind.TurnRightAlt) ? 1 : 0) -
            (Down(Bind.TurnLeft) || Down(Bind.TurnLeftAlt) ? 1 : 0);
        if (deck == Deck.Cockpit && PressBind(Bind.FlightAssist)) ToggleFlightAssist();
        var thrust = (Down(Bind.Thrust) || Down(Bind.ThrustAlt) ? 1 : 0) -
            (Down(Bind.Reverse) ? 1 : 0) + padThrust;
        var strafe = (Down(Bind.StrafeRight) ? 1 : 0) - (Down(Bind.StrafeLeft) ? 1 : 0) + padStrafe;
        var brake = padFlight && FlightDown(pad, Buttons.LeftShoulder) || Down(Bind.Brake) || Down(Bind.BrakeAlt) || Down(Bind.BrakeArrow);
        if (pendingDash && deck == Deck.Cockpit && navCooldown == 0)
        {
            // The selected tile owns the dash direction; live axes cannot cancel or turn it.
            thrust = 0f;
            strafe = pendingDashDirection;
            padThrust = 0f;
            padStrafe = 0f;
        }
        var cockpitFlight = deck == Deck.Cockpit && !campaign.Flagship.Docked;
        // Toggle mode latches on a press; braking, berthing or leaving the cockpit releases the latch.
        bool Latch(bool toggle, ref bool latched, bool pressed, bool held)
        {
            if (!toggle)
            {
                latched = false;
                return held;
            }
            if (!cockpitFlight || brake) return latched = false;
            if (pressed) latched = !latched;
            return latched;
        }
        if (!cockpitFlight || brake) controllerDrift = false;
        var shiftHeld = Down(Bind.CursorAim) || Down(Bind.CursorAimAlt);
        if (settings.ToggleCursorAim)
        {
            if (deck == Deck.Cockpit && (PressBind(Bind.CursorAim) || PressBind(Bind.CursorAimAlt))) cursorAimLatched = !cursorAimLatched;
            shiftHeld = cursorAimLatched;
        }
        else cursorAimLatched = false;
        var overFlight = onCanvas && cursor.Y > 90 && cursor.Y < 747 + FlightHudOffset;
        var contactPicking = deck == Deck.Cockpit && overFlight && !RadialOpen &&
            (keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl));
        if (contactPicking && !usedClick && mouse.LeftButton == ButtonState.Pressed &&
            lastMouse.LeftButton == ButtonState.Released)
            PickWorldOverviewContact(cursor);
        var mouseMine = overFlight && !contactPicking && !usedClick && mouse.LeftButton == ButtonState.Pressed && !RadialOpen;
        var mouseFire = overFlight && mouse.RightButton == ButtonState.Pressed && !RadialOpen;
        var cutRaw = mouseMine || Down(Bind.Cut) || padMine;
        var fireRaw = mouseFire || Down(Bind.Fire) || padFire;
        var cutPressed = padFlight && FlightPressed(Buttons.LeftTrigger) ||
            deck == Deck.Cockpit && PressBind(Bind.Cut) ||
            deck == Deck.Cockpit && mouseMine && lastMouse.LeftButton == ButtonState.Released;
        var firePressed = padFlight && FlightPressed(Buttons.RightTrigger) ||
            deck == Deck.Cockpit && PressBind(Bind.Fire) ||
            deck == Deck.Cockpit && mouseFire && lastMouse.RightButton == ButtonState.Released;
        var cutHeld = Latch(settings.ToggleCut, ref cutLatched, cutPressed, cutRaw);
        var fire = Latch(settings.ToggleFire, ref fireLatched, firePressed, fireRaw);
        var mineInput = cutMode == 0 && cutHeld;
        var assayInput = Down(Bind.Precision) || cutMode == 1 && cutHeld;
        var stripInput = Down(Bind.Strip) || cutMode == 2 && cutHeld;
        var pulseInput = Down(Bind.Pulse) || cutMode == 3 && cutHeld;
        var skimInput = Down(Bind.Skim) || cutMode == 4 && cutHeld;
        // Preserve a distinct survey tap between ticks, even while the launch transition
        // suppresses held controls. Never turn the button that closed a menu into a scan.
        if (!startedInCockpit || deck != Deck.Cockpit || campaign.Flagship.Docked ||
            planningPaused || campaign.State.TacticalPaused)
            pendingSurvey = false;
        else if (PressBind(Bind.Scan) || padFlight && FlightPressed(Buttons.X))
            pendingSurvey = true;
        var scanInput = Down(Bind.Scan) || padScan;
        var boost = padFlight && FlightDown(pad, Buttons.RightShoulder) || Down(Bind.Boost);
        var travel = padFlight && FlightDown(pad, Buttons.LeftStick) || Down(Bind.Travel);
        boost = Latch(settings.ToggleBoost, ref boostLatched,
            padFlight && FlightPressed(Buttons.RightShoulder) || deck == Deck.Cockpit && PressBind(Bind.Boost), boost);
        travel = Latch(settings.ToggleTravel, ref travelLatched,
            padFlight && FlightPressed(Buttons.LeftStick) || deck == Deck.Cockpit && PressBind(Bind.Travel), travel);
        var retro = padFlight && FlightDown(pad, Buttons.RightStick) || Down(Bind.Retro);
        drifting = Down(Bind.Drift) || controllerDrift;
        var dash = PressBind(Bind.Dash) || pendingDash;
        var vent = PressBind(Bind.Vent) || pendingVent;
        var helmReferencePressed = !CtrlHeld(keyboard) && Array.Exists(Bind.HelmReferences, PressBind);
        var explicitAim = shiftHeld || mouseMine || mouseFire;
        var passiveAim = mouseSteering && mouseMovedInCockpit && !controllerActive &&
            reference == Reference.None && !helmReferencePressed;
        var cursorAim = overFlight && !contactPicking && !RadialOpen && (explicitAim || passiveAim);
        // Velocity steering reads mouse travel as a turn rate; holding cursor aim still points the bow at the cursor.
        var velocitySteer = settings.MouseVelocitySteering && cursorAim && !shiftHeld && deck == Deck.Cockpit && !campaign.Flagship.Docked;
        var stickTurn = MouseStickTurn(velocitySteer, (float)elapsed);
        Numerics? aim = cursorAim && !velocitySteer && !campaign.Flagship.Docked ? N(Unproject(cursor)) : null;
        if (padAim is { } padPoint) aim = padPoint;
        var controls = deck == Deck.Cockpit && navCooldown == 0
            ? new FlightInput(Math.Clamp(turn + stickTurn, -1f, 1f), Math.Clamp(thrust, -1f, 1f), brake, scanInput, mineInput,
                fire, aim, assayInput, pulseInput, stripInput, skimInput, Math.Clamp(strafe, -1f, 1f), flightAssist,
                boost, travel, retro, drifting, dash, vent)
            {
                WeaponBearing = manualGunBearing,
                ScreenRelative = !settings.ShipRelativeMovement && (padThrust != 0 || padStrafe != 0) &&
                    thrust == padThrust && strafe == padStrafe
            }
            : new FlightInput(0, 0, true, false, false, false);
        if (deck == Deck.Cockpit && navCooldown == 0 && !RadialOpen)
        {
            ReadWingOrders(keyboard);
            ReadHelm(keyboard, controls);
        }
        if (deck != Deck.Help && deck != Deck.Settings && !planningPaused)
        {
            var waiting = CanWaitAtPort && (pad.IsConnected && pad.Triggers.Right > .8f || keyboard.IsKeyDown(Keys.RightShift));
            RunTicks(waiting ? elapsed * 4 : elapsed, controls);
        }
        lastKeyboard = keyboard;
        lastMouse = mouse;
    }

    // Only a deliberate hold in a docked console accelerates the ordinary fixed
    // steps. The flight trigger keeps its combat binding as soon as we leave.
    private bool CanWaitAtPort => practice == null && !demoMode && !planningPaused && !campaign.State.TacticalPaused &&
        deck is Deck.Fleet or Deck.Station or Deck.Charter && campaign.Flagship.Docked && campaign.Local.HostileSeconds <= 0 &&
        campaign.PendingEnding == null && campaign.State.Progress.LastRecovery is not { Acknowledged: false };

    private string WaitKey => controllerActive ? PadLabel(Buttons.RightTrigger) : "Right Shift";

    private void TogglePlanningPause() => SetPlanningPause(!planningPaused);

    private void SetPlanningPause(bool paused)
    {
        if (planningPaused == paused) return;
        planningPaused = paused;
        flightClock.Reset();
    }

    private bool focusFirstSale;

    private void ToggleHelmBerth() => ToggleHelmBerth(preselectSale: false);

    private void ToggleHelmBerth(bool preselectSale)
    {
        if (!Apply(new Dock()).Ok || !campaign.Flagship.Docked) return;
        laneLocked = claimCourse is not null;
        selectedSector = campaign.Flagship.Sector;
        focusFirstSale = preselectSale && campaign.Flagship.Payload > 0 && !FirstSaleComplete;
        if (focusFirstSale) service = ServicePage.Exchange;
        Navigate(Deck.Station);
    }

    private void OpenLocalStation()
    {
        selectedSector = campaign.Flagship.Sector;
        if (campaign.Local.Port is null && service != ServicePage.Facilities)
        {
            service = ServicePage.Facilities;
            if (deck == Deck.Station && portraitConsole) FitViewport();
        }
        Navigate(Deck.Station);
    }

    private void JumpFromHelm(Departure departure = Departure.Standard)
    {
        var origin = campaign.Flagship.Sector;
        if (claimCourse is { } course)
        {
            var shownGate = selectedJump;
            if (!RefreshCourse(course) || claimCourse is null) return;
            if (selectedJump != shownGate)
            {
                Toast($"Course updated via {campaign.Spec(selectedJump).Name}.", true);
                return;
            }
        }
        // A rejected jump should not replace the opening mining marker with an unsolicited gate.
        if (laneLocked || claimCourse is not null || FirstSaleComplete || !settings.OnboardingEnabled)
            laneLocked = campaign.CanPilotJump(origin, selectedJump);
        if (!Apply(new Jump(selectedJump, departure)).Ok) return;
        if (practice is { Drill.Id: 16 } run && claimCourse is { Anchor: false }) run.CourseJumps++;
        ReleaseHelm();
        laneLocked = false;
        selectedSector = campaign.Flagship.Sector;
        selectedJump = origin;
        if (claimCourse is { } arrival) RefreshCourse(arrival);
    }

    private bool ActivateAt(Vector2 location)
    {
        for (var i = hotspots.Count - 1; i >= 0; i--)
        {
            if (!hotspots[i].Rect.Contains(location.ToPoint())) continue;
            if (hotspots[i].Enabled)
            {
                focus = i;
                pointerActivation = true;
                ProbeActivation(hotspots[i], controllerActive ? "controller_pointer" : "mouse");
                try { hotspots[i].Activate(); }
                finally { pointerActivation = false; }
            }
            return true;
        }
        return false;
    }

    private void MoveFocus(int direction)
    {
        for (var i = 0; i < hotspots.Count; i++)
        {
            focus = (focus + direction + hotspots.Count) % hotspots.Count;
            if (hotspots[focus].Focusable) return;
        }
    }

    private void FocusCommandWorkspace()
    {
        var label = deck switch
        {
            Deck.Atlas when routeDraft is null && postureDraft is null => campaign.Spec(selectedSector).Name,
            Deck.Fleet when !showCrewPostings => orderDuty.ToString().ToUpperInvariant(),
            _ => null
        };
        if (label is null) return;
        var target = hotspots.FindIndex(item => item.Enabled && item.Label == label);
        if (target >= 0) focus = target;
    }

    private void MoveFocusAcross(int direction)
    {
        if (focus < 0 || focus >= hotspots.Count)
        {
            // An award changing identity clears focus. Right enters the new tray without claiming it.
            if (deck == Deck.Charter && direction > 0 && (focus = FirstRewardChoice(hotspots)) >= 0) return;
            MoveFocus(direction);
            return;
        }

        var origin = hotspots[focus].Rect;
        var best = int.MaxValue;
        for (var i = 0; i < hotspots.Count; i++)
        {
            var item = hotspots[i];
            if (!item.Focusable || item.Rect.Top >= origin.Bottom || item.Rect.Bottom <= origin.Top) continue;
            var distance = direction * (item.Rect.Center.X - origin.Center.X);
            if (distance <= 0) continue;
            var score = distance + 2 * Math.Abs(item.Rect.Center.Y - origin.Center.Y);
            if (score >= best) continue;
            best = score;
            focus = i;
        }
    }

    private void MoveFocusVertically(int direction)
    {
        if (focus < 0 || focus >= hotspots.Count)
        {
            // The compact pane tabs can send Down into the right-hand order column
            // before any ship is focused. Start in the visible roster when available.
            if (deck == Deck.Fleet && direction > 0)
            {
                var first = hotspots.FindIndex(item => item.Focusable && item.Rect == FirstRegistryCard);
                if (first >= 0)
                {
                    focus = first;
                    return;
                }
            }
            MoveFocus(direction);
            return;
        }

        var origin = FocusPosition(hotspots[focus]);
        var columnWeight = deck == Deck.Fleet ? 1f : 4f;
        var best = float.PositiveInfinity;
        var next = -1;
        for (var i = 0; i < hotspots.Count; i++)
        {
            if (!hotspots[i].Focusable) continue;
            var delta = FocusPosition(hotspots[i]) - origin;
            var distance = direction * delta.Y;
            if (distance <= 8) continue;
            var score = distance * distance + delta.X * delta.X * columnWeight;
            if (score >= best) continue;
            best = score;
            next = i;
        }

        if (next >= 0) focus = next;
        else MoveFocus(direction);
    }

    private Vector2 FocusPosition(Hotspot item) => FocusPosition(item.Rect.Center.ToVector2());

    private Vector2 FocusPosition(Vector2 center)
    {
        if (stackedAtlas)
        {
            if (MapPointBetween(center, atlasBodySource, atlasBodyViewport, out var body)) return body;
            if (atlasDossier && MapPointBetween(center, AtlasChartSource, atlasOverviewViewport, out var chart)) return chart;
            if (MapPointBetween(center, new(0, 0, Width, AtlasMastheadHeight), atlasHeaderViewport, out var header)) return header;
        }
        return AdaptiveConsole && MapConsolePointer(center, toCanvas: false, out var mapped) ? mapped : center;
    }

    private bool HasKeyboardFocus(Rectangle bounds, string label) => menuPointer == null && (deck != Deck.Cockpit || ControllerPanelOpen || cockpitPointerActive) && focus >= 0 && focus < hotspots.Count &&
        hotspots[focus].Rect == bounds && hotspots[focus].Label == label;

    private void RunTicks(double elapsed, FlightInput input, int maxSteps = int.MaxValue)
    {
        if (campaign.State.TacticalPaused) return;
        skimHeld = input.Skim;
        cutterHeld = input.Mine || input.Assay || input.Strip || input.Pulse || input.Skim;
        heldCutMode = input.Skim ? 4 : input.Pulse ? 3 : input.Assay ? 1 : input.Strip ? 2 : input.Mine ? 0 : null;
        var previousIce = campaign.Flagship.Cargo.Ice;
        var steps = Math.Min(maxSteps, flightClock.Advance(elapsed));
        ProbeHelm(input, steps);
        if (steps > 0)
        {
            if (pendingDash && input.Dash)
            {
                pendingDash = false;
                pendingDashDirection = 0;
            }
            if (pendingVent && input.Vent) pendingVent = false;
        }
        if (steps > 0 || !cutterHeld) observedCut = null;
        if (steps > 0 && pendingSurvey)
        {
            input = input with { Scan = true };
            pendingSurvey = false;
        }
        for (var i = 0; i < steps; i++)
        {
            if (!benchmarkProbe)
            {
                RecordPoses(poseBefore);
                campaign.Step(HelmInput(input));
                if (practice is { } activeDrill)
                {
                    if (activeDrill.Drill.Id == 15)
                        activeDrill.HoldTicks = HoldingDrillRock() ? activeDrill.HoldTicks + 1 : 0;
                    activeDrill.DriftingNow = input.Drift;
                    if (campaign.Flagship.DriveOutput.Boosting) activeDrill.ShieldBurstUsed = true;
                    if (input.Vent && campaign.Flagship.VentTicks > 0) activeDrill.Vented = true;
                }
                if (campaign.State.Progress.LastRecovery is { Acknowledged: false } || demoMode && campaign.DemoComplete) break;
            }
            else
            {
                var start = Stopwatch.GetTimestamp();
                campaign.Step(input);
                RecordBenchmarkStep(start);
            }
        }
        if (steps > 0) RecordPoses(poseAfter);
        fuelTipSeconds = Math.Max(0, fuelTipSeconds - steps * Campaign.StepTime);
        if (deck == Deck.Cockpit && previousIce == 0 && campaign.Flagship.Cargo.Ice > 0 &&
            fuelTipShownFor != campaign.State.Progress)
        {
            fuelTipShownFor = campaign.State.Progress;
            fuelTipSeconds = 8;
        }
        if (practice is { } run)
        {
            UpdateDrill(run);
            PresentSignals();
            return;
        }
        PresentSignals();
        if (!benchmarkProbe)
        {
            OpenPendingRecovery();
            OpenPendingEnding();
            OpenTowedFlagship();
            CheckDemoEnd();
        }
    }

    private void OpenPendingRecovery()
    {
        if (deck == Deck.Recovery || campaign.State.Progress.LastRecovery is not { Acknowledged: false }) return;
        EndDesign();
        selectedSector = campaign.Flagship.Sector;
        selectedJump = FirstLane(selectedSector);
        laneLocked = false;
        claimCourse = null;
        SelectShip(campaign.Flagship);
        constructionAnchor = null;
        camera = X(campaign.Flagship.Position);
        effects.Clear();
        flightClock.Reset();
        toastSeconds = 0;
        hudBump = 0;
        Navigate(Deck.Recovery);
    }

    private void AcceptRecovery()
    {
        if (campaign.State.Progress.LastRecovery is not { Acknowledged: false } recovery ||
            !Apply(new AcknowledgeRecovery(recovery.At)).Ok) return;
        service = ServicePage.Exchange;
        Navigate(campaign.Flagship.Docked ? Deck.Station : Deck.Cockpit);
    }

    private void PresentSignals()
    {
        if (campaign.Signals.Count == 0) return;
        foreach (var signal in campaign.Signals)
        {
            if (probeDirectory is not null && signal.Kind is NoticeKind.Dock or NoticeKind.Undock or NoticeKind.Jump)
                presentedTransitions[(int)signal.Kind]++;
            if (signal.Kind == NoticeKind.Beam && signal.Source == campaign.Flagship.Id &&
                signal.Beam is BeamOutcome.RockCut or BeamOutcome.PrecisionCut or BeamOutcome.StripCut)
                observedCut = signal.Beam;
            var playerHit = signal.Subject == campaign.Flagship.Id;
            ProbeSignal(signal, playerHit);
            ObservePresentationSignal(signal, playerHit);
            if (CanAnnounce) QueueVoiceOverSignal(signal, playerHit);
            if (deck == Deck.Cockpit || signal.Kind is NoticeKind.Trade or NoticeKind.Claim or NoticeKind.Dock or NoticeKind.Undock)
                audio.Play(signal, campaign.Flagship.Position, worldTime, muted, playerHit);
            RecordSignalJuice(signal, playerHit);
            RecordSignalRumble(signal, playerHit);
            effects.Receive(signal, reducedMotion || settings.LowFlash, playerHit);
            if (signal.Kind == NoticeKind.Break && signal.Subject is { } lost) ShowShipKill(signal, lost);
            ObserveIncomingHit(signal, playerHit);
        }
        campaign.ClearSignals();
    }

    private void Navigate(Deck next)
    {
        if (deck == next || practice?.Allows(next) == false) return;
        if (deck == Deck.Station) CloseOrderTools();
        shipToolsOpen = false;
        expandedPort = null;
        commandMenuOpen = false;
        flightTacticsExpanded = fleetOutlinerExpanded = false;
        if (deck == Deck.Settings)
        {
            modMenu = false;
            rebindingAction = null;
            bindingNotice = "";
        }
        ReleaseHelm();
        if (deck == Deck.Atlas)
        {
            waypoint = null;
            CancelRouteDraft();
            postureDraft = null;
            occupiedClaimReview = null;
        }
        if (next == Deck.Cockpit)
        {
            SetPlanningPause(false);
            mouseMovedInCockpit = false;
        }
        else if (deck == Deck.Help && next == Deck.Atlas) SetPlanningPause(true);
        if (deck == Deck.Station)
        {
            freightBoard = false;
            pendingSwap = null;
            paletteOrder = null;
        }
        if (deck == Deck.Fleet) showCrewPostings = false;
        pendingSurvey = false;
        cockpitPointerActive = false;
        cockpitPointerHold = 0;
        if (next == Deck.Cockpit) menuPointer = null;
        deck = next;
        if (next == Deck.Help && controllerActive && handbookPage == HandbookPage.Controls) handbookPage = HandbookPage.Controller;
        if (next == Deck.Atlas) atlasDossier = true;
        consolePane = ConsolePane.Overview;
        FitViewport();
        deckBlend = reducedMotion ? 1 : 0;
        focus = -1;
        navCooldown = 0.16f;
        if (next == Deck.Fleet)
        {
            var fleet = OwnedFleet();
            if (selectedShip == campaign.Flagship.Id)
                foreach (var candidate in fleet)
                {
                    if (candidate.Id == campaign.Flagship.Id) continue;
                    SelectShip(candidate);
                    break;
                }
        }
        if (next == Deck.Atlas && desiredZoom < 0.5f) desiredZoom = 0.76f;
    }

    private void FitViewport()
    {
        var settings = GraphicsDevice.PresentationParameters;
        var w = Math.Max(1, settings.BackBufferWidth);
        var h = Math.Max(1, settings.BackBufferHeight);
        var aspect = w / (float)h;
        if (ControllerPanelOpen)
        {
            stackedAtlas = portraitConsole = landscapeConsole = splitHeader = false;
            canvasHeight = Height;
            viewport = FitRegion(new(0, 0, w, h), Width, Height);
            return;
        }
        stackedAtlas = deck == Deck.Atlas && aspect < 1.4f && w >= 540 && h >= 540;
        canvasHeight = deck switch
        {
            Deck.Cockpit when aspect > 1.87f || aspect < 1.4f =>
                Math.Clamp((int)MathF.Round(Width / aspect), 620, MaximumCanvasHeight),
            Deck.Help when aspect > 1.9f => WideHandbookHeight,
            _ => Height
        };
        viewport = FitRegion(new(0, 0, w, h), Width, canvasHeight);
        FitConsole(w, h, aspect);
        if (!stackedAtlas) return;
        var masthead = Math.Max(1, (int)MathF.Round(w * AtlasMastheadHeight / (float)Width));
        atlasHeaderViewport = new(0, 0, w, masthead);
        atlasBodySource = atlasDossier ? AtlasDossierSource : AtlasChartSource;
        var body = new Rectangle(14, masthead + 4, w - 28, h - masthead - 36);
        if (atlasDossier)
        {
            var dossierLimit = Math.Min(body.Width * .46f, AtlasDossierSource.Width * AtlasDossierMaxScale);
            var dossierWidth = Math.Min((int)MathF.Round(body.Height * AtlasDossierSource.Width / (float)AtlasDossierSource.Height),
                (int)dossierLimit);
            atlasOverviewViewport = FitRegion(new(body.X, body.Y + 58, body.Width - dossierWidth - 14, body.Height - 116),
                AtlasChartSource.Width, AtlasChartSource.Height);
            atlasOverviewViewport.Y = body.Y + 72;
            body = new(body.Right - dossierWidth, body.Y, dossierWidth, body.Height);
        }
        atlasBodyViewport = FitRegion(body, atlasBodySource.Width, atlasBodySource.Height);
    }

    private static Rectangle FitRegion(Rectangle region, int width, int height)
    {
        var scale = Math.Min(region.Width / (float)width, region.Height / (float)height);
        var w = Math.Max(1, (int)MathF.Round(width * scale));
        var h = Math.Max(1, (int)MathF.Round(height * scale));
        return new(region.X + (region.Width - w) / 2, region.Y + (region.Height - h) / 2, w, h);
    }

    private bool TryMapPointer(Vector2 pointer, out Vector2 point)
    {
        if (stackedAtlas)
        {
            if (MapPointBetween(pointer, atlasBodyViewport, atlasBodySource, out point) ||
                atlasDossier && MapPointBetween(pointer, atlasOverviewViewport, AtlasChartSource, out point) ||
                MapPointBetween(pointer, atlasHeaderViewport, new(0, 0, Width, AtlasMastheadHeight), out point)) return true;
        }
        else if (AdaptiveConsole)
        {
            if (MapConsolePointer(pointer, toCanvas: true, out point)) return true;
        }
        else if (MapPointBetween(pointer, viewport, new(0, 0, Width, canvasHeight), out point)) return true;
        point = cursorInitial;
        return false;
    }

    private static bool MapPointBetween(Vector2 pointer, Rectangle from, Rectangle to, out Vector2 point)
    {
        if (pointer.X < from.Left || pointer.X >= from.Right || pointer.Y < from.Top || pointer.Y >= from.Bottom)
        {
            point = default;
            return false;
        }
        point = new(to.X + (pointer.X - from.X) * to.Width / from.Width, to.Y + (pointer.Y - from.Y) * to.Height / from.Height);
        return true;
    }

    private void SetAtlasDossier(bool visible)
    {
        atlasDossier = visible;
        FitViewport();
        focus = -1;
    }

    private void PresentCanvas()
    {
        if (captureLayer == CaptureLayer.Hulls)
            PresentSceneRegion(HullPlateViewport(), new(0, 0, Width, Height));
        else if (stackedAtlas && captureLayer == CaptureLayer.Scene)
        {
            PresentSceneRegion(atlasHeaderViewport, new(0, 0, Width, AtlasMastheadHeight));
            if (atlasDossier) PresentSceneRegion(atlasOverviewViewport, AtlasChartSource);
            if (directDossier) PresentAtlasDossier();
            else PresentSceneRegion(atlasBodyViewport, atlasBodySource);
        }
        else if (AdaptiveConsole && captureLayer == CaptureLayer.Scene) PresentConsole();
        else PresentSceneRegion(viewport, new(0, 0, Width, canvasHeight));
    }

    private void DrawPresentationNotice(int width, int height)
    {
        if (!(stackedAtlas || AdaptiveConsole) || captureLayer != CaptureLayer.Scene) return;
        if (WideAtlas) DrawWideAtlasHeading();
        if (stackedAtlas && atlasDossier)
        {
            var map = atlasOverviewViewport;
            var name = campaign.Spec(selectedSector).Name;
            draw.Begin();
            Section("SELECTED SECTOR", map.X, map.Y - 60);
            draw.Head(name, map.X, map.Y - 39, 31, Ink.Text);
            if (routeDraft is null && postureDraft is null)
                DrawMapFocusHint(map.Right, MapMarkerHasFocus && map.Width < 380 ? map.Bottom + 40 : map.Y - 63);
            if (layer == ChartLayer.Claims) DrawHomeLinkTally(map.Right, map.Bottom + 16, 15);
            else
            {
                var chartHelp = routeDraft is { RelaySupply: true } ? "Cancel the draft to inspect another sector." :
                    "Select a chart marker to inspect its record.";
                draw.Text(chartHelp, map.X, map.Bottom + 16, 14, Ink.Dim);
            }
            draw.End();
        }
        else if (stackedAtlas && MapMarkerHasFocus && routeDraft is null && postureDraft is null)
        {
            draw.Begin();
            DrawMapFocusHint(atlasBodyViewport.Left + 232, atlasBodyViewport.Top + 30);
            draw.End();
        }
        if (toastSeconds <= 0) return;
        var tone = ToastTint;
        var box = NoticeBounds(width, height);
        draw.Begin();
        Fill(box, Instrument);
        Frame(box, tone);
        DrawTrimmed(toast, box.X + 12, box.Y + 3, box.Width - 22, 14, Ink.Text);
        draw.End();
    }

    private Rectangle NoticeBounds(int width, int height)
    {
        var fit = Math.Clamp((int)MathF.Ceiling(draw.Body.Measure(toast, 14)) + 26, 120, width - 32);
        return new((width - fit) / 2, height - 28, fit, 24);
    }

    // Where the toast sits in the window, whether or not one is showing.
    private Rectangle PresentedToast(int width, int height)
    {
        if (stackedAtlas || AdaptiveConsole) return NoticeBounds(width, height);
        var box = ToastBounds();
        var scale = viewport.Width / (float)Width;
        return new(viewport.X + (int)(box.X * scale), viewport.Y + (int)(box.Y * scale), (int)MathF.Ceiling(box.Width * scale), (int)MathF.Ceiling(box.Height * scale));
    }

    private void KeepPilotInFrame(Ship ship)
    {
        var center = Project(ship.Position);
        var margin = Campaign.ShipRadius(ship) * 2.45f * FlightZoom + 21;
        var constrained = Vector2.Clamp(center, new(FlightSafe.Left + margin, FlightSafe.Top + margin),
            new(FlightSafe.Right - margin, FlightSafe.Bottom - margin));
        camera += (center - constrained) / FlightZoom;
    }

    private Matrix WorldMatrix => Matrix.CreateTranslation(-camera.X, -camera.Y, 0) *
        Matrix.CreateScale(FlightZoom) *
        Matrix.CreateTranslation(Width * .5f, FlightHeight * .53f + Math.Min(0, FlightHudOffset) * .145f, 0);

    private Vector2 Unproject(Vector2 point) => Vector2.Transform(point, Matrix.Invert(WorldMatrix));
    private Vector2 Project(Numerics point) => Vector2.Transform(X(point), WorldMatrix);
    private static Vector2 X(Numerics point) => new(point.X, point.Y);
    private static Numerics N(Vector2 point) => new(point.X, point.Y);

    private SectorId FirstLane(SectorId at)
    {
        foreach (var lane in campaign.Network.Lanes)
        {
            if (!campaign.Charted(lane.A) || !campaign.Charted(lane.B)) continue;
            if (lane.A == at) return lane.B;
            if (lane.B == at) return lane.A;
        }
        return Catalog.Home;
    }

    private void ChooseNearestGate()
    {
        var at = campaign.Flagship.Sector;
        var best = float.MaxValue;
        foreach (var destination in campaign.PilotGateDestinations(at))
        {
            var distance = Numerics.DistanceSquared(campaign.GatePosition(at, destination), campaign.Flagship.Position);
            if (distance >= best) continue;
            best = distance;
            selectedJump = destination;
        }
        if (best == float.MaxValue)
        {
            Toast("No charted lane leaves this sector.", false);
            return;
        }
        LockLane(selectedJump);
    }

    private void LockLane(SectorId destination)
    {
        if (reference == Reference.Gate) maneuver = Maneuver.Manual;
        selectedJump = destination;
        laneLocked = true;
        gateChosenOnReturn = SortieTaskFor(campaign.Flagship, campaign.Local) == SortieTask.Berth;
        claimCourse = null;
        constructionAnchor = null;
        Toast("Lane locked · " + campaign.Spec(destination).Name, true);
    }

    private ActionResult Apply(Command command)
    {
        var jumpOriginVelocity = command is Jump ? campaign.Flagship.Velocity : default;
        var probeCredits = deepProbe is null ? 0 : campaign.Credits;
        var probeLesson = ProbeLessonNow();
        var result = campaign.Execute(command);
        ProbeCommand(command, result, probeCredits, probeLesson);
        if (openingProbe) lastOpeningResult = result;
        var message = result.Ok ? command switch
        {
            Construct { Facility: Facility.Relay } construction when !campaign.Supplied(construction.At) =>
                $"Relay installed at {campaign.Spec(construction.At).Name}. Store Flux cells in its depot to power it.",
            Assign { Order.Duty: Duty.Assault } assignment when campaign.Find(assignment.Ship) is { } ship =>
                $"{ship.Name} · Assault order accepted for {campaign.Spec(assignment.Order.Source).Name}.",
            _ => result.Message
        } : result.Message;
        Toast(message, result.Ok, trade: command is Exchange or TradeHold or SignFreight or DeliverFreight);
        if (result.Ok)
        {
            campaignDirty = true;
            saveRevision++;
            if (command is Jump)
            {
                constructionAnchor = null;
                effects.Clear();
                var ship = campaign.Flagship;
                jumpStreak = reducedMotion ? default : jumpOriginVelocity;
                jumpStreakLeft = reducedMotion ? 0 : JumpStreakSeconds;
                var streakOffset = reducedMotion ? Numerics.Zero : jumpStreak * JumpStreakCameraShare;
                camera = X(ship.Position + (reducedMotion ? Numerics.Zero : ship.Velocity * .21f) + streakOffset);
                laneRevealLeft = reducedMotion ? 0 : LaneRevealSeconds;
            }
            else if (command is Dock)
            {
                clamping = campaign.Flagship.Docked;
                clampLeft = ClampSeconds;
            }
            if (command is Jump or Dock) PresentSignals();
            else audio.Play(command is Exchange or TradeHold ? NoticeKind.Trade : NoticeKind.Info, worldTime, muted);
        }
        return result;
    }

    private void Toast(string message, bool good, float lifetime = 4f, bool trade = false)
    {
        message = DisplayStatus(message);
        toast = message;
        toastGood = good;
        toastTrade = trade;
        toastSeconds = lifetime;
        ProbeToast(message, good, trade);
        QueueVoiceOverStatus(message, urgent: !good);
    }

    private void Restore() => Restore(null);

    // A generation number restores that numbered save (SaveHistoryView.cs); null loads the newest readable one.
    private void Restore(long? generation)
    {
        if (practice != null) return;
        if (campaign.IsIronman)
        {
            Toast("Ironman keeps a single campaign. Continue from the latest automatic save at launch.", false);
            return;
        }
        if (publishingSave is not null || waitingSave is not null)
        {
            restoreQueued = true;
            return;
        }
        try
        {
            var loaded = generation is { } number ? Campaign.OpenSaveGeneration(saveFile, number) : Campaign.Open(saveFile);
            if (demoMode && loaded.Campaign.DemoComplete)
            {
                Toast("That save has reached the end of the demo.", false);
                return;
            }
            EndDesign();
            ReleaseHelm();
            waypoint = null;
            campaign = loaded.Campaign;
            CancelRouteDraft();
            postureDraft = null;
            occupiedClaimReview = null;
            camera = X(campaign.Flagship.Position);
            selectedShip = campaign.Flagship.Id;
            selectedSector = campaign.Flagship.Sector;
            selectedJump = FirstLane(selectedSector);
            laneLocked = false;
            claimCourse = null;
            constructionAnchor = null;
            effects.Clear();
            flightClock.Reset();
            hudBump = 0;
            fleetOffset = 0;
            focus = -1;
            lastSavedTick = campaign.State.Tick;
            campaignDirty = false;
            saveProtection = SaveProtection.None;
            saveHistory = null;
            Toast(RestoredMessage(loaded), true);
            OpenPendingRecovery();
        }
        catch (Exception error) when (error is NewerCampaignSaveException or DataPackMismatchException)
        {
            saveProtection = error is DataPackMismatchException ? SaveProtection.ModMismatch : SaveProtection.NewerVersion;
            Toast(error.Message, false, 12);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        { Toast("Restore failed · " + error.Message, false, 8); }
    }

    private bool CanAutosave => probeDirectory is null && deck is not (Deck.Setup or Deck.FirstRun) &&
        saveProtection == SaveProtection.None;

    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        ReportTextContrast();
        SaveGameSettings();
        if (campaign is not null && CanAutosave) Save(announce: false);
        if (publishingSave is not null) DrainSavePublisher();
        SealDeepProbe("clean", 0);
        base.OnExiting(sender, args);
    }

    protected override void UnloadContent()
    {
        voiceOverAnnouncements = null;
        voiceOverSink?.Dispose();
        voiceOverSink = null;
        accessibilityTree?.Dispose();
        accessibilityTree = null;
        reviewSheet?.Dispose();
        foreach (var tile in architecturePreviews) tile.Dispose();
        padOutlineTexture?.Dispose();
        audio.Dispose();
        effects.Clear();
        draw.Dispose();
        DisposeDriveTextures();
        ClearFragmentTextures();
        art.Dispose();
        frame.Dispose();
        denseFrame?.Dispose();
        emissiveBloom?.Dispose();
        displayFilter?.Dispose();
        dossierFrame?.Dispose();
        DisposeDeepProbeTargets();
        base.UnloadContent();
    }

    private Ship[] OwnedFleet() => campaign.State.Ships.Where(ship => ship.Banner == Banner.Freehold && ship.Alive).ToArray();
    private void SelectShip(Ship ship)
    {
        selectedShip = ship.Id;
        orderStart = ship.Order.Source;
        orderEnd = ship.Order.Destination;
        orderDuty = ship.Order.Duty != Duty.Standby ? ship.Order.Duty : ship.Hull switch
        {
            Hull.Hauler or Hull.Lighter => Duty.Haul,
            Hull.Escort or Hull.Frigate or Hull.Capital => Duty.Patrol,
            _ => Duty.Mine
        };
        orderMaterial = ship.Order.Material;
        sellFleetCargo = ship.Order.SettleAtExchange;
        prospectNearby = ship.Order.ProspectNearby;
        miningPick = ship.Order.Pick;
        refineReturn = ship.Order.Refine;
        deliveryStockTarget = ship.Order.StockTarget;
        orderWard = ship.Order.Ward;
        draftOrderMode = ship.Order.Autonomy.Mode;
        draftOrderTons = ship.Order.Autonomy.Tons;
    }

    private void SaveGrayDiagnostic(string name)
    {
        var region = ScenePixels(new(0, 0, Width, captureLayer == CaptureLayer.Hulls ? Height : canvasHeight));
        var colors = new Color[region.Width * region.Height];
        SceneFrame.GetData(0, region, colors, 0, colors.Length);
        for (var i = 0; i < colors.Length; i++)
        {
            var pixel = colors[i];
            var tone = (byte)((pixel.R * 54 + pixel.G * 183 + pixel.B * 19) >> 8);
            colors[i] = new Color(tone, tone, tone, pixel.A);
        }
        using var grayscale = new Texture2D(GraphicsDevice, region.Width, region.Height);
        grayscale.SetData(colors);
        using var output = File.Create(Path.Combine(probeDirectory!, name + "-grayscale.png"));
        grayscale.SaveAsPng(output, region.Width, region.Height);
    }

    protected override void Draw(GameTime gameTime)
    {
        var began = Stopwatch.GetTimestamp();
        ProbeBeginDraw();
        LearnNames();
        if (benchmarkProbe) OnBenchmarkDraw(began);
        if (art.RefreshPalette(campaign)) ClearFragmentTextures();
        art.BeginModels();
        var capture = captureNext is not null;
        BeginTextContrastLog(capture);
        RetireFragments();
        nextHotspots.Clear();
        disabledHint = null;
        AdvanceHoverDwell();
        PrepareDossierFrame();
        if (captureLayer == CaptureLayer.Scene && deck == Deck.Cockpit) PrepareFlightFragments();
        BeginScene();
        GraphicsDevice.Clear(Ink.Background);
        if (captureLayer == CaptureLayer.Hulls) DrawHullPlate();
        else DrawSky();
        if (ControllerPanelOpen)
        {
            draw.Begin();
            DrawControllerPanel();
            draw.End();
        }
        else if (captureLayer == CaptureLayer.Scene)
        {
            if (deck == Deck.Cockpit)
            {
                BeginRenderPoses();
                try
                {
                    DrawFlight();
                    if (!promoProbe) DrawIncomingHits();
                    draw.Begin(Matrix.CreateTranslation(0, FlightHudOffset, 0));
                    if (!promoProbe) DrawCockpit();
                    if (!promoProbe) DrawMouseStick();
                    draw.End();
                }
                finally
                {
                    EndRenderPoses();
                }
            }
            draw.Begin();
            if (promoProbe) DrawHudChrome();
            else if (deck == Deck.FirstRun) DrawFirstRunPicker();
            else if (deck == Deck.Setup) DrawSetup();
            else if (deck != Deck.Cockpit)
            {
                DrawDeck();
                if (portraitConsole) DrawConsolePaneControls();
            }
            else if (practice is null or { Drill.Id: 12 } && campaign.BoardingTarget() is { } prize)
            {
                var board = campaign.State.Boarding;
                var label = board is null ? $"BOARD {prize.Name} · 1 CREW" :
                    $"BOARDING · {(Campaign.BoardingTicks - (campaign.State.Tick - board.StartedAt)) / 60f:0.0}s";
                Control(CharterAction, label, () => Apply(new BoardShip(prize.Id)), board is null,
                    style: ControlStyle.Hazard, disabledReason: "Stay within 240 u until capture.");
            }
            else if (practice == null && campaign.RevocationSecondsLeft is { } review)
                Control(CharterAction, $"CHARTER REVIEW {review / 60}:{review % 60:00} [F3]", () => Navigate(Deck.Charter),
                    style: ControlStyle.Hazard);
            else if (practice == null && ShowCharterAward)
                Control(CharterAction, "CHARTER AWARD", () => Navigate(Deck.Charter), style: ControlStyle.Primary, shortcut: CharterKey.Length == 0 ? null : CharterKey);
            if (!promoProbe && deck is not (Deck.Recovery or Deck.Setup or Deck.Ending or Deck.FirstRun))
            {
                if (practice is { } run) DrawDrillScore(run);
                else DrawTop();
                if (ExpandedCommands || practice != null) DrawFleetCommandOverlay();
            }
            if (!promoProbe && !stackedAtlas && !AdaptiveConsole) DrawToast();
            if (!promoProbe && whatsNewOpen) DrawWhatsNew();
            if (!promoProbe && clampLeft > 0 && deck == Deck.Cockpit && !clamping) DrawBerthClamps();
            draw.End();
        }
        if (directDossier) RenderDossierFrame();
        if (stackedAtlas && !atlasDossier)
            nextHotspots.RemoveAll(hotspot => hotspot.Rect.Top >= AtlasMastheadHeight && !AtlasChartSource.Contains(hotspot.Rect));
        if (portraitConsole && consolePane != ConsolePane.Overview)
            nextHotspots.RemoveAll(hotspot => hotspot.Rect.Top >= ConsoleToolbarSource.Bottom &&
                !consoleSource.Contains(hotspot.Rect) && !ConsolePaneSource.Contains(hotspot.Rect));
        var previous = focus >= 0 && focus < hotspots.Count ? hotspots[focus] : null;
        focus = previous is null ? -1 : nextHotspots.FindIndex(item =>
            item.Focusable && item.Rect == previous.Rect && item.Label == previous.Label);
        if (focus < 0 && previous != null && deck is (Deck.Settings or Deck.Help))
            focus = nextHotspots.FindIndex(item => item.Focusable && item.Label == previous.Label);
        // A cycled value changes its caption, but the editor stays on the same control.
        if (focus < 0 && previous != null && deck == Deck.Station && service == ServicePage.Fittings &&
            workshopShip != null && previous.Rect.Y >= 359)
            focus = nextHotspots.FindIndex(item => item.Enabled && item.Rect == previous.Rect);
        if (ControllerPanelOpen && focus < 0) focus = nextHotspots.FindIndex(item => item.Enabled);
        // A controller cursor always rests on a choice: the primary action, or else the first one.
        if (focus < 0 && menuPointer == null && PadCursorShown)
        {
            focus = nextHotspots.FindIndex(item => item is { Enabled: true, Focusable: true, PrimaryFocus: true });
            if (focus < 0) focus = nextHotspots.FindIndex(item => item is { Enabled: true, Focusable: true });
        }
        if (focus < 0 && deck is Deck.FirstRun or Deck.Setup && !drillMenu && !modMenu)
            focus = nextHotspots.FindIndex(item => item.Enabled && item.PrimaryFocus);
        if (focusFuelChoice)
        {
            focusFuelChoice = false;
            if (deck == Deck.Command && commandTab == CommandTab.Mining && millPage == MillPage.Press)
                focus = nextHotspots.FindIndex(item => item.Enabled && item.Label is "CONVERT FUEL ICE" or "KEEP IN HOLD");
        }
        if (focusFirstSale)
        {
            focusFirstSale = false;
            if (deck == Deck.Station && service == ServicePage.Exchange)
                focus = nextHotspots.FindIndex(item => item is { Enabled: true, PrimaryFocus: true, Label: "SELL HOLD" });
        }
        // A completed sale disables Sell Hold. Point the next confirm at the reward, never Buy.
        if (deck == Deck.Station && previous is { Enabled: true, Label: "SELL HOLD" } &&
            focus >= 0 && !nextHotspots[focus].Enabled && charterPulseLeft > 0)
            focus = nextHotspots.FindIndex(item => item.Enabled && item.Label == "CHARTERS F3");
        if (focusWakeChoices)
        {
            focusWakeChoices = false;
            if (deck == Deck.Charter && !operationsOpen && charterRewardAward == Campaign.WakeAward)
                focus = FirstRewardChoice(nextHotspots);
        }
        if (focusOrderAfterRecruit)
        {
            focusOrderAfterRecruit = false;
            if (deck == Deck.Fleet)
            {
                var next = settings.GuidedCampaign && CurrentLesson() == 10 ? GuidedDispatchTarget : "TRANSMIT ORDER";
                focus = nextHotspots.FindIndex(item => item.Enabled && item.Label == next);
                if (focus < 0)
                {
                    var duty = orderDuty.ToString().ToUpperInvariant();
                    focus = nextHotspots.FindIndex(item => item.Enabled && item.Label == duty);
                }
            }
        }
        hotspots.Clear();
        hotspots.AddRange(nextHotspots);
        AnnounceVoiceOverContext();
        RefreshAccessibilityTree();
        GraphicsDevice.SetRenderTarget(null);
        draw.RasterScale = 1;
        if (captureNext is { } name && (probeDirectory ?? virtualPad?.Outbox) is { } captureFolder)
        {
            if (probeDirectory is not null)
            {
                if (captureGroup != null) VerifyReviewFrame(name);
                GateTextContrast(name);
            }
            var size = GraphicsDevice.PresentationParameters;
            using var scaled = new RenderTarget2D(GraphicsDevice, size.BackBufferWidth, size.BackBufferHeight);
            RenderPresentationTo(scaled);
            using (var output = File.Create(Path.Combine(captureFolder, name + ".png")))
                scaled.SaveAsPng(output, scaled.Width, scaled.Height);
            if (captureGroup != null) AddReviewFrame(scaled);
            if (name is "05-tactical-battle" or "15-faction-hulls" && !compactProbe) SaveGrayDiagnostic(name);
            captureNext = null;
            if (probeDirectory is null) virtualPad?.Captured();
        }
        ProbeCaptureFrame();
        BeginNativePresentation();
        GraphicsDevice.Clear(Ink.Background);
        draw.Begin(blend: BlendState.Opaque, effect: PresentationFilter());
        PresentCanvas();
        draw.End();
        var presentation = GraphicsDevice.PresentationParameters;
        DrawPresentationNotice(presentation.BackBufferWidth, presentation.BackBufferHeight);
        DrawAudioCaption(presentation.BackBufferWidth, presentation.BackBufferHeight);
        PresentDisabledReason(presentation.BackBufferWidth, presentation.BackBufferHeight);
        DrawMenuPointer();
        EndNativePresentation();
        if (nativeReadback is not null) ReadNativeFramebuffer();
        base.Draw(gameTime);
        if (!capture)
        {
            SampleRender(began);
            if (benchmarkProbe) RecordPresentationMetrics();
        }
        ProbeEndDraw(began);
    }

    // What the window shows, composed into a target the size of the back buffer: the canvas and its overlays.
    private void RenderPresentationTo(RenderTarget2D target)
    {
        GraphicsDevice.SetRenderTarget(target);
        GraphicsDevice.Clear(Ink.Background);
        draw.Begin(blend: BlendState.Opaque, effect: PresentationFilter());
        PresentCanvas();
        draw.End();
        DrawPresentationNotice(target.Width, target.Height);
        DrawAudioCaption(target.Width, target.Height);
        PresentDisabledReason(target.Width, target.Height);
        DrawMenuPointer();
        GraphicsDevice.SetRenderTarget(null);
    }
}
