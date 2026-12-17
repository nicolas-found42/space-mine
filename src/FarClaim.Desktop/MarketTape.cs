using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawAskTrace(Rectangle box, SectorId sector, Material material, int ask)
    {
        var history = campaign.GetPriceHistory(sector, material);
        var tint = Procedural.Materials[(int)material];
        draw.Text("BUY HISTORY", box.X, box.Y, 11, Ink.Dim);
        draw.Right($"{ask} CR/T", box.Right, box.Y, 12, tint);
        var plot = new Rectangle(box.X, box.Y + 19, box.Width, box.Height - 19);
        draw.Rect(plot.X, plot.Bottom - 1, plot.Width, 1, Ink.Line);
        if (history.Count < 2)
        {
            draw.Rect(plot.Right - 3, plot.Center.Y, 3, 3, tint);
            return;
        }
        var minimum = Math.Min(history.Min(), ask);
        var spread = Math.Max(2, Math.Max(history.Max(), ask) - minimum);
        Vector2 Position(int index, int price) => new(
            plot.Left + (plot.Width - 3) * (index / (float)history.Count),
            plot.Bottom - 4 - (plot.Height - 8) * ((price - minimum) / (float)spread));
        var previous = Position(0, history[0]);
        for (var i = 1; i < history.Count; i++)
        {
            var point = Position(i, history[i]);
            draw.Line(previous, point, tint, 1.5f);
            previous = point;
        }
        var latest = Position(history.Count, ask);
        draw.Line(previous, latest, Ink.Mix(tint, Ink.Dim, .5f), 1.5f);
        draw.Rect(latest.X - 1, latest.Y - 1, 3, 3, tint);
    }
}
