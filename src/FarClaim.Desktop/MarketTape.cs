using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawAskTrace(Rectangle box, SectorId sector, Material material, int ask)
    {
        var history = campaign.GetPriceHistory(sector, material);
        // One price is not a history yet.
        if (history.Count < 2) return;
        var tint = Ink.Dim;
        draw.Text("ASK TREND", box.X, box.Y + 10, 13, Ink.Dim);
        var plot = new Rectangle(box.X + 74, box.Y + 6, box.Width - 74, box.Height - 12);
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
        draw.Line(previous, latest, tint, 1.5f);
        Dot(latest, 3, Ink.Text);
    }
}
