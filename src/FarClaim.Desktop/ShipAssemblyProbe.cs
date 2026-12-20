using FarClaim.Core;
using Microsoft.Xna.Framework;
using Section = FarClaim.Desktop.ShipAssembly.Section;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Run on the first capture frame, before the probe starts any save work.
    private void DrawBeamModPlate()
    {
        using var json = new MemoryStream("""
            {"Version":1,"Id":"cutter-probe","Hulls":[],"Prices":{},
             "Modules":[{"Slot":"Beam","Name":"Quartz cutter","Price":80,"Mass":6,
                         "Draw":4,"Heat":9,"Rating":17,"Effect":"Cuts rock"}]}
            """u8.ToArray());
        var previous = Catalog.ActivePack;
        try
        {
            Catalog.SetDataPack(DataPack.Read(json));
            var beam = Catalog.ModulesForSlot(Slot.Beam)[^1];
            var game = Campaign.New(41702);
            var fit = game.Flagship.Fit.With(Slot.Beam, beam);
            draw.Begin();
            draw.Center("QUARTZ CUTTER  /  FIT PREVIEW", new(360, 170), 22, Ink.Text);
            DrawShipAssembly(game.Flagship, new(360, 450), 540, 0, true, engineering: true, proposedFit: fit);
            game.Flagship.Fit = fit;
            var restored = Campaign.Deserialize(game.Serialize()).Flagship;
            if (restored.Fit.Beam != beam || Catalog.Part(beam).Name != "Quartz cutter")
                throw new InvalidOperationException("The saved ship lost its data-pack cutter.");
            draw.Center("QUARTZ CUTTER  /  RELOADED", new(1080, 170), 22, Ink.Text);
            DrawShipAssembly(restored, new(1080, 450), 540, 0, true, live: true);
            draw.End();
            Console.WriteLine("Rendered the data-pack beam in fitting preview and after campaign reload.");
        }
        finally
        {
            Catalog.SetDataPack(previous);
        }
    }
}

internal sealed partial class Procedural
{
    internal void VerifyPartConnections()
    {
        // The atlas follows the base catalogue, guns first, then cutters. Probe every
        // built-in module even when no stock hull happens to carry it.
        var cell = 0;
        foreach (var type in new[] { Slot.Gun, Slot.Beam })
        foreach (var module in Catalog.ModulesForSlot(type))
        {
            var sprite = Hardpoint(module);
            // Specialist cutters share the standard emitter body.
            if (module is Module.ForkCutter or Module.VeinSieve or Module.HaulBeam)
            {
                if (sprite != hardware[6]) throw new InvalidDataException($"Wrong emitter for {module}.");
                continue;
            }
            if (cell >= hardware.Length || sprite != hardware[cell])
                throw new InvalidDataException($"Incorrect hardware cell {cell} for {module}.");
            cell++;
        }
        if (cell != hardware.Length) throw new InvalidDataException("Unreferenced hardware cells.");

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
