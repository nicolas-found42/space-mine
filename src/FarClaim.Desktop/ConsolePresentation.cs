using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum ConsolePane { Overview, Main, Sidebar }

    private static readonly Rectangle ConsoleHeaderSource = new(0, 0, Width, CommandAlertBottom);
    private static readonly Rectangle ConsoleToolbarSource = new(0, CommandAlertBottom, Width, 213 - CommandAlertBottom);
    // Tall windows show the page's own tabs in the toolbar and this row of panes under it. The canvas strip below the
    // panels is free on these pages, because the notice they would put there is drawn on the window instead.
    private static readonly Rectangle ConsolePaneSource = new(30, 847, 1383, 50);
    private static readonly Rectangle ExpandedFittingSource = new(583, 218, 822, 625);
    private Rectangle consoleHeader;
    private Rectangle consoleToolbar;
    private Rectangle consoleBody;
    private Rectangle consoleSource;
    private bool portraitConsole;
    private bool landscapeConsole;
    private bool splitHeader;
    private bool AdaptiveConsole => portraitConsole || landscapeConsole || splitHeader;
    private bool WideAtlas => landscapeConsole && deck == Deck.Atlas;
    private bool ExpandedFittingView => workshopShip == null && portraitConsole && deck == Deck.Station && service == ServicePage.Fittings &&
        consolePane == ConsolePane.Sidebar;
    private ConsolePane consolePane;
    private readonly (Rectangle Source, Rectangle Destination)[] sideControls = new (Rectangle, Rectangle)[5];
    private int sideControlCount;

    private void FitConsole(int width, int height, float aspect)
    {
        var consoleDeck = deck is Deck.Station or Deck.Fleet or Deck.Charter;
        var hasHeader = consoleDeck || deck is Deck.Atlas or Deck.Command or Deck.Settings;
        // Popovers that cross a panel boundary need one continuous pointer and presentation region.
        var continuous = modMenu || fleetOutlinerExpanded || whatsNewOpen;
        portraitConsole = consoleDeck && !continuous && aspect < 1.4f && width >= 540 && height >= 540;
        landscapeConsole = hasHeader && !continuous && aspect > 1.9f && width >= 1000 && height >= 460;
        splitHeader = hasHeader && !stackedAtlas && !landscapeConsole && !portraitConsole &&
            width >= 540 && height >= 460 && (aspect >= 1.67f || aspect < 1.5f);
        if (!AdaptiveConsole) return;
        consoleHeader = new(0, 0, width, (int)MathF.Round(width * ConsoleHeaderSource.Height / (float)Width));
        if (splitHeader)
        {
            // The navigation strip spans the window. Reclaim outer margins around the workspace
            // without distorting text, and leave room for a notice below it.
            sideControlCount = 0;
            consoleToolbar = default;
            consoleSource = new(28, CommandAlertBottom, Width - 56, 850 - CommandAlertBottom);
            var available = new Rectangle(6, consoleHeader.Bottom, width - 12, height - consoleHeader.Height - 30);
            consoleBody = FitRegion(available, consoleSource.Width, consoleSource.Height);
            consoleBody.Y = available.Y + Math.Min(14, consoleBody.Y - available.Y);
            return;
        }
        if (landscapeConsole)
        {
            FitLandscapeConsole(width, height);
            return;
        }
        sideControlCount = 0;
        consoleToolbar = new(0, consoleHeader.Bottom, width, (int)MathF.Round(width * ConsoleToolbarSource.Height / (float)Width));
        consoleSource = (deck, consolePane) switch
        {
            (Deck.Station, ConsolePane.Main) => new(38, 218, 957, 625),
            (Deck.Station, ConsolePane.Sidebar) when ExpandedFittingView => ExpandedFittingSource,
            (Deck.Station, ConsolePane.Sidebar) => new(1011, 218, 394, 625),
            (Deck.Fleet, ConsolePane.Main) => new(455, 218, 950, 625),
            (Deck.Fleet, ConsolePane.Sidebar) => new(38, 218, 400, 625),
            (Deck.Charter, ConsolePane.Main) => new(366, 218, 1039, 625),
            (Deck.Charter, ConsolePane.Sidebar) => new(38, 218, 311, 625),
            _ => new(38, 218, 1367, 625)
        };
        // The strip reaches a little past the panels on each side, so a focus ring is never cut off.
        var paneScale = (width - 28) / 1367f;
        var panes = new Rectangle((int)MathF.Round(14 - 8 * paneScale), consoleToolbar.Bottom - 3,
            (int)MathF.Round(ConsolePaneSource.Width * paneScale), (int)MathF.Round(ConsolePaneSource.Height * paneScale));
        sideControls[0] = (ConsolePaneSource, panes);
        sideControlCount = 1;
        var region = new Rectangle(14, panes.Bottom + 6, width - 28, height - panes.Bottom - 37);
        consoleBody = FitRegion(region, consoleSource.Width, consoleSource.Height);
        if (consolePane == ConsolePane.Overview)
            consoleBody.Y = region.Y + Math.Min(14, Math.Max(0, region.Height - consoleBody.Height));
    }

    // The page name alone. Its caption and any button beside it would be cut off at the edge of the rail.
    private Rectangle LandscapeTitleSource => new(36, 116, deck == Deck.Station ? 440 : 330, 56);

    // Short, wide windows put the page's own controls in a rail beside it. Every item keeps the page's scale and one
    // left edge, so the rail reads as part of the page.
    private void FitLandscapeConsole(int width, int height)
    {
        const int edge = 15;
        var railWidth = (int)MathF.Round(width * .205f);
        var top = consoleHeader.Bottom + 12;
        consoleSource = deck switch
        {
            Deck.Settings => new(34, 204, 1372, 640),
            Deck.Command => new(34, 245, 1372, 603),
            _ => new(38, 218, 1367, 625)
        };
        var bodyArea = new Rectangle(railWidth + 9, top, width - railWidth - 20, height - top - 32);
        consoleBody = FitRegion(bodyArea, consoleSource.Width, consoleSource.Height);
        sideControlCount = deck switch
        {
            Deck.Station => 4, Deck.Fleet or Deck.Atlas => 5, Deck.Settings => 4, Deck.Command => 3, _ => 0
        };
        var limit = railWidth - edge;
        var scale = consoleBody.Width / (float)consoleSource.Width;
        for (var i = 0; i < sideControlCount; i++)
        {
            sideControls[i].Source = deck switch
            {
                Deck.Station => new Rectangle(705 + 172 * i, 143, 163, 40),
                Deck.Atlas when i == 4 => AtlasPauseControl,
                Deck.Atlas => AtlasLayerControls[i],
                Deck.Settings => i == 0 ? TutorialAction : SettingsActions[i - 1],
                Deck.Command => MiningActions[i],
                Deck.Fleet when i == 4 => FleetCommandAction,
                _ => new Rectangle(720 + 171 * i, 129, 150, 65)
            };
            scale = MathF.Min(scale, limit / (float)sideControls[i].Source.Width);
        }
        consoleToolbar = Placed(LandscapeTitleSource, edge, top);
        var metrics = deck == Deck.Fleet ? 4 : 0;
        var y = consoleToolbar.Bottom + 14;
        for (var i = 0; i < sideControlCount; i++)
        {
            var source = sideControls[i].Source;
            sideControls[i].Destination = Placed(source, i < metrics && i % 2 == 1 ? edge + limit / 2 : edge, y);
            if (i >= metrics || i % 2 == 1) y = sideControls[i].Destination.Bottom + 10;
        }

        Rectangle Placed(Rectangle source, int x, int at)
        {
            var fit = MathF.Min(scale, limit / (float)source.Width);
            return new(x, at, (int)MathF.Round(source.Width * fit), (int)MathF.Round(source.Height * fit));
        }
    }

    private bool MapConsolePointer(Vector2 input, bool toCanvas, out Vector2 output)
    {
        var toolbar = landscapeConsole ? LandscapeTitleSource : ConsoleToolbarSource;
        if (MapConsoleRegion(input, consoleHeader, ConsoleHeaderSource, toCanvas, out output) ||
            !splitHeader && !WideAtlas && MapConsoleRegion(input, consoleToolbar, toolbar, toCanvas, out output) ||
            MapConsoleRegion(input, consoleBody, consoleSource, toCanvas, out output)) return true;
        for (var i = 0; i < sideControlCount; i++)
        {
            var (source, destination) = sideControls[i];
            if (MapConsoleRegion(input, destination, source, toCanvas, out output)) return true;
        }
        return false;
    }

    private static bool MapConsoleRegion(Vector2 input, Rectangle window, Rectangle canvas, bool toCanvas, out Vector2 output) =>
        toCanvas ? MapPointBetween(input, window, canvas, out output) : MapPointBetween(input, canvas, window, out output);

    private void DrawConsolePaneControls()
    {
        var main = deck == Deck.Fleet ? "COMMAND" : deck == Deck.Charter ? "DOSSIERS" : "WORKSPACE";
        var side = deck == Deck.Fleet ? "REGISTRY" : deck == Deck.Charter ? "FILING OFFICE" :
            service == ServicePage.Fittings ? "HULL PREVIEW" : "PORT DETAILS";
        DrawConsolePaneControl(new(38, 853, 449, 38), "OVERVIEW", ConsolePane.Overview);
        DrawConsolePaneControl(new(497, 853, 449, 38), main, ConsolePane.Main);
        DrawConsolePaneControl(new(956, 853, 449, 38), side, ConsolePane.Sidebar);
    }

    private void DrawConsolePaneControl(Rectangle box, string label, ConsolePane pane)
    {
        Control(box, label, () =>
        {
            consolePane = pane;
            FitViewport();
        }, selected: consolePane == pane, style: ControlStyle.Item);
    }

    private void PresentConsole()
    {
        var size = GraphicsDevice.PresentationParameters;
        // The page's own flat backdrop, so the regions join without a seam.
        draw.Rect(0, 0, size.BackBufferWidth, size.BackBufferHeight, Ink.Background);
        PresentSceneRegion(consoleHeader, ConsoleHeaderSource);
        if (!splitHeader && !WideAtlas) PresentSceneRegion(consoleToolbar, landscapeConsole ? LandscapeTitleSource : ConsoleToolbarSource);
        PresentSceneRegion(consoleBody, consoleSource);
        for (var i = 0; i < sideControlCount; i++)
        {
            var (source, destination) = sideControls[i];
            PresentSceneRegion(destination, source);
        }
    }
}
