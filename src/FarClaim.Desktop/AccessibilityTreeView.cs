using System.Diagnostics;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Publishes the current screen's hotspots as a navigable macOS accessibility tree. Announcements
// (VoiceOverView) speak focus changes; this tree lets VoiceOver itself walk, read and press controls.
internal sealed partial class FarClaimGame
{
    private MacAccessibilityTree? accessibilityTree;
    private bool accessibilityTreeUnavailable;
    private bool accessibilityTreeForced = Environment.GetEnvironmentVariable("FAR_CLAIM_ACCESSIBILITY_TREE") == "1";
    private bool voiceOverRunning;
    private double voiceOverCheckedAt = double.NegativeInfinity;
    private double accessibilityPublishedAt = double.NegativeInfinity;
    private int accessibilitySignature;
    private Deck accessibilityDeck;
    private (int Index, string Label)? accessibilityPress;
    private readonly List<AccessibleControl> accessibleControls = [];

    private bool AccessibilityTreeWanted()
    {
        if (!OperatingSystem.IsMacOS() || accessibilityTreeUnavailable) return false;
        if (accessibilityTreeForced) return true;
        if (probeDirectory is not null) return false;
        var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (now - voiceOverCheckedAt >= 1)
        {
            voiceOverCheckedAt = now;
            var workspace = ObjC.Send(ObjC.Class("NSWorkspace"), ObjC.Sel("sharedWorkspace"));
            voiceOverRunning = workspace != 0 && ObjC.SendBool(workspace, ObjC.Sel("isVoiceOverEnabled"));
        }
        return voiceOverRunning;
    }

    private void RefreshAccessibilityTree(bool immediate = false)
    {
        if (!AccessibilityTreeWanted())
        {
            accessibilityTree?.Clear();
            accessibilitySignature = 0;
            return;
        }
        if (accessibilityTree is null)
        {
            accessibilityTree = MacAccessibilityTree.TryCreate(Window.Handle);
            if (accessibilityTree is null)
            {
                accessibilityTreeUnavailable = true;
                return;
            }
            accessibilityTree.Pressed += index =>
            {
                if (index >= 0 && index < hotspots.Count) accessibilityPress = (index, hotspots[index].Label);
            };
        }
        CollectAccessibleControls(accessibleControls);
        var title = DeckTitle;
        var signature = new HashCode();
        signature.Add(title);
        foreach (var control in accessibleControls) signature.Add(control);
        var hash = signature.ToHashCode();
        var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (hash == accessibilitySignature) return;
        // Timers and counters relabel controls every frame on some decks; republish at most four times a
        // second unless the deck itself changed, so VoiceOver is not handed a new tree mid-sentence.
        if (!immediate && deck == accessibilityDeck && now - accessibilityPublishedAt < .25) return;
        accessibilityTree.Publish(title, accessibleControls);
        accessibilitySignature = hash;
        accessibilityDeck = deck;
        accessibilityPublishedAt = now;
    }

    private void CollectAccessibleControls(List<AccessibleControl> controls)
    {
        controls.Clear();
        for (var i = 0; i < hotspots.Count; i++)
        {
            var hotspot = hotspots[i];
            if (!TryWindowFrame(hotspot.Rect, out var frame)) continue;
            var label = hotspot.AccessibleText ?? hotspot.Label;
            controls.Add(new(i, frame, label, hotspot.Enabled, hotspot.Enabled ? null : hotspot.DisabledReason));
        }
    }

    // Maps a canvas rectangle to window points through the same presentation region the pointer uses,
    // so a VoiceOver highlight lands exactly where the control is drawn. Unpresented regions return false.
    private bool TryWindowFrame(Rectangle canvas, out NSRect frame)
    {
        frame = default;
        if (!TryPresentationRegion(canvas.Center.ToVector2(), out var from, out var to)) return false;
        var sx = to.Width / (double)from.Width;
        var sy = to.Height / (double)from.Height;
        frame = new(to.X + (canvas.X - from.X) * sx, to.Y + (canvas.Y - from.Y) * sy, canvas.Width * sx, canvas.Height * sy);
        return frame.Width > 0 && frame.Height > 0;
    }

    private bool TryPresentationRegion(Vector2 point, out Rectangle from, out Rectangle to)
    {
        bool Inside(Rectangle source, Rectangle destination, out Rectangle f, out Rectangle t)
        {
            (f, t) = (source, destination);
            return point.X >= source.Left && point.X < source.Right && point.Y >= source.Top && point.Y < source.Bottom &&
                destination.Width > 0 && destination.Height > 0;
        }

        if (stackedAtlas)
            return Inside(atlasBodySource, atlasBodyViewport, out from, out to) ||
                atlasDossier && Inside(AtlasChartSource, atlasOverviewViewport, out from, out to) ||
                Inside(new(0, 0, Width, AtlasMastheadHeight), atlasHeaderViewport, out from, out to);
        if (AdaptiveConsole)
        {
            if (Inside(ConsoleHeaderSource, consoleHeader, out from, out to) ||
                !splitHeader && !WideAtlas && Inside(landscapeConsole ? LandscapeTitleSource : ConsoleToolbarSource, consoleToolbar, out from, out to) ||
                Inside(consoleSource, consoleBody, out from, out to)) return true;
            for (var i = 0; i < sideControlCount; i++)
                if (Inside(sideControls[i].Source, sideControls[i].Destination, out from, out to)) return true;
            return false;
        }
        return Inside(new(0, 0, Width, canvasHeight), viewport, out from, out to);
    }

    private void ApplyAccessibilityPress()
    {
        if (accessibilityPress is not { } press) return;
        accessibilityPress = null;
        if (press.Index >= hotspots.Count || hotspots[press.Index] is not { Enabled: true } hotspot || hotspot.Label != press.Label)
            return;
        focus = press.Index;
        ProbeActivation(hotspot, "accessibility");
        hotspot.Activate();
    }
}
