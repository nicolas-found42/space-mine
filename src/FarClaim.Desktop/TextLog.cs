using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

// One text draw as the capture probe's contrast gate sees it: the layout box mapped into the bound
// render target's pixels, the tint, and the pass it was drawn in.
internal readonly record struct TextDraw(string Text, Rectangle Bounds, Color Tint, float Size, bool Display,
    RenderTarget2D? Target, bool Additive, bool Clipped);

internal sealed partial class Drawing
{
    private Matrix textTransform = Matrix.Identity;
    private RenderTarget2D? textTarget;
    private bool textAdditive;
    private bool textClipped;

    /// <summary>Set by the capture probe for one frame; every Text and Head call is recorded while it is set.</summary>
    public List<TextDraw>? TextLog { get; set; }

    /// <summary>Forgets text already drawn under an opaque popover, so the gate judges only what stays visible.</summary>
    /// <remarks>The panel is in layout units. It is mapped like the text bounds, so a dense scene raster still matches.</remarks>
    public void CoverText(Rectangle panel)
    {
        if (TextLog is null) return;
        var a = Vector2.Transform(new Vector2(panel.Left, panel.Top), textTransform);
        var b = Vector2.Transform(new Vector2(panel.Right, panel.Bottom), textTransform);
        var covered = new Rectangle((int)MathF.Floor(MathF.Min(a.X, b.X)), (int)MathF.Floor(MathF.Min(a.Y, b.Y)),
            (int)MathF.Ceiling(MathF.Abs(b.X - a.X)), (int)MathF.Ceiling(MathF.Abs(b.Y - a.Y)));
        TextLog.RemoveAll(text => text.Target == textTarget && covered.Intersects(text.Bounds));
    }

    private void NoteBegin(Matrix? transform, BlendState? blend, bool scissor)
    {
        textTransform = transform ?? Matrix.Identity;
        var bound = Batch.GraphicsDevice.GetRenderTargets();
        textTarget = bound.Length > 0 ? bound[0].RenderTarget as RenderTarget2D : null;
        textAdditive = blend == BlendState.Additive;
        textClipped = scissor;
    }

    private void NoteText(AtlasFont font, ReadOnlySpan<char> value, float x, float y, float size, Color tint, bool display)
    {
        if (value.IsWhiteSpace()) return;
        var extent = font.MeasureBlock(value, size);
        if (!(extent.X > 0f) || !(extent.Y > 0f)) return;
        var a = Vector2.Transform(new Vector2(x, y), textTransform);
        var b = Vector2.Transform(new Vector2(x + extent.X, y + extent.Y), textTransform);
        var bounds = new Rectangle((int)MathF.Floor(MathF.Min(a.X, b.X)), (int)MathF.Floor(MathF.Min(a.Y, b.Y)),
            (int)MathF.Ceiling(MathF.Abs(b.X - a.X)), (int)MathF.Ceiling(MathF.Abs(b.Y - a.Y)));
        TextLog!.Add(new(value.ToString(), bounds, tint, size * font.UiScale, display, textTarget, textAdditive, textClipped));
    }
}
