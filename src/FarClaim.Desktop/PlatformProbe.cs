using System.Text;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Platform checks that need the real AppKit window: the exported accessibility tree and its press
// action, native backing-scale presentation and pointer agreement at several window sizes.
internal sealed partial class FarClaimGame
{
    private int probeTreeElements;

    private void PlatformProbe(int frame)
    {
        switch (frame)
        {
            case 0:
                if (!OperatingSystem.IsMacOS())
                {
                    Console.WriteLine("Platform probe skipped: the accessibility tree and Retina presentation are macOS features.");
                    Exit();
                    return;
                }
                accessibilityTreeForced = true;
                ResizeProbeWindow(Width, Height);
                OpenLocalStation();
                break;
            case 2:
                CheckAccessibilityTree("station");
                var atlas = ExportedIndex("ATLAS TAB");
                if (!accessibilityTree!.PressElement(atlas))
                    throw new InvalidOperationException("The exported Atlas tab did not accept AXPress.");
                if (deck != Deck.Station)
                    throw new InvalidOperationException("AXPress ran a deck change inside AppKit's callback instead of the next update.");
                break;
            case 3:
                if (deck != Deck.Atlas)
                    throw new InvalidOperationException($"AXPress on the Atlas tab left the {deck} deck open.");
                Console.WriteLine("VoiceOver AXPress on the exported Atlas tab opened the Atlas on the next update.");
                ResizeProbeWindow(1600, 1320);
                OpenLocalStation();
                break;
            case 5:
                if (!portraitConsole) throw new InvalidOperationException("1600×1320 did not open the portrait station console.");
                CheckAccessibilityTree("portrait-station");
                ResizeProbeWindow(2560, 1080);
                Navigate(Deck.Fleet);
                break;
            case 7:
                if (!landscapeConsole) throw new InvalidOperationException("2560×1080 did not open the landscape fleet console.");
                CheckAccessibilityTree("landscape-fleet");
                var locked = hotspots.FindIndex(item => !item.Enabled && !string.IsNullOrWhiteSpace(item.DisabledReason));
                if (locked >= 0)
                {
                    var pressed = accessibilityTree!.Export().Elements.FindIndex(item => !item.Enabled);
                    accessibilityTree.PressElement(pressed);
                }
                probeTreeElements = (int)deck;
                break;
            case 8:
                if ((int)deck != probeTreeElements)
                    throw new InvalidOperationException("AXPress on a disabled control changed the deck.");
                accessibilityTreeForced = false;
                RefreshAccessibilityTree();
                if (accessibilityTree!.Export().Elements.Count != 0)
                    throw new InvalidOperationException("The accessibility tree stayed published after VoiceOver went away.");
                ResizeProbeWindow(Width, Height);
                Console.WriteLine("Accessibility tree probes passed.");
                Exit();
                break;
        }
    }

    private int ExportedIndex(string hotspotLabel)
    {
        var index = hotspots.FindIndex(item => item.Label == hotspotLabel);
        var spoken = index >= 0 ? hotspots[index].AccessibleText ?? hotspots[index].Label : null;
        var exported = accessibilityTree!.Export().Elements.FindIndex(item => item.Label == spoken);
        return exported >= 0 ? exported : throw new InvalidOperationException($"{hotspotLabel} is missing from the accessibility tree.");
    }

    private void CheckAccessibilityTree(string name)
    {
        RefreshAccessibilityTree(immediate: true);
        if (accessibilityTree is null) throw new InvalidOperationException("The accessibility tree could not attach to the SDL content view.");
        var (title, exported) = accessibilityTree.Export();
        CollectAccessibleControls(accessibleControls);
        var bounds = accessibilityTree.ViewBounds;
        var client = Window.ClientBounds;
        if (Math.Abs(bounds.Width - client.Width) > .5 || Math.Abs(bounds.Height - client.Height) > .5)
            throw new InvalidOperationException($"Content view {bounds.Width}×{bounds.Height} pt differs from the {client.Width}×{client.Height} client.");
        if (title != DeckTitle || exported.Count != accessibleControls.Count || exported.Count < 8)
            throw new InvalidOperationException($"Tree '{title}' exported {exported.Count} of {accessibleControls.Count} controls.");
        var report = new StringBuilder($"{title} · {client.Width}×{client.Height} pt · {exported.Count} controls\n");
        var disabledWithReason = 0;
        for (var i = 0; i < exported.Count; i++)
        {
            var element = exported[i];
            var control = accessibleControls[i];
            var hotspot = hotspots[control.Index];
            var flipped = control.Frame with { Y = bounds.Height - control.Frame.Y - control.Frame.Height };
            if (element.Role != "AXButton" || element.Label != control.Label || element.Enabled != hotspot.Enabled ||
                !element.ParentIsView || !element.Pressable || Distance(element.Frame, flipped) > .5)
                throw new InvalidOperationException($"Exported control {i} '{element.Label}' does not match hotspot '{control.Label}'.");
            if (!hotspot.Enabled && !string.IsNullOrWhiteSpace(hotspot.DisabledReason))
            {
                if (element.Help != hotspot.DisabledReason)
                    throw new InvalidOperationException($"'{element.Label}' lost its disabled reason.");
                disabledWithReason++;
            }
            if (Math.Abs(element.ScreenFrame.Width - element.Frame.Width) > .5 || Math.Abs(element.ScreenFrame.Height - element.Frame.Height) > .5)
                throw new InvalidOperationException($"'{element.Label}' has a screen frame that disagrees with its view frame.");
            // The centre of each exported frame, read back as a pointer, must hit the same control.
            var centre = new Vector2((float)(control.Frame.X + control.Frame.Width / 2), (float)(control.Frame.Y + control.Frame.Height / 2));
            if (!TryMapPointer(centre, out var canvas) || !hotspot.Rect.Contains(canvas.ToPoint()))
                throw new InvalidOperationException($"'{element.Label}' frame centre does not map back to its hotspot.");
            report.Append($"{element.Role} \"{element.Label}\"{(element.Enabled ? "" : " (dimmed: " + element.Help + ")")} " +
                $"@ {element.Frame.X:0},{element.Frame.Y:0} {element.Frame.Width:0}×{element.Frame.Height:0}\n");
        }
        File.WriteAllText(Path.Combine(probeDirectory!, $"accessibility-tree-{name}.txt"), report.ToString());
        Console.WriteLine($"Accessibility tree for {title} at {client.Width}×{client.Height}: {exported.Count} AXButton children, " +
            $"{disabledWithReason} dimmed with reasons, frames and pointer agree.");
    }

    private static double Distance(NSRect a, NSRect b) =>
        Math.Max(Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)), Math.Max(Math.Abs(a.Width - b.Width), Math.Abs(a.Height - b.Height)));
}
