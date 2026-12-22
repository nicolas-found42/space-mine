using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Capture-probe gate for WCAG 2 text contrast. Every Text and Head draw in a captured frame is sampled
// from the scene raster: the backplate is the luminance median inside the text's layout box, and the
// text colour is its strongest few pixels against that plate. Body text must reach 4.5:1 and large text
// (24 px, or 18.7 px in the semibold display face) 3:1.
internal sealed partial class FarClaimGame
{
    private const float BodyContrast = 4.5f;
    private const float LargeContrast = 3f;
    private readonly List<TextDraw> textDraws = [];
    private readonly StringBuilder textContrastReport = new();
    private int textContrastSamples;
    private float textContrastLowest = float.MaxValue;
    private string textContrastLowestAt = "";
    private readonly List<string> textContrastFailures = [];

    private void BeginTextContrastLog(bool capture)
    {
        textDraws.Clear();
        draw.TextLog = capture && probeDirectory is not null ? textDraws : null;
    }

    private void GateTextContrast(string capture)
    {
        draw.TextLog = null;
        if (textDraws.Count == 0) return;
        var target = SceneFrame;
        var canvas = ScenePixels(new(0, 0, Width, captureLayer == CaptureLayer.Hulls ? Height : canvasHeight));
        var pixels = new Color[target.Width * target.Height];
        target.GetData(pixels);
        var scale = sceneScale;
        var failures = new List<string>();
        foreach (var text in textDraws)
        {
            // Text drawn into other targets (dossier pages, bloom sources) is checked where it is composited.
            if (text.Target != target) continue;
            var box = Rectangle.Intersect(text.Bounds, canvas);
            if (box.Width * box.Height < text.Bounds.Width * text.Bounds.Height * .6f) continue;
            var background = BoxMedian(pixels, target.Width, box);
            var ratios = new List<float>(box.Width * box.Height);
            for (var y = box.Top; y < box.Bottom; y++)
                for (var x = box.Left; x < box.Right; x++)
                    ratios.Add(Contrast(pixels[y * target.Width + x], background));
            ratios.Sort();
            var measured = ratios[Math.Max(0, ratios.Count - Math.Max(3, ratios.Count / 50))];
            var a = text.Tint.A / 255f;
            var composite = new Color(
                (int)MathF.Round(text.Tint.R * a + background.R * (1 - a)),
                (int)MathF.Round(text.Tint.G * a + background.G * (1 - a)),
                (int)MathF.Round(text.Tint.B * a + background.B * (1 - a)));
            var expected = Contrast(composite, background);
            // A lone dash or dot has too few solid pixels to measure, so it is judged on its colour.
            var glyphless = !text.Text.Any(char.IsLetterOrDigit);
            var ratio = glyphless ? expected : measured;
            var large = text.Size >= (text.Display ? 18.67f : 24f);
            var floor = large ? LargeContrast : BodyContrast;
            textContrastSamples++;
            if (ratio < textContrastLowest)
                (textContrastLowest, textContrastLowestAt) = (ratio, $"\"{text.Text}\" in {capture}");
            textContrastReport.Append(CultureInfo.InvariantCulture,
                $"{capture}\t{text.Text.Replace('\n', ' ').Replace('\t', ' ')}\t{text.Size:0.#}\t{(text.Display ? "head" : "body")}\t" +
                $"{text.Tint.R},{text.Tint.G},{text.Tint.B},{text.Tint.A}\t{background.R},{background.G},{background.B}\t" +
                $"{measured:0.00}\t{expected:0.00}\t{ratio:0.00}\t{floor:0.0}\t{text.Bounds.X / scale},{text.Bounds.Y / scale}\n");
            if (ratio < floor)
                failures.Add(string.Create(CultureInfo.InvariantCulture,
                    $"\"{text.Text}\" ({text.Size:0.#} px) at {text.Bounds.X / scale},{text.Bounds.Y / scale} reads {ratio:0.00}:1 on " +
                    $"{background.R},{background.G},{background.B}, under {floor:0.0}:1"));
        }
        File.WriteAllText(Path.Combine(probeDirectory!, "text-contrast.tsv"), textContrastReport.ToString());
        if (failures.Count > 0) textContrastFailures.Add($"{capture}: " + string.Join("; ", failures));
    }

    private void ReportTextContrast()
    {
        if (probeDirectory is null || textContrastSamples == 0) return;
        if (textContrastFailures.Count > 0)
            throw new InvalidOperationException("Text contrast failed in " + string.Join("\n", textContrastFailures));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Text contrast: {textContrastSamples} labels across the captures met 4.5:1 body / 3:1 large; lowest {textContrastLowest:0.00}:1 ({textContrastLowestAt})."));
    }

    // Luminance-median colour inside the text box. Glyphs cover well under half of a layout box, so the
    // median lands on the backplate even when the plate is a tight chip around the text.
    private static Color BoxMedian(Color[] pixels, int stride, Rectangle box)
    {
        var samples = new List<(float Luma, Color Color)>(box.Width * box.Height);
        for (var y = box.Top; y < box.Bottom; y++)
            for (var x = box.Left; x < box.Right; x++)
                samples.Add((Luminance(pixels[y * stride + x]), pixels[y * stride + x]));
        samples.Sort((p, q) => p.Luma.CompareTo(q.Luma));
        return samples[samples.Count / 2].Color;
    }
}
