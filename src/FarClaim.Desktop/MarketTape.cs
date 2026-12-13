using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private sealed class QuoteTrace
    {
        private const int Capacity = 28;
        private readonly (long Tick, int Ask)[] entries = new (long, int)[Capacity];
        private int next;
        public int Count { get; private set; }
        public (long Tick, int Ask) this[int index] => entries[(next + Capacity - Count + index) % Capacity];

        public void Record(long tick, int ask)
        {
            if (Count > 0 && tick - this[Count - 1].Tick < Campaign.TicksPerSecond) return;
            entries[next] = (tick, ask);
            next = (next + 1) % Capacity;
            Count = Math.Min(Capacity, Count + 1);
        }
    }

    private Campaign? marketTraceCampaign;
    private readonly Dictionary<(SectorId, Material), QuoteTrace> marketTraces = new();

    private void DrawAskTrace(Rectangle box, SectorId sector, Material material, int ask)
    {
        if (marketTraceCampaign != campaign)
        {
            marketTraces.Clear();
            marketTraceCampaign = campaign;
        }
        if (!marketTraces.TryGetValue((sector, material), out var trace))
        {
            trace = new();
            marketTraces.Add((sector, material), trace);
        }
        trace.Record(campaign.State.Tick, ask);
        var tint = Procedural.Materials[(int)material];
        draw.Text("ASK · SESSION", box.X, box.Y, 11, Ink.Dim);
        draw.Right($"{ask} CR/T", box.Right, box.Y, 12, tint);
        var plot = new Rectangle(box.X, box.Y + 19, box.Width, box.Height - 19);
        draw.Rect(plot.X, plot.Bottom - 1, plot.Width, 1, Ink.Line);
        if (trace.Count < 2)
        {
            draw.Rect(plot.Right - 3, plot.Center.Y, 3, 3, tint);
            return;
        }
        var first = trace[0];
        var last = trace[trace.Count - 1];
        var minimum = first.Ask;
        var maximum = first.Ask;
        for (var i = 1; i < trace.Count; i++)
        {
            minimum = Math.Min(minimum, trace[i].Ask);
            maximum = Math.Max(maximum, trace[i].Ask);
        }
        var span = Math.Max(1, last.Tick - first.Tick);
        var spread = Math.Max(2, maximum - minimum);
        Vector2 Position((long Tick, int Ask) quote) => new(
            plot.Left + (plot.Width - 3) * ((quote.Tick - first.Tick) / (float)span),
            plot.Bottom - 4 - (plot.Height - 8) * ((quote.Ask - minimum) / (float)spread));
        var previous = Position(first);
        for (var i = 1; i < trace.Count; i++)
        {
            var point = Position(trace[i]);
            if (trace[i].Tick - trace[i - 1].Tick <= 2L * Campaign.TicksPerSecond)
                draw.Line(previous, point, tint, 1.5f);
            draw.Rect(point.X, point.Y - 1, 2, 2, tint);
            previous = point;
        }
    }
}
