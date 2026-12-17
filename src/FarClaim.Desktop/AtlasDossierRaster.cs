using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private RenderTarget2D? dossierFrame;
    private bool dossierFrameUnavailable;
    private bool directDossier;
    private int dossierHotspotStart;
    private readonly List<Hotspot> dossierTrailingHotspots = new(12);

    private void PrepareDossierFrame()
    {
        directDossier = false;
        // The point-sized dossier raster would be magnified on Retina; the dense scene raster is used instead.
        if (dossierFrameUnavailable || compareStandardRaster || backingScale > 1 || captureLayer != CaptureLayer.Scene ||
            !stackedAtlas || !atlasDossier || !Enlarges(atlasBodyViewport, AtlasDossierSource.Width, AtlasDossierSource.Height))
            return;
        if (dossierFrame is null)
        {
            try
            {
                var width = (int)MathF.Ceiling(AtlasDossierSource.Width * AtlasDossierMaxScale);
                var height = (int)MathF.Ceiling(AtlasDossierSource.Height * AtlasDossierMaxScale);
                dossierFrame = new(GraphicsDevice, width, height, false, SurfaceFormat.Color, DepthFormat.None);
                if (probeDirectory is not null)
                    Console.WriteLine($"Allocated {width} × {height} Atlas dossier raster.");
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or OutOfMemoryException)
            {
                dossierFrameUnavailable = true;
                Console.Error.WriteLine($"Direct Atlas dossier raster unavailable: {error.Message}");
                return;
            }
        }
        directDossier = atlasBodyViewport.Width <= dossierFrame.Width && atlasBodyViewport.Height <= dossierFrame.Height;
    }

    private void DrawDossierSurface(Sector sector)
    {
        var banner = sector.Port?.Owner ?? sector.Controller;
        Surface(AtlasDossierSource, banner is { } government ? AtlasBoard.BannerColor(government) : null);
    }

    private void RenderDossierFrame()
    {
        // Retain the inspector's logical hit targets and their original keyboard order.
        dossierTrailingHotspots.Clear();
        for (var i = dossierHotspotStart; i < nextHotspots.Count; i++)
            dossierTrailingHotspots.Add(nextHotspots[i]);
        nextHotspots.RemoveRange(dossierHotspotStart, dossierTrailingHotspots.Count);

        var source = AtlasDossierSource;
        var transform = Matrix.CreateTranslation(-source.X, -source.Y, 0f) *
            Matrix.CreateScale(atlasBodyViewport.Width / (float)source.Width,
                atlasBodyViewport.Height / (float)source.Height, 1f);
        GraphicsDevice.SetRenderTarget(dossierFrame);
        GraphicsDevice.Clear(Ink.Background);
        GraphicsDevice.ScissorRectangle = new(0, 0, atlasBodyViewport.Width, atlasBodyViewport.Height);
        draw.RasterScale = 1;
        draw.Begin(transform, scissor: true);
        var sector = campaign.At(selectedSector);
        DrawDossierSurface(sector);
        DrawSectorInspector(sector);
        draw.End();

        nextHotspots.AddRange(dossierTrailingHotspots);
        dossierTrailingHotspots.Clear();
    }

    private void PresentAtlasDossier()
    {
        var source = new Rectangle(0, 0, atlasBodyViewport.Width, atlasBodyViewport.Height);
        draw.Batch.Draw(dossierFrame!, atlasBodyViewport, source, Color.White);
    }
}
