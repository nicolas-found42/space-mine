using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool freightBoard;
    private int freightOfferIndex;
    private ShipId? freightCarrier;

    private void DrawFreightBoard(SectorId supplier, bool docked)
    {
        draw.Head("Freight office", 59, 240, 35, Ink.Text);
        Button(new(753, 247, 205, 39), "RETURN TO EXCHANGE", () => freightBoard = false);
        var fleet = OwnedFleet();
        var carrier = campaign.Find(freightCarrier ?? campaign.Flagship.Id);
        if (carrier is not { Alive: true, Banner: Banner.Freehold }) carrier = campaign.Flagship;
        var ship = carrier;
        draw.Card(new(60, 298, 898, 50), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
        Label("CARRIER", 74, 315, Ink.Amber);
        Button(new(153, 304, 242, 38), ship.Name, () =>
        {
            var index = Array.FindIndex(fleet, item => item.Id == ship.Id);
            freightCarrier = fleet[(index + 1) % fleet.Length].Id;
        }, fleet.Length > 1);
        Label($"HOLD {ship.Cargo.Total}/{ship.Capacity} T", 436, 315, Ink.Text);
        if (ship.Freight is { } contract)
        {
            DrawActiveFreight(ship, contract, supplier, docked);
            return;
        }
        if (ship.LastFreight is { } receipt)
            Label($"LAST CONTRACT {receipt.Id.Value} · {receipt.Outcome.ToString().ToUpperInvariant()}", 64, 737, Ink.Dim);

        var offers = campaign.ListFreight(Banner.Freehold, supplier).ToArray();
        if (offers.Length == 0)
        {
            draw.Card(new(60, 366, 898, 64), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Dim, 3);
            Label("No funded depot requests from this exchange.", 76, 389, Ink.Dim);
            return;
        }
        var index = freightOfferIndex % offers.Length;
        var first = offers[index];
        var origin = Catalog.Sector(first.Supplier);
        var destination = Catalog.Sector(first.Destination);
        var blocker = campaign.FreightCarrierBlocker(ship, first);
        draw.Card(new(60, 366, 898, 250), Ink.CardTop, Ink.CardBottom, Ink.Border, blocker is null ? Ink.Mint : Ink.Amber, 3);
        draw.Head(destination.Name, 76, 382, 33, Ink.Text);
        var matW = draw.Badge(76, 424, $"{first.Units} T {Campaign.MaterialName(first.Material).ToUpperInvariant()}", Procedural.Materials[(int)first.Material], true);
        Label($"{origin.Name} → {destination.Name}", 76 + matW + 14, 427, Ink.Amber);
        draw.KpiTile(new(76, 464, 260, 56), "PICKUP COST", $"{first.Purchase:N0} CR", Ink.Text);
        draw.KpiTile(new(348, 464, 260, 56), "DELIVERY PAYOUT", $"{first.Payout:N0} CR", Ink.Mint);
        draw.KpiTile(new(620, 464, 260, 56), "NET MARGIN", $"{first.Payout - first.Purchase:N0} CR", Ink.Amber);
        Label($"DELIVERY WINDOW {first.Seconds}s PLUS PICKUP TRAVEL", 76, 536, Ink.Text);
        var spot = campaign.Market(first.Supplier, first.Material);
        Label($"{origin.Name.ToUpperInvariant()} EXCHANGE ASKS {spot.Ask} CR/T ON THE SPOT MARKET", 76, 566, Ink.Dim);
        if (offers.Length > 1)
            Button(new(754, 382, 202, 38), $"NEXT OFFER {index + 1}/{offers.Length}", () => freightOfferIndex = (index + 1) % offers.Length);
        if (blocker is not null)
        {
            draw.Card(new(60, 626, 898, 34), Ink.CardTop, Ink.Inset, Ink.Alpha(Ink.Amber, 150), Ink.Amber, 3);
            DrawTrimmed(blocker, 74, 635, 868, 15, Ink.Amber);
        }
        Button(new(64, 671, 338, 42), "SIGN FREIGHT CONTRACT", () => Apply(new SignFreight(ship.Id, first)), blocker is null, blocker is null);
        if (blocker is not null && ship.Id != campaign.Flagship.Id)
            Button(new(421, 671, 286, 42), "OPEN CARRIER IN FLEET", () => { SelectShip(ship); Navigate(Deck.Fleet); });
    }

    private void DrawActiveFreight(Ship ship, FreightContract contract, SectorId sector, bool docked)
    {
        var terms = contract.Terms;
        var loaded = contract.Phase == FreightPhase.Loaded;
        var next = loaded ? terms.Destination : terms.Supplier;
        var time = (int)Math.Ceiling(Math.Max(0, contract.Deadline - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
        var at = Catalog.Sector(next);
        draw.Card(new(60, 366, 898, 280), Ink.CardTop, Ink.CardBottom, Ink.Border, loaded ? Ink.Mint : Ink.Amber, 3);
        draw.Head(loaded ? "Cargo committed" : "Pickup reserved", 76, 382, 33, Ink.Text);
        draw.BadgeRight(942, 388, loaded ? "IN TRANSIT" : "RESERVED", loaded ? Ink.Mint : Ink.Amber, true);
        Label($"{terms.Units} T {Campaign.MaterialName(terms.Material).ToUpperInvariant()} · {time}s LEFT", 76, 434, Ink.Amber);
        Label($"{(loaded ? "DELIVER TO" : "PICK UP AT")} {at.Name}", 76, 468, Ink.Text);
        Label($"PAYOUT {terms.Payout:N0} CR", 76, 502, Ink.Mint);
        if (ship.Id != campaign.Flagship.Id) DrawTrimmed(ship.Status, 76, 542, 830, 15, Ink.Dim);
        else
        {
            var atBerth = docked && sector == next;
            if (!atBerth)
            {
                Label($"Dock at {at.Name} to {(loaded ? "deliver" : "load")} the lot.", 76, 542, Ink.Amber);
                Button(new(64, 586, 338, 39), "LOCATE BERTH ON ATLAS", () => { selectedSector = next; Navigate(Deck.Atlas); });
            }
            Button(new(64, 671, 338, 42), loaded ? "DELIVER RESERVED LOT" : "LOAD RESERVED LOT", () =>
            {
                if (loaded) Apply(new DeliverFreight(contract.Id));
                else Apply(new LoadFreight(contract.Id));
            }, atBerth, atBerth);
        }
        Button(new(425, 671, 238, 42), "RELEASE CONTRACT", () => Apply(new CancelFreight(ship.Id, contract.Id)));
    }

    private void DrawFreightRoute(Ship ship, FreightContract freight)
    {
        var terms = freight.Terms;
        var remaining = (int)Math.Ceiling(Math.Max(0, freight.Deadline - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
        draw.Card(new(1035, 394, 349, 156), Ink.CardTop, Ink.Inset, Ink.Border, Ink.Amber, 3);
        Label($"CONTRACT {freight.Id.Value} · {remaining}s LEFT", 1047, 402, Ink.Amber);
        DrawTrimmed(ship.Name, 1047, 430, 326, 16, Ink.Text);
        DrawTrimmed($"{Catalog.Sector(terms.Supplier).Name} → {Catalog.Sector(terms.Destination).Name}", 1047, 458, 326, 14, Ink.Dim);
        Label($"{terms.Units} T {ShortMaterial(terms.Material)} · {terms.Payout:N0} CR", 1047, 486, Ink.Mint);
        var status = ship.Id == campaign.Flagship.Id ? freight.Phase == FreightPhase.Loaded ? "DELIVER FROM THE FREIGHT OFFICE" :
            "LOAD FROM THE FREIGHT OFFICE" : ship.Status;
        DrawTrimmed(status, 1047, 518, 326, 13, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
        Button(new(1035, 558, 349, 35), "OPEN CONTRACT SHIP", () => { SelectShip(ship); Navigate(Deck.Fleet); });
    }
}
