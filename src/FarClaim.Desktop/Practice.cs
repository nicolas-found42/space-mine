using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private sealed record PracticeSession(
        Campaign Campaign,
        DrillDefinition Drill,
        Numerics Start,
        SectorId StartSector,
        long StartTick,
        Ship? Target,
        bool Dirty,
        long Revision)
    {
        public int GatesPassed { get; set; }
        public int CourseJumps { get; set; }
        public int HoldTicks { get; set; }
        public ClaimCourse? SavedCourse { get; init; }
        public SectorId SavedJump { get; init; }
        public bool SavedLaneLock { get; init; }
        public bool ShieldBurstUsed { get; set; }
        public bool Vented { get; set; }
        public bool DriftingNow { get; set; }
        public int StartCells { get; init; }
        public int StartStockCells { get; init; }

        public bool Allows(Deck next) => next switch
        {
            Deck.Cockpit => true,
            Deck.Atlas => Drill.Id == 16,
            Deck.Station => Drill.Category == DrillCategory.Station,
            Deck.Fleet => Drill.Id == 19,
            _ => false
        };
    }

    private PracticeSession? practice;
    private bool drillMenu;
    private Deck drillReturn;
    private DrillCategory drillCategory;
    private DrillProgressFile drillProgress = new();

    private void OpenDrills()
    {
        DrainSavePublisher();
        drillReturn = deck;
        drillMenu = true;
        drillProgress = probeDirectory is null ? DrillProgressFile.Load() : new DrillProgressFile();
        Navigate(Deck.Setup);
    }

    private void DrawDrillMenu()
    {
        Surface(new(216, 123, 1008, 655), Cyan);
        draw.Head("Practice range", 273, 168, 52, Ink.Text);
        Label("TIME-MEDALED DRILLS    /    CAMPAIGN PROGRESS IS UNCHANGED", 275, 251, Cyan);

        foreach (var category in DrillCategories)
        {
            var index = (int)category;
            Control(new(274 + index * 190, 280, 182, 32), $"DRILL CATEGORY {index}",
                () => drillCategory = category, selected: category == drillCategory,
                visible: DrillCategoryNames[index]);
        }

        const int firstRow = 330;
        var y = firstRow;
        foreach (var drill in DrillCatalog)
        {
            if (drill.Category != drillCategory) continue;
            var progress = drillProgress.Get(drill.Id);
            var medal = progress?.Medal ?? MedalTier.None;
            var best = progress is null ? "—" : $"{progress.BestTime:0.0}s";
            Control(new(274, y, 420, 50), $"DRILL {drill.Id} {drill.Name}", () => BeginDrill(drill),
                glyph: Mark.Pilot, primaryFocus: y == firstRow,
                visible: $"{drill.Id}. {drill.Name.ToUpperInvariant()}",
                accessibleText: $"{drill.Name}. {drill.Objective}. Best {best}, medal {MedalLabel(medal)}.");
            Label(drill.Objective, 710, y + 4, Ink.Text);
            Label($"BEST {best}   {MedalLabel(medal)}   GOLD {drill.GoldTime:0}s  SILVER {drill.SilverTime:0}s  BRONZE {drill.BronzeTime:0}s",
                710, y + 26, Ink.Amber);
            y += 62;
        }

        Control(new(274, 673, 288, 49), "LEAVE RANGE", () =>
        {
            drillMenu = false;
            Navigate(drillReturn);
        }, glyph: Mark.Menu);
    }

    private void BeginDrill(DrillDefinition drill)
    {
        var saved = campaign;
        campaign = Campaign.New();
        var target = SetupDrill(drill, campaign);
        var ship = campaign.Flagship;
        ReleaseHelm();
        radialPinned = false;
        radialHeld = false;
        cursorAimLatched = false;
        mouseMovedInCockpit = false;
        lastKeyboard = default;
        practice = new(saved, drill, ship.Position, ship.Sector, campaign.State.Tick, target, campaignDirty, saveRevision)
        {
            SavedCourse = claimCourse,
            SavedJump = selectedJump,
            SavedLaneLock = laneLocked,
            StartCells = ship.Cargo.Cells,
            StartStockCells = campaign.Local.Port?.Stock.Cells ?? 0
        };
        claimCourse = null;
        laneLocked = false;
        drillMenu = false;
        flightClock.Reset();
        camera = X(ship.Position);
        selectedShip = ship.Id;
        selectedSector = ship.Sector;
        selectedJump = FirstLane(ship.Sector);
        toastSeconds = 0;
        Navigate(Deck.Cockpit);
    }

    private float ElapsedSeconds(PracticeSession run) =>
        (campaign.State.Tick - run.StartTick) / (float)Campaign.TicksPerSecond;

    private void UpdateDrill(PracticeSession run)
    {
        var drill = run.Drill;
        var elapsed = ElapsedSeconds(run);
        if (campaign.State.Progress.LastRecovery != null)
        {
            EndDrill();
            Toast("DNF · SHIP LOST", false, 6f);
        }
        else if (DrillObjectiveMet(run))
        {
            var medal = MedalForTime(drill, elapsed);
            drillProgress.Record(drill.Id, elapsed, medal);
            if (probeDirectory is null) drillProgress.Save();
            EndDrill();
            Toast(medal == MedalTier.None
                ? $"COMPLETED · NO MEDAL · {elapsed:0.0}s (bronze at {drill.BronzeTime:0}s)"
                : $"{MedalLabel(medal)} MEDAL · {elapsed:0.0}s", medal != MedalTier.None, 6f);
        }
        else if (elapsed >= drill.TimeLimit)
        {
            EndDrill();
            Toast($"DNF · TIME LIMIT {drill.TimeLimit:0}s", false, 6f);
        }
    }

    private void DrawDrillScore(PracticeSession run)
    {
        var drill = run.Drill;
        var elapsed = ElapsedSeconds(run);
        var remaining = Math.Max(0, drill.TimeLimit - elapsed);
        var medal = MedalForTime(drill, elapsed);
        var pace = medal == MedalTier.None ? "NO MEDAL" : MedalLabel(medal);
        if (run.Allows(Deck.Station))
            Control(new(40, 16, 166, 50), "STATION", OpenLocalStation, shortcut: Shortcut(Bind.Station));
        if (run.Allows(Deck.Fleet))
            Control(new(218, 16, 166, 50), "FLEET", () => Navigate(Deck.Fleet), shortcut: Shortcut(Bind.Fleet));
        Control(new(420, 16, 600, 50),
            $"PRACTICE · {drill.Name.ToUpperInvariant()}   /   {remaining:0}s LEFT   /   {pace} PACE   /   END DRILL",
            EndDrill, glyph: Mark.Pilot, shortcut: Shortcut(Bind.Back));
        var objective = drill.Id == 2 ? $"{drill.Objective} · {run.GatesPassed}/5" : drill.Objective;
        Label(objective.ToUpperInvariant(), 40, 72, Ink.Text);
    }

    private void EndDrill()
    {
        if (practice is not { } run) return;
        practice = null;
        campaign = run.Campaign;
        campaignDirty = run.Dirty;
        saveRevision = run.Revision;
        camera = X(campaign.Flagship.Position);
        selectedShip = campaign.Flagship.Id;
        selectedSector = campaign.Flagship.Sector;
        selectedJump = run.SavedJump;
        claimCourse = run.SavedCourse;
        laneLocked = run.SavedLaneLock;
        effects.Clear();
        flightClock.Reset();
        toastSeconds = 0;
        drillMenu = !trainingDrill;
        if (trainingDrill)
        {
            trainingDrill = false;
            trainingOpen = true;
            cutMode = previousCutMode;
        }
        Navigate(Deck.Setup);
    }
}
