using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Physical departure slots on narrow lanes. A narrow lane serves two departures
// per 12-second interval; ships already waiting keep priority over new arrivals
// (longest wait first, then stable ship ID), and the window survives save/load.
public sealed class LaneSlotWindow
{
    public long Interval { get; set; }
    public int Used { get; set; }
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<int, LaneSlotWindow>? LaneSlots { get; set; }
}

public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LaneWaitSeconds { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LaneWaitKey { get; set; }
}

public readonly record struct LaneQueueStatus(int Position, int Total, int SecondsToSlot);

public sealed partial class Campaign
{
    public const int NarrowLaneSlots = 2;
    public const int LaneSlotIntervalSeconds = 12;
    public const int NarrowLaneBypassSeconds = 40;

    // Sector 10 is the central transit chokepoint (lanes 5-10 and 10-11).
    // Those two narrow lanes carry the full cross-frontier through traffic.
    public static bool IsNarrowLane(SectorId a, SectorId b) =>
        a != b && (a.Value == 10 || b.Value == 10);

    public static int LaneKey(SectorId a, SectorId b)
    {
        var low = Math.Min(a.Value, b.Value);
        var high = Math.Max(a.Value, b.Value);
        return low * Catalog.SectorCount + high;
    }

    internal bool TryReserveLaneSlotForTest(Ship ship, SectorId from, SectorId to, long clock) =>
        TryReserveLaneSlot(ship, from, to, clock);

    private bool TryReserveLaneSlot(Ship ship, SectorId from, SectorId to, long clock)
    {
        if (IsOperationalGateBetween(from, to) || !IsNarrowLane(from, to))
        {
            ship.LaneWaitSeconds = 0;
            ship.LaneWaitKey = 0;
            return true;
        }
        var key = LaneKey(from, to);
        var slots = State.LaneSlots ??= [];
        var interval = clock / LaneSlotIntervalSeconds;
        if (!slots.TryGetValue(key, out var window) || window.Interval != interval)
        {
            window = new LaneSlotWindow { Interval = interval };
            slots[key] = window;
        }
        if (window.Used < NarrowLaneSlots)
        {
            window.Used++;
            ship.LaneWaitSeconds = 0;
            ship.LaneWaitKey = 0;
            return true;
        }
            var firstWait = ship.LaneWaitSeconds == 0;
            ship.LaneWaitSeconds++;
            ship.LaneWaitKey = key;
            if (firstWait)
                Report($"{ship.Name} is holding for the narrow-lane departure slot · {DescribeLaneQueue(ship)}.",
                    NoticeKind.Info);
            else if (ship.LaneWaitSeconds == 3)
                Report($"{ship.Name} departure is escalated after three missed planning rounds.", NoticeKind.Alert);
            return false;
    }

    public LaneQueueStatus LaneQueueFor(Ship ship)
    {
        var key = ship.LaneWaitKey;
        var peers = State.Ships
            .Where(other => other.Alive && other.LaneWaitKey == key && other.LaneWaitSeconds > 0)
            .OrderByDescending(other => other.LaneWaitSeconds).ThenBy(other => other.Id.Value).ToList();
        var position = Math.Max(1, peers.FindIndex(other => other.Id == ship.Id) + 1);
        var window = State.LaneSlots is { } slots && slots.TryGetValue(key, out var active) ? active : null;
        var clock = State.Tick / TicksPerSecond;
        var interval = window?.Interval ?? clock / LaneSlotIntervalSeconds;
        var seconds = Math.Max(1, (int)((interval + 1) * LaneSlotIntervalSeconds - clock));
        var total = Math.Max(position, (window?.Used ?? NarrowLaneSlots) + Math.Max(0, peers.Count - NarrowLaneSlots));
        return new(position, total, seconds);
    }

    public string DescribeLaneQueue(Ship ship)
    {
        var queue = LaneQueueFor(ship);
        return $"Departure queue {queue.Position} of {queue.Total} · slot in {queue.SecondsToSlot}s";
    }

    public int LaneSlotsUsed(SectorId a, SectorId b)
    {
        if (State.LaneSlots is not { } slots || !slots.TryGetValue(LaneKey(a, b), out var window)) return 0;
        var interval = State.Tick / TicksPerSecond / LaneSlotIntervalSeconds;
        return window.Interval == interval ? window.Used : 0;
    }
}
