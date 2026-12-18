using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Paged lists show where the visible rows sit in the whole list. The track is also a control:
// a click above the thumb pages up; a click on or below it, or keyboard activation, pages down
// and wraps to the top after the last page.
internal sealed partial class FarClaimGame
{
    private void ScrollBar(Rectangle track, int offset, int visible, int total, Action<int> scrollTo, string label)
    {
        if (total <= visible || visible <= 0 || track.Height < 12) return;
        var maxOffset = total - visible;
        offset = Math.Clamp(offset, 0, maxOffset);
        var thumbHeight = Math.Max(18, track.Height * visible / total);
        var thumbY = track.Y + (int)MathF.Round((track.Height - thumbHeight) * offset / (float)maxOffset);
        var thumb = new Rectangle(track.X, thumbY, track.Width, thumbHeight);
        var hovered = (!controllerActive || menuPointer != null) && track.Contains(cursor.ToPoint());
        var focused = HasKeyboardFocus(track, label);
        draw.Rect(track.X, track.Y, track.Width, track.Height, Ink.Alpha(Ink.Background, 170));
        draw.Rect(track.Center.X, track.Y, 1, track.Height, Ink.Alpha(Cyan, hovered ? 90 : 46));
        draw.Rect(thumb.X, thumb.Y, thumb.Width, thumb.Height, Ink.Alpha(Cyan, hovered || focused ? 235 : 160));
        if (focused) CutOutline(track, 2, Color.White);
        nextHotspots.Add(new(track, label, () =>
        {
            var pointer = cursor.ToPoint();
            if (track.Contains(pointer) && pointer.Y < thumb.Y) scrollTo(Math.Max(0, offset - visible));
            else scrollTo(offset >= maxOffset ? 0 : Math.Min(maxOffset, offset + visible));
        }, true, AccessibleText: $"{label} · ROWS {offset + 1} TO {offset + visible} OF {total}"));
    }
}
