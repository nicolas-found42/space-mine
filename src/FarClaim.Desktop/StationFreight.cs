using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool freightBoard;
    private int freightOfferIndex;
    private ShipId? freightCarrier;

    private void DrawFreightBoard(SectorId supplier, bool docked)
    {
        draw.Head("Freight office", 59, 245, 35, Ink.Text);
        Button(new(753, 247, 205, 39), "RETURN TO EXCHANGE", () => freightBoard = false);
        var fleet = OwnedFleet();
        var carrier = campaign.Find(freightCarrier ?? campaign.Flagship.Id);
        if (carrier is not { Alive: true, Banner: Banner.Freehold }) carrier = campaign.Flagship;
        var ship = carrier;
        Label("CARRIER", 64, 317, Ink.Amber);
        Button(new(153, 304, 242, 38), ship.Name, () =>
        {
            var index = Array.FindIndex(fleet, item => item.Id == ship.Id);
            freightCarrier = fleet[(index + 1) % fleet.Length].Id;
        }, fleet.Length > 1);
        Label($"HOLD {ship.Cargo.Total}/{ship.Capacity} T", 436, 317);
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
            Label("No funded depot requests from this exchange.", 64, 385);
            return;
        }
        var index = freightOfferIndex % offers.Length;
        var first = offers[index];
        var origin = Catalog.Sector(first.Supplier);
        var destination = Catalog.Sector(first.Destination);
        draw.Head(destination.Name, 63, 388, 33, Ink.Text);
        Label($"{first.Units} T {Campaign.MaterialName(first.Material).ToUpperInvariant()} · {origin.Name} TO {destination.Name}", 64, 441, Ink.Amber);
        Label($"PICKUP COST {first.Purchase:N0} CR", 64, 481);
        Label($"DELIVERY PAYS {first.Payout:N0} CR · NET {first.Payout - first.Purchase:N0} CR", 64, 510, Ink.Mint);
        Label($"DELIVERY WINDOW {first.Seconds}s PLUS PICKUP TRAVEL", 64, 554);
        var spot = campaign.Market(first.Supplier, first.Material);
        Label($"{origin.Name.ToUpperInvariant()} EXCHANGE ASKS {spot.Ask} CR/T ON THE SPOT MARKET", 64, 586, Ink.Dim);
        if (offers.Length > 1)
            Button(new(754, 382, 202, 38), $"NEXT OFFER {index + 1}/{offers.Length}", () => freightOfferIndex = (index + 1) % offers.Length);
        var blocker = campaign.FreightCarrierBlocker(ship, first);
        if (blocker is not null) DrawTrimmed(blocker, 64, 633, 880, 15, Ink.Amber);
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
        draw.Head(loaded ? "Cargo committed" : "Pickup reserved", 63, 388, 33, Ink.Text);
        Label($"{terms.Units} T {Campaign.MaterialName(terms.Material).ToUpperInvariant()} · {time}s LEFT", 64, 443, Ink.Amber);
        Label($"{(loaded ? "DELIVER TO" : "PICK UP AT")} {at.Name}", 64, 482);
        Label($"PAYOUT {terms.Payout:N0} CR", 64, 517, Ink.Mint);
        if (ship.Id != campaign.Flagship.Id) DrawTrimmed(ship.Status, 64, 554, 830, 15, Ink.Dim);
        else
        {
            var atBerth = docked && sector == next;
            if (!atBerth)
            {
                Label($"Dock at {at.Name} to {(loaded ? "deliver" : "load")} the lot.", 64, 554, Ink.Amber);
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
        Label($"CONTRACT {freight.Id.Value} · {remaining}s LEFT", 1036, 401, Ink.Amber);
        DrawTrimmed(ship.Name, 1036, 433, 347, 16, Ink.Text);
        DrawTrimmed($"{Catalog.Sector(terms.Supplier).Name} → {Catalog.Sector(terms.Destination).Name}", 1036, 462, 347, 14, Ink.Dim);
        Label($"{terms.Units} T {ShortMaterial(terms.Material)} · {terms.Payout:N0} CR", 1036, 490, Ink.Mint);
        var status = ship.Id == campaign.Flagship.Id ? freight.Phase == FreightPhase.Loaded ? "DELIVER FROM THE FREIGHT OFFICE" :
            "LOAD FROM THE FREIGHT OFFICE" : ship.Status;
        DrawTrimmed(status, 1036, 526, 347, 13, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
        Button(new(1035, 558, 349, 35), "OPEN CONTRACT SHIP", () => { SelectShip(ship); Navigate(Deck.Fleet); });
    }
}
