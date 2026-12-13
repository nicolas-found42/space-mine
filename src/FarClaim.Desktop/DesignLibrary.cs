using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private FitDoctrineId? editing;
    private PartSet selection;
    private DesignTag? filter;
    private bool hullOnly, sharing;
    private string search = "";

    private void ResetLibrary()
    {
        editing = deleting = null;
        filter = null;
        hullOnly = sharing = false;
        search = "";
        libraryPage = 0;
    }

    private bool MatchesDesign(FitDoctrine d) => (!hullOnly || d.Hull == mockup.Hull) &&
        (filter == null || filter == d.Tag) && d.Name.Contains(search, StringComparison.OrdinalIgnoreCase);

    private void CycleFilter()
    {
        filter = filter switch { null => DesignTag.General, DesignTag.Favorite => null, _ => NextEnum(filter.Value) };
        libraryPage = 0;
    }

    private void LoadIndustrial(LaunchBay bay)
    {
        var pod = bay == LaunchBay.Pod;
        Draft = Catalog.DefaultFit(mockup.Hull) with
        {
            Core = Module.FluxCore, Hold = Module.ExpandedRack,
            CargoGear = new() { Bay = bay, Gate = pod ? Baffle.Bulk : Baffle.Fines,
                Priority = pod ? Material.Ore : Material.Ice, Reserve = pod ? Partition.Open : Partition.Quarter },
            Rigs = pod ? new(RigKit.Radiator, RigKit.Brake) : new(RigKit.Winch, RigKit.Aperture)
        };
        ShowBench(Bench.Parts);
        cargoPage = true;
    }

    private bool Overlay(Fitting source, PartSet parts)
    {
        var candidate = parts.Overlay(Draft, source);
        if (Campaign.DesignBlocker(mockup.Hull, candidate) is { } issue)
        {
            Toast(issue, false);
            return false;
        }
        Draft = candidate;
        return true;
    }

    private void DrawPackage(FitDoctrine design)
    {
        var id = design.Id;
        Label(Trim(design.Name, 312, 15), 62, 371, Ink.Text);
        Button(new(393, 359, 210, 37), $"TAG · {design.Tag.ToString().ToUpperInvariant()}", () =>
            Apply(new CatalogDesign(id, design.Name, NextEnum(design.Tag))));
        Button(new(615, 359, 169, 37), "RENAME", () => BeginName(Naming.Rename));
        Button(new(796, 359, 169, 37), "BACK", () => ShowBench(Bench.Library));
        Label("SELECT SOCKETS   /   SAVED PARTS AND THEIR TUNING REPLACE ONLY THE SELECTED SLOTS", 62, 412, Ink.Amber);
        var i = 0;
        foreach (var slot in Catalog.Slots)
        {
            var module = design.Fit.At(slot);
            var text = module is { } m ? Catalog.Part(m).Name : "Remove plant";
            var selected = selection.Includes(slot);
            Button(new(62 + i % 2 * 455, 442 + i / 2 * 42, 445, 36),
                $"{(selected ? "+" : "-")} {slot}   /   {text}", () => selection = selection.Toggle(slot), true, selected);
            i++;
        }
        var candidate = selection.Overlay(Draft, design.Fit);
        var issue = Campaign.DesignBlocker(mockup.Hull, candidate);
        var delta = Campaign.DesignDelta(Draft, candidate);
        DrawTrimmed(selection == default ? "Select parts to make a set or overlay them on your current draft." :
            issue ?? $"{delta.ChangedSlots} socket changes · {PriceLabel(delta.NetCost)} · {Catalog.Draw(candidate)}/{Catalog.CoreCapacity(candidate)} power",
            62, 623, 900, 15, issue == null ? Ink.Text : Ink.Amber);
        Button(new(62, 661, 150, 39), "OVERLAY", () =>
        {
            if (Overlay(design.Fit, selection)) ShowBench(Bench.Parts);
        }, selection != default && issue == null);
        Button(new(222, 661, 151, 39), "SAVE SET", () => BeginName(Naming.Package), selection != default);
        Button(new(383, 661, 156, 39), "EXPORT FILE", () => ExportFile(design));
        Button(new(549, 661, 156, 39), "COPY TEXT", () => CopyPlan(design));
        Button(new(715, 661, 250, 39), deleting == id ? "CONFIRM DELETE" : "DELETE DESIGN", () =>
        {
            if (deleting != id) { deleting = id; return; }
            if (Apply(new DeleteDesign(id)).Ok) ShowBench(Bench.Library);
        }, true, deleting == id);
    }
}
