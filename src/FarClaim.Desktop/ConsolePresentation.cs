using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum ConsolePane { Overview, Main, Sidebar }

    private static readonly Rectangle ConsoleHeaderSource = new(0, 0, Width, CommandAlertBottom);
    private static readonly Rectangle ConsoleToolbarSource = new(0, CommandAlertBottom, Width, 213 - CommandAlertBottom);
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
        var region = new Rectangle(14, consoleToolbar.Bottom + 5, width - 28, height - consoleToolbar.Bottom - 36);
        consoleBody = FitRegion(region, consoleSource.Width, consoleSource.Height);
        if (consolePane == ConsolePane.Overview)
            consoleBody.Y = region.Y + Math.Min(14, Math.Max(0, region.Height - consoleBody.Height));
    }

    private Rectangle LandscapeTitleSource => deck == Deck.Fleet ? new(36, 109, 520, 95) : new(36, 109, 638, 95);

    private void FitLandscapeConsole(int width, int height)
    {
        var railWidth = (int)MathF.Round(width * .205f);
        var top = consoleHeader.Bottom + 12;
        var pitch = Math.Clamp((height - top - 124) / 5, 40, 98);
        var toolbarHeight = Math.Max(55, pitch);
        consoleToolbar = FitRegion(new(15, top, railWidth - 19, toolbarHeight), LandscapeTitleSource.Width, LandscapeTitleSource.Height);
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
            Deck.Station => 4, Deck.Fleet or Deck.Atlas => 5, Deck.Settings => 3, Deck.Command => 4, _ => 0
        };
        for (var i = 0; i < sideControlCount; i++)
        {
            var source = deck switch
            {
                Deck.Station => new Rectangle(705 + 172 * i, 143, 163, 40),
                Deck.Atlas when i == 4 => AtlasPauseControl,
                Deck.Atlas => AtlasLayerControls[i],
                Deck.Settings => SettingsActions[i],
                Deck.Command when i == 3 => new Rectangle(734, 206, 664, 36),
                Deck.Command => MiningActions[i],
                Deck.Fleet when i == 4 => FleetCommandAction,
                _ => new Rectangle(720 + 171 * i, 129, 167, 65)
            };
            var firstRow = top + toolbarHeight + 14;
            var dest = deck == Deck.Fleet && i < 4
                ? new Rectangle(14 + i % 2 * (railWidth / 2), firstRow + i / 2 * pitch, railWidth / 2 - 14, pitch - 6)
                : new Rectangle(15, firstRow + (deck == Deck.Fleet ? 2 : i) * pitch, railWidth - 20, pitch - 6);
            sideControls[i] = (source, FitRegion(dest, source.Width, source.Height));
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
        DrawConsolePaneControl(new(730, 184, 176, 27), "OVERVIEW", ConsolePane.Overview);
        DrawConsolePaneControl(new(916, 184, 206, 27), main, ConsolePane.Main);
        DrawConsolePaneControl(new(1132, 184, 251, 27), side, ConsolePane.Sidebar);
    }

    private void DrawConsolePaneControl(Rectangle box, string label, ConsolePane pane)
    {
        Control(box, label, () =>
        {
            consolePane = pane;
            FitViewport();
        }, selected: consolePane == pane, style: ControlStyle.Tab);
    }

    private void PresentConsole()
    {
        var size = GraphicsDevice.PresentationParameters;
        var sector = Catalog.Sector(campaign.Flagship.Sector);
        draw.Batch.Draw(art.Sky(sector.Biome), new Rectangle(0, 0, size.BackBufferWidth, size.BackBufferHeight),
            Ink.Mix(Ink.Background, Color.White, .20f));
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
