using FarClaim.Core;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private sealed record PracticeSession(Campaign Campaign, int Drill, Numerics Start, Ship? Target, bool Dirty, long Revision);
    private PracticeSession? practice;
    private bool drillMenu;
    private Deck drillReturn;
    private readonly int[] drillScores = new int[3];
    private int drillScore;

    private void OpenDrills()
    {
        DrainSavePublisher();
        drillReturn = deck;
        drillMenu = true;
        Navigate(Deck.Setup);
    }

    private void DrawDrillMenu()
    {
        Surface(new(216, 123, 1008, 655), Cyan);
        draw.Head("Practice range", 273, 168, 52, Ink.Text);
        Label("ONE MINUTE PER DRILL    /    CAMPAIGN PROGRESS IS UNCHANGED", 275, 251, Cyan);
        void Row(int index, string name, string hint)
        {
            var y = 310 + index * 112;
            Control(new(274, y, 288, 57), name, () => BeginDrill(index), glyph: Mark.Pilot, primaryFocus: index == 0);
            Label(hint, 592, y + 2, Ink.Text);
            Label($"BEST THIS SESSION    {drillScores[index]}", 592, y + 34, Ink.Amber);
        }
        Row(0, "FLIGHT DRILL", "Fly out, then brake. Score by distance at rest.");
        Row(1, "MINING DRILL", "Cut the marked seam. Score one point per ton.");
        Row(2, "COMBAT DRILL", "Fire on the hostile rig. Score by damage dealt.");
        Control(new(274, 673, 288, 49), "LEAVE RANGE", () =>
        {
            drillMenu = false;
            Navigate(drillReturn);
        }, glyph: Mark.Menu);
    }

    private void BeginDrill(int index)
    {
        var saved = campaign;
        campaign = Campaign.New();
        var ship = campaign.Flagship;
        ship.Position = new(0, 460);
        ship.Velocity = default;
        ship.Heading = 0;
        ship.Docked = false;
        campaign.Local.Rocks.Clear();
        if (index == 1)
            campaign.Local.Rocks.Add(new Rock { Id = new(1), Position = ship.Position + new Numerics(115, 0),
                Radius = 24, Units = 80, Grade = 2, Material = Material.Ore, Scanned = true });
        Ship? target = null;
        if (index == 2)
        {
            campaign.Execute(new SetRelation(Banner.Cinder, Relation.War));
            target = campaign.State.Ships.First(s => s.Banner == Banner.Cinder && s.Hull == Hull.Rig);
            target.Sector = ship.Sector;
            target.Position = ship.Position + new Numerics(190, 0);
            target.Order = Order.StandbyAt(ship.Sector);
            target.Shield = 0;
            target.ShieldDelay = 3600;
        }
        practice = new(saved, index, ship.Position, target, campaignDirty, saveRevision);
        drillScore = 0;
        drillMenu = false;
        flightClock.Reset();
        camera = X(ship.Position);
        selectedShip = ship.Id;
        selectedSector = ship.Sector;
        selectedJump = FirstLane(ship.Sector);
        toastSeconds = 0;
        Navigate(Deck.Cockpit);
    }

    private void UpdateDrill()
    {
        var run = practice!;
        var ship = campaign.Flagship;
        var points = run.Drill switch
        {
            0 => ship.Velocity.Length() < 30 && ship.Sector == Catalog.Home && !ship.Docked
                ? (int)Numerics.Distance(run.Start, ship.Position) : 0,
            1 => campaign.State.Progress.HandMined,
            _ => (int)(run.Target!.MaximumHull - run.Target.HitPoints)
        };
        drillScore = Math.Max(drillScore, points);
    }

    private void DrawDrillScore()
    {
        var remaining = 60 - campaign.State.Tick / Campaign.TicksPerSecond;
        Control(new(420, 16, 600, 50), $"PRACTICE    /    {remaining}s    /    SCORE {drillScore}    /    END DRILL",
            EndDrill, glyph: Mark.Pilot, shortcut: Shortcut(Bind.Back));
    }

    private void EndDrill()
    {
        if (practice is not { } run) return;
        drillScores[run.Drill] = Math.Max(drillScore, drillScores[run.Drill]);
        practice = null;
        campaign = run.Campaign;
        campaignDirty = run.Dirty;
        saveRevision = run.Revision;
        camera = X(campaign.Flagship.Position);
        selectedShip = campaign.Flagship.Id;
        selectedSector = campaign.Flagship.Sector;
        selectedJump = FirstLane(selectedSector);
        effects.Clear();
        flightClock.Reset();
        toastSeconds = 0;
        drillMenu = true;
        Navigate(Deck.Setup);
    }
}
