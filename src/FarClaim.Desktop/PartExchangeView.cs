using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private int partnerIndex;
    private SwapParts? pendingSwap;

    private void DrawExchangePartner(Ship ship)
    {
        var partners = OwnedFleet().Where(other => other.Id != ship.Id && other.Sector == selectedSector &&
            campaign.CanServiceAtYard(other)).ToArray();
        var available = partners.Length > 0 && ship.Sector == selectedSector && campaign.CanServiceAtYard(ship);
        DrawShipAssembly(ship, new(1204, available ? 436 : 493), available ? 188 : 254, -.21f, true);
        var flight = Campaign.DescribeFlight(ship.Hull, ship.Fit, ship.Cargo.Total);
        Label($"MASS {flight.LoadedMass:0.#} T  ·  HOLD {ship.Cargo.Total}/{ship.Capacity} T", 1035, available ? 548 : 654);
        if (!available)
        {
            pendingSwap = null;
            Label("Co-locate ships to exchange parts.", 1035, 688);
            return;
        }
        var other = partners[partnerIndex % partners.Length];
        var request = new SwapParts(ship.Id, other.Id, slot);
        var offer = campaign.PreviewSwap(request);
        if (pendingSwap != request || offer.Blocker != null) pendingSwap = null;
        Button(new(1035, 583, 346, 36), $"FC-{other.Id.Value:000}  /  {other.Name}", () =>
            partnerIndex = (partnerIndex + 1) % partners.Length, partners.Length > 1);
        var part = other.Fit.At(slot);
        var name = part is { } item ? Catalog.Part(item).Name : "Empty";
        Label($"{slot} · {name} · {Campaign.GetModuleWear(other, slot):0}% wear", 1035, 634, Ink.Text);
        DrawTrimmed(offer.Blocker ?? "Clears both undos. Swap back free.", 1035, 663, 346, 14, Ink.Amber);
        Button(new(1035, 699, 220, 39), pendingSwap == null ? "SWAP PARTS" : "CONFIRM SWAP", () =>
        {
            if (pendingSwap == null) pendingSwap = request;
            else
            {
                Apply(request);
                pendingSwap = null;
            }
        }, offer.Blocker == null, pendingSwap != null);
        if (pendingSwap != null) Button(new(1265, 699, 116, 39), "CANCEL", () => pendingSwap = null);
    }
}
