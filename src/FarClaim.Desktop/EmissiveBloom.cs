using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private EmissiveBloom? emissiveBloom;
    private bool bloomChecked, bloomReady, bloomProbed;
    private static readonly string[] BloomModeNames = ["OFF", "SOFT", "SHADER"];

    // FAR_CLAIM_BLOOM still wins so diagnostics can force a backend; otherwise Settings chooses it.
    private static string? ForcedBloom =>
        Environment.GetEnvironmentVariable("FAR_CLAIM_BLOOM") is { Length: > 0 } backend ? backend : null;

    private string? BloomBackend => ForcedBloom ?? settings.BloomMode switch
    {
        1 => "post",
        2 => "shader",
        _ => null
    };

    private string BloomCaption => ForcedBloom is { } forced ? $"BLOOM · {forced.ToUpperInvariant()} (ENV)" :
        settings.BloomMode != 0 && bloomChecked && emissiveBloom is null ? "BLOOM · UNAVAILABLE" :
        $"BLOOM · {BloomModeNames[settings.BloomMode]}";

    private void CycleBloom()
    {
        settings.BloomMode = (settings.BloomMode + 1) % BloomModeNames.Length;
        // The next frame creates the chosen backend; the old targets are released now.
        emissiveBloom?.Dispose();
        emissiveBloom = null;
        bloomChecked = false;
        bloomReady = false;
        SaveSettingsQuietly();
    }

    private void PrepareEmissiveBloom()
    {
        bloomReady = false;
        if (!bloomChecked)
        {
            bloomChecked = true;
            emissiveBloom = EmissiveBloom.TryCreate(GraphicsDevice, draw, BloomBackend);
            if (!bloomProbed && probeDirectory is not null && Environment.GetEnvironmentVariable("FAR_CLAIM_BLOOM_PROBE") == "1")
            {
                bloomProbed = true;
                ProbeExitCode = RunEmissiveProbe();
                Exit();
            }
        }
        if (emissiveBloom is not { } bloom || deck != Deck.Cockpit || captureLayer != CaptureLayer.Scene ||
            settings.LowFlash || reducedMotion || !effects.HasEmissiveSources) return;
        try
        {
            bloomReady = bloom.Prepare(Width, canvasHeight, sceneScale, RenderWorldMatrix, FlightSafe, effects);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or OutOfMemoryException)
        {
            GraphicsDevice.SetRenderTarget(null);
            bloom.Dispose();
            emissiveBloom = null;
            Console.Error.WriteLine($"Bloom: stock effects after render failure ({error.Message}).");
        }
        finally
        {
            draw.RasterScale = sceneScale;
        }
    }

    private void DrawEmissiveBloom()
    {
        if (bloomReady) emissiveBloom!.Composite(ScenePixels(FlightSafe), ScenePixels(new(0, 0, Width, canvasHeight)));
    }

    private int RunEmissiveProbe()
    {
        if (emissiveBloom is not { } bloom)
        {
            Console.WriteLine("Bloom diagnostic: stock backend selected.");
            return 0;
        }
        if (bloom.Probe() && ProbeDirectionalRim()) return 0;
        Console.Error.WriteLine("Bloom or directional-rim diagnostic failed.");
        return 1;
    }

    private bool ProbeDirectionalRim()
    {
        const int size = 12;
        var opacity = new byte[size * size];
        for (var y = 3; y < 9; y++)
        for (var x = 3; x < 9; x++)
            opacity[y * size + x] = 255;
        using var rim = new DirectionalRim(size, opacity);
        var pixels = new Color[opacity.Length];
        rim.Mask(GraphicsDevice, 0).GetData(pixels);
        var correct = pixels[6 * size + 8].A == 255 && pixels[6 * size + 3].A == 0 && pixels[6 * size + 9].A == 0;
        rim.Mask(GraphicsDevice, 2).GetData(pixels);
        correct &= pixels[6 * size + 3].A == 255 && pixels[6 * size + 8].A == 0 && pixels[6 * size + 2].A == 0;
        if (correct) Console.WriteLine("Directional rim diagnostic: opposite light directions selected opposite in-mask edges.");
        return correct;
    }
}

internal sealed class EmissiveBloom : IDisposable
{
    private readonly GraphicsDevice device;
    private readonly Drawing draw;
    // RGB in these targets is already weighted by source coverage, so only addition remains.
    private readonly BlendState addRgb = new()
    {
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One
    };
    private static readonly float[] BlurWeights = [ .0625f, .25f, .375f, .25f, .0625f ];
    private readonly Effect? shader;
    private readonly EffectParameter? stepSize;
    private RenderTarget2D? emission, horizontal, vertical;

    private EmissiveBloom(GraphicsDevice device, Drawing draw, Effect? shader, EffectParameter? stepSize)
    {
        this.device = device;
        this.draw = draw;
        this.shader = shader;
        this.stepSize = stepSize;
    }

    public static EmissiveBloom? TryCreate(GraphicsDevice device, Drawing draw, string? backend)
    {
        if (backend == "post")
        {
            Console.WriteLine("Bloom: half-resolution SpriteBatch blur.");
            return new(device, draw, null, null);
        }
        if (backend != "shader") return null;

        Effect? effect = null;
        try
        {
            using var resource = typeof(EmissiveBloom).Assembly.GetManifestResourceStream("FarClaim.Desktop.Effects.Bloom.mgfxo");
            if (resource is null)
            {
                Console.WriteLine("Bloom: stock effects (compiled shader unavailable).");
                return null;
            }
            using var bytes = new MemoryStream();
            resource.CopyTo(bytes);
            effect = new Effect(device, bytes.ToArray());
            var step = effect.Parameters["StepSize"] ?? throw new InvalidOperationException("Missing StepSize parameter.");
            step.SetValue(Vector2.Zero);
            Console.WriteLine("Bloom: half-resolution DesktopGL shader.");
            return new(device, draw, effect, step);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or IOException)
        {
            effect?.Dispose();
            Console.Error.WriteLine($"Bloom: stock effects (shader initialization failed: {error.Message}).");
            return null;
        }
    }

    public bool Prepare(int width, int height, int rasterScale, Matrix projection, Rectangle safe, FlightEffects effects)
    {
        var pixelWidth = (width * rasterScale + 1) / 2;
        var pixelHeight = (height * rasterScale + 1) / 2;
        EnsureTargets(pixelWidth, pixelHeight);
        var scale = Matrix.CreateScale(pixelWidth / (float)width, pixelHeight / (float)height, 1f);
        device.SetRenderTarget(emission);
        device.Clear(Color.Transparent);
        draw.RasterScale = 1;
        draw.Begin(projection * scale, BlendState.Additive);
        effects.DrawEmission(draw, projection, safe);
        draw.End();

        // The tap radius is in logical pixels, preserving coverage at both stock and dense raster scales.
        var stride = rasterScale;
        Blur(emission!, horizontal!, stride, 0);
        Blur(horizontal!, vertical!, 0, stride);
        return true;
    }

    private void EnsureTargets(int width, int height)
    {
        if (emission is { } old && old.Width == width && old.Height == height) return;
        ReleaseTargets();
        try
        {
            emission = NewTarget(width, height);
            horizontal = NewTarget(width, height);
            vertical = NewTarget(width, height);
        }
        catch
        {
            ReleaseTargets();
            throw;
        }
    }

    private RenderTarget2D NewTarget(int width, int height) =>
        new(device, width, height, false, SurfaceFormat.Color, DepthFormat.None);

    private void ReleaseTargets()
    {
        emission?.Dispose();
        horizontal?.Dispose();
        vertical?.Dispose();
        emission = horizontal = vertical = null;
    }

    private void Blur(RenderTarget2D source, RenderTarget2D target, int dx, int dy)
    {
        device.SetRenderTarget(target);
        device.Clear(Color.Transparent);
        draw.RasterScale = 1;
        if (shader is not null)
        {
            stepSize!.SetValue(new Vector2(dx / (float)source.Width, dy / (float)source.Height));
            draw.Begin(blend: BlendState.Opaque, effect: shader);
            draw.Batch.Draw(source, target.Bounds, Color.White);
            draw.End();
            return;
        }

        draw.Begin(blend: addRgb);
        for (var i = 0; i < BlurWeights.Length; i++)
        {
            var offset = i - 2;
            draw.Batch.Draw(source, new Rectangle(dx * offset, dy * offset, target.Width, target.Height),
                Color.White * BlurWeights[i]);
        }
        draw.End();
    }

    public void Composite(Rectangle clip, Rectangle destination)
    {
        device.ScissorRectangle = clip;
        var previous = draw.RasterScale;
        draw.RasterScale = 1;
        draw.Begin(blend: addRgb, scissor: true);
        draw.Batch.Draw(vertical!, destination, Color.White * .32f);
        draw.End();
        draw.RasterScale = previous;
    }

    internal bool Probe()
    {
        const int width = 101;
        const int height = 53;
        const int cx = width / 2;
        const int cy = height / 2;
        var backdrop = new Color(12, 21, 29);
        var hud = new Color(42, 87, 133);
        var previousScale = draw.RasterScale;
        EnsureTargets(width, height);
        using var result = NewTarget(width, height);
        try
        {
            draw.RasterScale = 1;
            device.SetRenderTarget(emission);
            device.Clear(Color.Transparent);
            draw.Begin(blend: BlendState.Opaque);
            draw.Rect(cx, cy, 1, 1, Color.White);
            draw.End();
            Blur(emission!, horizontal!, 1, 0);
            Blur(horizontal!, vertical!, 0, 1);
            device.SetRenderTarget(result);
            device.Clear(backdrop);
            var hudPane = new Rectangle(0, cy + 1, width, height - cy - 1);
            draw.Begin(blend: BlendState.Opaque);
            draw.Box(hudPane, hud);
            draw.End();
            Composite(new Rectangle(0, 0, width, cy + 1), result.Bounds);
            device.SetRenderTarget(null);

            var pixels = new Color[width * height];
            vertical!.GetData(pixels);
            int Read(int x, int y) => pixels[(cy + y) * width + cx + x].R;
            var center = Read(0, 0);
            var immediate = Read(1, 0);
            var edge = Read(2, 0);
            var symmetric = Math.Abs(immediate - Read(-1, 0)) <= 1 &&
                Math.Abs(immediate - Read(0, 1)) <= 1 && Math.Abs(immediate - Read(0, -1)) <= 1 &&
                Math.Abs(edge - Read(-2, 0)) <= 1;
            var finiteSupport = center is >= 33 and <= 39 && center > immediate && immediate > edge &&
                edge > 0 && Read(3, 0) == 0 && Read(0, -3) == 0;
            result.GetData(pixels);
            var clipped = pixels[(cy + 1) * width + cx] == hud && pixels[cy * width + cx].R > backdrop.R;
            Console.WriteLine($"Bloom diagnostic {width}×{height}: center {center}, immediate {immediate}, edge {edge}; " +
                $"symmetric {symmetric}, bounded kernel {finiteSupport}, opaque HUD unchanged {clipped}.");
            return symmetric && finiteSupport && clipped;
        }
        finally
        {
            device.SetRenderTarget(null);
            draw.RasterScale = previousScale;
        }
    }

    public void Dispose()
    {
        ReleaseTargets();
        shader?.Dispose();
        addRgb.Dispose();
    }
}
