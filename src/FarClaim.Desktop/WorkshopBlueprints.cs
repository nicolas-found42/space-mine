using FarClaim.Core;
using System.Text;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool blueprintLab, communityListings;
    private BlueprintListing[] listings = [];
    private string SharedBlueprintsFolder => Environment.GetEnvironmentVariable("FAR_CLAIM_BLUEPRINT_EXCHANGE") is { } directory &&
        Path.IsPathFullyQualified(directory) ? directory : Path.Combine(BlueprintFolder, "Exchange");

    private void DrawBlueprintLab()
    {
        var hull = mockup.Hull;
        var blueprint = campaign.HullBlueprint(hull);
        var me = campaign.BlueprintResearchBlocker(hull, true);
        var te = campaign.BlueprintResearchBlocker(hull, false);
        var invention = campaign.BlueprintInventionBlocker(hull);
        draw.Head("Hull blueprint lab", 62, 353, 29, Ink.Text);
        Button(new(738, 350, 227, 39), "BACK TO LIBRARY", () => blueprintLab = false);
        Label(blueprint switch
        {
            { IsOriginal: true } => "REGISTERED ORIGINAL",
            { IsOriginal: false, RunsRemaining: > 0 } => $"RECOVERED COPY · {blueprint.RunsRemaining} RUNS",
            { IsOriginal: false } => "RECOVERED COPY · EXHAUSTED",
            _ => "NO ORIGINAL · FIRST RESEARCH REGISTERS ONE"
        }, 62, 412, Ink.Amber);
        Label($"MATERIAL EFFICIENCY {blueprint?.MaterialEfficiency ?? 0}/10", 62, 467, Ink.Text);
        Label($"TIME EFFICIENCY {blueprint?.TimeEfficiency ?? 0}/20", 62, 521, Ink.Text);
        Button(new(627, 450, 338, 40), "RESEARCH MATERIAL EFFICIENCY",
            () => Apply(new ResearchBlueprint(hull, true)), me is null, disabledReason: me);
        Button(new(627, 504, 338, 40), "RESEARCH TIME EFFICIENCY",
            () => Apply(new ResearchBlueprint(hull, false)), te is null, disabledReason: te);
        var inputs = campaign.QuoteHullInputs(hull, Draft);
        Label($"DRAFT CONSTRUCTION   {inputs.Alloy} T ALLOY · {inputs.Cells} T CELLS · {campaign.QuoteHullWork(hull, Draft)} WORK",
            62, 576, Ink.Amber);
        Label($"Each study costs {Campaign.BlueprintResearchCredits} cr and {Campaign.BlueprintResearchData} Operational Data.", 62, 620);
        if (blueprint is { IsOriginal: false })
        {
            Button(new(627, 644, 338, 40), "DEVELOP ORIGINAL",
                () => Apply(new DevelopBlueprint(hull)), invention is null,
                disabledReason: invention);
            DrawTrimmed(invention ?? "Development uses the remaining copy to establish a permanent original.",
                62, 660, 548, 15, Ink.Amber);
        }
        else if (me is not null || te is not null)
            DrawTrimmed(me == te ? me! : $"Materials: {me ?? "ready"} · Time: {te ?? "ready"}", 62, 660, 900, 15, Ink.Amber);
        if (campaign.ActiveRelicLab is { } lab)
        {
            DrawTrimmed($"RELIC EXPERIMENT · {Catalog.Ship(lab.Hull).Name} · {(_labSeconds(lab) > 0 ? $"{_labSeconds(lab)}s" : "ready")}",
                62, 682, 548, 13, Ink.Mint);
            Button(new(627, 676, 338, 34), "CANCEL RELIC EXPERIMENT",
                () => Apply(new CancelRelicLab(lab.Port)), glyph: Mark.Station);
        }
        else
        {
            var relicQuote = campaign.QuoteRelicExperiment(Catalog.Home, hull);
            DrawTrimmed($"RELIC LAB · {relicQuote.Relics} t relics · bid {relicQuote.ExchangeBid:N0} cr vs savings {relicQuote.ProjectedSavings:N0} cr" +
                (relicQuote.Blocker is { } issue ? $" · {issue}" : ""), 62, 682, 548, 12, relicQuote.Blocker is null ? Ink.Dim : Ink.Amber);
            Button(new(627, 676, 338, 34), $"RUN {Catalog.Ship(hull).Name.ToUpperInvariant()} EXPERIMENT",
                () => Apply(new StartRelicLab(Catalog.Home, hull)), relicQuote.Blocker is null,
                disabledReason: relicQuote.Blocker, glyph: Mark.Scanner);
        }
    }

    private int _labSeconds(RelicLabRun lab) => (int)Math.Max(0, (lab.Ready - campaign.State.Tick) / Campaign.TicksPerSecond);

    private bool PublishBlueprint(FitDoctrine design, string author)
    {
        var listing = new BlueprintListing(1, author, Blueprint.From(design));
        try
        {
            var text = listing.Export();
            BlueprintListing.Import(text);
            var folder = SharedBlueprintsFolder;
            Directory.CreateDirectory(folder);
            var stem = Guid.NewGuid().ToString("N");
            var temporary = Path.Combine(folder, stem + ".pending");
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(file)) writer.Write(text);
                File.Move(temporary, Path.Combine(folder, stem + ".offer.json"));
            }
            finally
            {
                File.Delete(temporary);
            }
            Toast("Published to Blueprint Exchange.", true);
            return true;
        }
        catch (InvalidDataException e) { Toast(e.Message, false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Toast("Blueprint Exchange cannot be written.", false);
        }
        return false;
    }

    private void OpenCommunityListings()
    {
        communityListings = true;
        filePage = 0;
        var found = new List<BlueprintListing>();
        var skipped = 0;
        var folder = SharedBlueprintsFolder;
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (var path in Directory.EnumerateFiles(folder, "*.offer.json").Order(StringComparer.Ordinal))
                {
                    try
                    {
                        using var file = File.OpenRead(path);
                        if (file.Length > Blueprint.Limit) { skipped++; continue; }
                        var bytes = new byte[file.Length];
                        file.ReadExactly(bytes);
                        found.Add(BlueprintListing.Import(Encoding.UTF8.GetString(bytes)));
                    }
                    catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { skipped++; }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Toast("Blueprint Exchange cannot be read.", false);
        }
        listings = found.OrderBy(l => l.Plan.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.Author, StringComparer.OrdinalIgnoreCase).ToArray();
        if (skipped > 0) Toast($"Skipped {skipped} unreadable blueprint listings.", false);
    }

    private void DrawCommunityListings()
    {
        draw.Head("Blueprint Exchange", 62, 353, 29, Ink.Text);
        Label("Free plans · importing adds a library copy and opens the isolated trial.", 62, 402);
        if (listings.Length == 0) Label("No published designs available in the exchange folder.", 62, 482);
        for (var i = 0; i < 5 && filePage * 5 + i < listings.Length; i++)
        {
            var listing = listings[filePage * 5 + i];
            var y = 442 + 42 * i;
            DrawTrimmed($"{listing.Plan.Name} / {listing.Author}", 62, y + 10, 358, 15, Ink.Text);
            Label($"{Catalog.Ship(listing.Plan.Hull).Name} · {listing.BuildPrice():N0} cr build", 451, y + 10);
            Button(new(730, y, 235, 36), "IMPORT & TRIAL", () =>
            {
                var plan = listing.Plan;
                if (!Apply(new SaveFitDoctrine(plan.Name, plan.Hull, plan.Fit, plan.Tag, plan.Parts)).Ok) return;
                ResetLibrary();
                ChangeDraft(plan.Hull, plan.Fit);
                ShowBench(Bench.Trial);
            });
        }
        Button(new(62, 661, 137, 39), "PREVIOUS", () => filePage--, filePage > 0,
            disabledReason: filePage > 0 ? null : "FIRST BLUEPRINT PAGE");
        Button(new(209, 661, 137, 39), "NEXT", () => filePage++, (filePage + 1) * 5 < listings.Length,
            disabledReason: (filePage + 1) * 5 < listings.Length ? null : "LAST BLUEPRINT PAGE");
        Button(new(356, 661, 159, 39), "REFRESH", OpenCommunityListings);
        Button(new(795, 661, 170, 39), "LOCAL IMPORT", OpenExchangeFiles);
    }
}
