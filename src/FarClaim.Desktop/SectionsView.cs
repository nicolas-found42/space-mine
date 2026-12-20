using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool sectionsPage, pairedFlanks = true;
    private Fitting sectionProbe;

    // Swap whole hull sections from sister frames: the drawing, mounts and stats follow the donor.
    private void DrawHullSections()
    {
        var hull = mockup.Hull;
        var frame = Draft.Frame;
        var sections = frame.Sections;
        draw.Head("Hull sections", 62, 353, 29, Ink.Text);
        Button(new(737, 352, 228, 39), "BACK TO FRAME", () => sectionsPage = false);
        if (frame.Layout.Custom)
        {
            Label("This draft uses a panel grid. Restore the factory frame to fit donor sections.", 62, 411);
            Button(new(62, 459, 280, 40), "RESTORE FACTORY FRAME",
                () => Draft = Draft with { Frame = frame with { Layout = default, AuxiliaryGun = null } });
            return;
        }

        Label("Donor sections must come from a frame within one size class.", 62, 395);
        Label("SECTION", 62, 422, Ink.Amber);
        Label("DONOR · CYCLE", 192, 422, Ink.Amber);
        Label("MASS · COOLING · POWER · PRICE", 444, 422, Ink.Amber);
        var y = 444;
        foreach (var slot in HullSections.Slots)
        {
            var donor = sections.At(slot) ?? hull;
            var candidate = NextSection(sections, slot, hull, donor);
            var pair = pairedFlanks && slot is HullSection.Port or HullSection.Starboard;
            var next = Draft with { Frame = frame with { Sections = candidate } };
            var name = Catalog.Ship(donor).Name.ToUpperInvariant() + (donor == hull ? " · FACTORY" : "");
            var button = new Rectangle(190, y, 236, 35);
            Label(slot.ToString().ToUpperInvariant(), 62, y + 10);
            Button(button, name, () => Draft = next, selected: donor != hull);
            var spec = HullSections.Spec(slot, sections.At(slot));
            Label(donor == hull ? "FACTORY PART" :
                $"{spec.Mass:+0;-0;0} T   ·   {spec.Cooling:+0;-0;0}   ·   {spec.Draw} PWR   ·   {spec.Price} CR",
                444, y + 10, donor == hull ? Ink.Dim : Ink.Text);
            if (button.Contains(cursor.ToPoint()) || nextPart == null && HasKeyboardFocus(button, name))
            {
                var nextDonor = candidate.At(slot) ?? hull;
                var delta = Campaign.DesignDelta(Draft, next);
                var flight = Campaign.DescribeFlight(hull, next, mockup.Cargo.Total);
                nextPart = $"NEXT · {Catalog.Ship(nextDonor).Name} {HullSections.Name(slot).ToLowerInvariant()}" +
                    (pair ? " (both flanks)" : "") + $"   /   {Catalog.Mass(hull, next)} T DRY   /   " +
                    $"{flight.ColdAcceleration:0} ACCEL   /   {delta.NetCost:+#,0;-#,0;0} CR";
            }
            y += 40;
        }

        var total = sections.Total();
        Label(sections == default ? "FACTORY SECTIONS" :
            $"SECTIONS   /   {total.Mass:+0;-0;0} T   ·   {total.Cooling:+0;-0;0} COOLING   ·   {total.Draw} POWER   ·   {total.Price} CR",
            62, 652, Ink.Amber);
        Button(new(590, 672, 180, 35), pairedFlanks ? "PAIRED FLANKS" : "FREE FLANKS", () =>
        {
            pairedFlanks = !pairedFlanks;
            if (pairedFlanks && sections.Port != sections.Starboard)
                Draft = Draft with { Frame = frame with { Sections = sections with { Starboard = sections.Port } } };
        }, selected: pairedFlanks);
        Button(new(781, 672, 184, 35), "FACTORY PARTS", () => Draft = Draft with { Frame = frame with { Sections = default } },
            sections != default, disabledReason: "ALREADY FACTORY");
    }

    // The next donor for a slot that keeps the whole set buildable. Free flanks skip donors whose size class
    // would unbalance the other side rather than offering a choice the yard would refuse.
    private HullSections NextSection(HullSections sections, HullSection slot, Hull hull, Hull donor)
    {
        var donors = HullSections.Donors(hull).ToArray();
        var index = Array.IndexOf(donors, donor);
        var pair = pairedFlanks && slot is HullSection.Port or HullSection.Starboard;
        for (var step = 1; step <= donors.Length; step++)
        {
            var candidate = sections.With(slot, hull, donors[(index + step) % donors.Length], pair);
            if (candidate.Blocker(hull) is null) return candidate;
        }
        return sections;
    }
}
