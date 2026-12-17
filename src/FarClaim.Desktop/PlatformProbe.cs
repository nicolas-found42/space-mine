using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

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
                toastSeconds = 0;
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
                Console.WriteLine("Accessibility tree probes passed.");
                ResizeProbeWindow(1280, 720);
                InitializeNativeBacking(true);
                if (!nativeBacking) throw new InvalidOperationException("The SDL content view refused a best-resolution OpenGL surface.");
                OpenLocalStation();
                break;
            case 10: RequestNativeReadback("retina-1280x720"); break;
            case 11:
                CheckNativeReadback();
                ResizeProbeWindow(1920, 1200);
                Navigate(Deck.Command);
                break;
            case 13: RequestNativeReadback("retina-1920x1200"); break;
            case 14:
                CheckNativeReadback();
                ResizeProbeWindow(1024, 640);
                Navigate(Deck.Fleet);
                break;
            case 16: RequestNativeReadback("retina-1024x640"); break;
            case 17:
                CheckNativeReadback();
                DisableNativeBacking();
                ResizeProbeWindow(Width, Height);
                Console.WriteLine("Retina presentation probes passed.");
                ResizeProbeWindow(2560, 1080);
                accessibilityTreeForced = true;
                Navigate(Deck.Atlas);
                break;
            case 19:
                CheckAccessibilityTree("wide-atlas");
                CheckRail("CLAIMS", "ROUTES", "MARKETS", "OUTPUT", "ATLAS PLANNING PAUSE");
                captureNext = "wide-atlas-rail";
                break;
            case 20: Navigate(Deck.Fleet); break;
            case 22:
                CheckRail("FLEET COMMAND");
                captureNext = "wide-fleet-rail";
                break;
            case 23: Navigate(Deck.Command); break;
            case 25:
                CheckAccessibilityTree("wide-command");
                CheckRail("FIELD INSTRUMENTS");
                captureNext = "wide-command-rail";
                break;
            case 26: OpenSettings(); break;
            case 28:
                CheckAccessibilityTree("wide-settings");
                CheckRail("DATA MODS", "PRACTICE", "BACK TO DECK [ESC]");
                captureNext = "wide-settings-rail";
                break;
            case 29: Navigate(Deck.Charter); break;
            case 31:
                CheckAccessibilityTree("wide-charter");
                captureNext = "wide-charter";
                break;
            case 32:
                accessibilityTreeForced = false;
                Console.WriteLine("Ultrawide console controls and accessibility frames agree.");
                Exit();
                break;
        }
    }

    private void CheckRail(params string[] labels)
    {
        foreach (var label in labels)
        {
            var hit = hotspots.Single(h => h.Label == label);
            if (!landscapeConsole || !sideControls.Take(sideControlCount).Any(c => c.Source.Contains(hit.Rect)) ||
                !TryWindowFrame(hit.Rect, out var frame) ||
                !TryMapPointer(new((float)(frame.X + frame.Width / 2), (float)(frame.Y + frame.Height / 2)), out var point) ||
                !hit.Rect.Contains(point.ToPoint()))
                throw new InvalidOperationException($"Wide {deck} rail lost {label}.");
        }
    }

    private string? nativeReadback;
    private byte[]? nativePixels;
    private (int X, int Y, int Width, int Height) nativeViewport;

    private void RequestNativeReadback(string name)
    {
        TrackBackingScale();
        var (width, height) = BackingPixels();
        var client = Window.ClientBounds;
        if (backingScale != MeasureBackingScale() || width != client.Width * backingScale || height != client.Height * backingScale)
            throw new InvalidOperationException($"Backing store {width}×{height} px does not match {client.Width}×{client.Height} pt at {backingScale}×.");
        nativeReadback = name;
        captureNext = name + "-points";
    }

    private void ReadNativeFramebuffer()
    {
        var size = GraphicsDevice.PresentationParameters;
        nativeViewport = NativeFramebuffer.Viewport();
        nativePixels = NativeFramebuffer.Read(size.BackBufferWidth * backingScale, size.BackBufferHeight * backingScale);
    }

    // Compares the frame presented to the Retina framebuffer with the same frame rendered at point size
    // by the capture path. Agreement after a 2×2 box filter shows every control is drawn at the backing
    // pixels under its point-space hit box; a two-point shift must disagree far more.
    private void CheckNativeReadback()
    {
        var name = nativeReadback!;
        var size = GraphicsDevice.PresentationParameters;
        var (w, h, s) = (size.BackBufferWidth, size.BackBufferHeight, backingScale);
        nativeReadback = null;
        if (nativeViewport != (0, 0, w * s, h * s))
            throw new InvalidOperationException($"Presentation viewport {nativeViewport} is not the {w * s}×{h * s} px drawable.");
        var pixels = nativePixels!;
        using (var texture = new Texture2D(GraphicsDevice, w * s, h * s))
        {
            texture.SetData(pixels);
            using var file = File.Create(Path.Combine(probeDirectory!, name + ".png"));
            texture.SaveAsPng(file, w * s, h * s);
        }
        Color[] reference;
        using (var points = Texture2D.FromFile(GraphicsDevice, Path.Combine(probeDirectory!, name + "-points.png")))
        {
            if (points.Width != w || points.Height != h) throw new InvalidOperationException("The point capture changed size.");
            reference = new Color[w * h];
            points.GetData(reference);
        }
        double Difference(int shift)
        {
            double total = 0;
            var count = 0;
            for (var y = 8; y < h - 8; y += 2)
                for (var x = 8; x < w - 8; x += 2)
                {
                    var r = reference[y * w + x];
                    var px = (x + shift) * s;
                    var py = y * s;
                    int R = 0, G = 0, B = 0;
                    for (var dy = 0; dy < s; dy++)
                        for (var dx = 0; dx < s; dx++)
                        {
                            var i = ((py + dy) * w * s + px + dx) * 4;
                            R += pixels[i];
                            G += pixels[i + 1];
                            B += pixels[i + 2];
                        }
                    var n = s * s;
                    total += Math.Abs(R / n - r.R) + Math.Abs(G / n - r.G) + Math.Abs(B / n - r.B);
                    count += 3;
                }
            return total / count;
        }
        var aligned = Difference(0);
        var shifted = Difference(2);
        var detail = 0;
        for (var i = 4; i < pixels.Length - 4; i += 4)
            if (Math.Abs(pixels[i] - pixels[i - 4]) > 48) detail++;
        if (s > 1 && (aligned > 6 || shifted < aligned * 2 || detail < w * h / 50))
            throw new InvalidOperationException($"{name}: native frame differs from the point frame by {aligned:0.0} levels " +
                $"(shifted {shifted:0.0}, {detail} edges).");
        var checkedControls = 0;
        foreach (var hotspot in hotspots.Where(item => item.Enabled).Take(12).ToArray())
        {
            var centre = hotspot.Rect.Center;
            ReadInput(0, default, ProbePointer(centre.X, centre.Y, 0), true);
            if (!hotspot.Rect.Contains(cursor.ToPoint()))
                throw new InvalidOperationException($"{name}: the pointer over '{hotspot.Label}' mapped to {cursor}.");
            checkedControls++;
        }
        Console.WriteLine($"{name}: {w}×{h} pt presented to a {w * s}×{h * s} px drawable at {s}×; mean difference from the " +
            $"point frame {aligned:0.0} levels aligned vs {shifted:0.0} shifted two points; {checkedControls} controls hit under the pointer.");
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
