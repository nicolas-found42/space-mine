using FarClaim.Core;
using Microsoft.Xna.Framework;
using Section = FarClaim.Desktop.ShipAssembly.Section;

namespace FarClaim.Desktop;

internal sealed partial class Procedural
{
    internal void VerifyPartConnections()
    {
        // Check each attachment against every bare keel. Other sections can conceal a
        // detached part in the complete model. Start the flood at the common origin.
        const int size = EngineeringTextureSize;
        var pixels = new Color[size * size];
        var queue = new int[pixels.Length];
        var count = 0;
        Section[] attachments = [Section.Engines, Section.Port, Section.Starboard, Section.Bridge];
        foreach (var builder in Catalog.Banners)
        foreach (var keel in Catalog.Hulls)
        foreach (var donor in Catalog.Hulls)
        foreach (var slot in attachments)
        {
            Array.Clear(pixels);
            var recipe = ShipAssembly.Stock(donor) with { Keel = keel };
            recipe.Compose(builder, Sheet, pixels, Section.Keel | slot);
            VerifyConnected(pixels, queue, size, $"{builder} {keel} + {donor} {slot}");
            count++;
        }
        Console.WriteLine($"Checked {count} independent module-to-keel connections across all builders.");
    }

    private static void VerifyConnected(Color[] pixels, int[] queue, int size, string name)
    {
        var tail = 0;
        void Visit(int i)
        {
            if (pixels[i].A < 128) return;
            pixels[i] = default;
            queue[tail++] = i;
        }
        Visit(size * size / 2 + size / 2);
        for (var head = 0; head < tail; head++)
        {
            var i = queue[head];
            if (i < size || i >= pixels.Length - size || i % size == 0 || i % size == size - 1)
                throw new InvalidDataException($"Clipped {name}.");
            for (var dy = -size; dy <= size; dy += size)
            {
                Visit(i + dy - 1);
                Visit(i + dy);
                Visit(i + dy + 1);
            }
        }
        // Allow four isolated antialias samples along acute edges.
        var detached = pixels.Count(c => c.A >= 128);
        if (tail == 0 || detached > 4)
            throw new InvalidDataException($"{name} left {detached} detached pixels.");
    }

    internal void VerifyStationFrames()
    {
        var count = 0;
        foreach (var name in new[] { "Ports", "Outposts" })
        {
            var sheet = Sheet(name);
            var pixels = new Color[sheet.Size * sheet.Size];
            var queue = new int[pixels.Length];
            foreach (var focus in Enum.GetValues<FactionFocus>())
            {
                Array.Clear(pixels);
                sheet.Overlay(pixels, (int)focus);
                VerifyConnected(pixels, queue, sheet.Size, $"{focus} {name}");
                count++;
            }
        }
        Console.WriteLine($"Checked {count} integral station frames for clipping and disconnected parts.");
    }
}
