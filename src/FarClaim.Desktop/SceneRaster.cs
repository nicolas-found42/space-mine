using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const int DenseSceneScale = 2;
    private RenderTarget2D? denseFrame;
    private int sceneScale = 1;
    private bool denseFrameUnavailable;
    private readonly bool compareStandardRaster;

    private RenderTarget2D SceneFrame => sceneScale == DenseSceneScale ? denseFrame! : frame;

    private void BeginScene()
    {
        var needsDensity = !compareStandardRaster && !denseFrameUnavailable && PresentationMagnifiesScene();
        if (needsDensity && denseFrame is null)
        {
            try
            {
                denseFrame = new(GraphicsDevice, Width * DenseSceneScale, MaximumCanvasHeight * DenseSceneScale,
                    false, SurfaceFormat.Color, DepthFormat.None);
                if (probeDirectory is not null)
                    Console.WriteLine($"Allocated {denseFrame.Width} × {denseFrame.Height} scene raster.");
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or OutOfMemoryException)
            {
                denseFrameUnavailable = true;
                Console.Error.WriteLine($"Higher-resolution scene raster unavailable: {error.Message}");
            }
        }

        sceneScale = needsDensity && denseFrame is not null ? DenseSceneScale : 1;
        draw.RasterScale = sceneScale;
        PrepareEmissiveBloom();
        GraphicsDevice.SetRenderTarget(SceneFrame);
    }

    private bool PresentationMagnifiesScene()
    {
        if (captureLayer == CaptureLayer.Hulls)
            return Enlarges(HullPlateViewport(), Width, Height);
        if (stackedAtlas)
            return Enlarges(atlasHeaderViewport, Width, AtlasMastheadHeight) ||
                !directDossier && Enlarges(atlasBodyViewport, atlasBodySource.Width, atlasBodySource.Height) ||
                atlasDossier && Enlarges(atlasOverviewViewport, AtlasChartSource.Width, AtlasChartSource.Height);
        if (!AdaptiveConsole) return Enlarges(viewport, Width, canvasHeight);

        var toolbarSource = landscapeConsole ? LandscapeTitleSource : ConsoleToolbarSource;
        return Enlarges(consoleHeader, ConsoleHeaderSource.Width, ConsoleHeaderSource.Height) ||
            Enlarges(consoleToolbar, toolbarSource.Width, toolbarSource.Height) ||
            Enlarges(consoleBody, consoleSource.Width, consoleSource.Height);
    }

    // Destinations are in points; on a Retina back buffer each point covers backingScale pixels.
    private bool Enlarges(Rectangle destination, int sourceWidth, int sourceHeight) =>
        destination.Width * backingScale > sourceWidth + 1 || destination.Height * backingScale > sourceHeight + 1;

    private Rectangle HullPlateViewport()
    {
        var settings = GraphicsDevice.PresentationParameters;
        return FitRegion(new(0, 0, settings.BackBufferWidth, settings.BackBufferHeight), Width, Height);
    }

    private Rectangle ScenePixels(Rectangle logical) => new(
        logical.X * sceneScale, logical.Y * sceneScale, logical.Width * sceneScale, logical.Height * sceneScale);

    private void PresentSceneRegion(Rectangle destination, Rectangle source) =>
        draw.Batch.Draw(SceneFrame, destination, ScenePixels(source), Color.White);
}
