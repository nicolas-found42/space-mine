using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool freightBoard;
    private int freightOfferIndex;
    private bool incomingRelief;
    private ShipId? freightCarrier;

    private bool HasMarketReport => campaign.State.TradeReports is { Count: > 0 };
    private bool HasFreightPolicy => campaign.State.InsurancePolicies?.Any(p => p.Beneficiary == Banner.Freehold) == true;
    private Ship? UninsuredCarrier => campaign.State.Ships.FirstOrDefault(s => s.Alive && s.Banner == Banner.Freehold &&
        s.Freight is { } manifest && campaign.State.InsurancePolicies?.Any(p => p.Active && p.Freight == manifest.Id) != true);
    private Ship? WorkingCarrier => UninsuredCarrier ?? campaign.State.Ships.FirstOrDefault(s =>
        s.Alive && s.Banner == Banner.Freehold && s.Freight != null);

    private void OpenFreightOffice(Ship? carrier)
    {
        // A home exchange can have no offers even when another port has a
        // funded job. Only select a candidate. Signing stays in the office.
        var at = carrier?.Freight?.Terms.Supplier ?? Catalog.Home;
        var index = 0;
        if (carrier == null)
        {
            var ships = OwnedFleet().OrderBy(s => s.Id == campaign.Flagship.Id).ThenBy(s => s.Order.Duty != Duty.Standby).ToArray();
            foreach (var sector in campaign.State.Sectors.Where(s => campaign.Charted(s.Id)))
            {
                index = 0;
                foreach (var offer in campaign.ListFreight(Banner.Freehold, sector.Id))
                {
                    carrier = ships.FirstOrDefault(s => campaign.FreightCarrierBlocker(s, offer) == null);
                    if (carrier != null) break;
                    index++;
                }
                if (carrier == null) continue;
                at = sector.Id;
                break;
            }
        }
        selectedSector = at;
        service = ServicePage.Exchange;
        Navigate(Deck.Station);
        freightBoard = true;
        incomingRelief = false;
        freightOfferIndex = carrier == null ? 0 : index;
        freightCarrier = carrier?.Id;
    }

    private void DrawFreightBoard(SectorId supplier, bool docked)
    {
        draw.Head(incomingRelief ? "Breach runs" : "Freight office", 59, 245, 35, Ink.Text);
        Button(new(535, 247, 205, 39), incomingRelief ? "OUTBOUND OFFERS" : "INCOMING RELIEF", () =>
        {
            incomingRelief = !incomingRelief;
            freightOfferIndex = 0;
        });
        Button(new(753, 247, 205, 39), "RETURN TO EXCHANGE", () => freightBoard = false);
        var fleet = OwnedFleet();
        var carrier = campaign.Find(freightCarrier ?? campaign.Flagship.Id);
        if (carrier is not { Alive: true, Banner: Banner.Freehold }) carrier = campaign.Flagship;
        var ship = carrier;
        Section("CARRIER", 62, 316, Ink.Amber, Mark.Haul);
        Button(new(153, 304, 242, 38), ship.Name, () =>
        {
            var index = Array.FindIndex(fleet, item => item.Id == ship.Id);
            freightCarrier = fleet[(index + 1) % fleet.Length].Id;
        }, fleet.Length > 1, disabledReason: "NO OTHER CARRIER AVAILABLE");
        draw.Sprite(art.Ship(ship.Banner, ship.Hull), new(414, 322), 36, 36, 0, Color.White);
        Label($"HOLD {ship.Cargo.Total}/{ship.Capacity} T", 444, 309);
        Segments(444, 331, 137, 6, ship.Cargo.Total / (float)ship.Capacity, Cyan, 10);
        if (ship.Id != campaign.Flagship.Id)
        {
            Label($"FUEL {ship.Fuel} HOPS", 619, 309);
            Segments(619, 331, 130, 6, ship.Fuel / 23f, Ink.Amber, 12);
        }
        if (ship.Freight is { } contract)
        {
            DrawActiveFreight(ship, contract, supplier, docked);
            return;
        }
        if (!incomingRelief && ship.Id == campaign.Flagship.Id && DrawReliefHaul(supplier, docked)) return;
        var receipt = ship.LastFreight;
        var offers = (incomingRelief ? campaign.ListBreachFreight(supplier)
            .OrderBy(offer => offer.Seconds).ThenBy(offer => offer.Purchase) : campaign.ListFreight(Banner.Freehold, supplier)).ToArray();
        if (offers.Length == 0 && receipt is { Outcome: FreightOutcome.Delivered } delivered)
        {
            draw.Head("Delivery receipt", 63, 378, 32, Ink.Text);
            DrawManifestRoute(delivered.Terms, 425);
            DrawFreightTerms(delivered.Terms, 526);
            StatusTag($"CONTRACT {delivered.Id.Value} · DELIVERED", new(64, 605, 353, 35), Ink.Mint, Mark.Check);
            Label("No new funded depot requests.", 64, 689, Ink.Dim);
            return;
        }
        if (offers.Length == 0)
        {
            Surface(new(63, 378, 895, 309), Ink.Amber, grid: true);
            DrawMark(Mark.Charter, new(510, 485), 46, Ink.Amber);
            draw.Center("NO FUNDED REQUESTS", new(510, 557), 23, Ink.Text);
            draw.Center(incomingRelief ? "A blocked standing haul and a funded alternate supplier are required."
                : "Depot requests appear here when funded.", new(510, 597), 15, Ink.Dim);
            if (receipt is not null) Label($"LAST CONTRACT {receipt.Id.Value} · {receipt.Outcome.ToString().ToUpperInvariant()}", 64, 737, Ink.Dim);
            return;
        }
        var index = freightOfferIndex % offers.Length;
        var first = offers[index];
        var origin = Catalog.Sector(first.Supplier);
        var relief = first.RelievesShip is { } stalledId ? campaign.Find(stalledId) : null;
        draw.Head(relief is null ? "Bill of lading" : "Breach run manifest", 63, 378, 32, Ink.Text);
        DrawManifestRoute(first, 425);
        DrawFreightTerms(first, 526);
        var spot = campaign.Market(first.Supplier, first.Material);
        var bond = first.Collateral > 0 ? $" · {first.Collateral:N0} CR REFUNDABLE BOND" : "";
        DrawTrimmed($"{origin.Name.ToUpperInvariant()} SPOT ASK {spot.Ask} CR/T · {first.Seconds}s DELIVERY + PICKUP TIME{bond}",
            64, 594, 891, 13, Ink.Dim);
        if (offers.Length > 1)
            Button(new(754, 382, 202, 38), $"NEXT OFFER {index + 1}/{offers.Length}", () => freightOfferIndex = (index + 1) % offers.Length);
        if (relief is not null)
        {
            var estimate = campaign.FreightDeliveryEstimate(ship, first);
            DrawTrimmed($"{relief.Name} STANDING HAUL BLOCKED · " +
                (estimate is { } seconds ? $"{ship.Name} RELIEF ETA ~{seconds}s" : "RELIEF ETA UNAVAILABLE"),
                64, 614, 891, 13, Ink.Amber);
        }
        var blocker = campaign.FreightCarrierBlocker(ship, first);
        if (blocker is not null)
        {
            CutFill(new(64, 635, 894, 28), 5, Ink.Mix(Instrument, Ink.Amber, .17f));
            DrawMark(Mark.Warning, new(82, 649), 8, Ink.Amber);
            DrawTrimmed(blocker, 101, 641, 836, 14, Ink.Amber);
        }
        Control(new(64, 671, 338, 42), "SIGN FREIGHT CONTRACT", () => Apply(new SignFreight(ship.Id, first)),
            blocker is null, style: ControlStyle.Primary, glyph: Mark.Charter, disabledReason: blocker);
        if (blocker is not null && ship.Id == campaign.Flagship.Id && supplier != first.Supplier)
            Control(new(421, 671, 286, 42), "LOCATE SUPPLIER", () =>
            {
                selectedSector = first.Supplier;
                Navigate(Deck.Atlas);
            }, glyph: Mark.Transit);
        else if (blocker is not null && ship.Id != campaign.Flagship.Id)
            Control(new(421, 671, 286, 42), "OPEN CARRIER IN FLEET", () => { SelectShip(ship); Navigate(Deck.Fleet); },
                glyph: blocker.Contains("fuel", StringComparison.OrdinalIgnoreCase) ? Mark.Cells : Mark.Fleet,
                visible: blocker.Contains("fuel", StringComparison.OrdinalIgnoreCase) ? "OPEN FLEET TO REFUEL" : null);
        if (receipt is { } last)
            DrawTrimmed(last.Outcome == FreightOutcome.Delivered
                ? $"LAST DELIVERY · {last.Terms.Units} T {ShortMaterial(last.Terms.Material)} TO {Catalog.Sector(last.Terms.Destination).Name} · {last.Terms.Payout:N0} CR PAID"
                : $"LAST CONTRACT {last.Id.Value} · {last.Outcome.ToString().ToUpperInvariant()}", 64, 737, 894, 14,
                last.Outcome == FreightOutcome.Delivered ? Ink.Mint : Ink.Dim);
    }

    private void DrawActiveFreight(Ship ship, FreightContract contract, SectorId sector, bool docked)
    {
        var terms = contract.Terms;
        var loaded = contract.Phase == FreightPhase.Loaded;
        var next = loaded ? terms.Destination : terms.Supplier;
        var time = (int)Math.Ceiling(Math.Max(0, contract.Deadline - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
        var at = Catalog.Sector(next);
        draw.Head(loaded ? "Cargo committed" : "Pickup reserved", 63, 378, 33, Ink.Text);
        StatusTag($"{time}S LEFT", new(775, 382, 183, 30), time < 12 ? Ink.Red : Ink.Amber, Mark.Warning);
        DrawManifestRoute(terms, 425);
        var scale = terms.Seconds;
        Segments(64, 516, 893, 7, time / (float)Math.Max(1, scale), time < 12 ? Ink.Red : Ink.Amber, 25);
        DrawTrimmed($"{(loaded ? "DELIVER TO" : "PICK UP AT")} {at.Name.ToUpperInvariant()} · PAYOUT {terms.Payout:N0} CR",
            64, 533, 893, 14, Ink.Mint);
        if (ship.Id != campaign.Flagship.Id) DrawTrimmed(DisplayStatus(ship.Status), 64, 554, 830, 15, Ink.Dim);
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
            }, atBerth, atBerth,
                disabledReason: atBerth ? null : $"DOCK AT {at.Name.ToUpperInvariant()} TO {(loaded ? "DELIVER" : "LOAD")} THE LOT");
        }
        if (terms.Collateral > 0)
            DrawTrimmed($"{terms.Collateral} CR BOND HELD · " + (loaded ? "FORFEITED ON CANCEL OR DEFAULT" : "REFUNDED IF RELEASED BEFORE PICKUP"),
                64, 639, 890, 13, Ink.Amber);
        Control(new(425, 671, 238, 42), "RELEASE CONTRACT", () => Apply(new CancelFreight(ship.Id, contract.Id)),
            style: ControlStyle.Hazard, glyph: Mark.Warning);
    }

    private void DrawManifestRoute(FreightTerms terms, int y)
    {
        var frame = new Rectangle(63, y, 895, 79);
        Surface(frame, Cyan, grid: true);
        Glyph(terms.OriginOwner, new(92, y + 42), 13, Procedural.Banners[(int)terms.OriginOwner]);
        Glyph(terms.Receiver, new(926, y + 42), 13, Procedural.Banners[(int)terms.Receiver]);
        draw.Text("ORIGIN", 120, y + 13, 12, Ink.Dim);
        draw.Head(Catalog.Sector(terms.Supplier).Name, 120, y + 31, 28, Ink.Text);
        draw.Right("DESTINATION", 896, y + 13, 12, Ink.Dim);
        var destination = Catalog.Sector(terms.Destination).Name;
        draw.Head(destination, 895 - draw.Display.Measure(destination, 28), y + 31, 28, Ink.Text);
        draw.Dash(new(351, y + 62), new(660, y + 62), Ink.Alpha(Cyan, 147), 15, 1.5f);
        DrawMark(Mark.Transit, new(665, y + 62), 6, Cyan);
        var tint = Procedural.Materials[(int)terms.Material];
        var hops = campaign.FindLane(terms.Supplier, terms.Destination, Banner.Freehold, false, out _, out var count)
            ? $" · {count} {(count == 1 ? "HOP" : "HOPS")}" : " · ROUTE CLOSED";
        StatusTag($"{terms.Units} T {ShortMaterial(terms.Material)}{hops}", new(350, y + 15, 318, 30),
            tint, CommodityMarks[(int)terms.Material]);
    }

    private void DrawFreightTerms(FreightTerms terms, int y)
    {
        var margin = (long)terms.Payout - terms.Purchase;
        Metric(new(64, y, 275, 53), "PICKUP COST", $"{terms.Purchase:N0} CR", Ink.Text);
        Metric(new(373, y, 275, 53), "CONTRACT PAYOUT", $"{terms.Payout:N0} CR", Ink.Amber);
        Metric(new(681, y, 276, 53), "NET CREDIT", $"{margin:+#,0;-#,0;0} CR", margin >= 0 ? Ink.Mint : Ink.Red);
    }

    private void DrawFreightRoute(Ship ship, FreightContract freight)
    {
        var terms = freight.Terms;
        var remaining = (int)Math.Ceiling(Math.Max(0, freight.Deadline - campaign.State.Tick) / (double)Campaign.TicksPerSecond);
        Label($"CONTRACT {freight.Id.Value} · {remaining}s LEFT", 1036, 401, Ink.Amber);
        DrawTrimmed(ship.Name, 1036, 433, 347, 16, Ink.Text);
        DrawTrimmed($"{Catalog.Sector(terms.Supplier).Name} → {Catalog.Sector(terms.Destination).Name}", 1036, 462, 347, 14, Ink.Dim);
        Label($"{terms.Units} T {ShortMaterial(terms.Material)} · {terms.Payout:N0} CR", 1036, 490, Ink.Mint);
        if (ship.Id != campaign.Flagship.Id)
            DrawTrimmed($"THEN RESUME {ship.Order.Duty}", 1036, 508, 347, 12, Ink.Dim);
        var status = ship.Id == campaign.Flagship.Id ? freight.Phase == FreightPhase.Loaded ? "DELIVER FROM THE FREIGHT OFFICE" :
            "LOAD FROM THE FREIGHT OFFICE" : DisplayStatus(ship.Status);
        DrawTrimmed(status, 1036, 526, 347, 13, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
        Button(new(1035, 558, 349, 35), "OPEN CONTRACT SHIP", () => { SelectShip(ship); Navigate(Deck.Fleet); });
    }
}
