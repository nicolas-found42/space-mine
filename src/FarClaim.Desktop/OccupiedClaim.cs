using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private SectorId? occupiedClaimReview;

    private void OpenOccupiedClaimReview(SectorId target)
    {
        occupiedClaimReview = target;
        if (stackedAtlas && !atlasDossier) SetAtlasDossier(true);
    }

    private void DrawOccupiedClaimReview(Sector sector, Port port)
    {
        var at = sector.Id;
        var owner = Catalog.Faction(port.Owner);
        var atWar = campaign.Between(Banner.Freehold, port.Owner) == Relation.War;
        var color = AtlasBoard.BannerColor(port.Owner);
        draw.Head("Claim options", 1035, 245, 34, Ink.Text);
        Glyph(port.Owner, new(1370, 267), 13, color);
        DrawTrimmed(Catalog.Sector(at).Name.ToUpperInvariant(), 1036, 294, 346, 15, Ink.Text);
        DrawTrimmed($"PORT HELD BY {owner.Name.ToUpperInvariant()}", 1036, 323, 346, 13, color);
        draw.Rect(1035, 350, 349, 1, Ink.Line);

        Section("TAKE THE PORT", 1036, 369, Ink.Amber, DutyMarks[(int)Duty.Assault]);
        DrawTrimmed(atWar ? "Fleet assault can capture this port." : "Fleet assault requires war with its owner.",
            1036, 394, 346, 13, Ink.Text);
        DrawTrimmed($"Integrity {port.Integrity:0}/{port.MaximumIntegrity} · {BatteryStatus(port)}",
            1036, 415, 346, 13, Ink.Dim);
        DrawTrimmed("Trade retains current port ownership.", 1036, 436, 346, 13, Ink.Dim);

        Section("ESTABLISH THE CLAIM", 1036, 474, Cyan, Mark.Relay);
        DrawTrimmed(port.Has(Facility.Relay) ? "Supply the relay with Flux cells." : "Install a relay and supply it with Flux cells.",
            1036, 499, 346, 13, Ink.Text);
        DrawTrimmed("Hold the supplied sector clear of hostiles.", 1036, 520, 346, 13, Ink.Text);
        var link = NeighboringHomeLink(at);
        DrawTrimmed(link is { } neighbor ? $"Adjacent Home link · {Catalog.Sector(neighbor).Name}" :
            "No adjacent Home-linked sector", 1036, 542, 346, 13, link is null ? Ink.Amber : Ink.Mint);
        draw.Rect(1035, 568, 349, 1, Ink.Line);

        var ship = campaign.State.Ships.FirstOrDefault(CanPlanClaimAssault);
        if (ship is not null)
        {
            var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
            var reachable = campaign.FindLane(start, at, ship.Banner, true, out _, out var hops);
            var route = !reachable ? "NO APPROACH LANE" : hops > ship.Fuel ? $"NEEDS {hops} HOPS · HAS {ship.Fuel}" :
                hops == 0 ? "ON STATION" : $"{hops} {(hops == 1 ? "HOP" : "HOPS")} TO TARGET";
            DrawTrimmed($"{ship.Name.ToUpperInvariant()} · {route}", 1036, 593, 346, 13, Ink.Dim);
            Control(new(1035, 615, 349, 42), "DRAFT FLEET ASSAULT", () => DraftClaimAssault(at, ship.Id),
                style: ControlStyle.Primary, glyph: DutyMarks[(int)Duty.Assault], primaryFocus: true);
        }
        else
        {
            DrawTrimmed("No ready combat hull in your fleet.", 1036, 593, 346, 13, Ink.Amber);
            var yard = FindClaimPlanningYard();
            Control(new(1035, 615, 349, 42), "VIEW OWNED SHIPYARD", () =>
            {
                if (yard is not { } portAt) return;
                selectedSector = portAt;
                service = ServicePage.Shipyard;
                Navigate(Deck.Station);
            }, enabled: yard is not null, style: ControlStyle.Primary, glyph: Mark.Yard, primaryFocus: yard is not null,
                visible: yard is null ? "NO REACHABLE OWNED SHIPYARD" : $"VIEW {Catalog.Sector(yard.Value).Mark} SHIPYARD");
        }

        if (!atWar)
            Control(new(1035, 670, 349, 39), "REVIEW WAR TERMS", () => OpenPostureReview(at, port.Owner, Relation.War),
                style: ControlStyle.Secondary, glyph: Mark.Diplomacy);
        Control(new(1035, 729, 349, 39), "BACK TO SECTOR", () => occupiedClaimReview = null, shortcut: "ESC");
    }

    private static string BatteryStatus(Port port) =>
        !port.Has(Facility.Battery) ? "no battery" : port.Stock.Cells > 0 ? "battery supplied" : "battery out of cells";

    private bool CanPlanClaimAssault(Ship ship) =>
        ship is { Alive: true, Banner: Banner.Freehold, Hull: Hull.Escort or Hull.Frigate or Hull.Capital,
            Withdrawal: null, Posting: null, Freight: null, Shipment: null } &&
        ship.Id != campaign.Flagship.Id && ship.Crew >= ship.RequiredCrew;

    private void DraftClaimAssault(SectorId target, ShipId id)
    {
        if (campaign.Find(id) is not { } ship || !CanPlanClaimAssault(ship) ||
            campaign.At(target).Port is not { Owner: not Banner.Freehold })
        {
            Toast("Claim conditions changed. Review the port and fleet.", false);
            return;
        }
        SelectShip(ship);
        orderDuty = Duty.Assault;
        orderStart = orderEnd = target;
        fleetOffset = Array.IndexOf(OwnedFleet(), ship);
        fleetFilter = FleetFilter.All;
        Navigate(Deck.Fleet);
    }

    private SectorId? FindClaimPlanningYard()
    {
        SectorId? best = null;
        var fewest = int.MaxValue;
        foreach (var sector in campaign.State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold } port || port.Integrity <= 0 || !port.Has(Facility.Shipyard) ||
                !campaign.FindLane(campaign.Flagship.Sector, sector.Id, Banner.Freehold, false, out _, out var hops) ||
                hops >= fewest) continue;
            fewest = hops;
            best = sector.Id;
        }
        return best;
    }
}
