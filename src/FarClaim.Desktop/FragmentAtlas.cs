using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed class FragmentAtlas : IDisposable
{
    internal sealed class Page(Texture2D texture) : IDisposable
    {
        public readonly Texture2D Texture = texture;
        public readonly Stack<int> Free = new(CellsPerPage);
        public int Next;
        public void Dispose() => Texture.Dispose();
    }

    internal readonly record struct Tile(Page Page, int Index, Rectangle Region)
    {
        public Texture2D Texture => Page.Texture;
        public void Release() => Page.Free.Push(Index);
    }

    private const int PageSide = 1024;
    private const int Size = Core.RockBody.Size * 4;
    private const int Pitch = Size + 2;
    private const int Columns = PageSide / Pitch;
    private const int CellsPerPage = Columns * Columns;
    private readonly List<Page> pages = [];
    private readonly Color[] padded = new Color[Pitch * Pitch];

    public static readonly Rectangle WorldGlow = new(1, 1, 96, 96);
    public static readonly Rectangle WorldPixel = new(99, 1, 1, 1);

    public Texture2D WorldPrimitives(GraphicsDevice graphics)
    {
        if (pages.Count != 0) return pages[0].Texture;
        var page = new Page(new Texture2D(graphics, PageSide, PageSide)) { Next = 1 };
        try
        {
            Array.Clear(padded);
            // Slot zero shares the page with the asteroid and flotsam images, so the overlay can keep its painter order.
            for (var y = 0; y <= WorldGlow.Bottom; y++)
            for (var x = 0; x <= WorldGlow.Right; x++)
                padded[y * Pitch + x] = DrawingAtlas.PaintGlow(Math.Clamp(x - 1, 0, 95), Math.Clamp(y - 1, 0, 95));
            for (var y = 0; y < 3; y++)
            for (var x = WorldPixel.X - 1; x <= WorldPixel.X + 1; x++)
                padded[y * Pitch + x] = Color.White;
            page.Texture.SetData(0, new Rectangle(0, 0, Pitch, Pitch), padded, 0, padded.Length);
            pages.Add(page);
            return page.Texture;
        }
        catch
        {
            page.Dispose();
            throw;
        }
    }

    public Tile Add(GraphicsDevice graphics, Color[] pixels)
    {
        if (pages.Count == 0) WorldPrimitives(graphics);
        Page? page = null;
        foreach (var candidate in pages)
            if (candidate.Free.Count > 0 || candidate.Next < CellsPerPage)
            {
                page = candidate;
                break;
            }
        if (page is null)
        {
            page = new Page(new Texture2D(graphics, PageSide, PageSide));
            pages.Add(page);
        }
        var index = page.Free.TryPop(out var recycled) ? recycled : page.Next++;
        var x = index % Columns * Pitch;
        var y = index / Columns * Pitch;
        // Duplicate the edge to preserve the old standalone texture's clamp sampling.
        for (var row = 0; row < Pitch; row++)
        {
            var source = pixels.AsSpan(Math.Clamp(row - 1, 0, Size - 1) * Size, Size);
            var target = padded.AsSpan(row * Pitch, Pitch);
            source.CopyTo(target[1..]);
            target[0] = source[0];
            target[^1] = source[^1];
        }
        try
        {
            page.Texture.SetData(0, new Rectangle(x, y, Pitch, Pitch), padded, 0, padded.Length);
        }
        catch
        {
            page.Free.Push(index);
            throw;
        }
        return new Tile(page, index, new Rectangle(x + 1, y + 1, Size, Size));
    }

    public void Dispose()
    {
        foreach (var page in pages) page.Dispose();
        pages.Clear();
    }
}
