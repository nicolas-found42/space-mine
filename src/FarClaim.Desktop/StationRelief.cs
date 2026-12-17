using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool ReliefWaitingAt(SectorId sector) =>
        campaign.State.Relief is { Phase: ReliefPhase.Posted } relief && relief.Refuge == sector;

    // Draws the registry relief job in the freight office in place of ordinary offers.
    // Returns false when no relief job concerns the flagship here.
    private bool DrawReliefHaul(SectorId supplier, bool docked)
    {
        if (campaign.State.Relief is not { } relief || relief.Phase == ReliefPhase.Paid ||
            relief.Phase == ReliefPhase.Posted && relief.Refuge != supplier) return false;
        var refuge = Catalog.Sector(relief.Refuge);
        var destination = Catalog.Sector(relief.Destination);
        var loaded = relief.Phase == ReliefPhase.Loaded;
        Surface(new(63, 378, 895, 270), Ink.Mint);
        Section(loaded ? "RELIEF CRATES ABOARD" : "REGISTRY RELIEF HAUL", 85, 402, Ink.Mint, Mark.Charter);
        draw.Head(loaded ? $"Deliver to {destination.Name}" : "One paid run to get flying", 84, 432, 32, Ink.Text);
        DrawTrimmed($"{refuge.Name.ToUpperInvariant()} → {destination.Name.ToUpperInvariant()} · {relief.Units} T SEALED CRATES",
            85, 492, 850, 16, Ink.Text);
        DrawTrimmed($"PAYS {relief.Pay:N0} CR ON DOCKING · NO PURCHASE, BOND OR DEADLINE · OFFERED ONCE", 85, 520, 850, 14, Ink.Mint);
        DrawTrimmed("The crates ride outside the trade hold and cannot be sold. Losing the ship reissues them here.",
            85, 548, 850, 14, Ink.Dim);
        if (loaded)
        {
            Control(new(64, 671, 338, 42), "LOCATE RELIEF BERTH", () => { selectedSector = relief.Destination; Navigate(Deck.Atlas); },
                style: ControlStyle.Primary, glyph: Mark.Transit, primaryFocus: true);
            return true;
        }
        var blocker = !docked ? $"DOCK AT {refuge.Name.ToUpperInvariant()} TO LOAD" :
            campaign.Flagship.Sector != relief.Refuge ? "FLAGSHIP IS NOT AT THIS BERTH" : null;
        Control(new(64, 671, 338, 42), "ACCEPT RELIEF HAUL", () => Apply(new AcceptRelief(relief.Posted)),
            blocker is null && campaign.CanAcceptRelief, style: ControlStyle.Primary, glyph: Mark.Charter,
            primaryFocus: true, disabledReason: blocker);
        return true;
    }
}
