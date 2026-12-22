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
        var owner = campaign.HouseName(port.Owner);
        var atWar = campaign.Between(Banner.Freehold, port.Owner) == Relation.War;
        var color = AtlasBoard.BannerColor(port.Owner);
        draw.Head("Claim options", 1035, 245, 34, Ink.Text);
        Glyph(port.Owner, new(1370, 267), 13, color);
        DrawTrimmed(campaign.Spec(at).Name.ToUpperInvariant(), 1036, 294, 346, 15, Ink.Text);
        DrawTrimmed($"PORT HELD BY {owner.ToUpperInvariant()}", 1036, 323, 346, 13, color);
        draw.Rect(1035, 350, 349, 1, Ink.Line);

        Section("TAKE THE PORT", 1036, 369, Ink.Amber, DutyMarks[(int)Duty.Assault]);
        DrawTrimmed(atWar ? "Fleet assault can capture this port." : "Fleet assault requires war with its owner.",
            1036, 394, 346, 13, Ink.Text);
        DrawTrimmed($"Integrity {port.Integrity:0}/{port.MaximumIntegrity} · {BatteryStatus(port)}",
            1036, 415, 346, 13, Ink.Dim);
        var siege = campaign.AssessSiege(at);
        var timing = siege.ReinforcedSeconds > 0 ? $"REINFORCEMENT · {siege.ReinforcedSeconds}S" :
            siege.NextStrikeSeconds is { } due ? $"COMMITTED STRIKE · {due}S" :
            siege.Interrupted > 0 ? "ASSAULT INTERRUPTED BY SHIELD BREAK" : null;
        if (timing is not null) DrawTrimmed(timing, 1036, 455, 346, 13, Ink.Red);
        var influence = campaign.GetCommercialInfluence(at);
        DrawTrimmed($"Commercial acquisition · influence {influence}/100", 1036, 436, 346, 13, Ink.Dim);

        Section("AFTER CAPTURE", 1036, 474, Cyan, Mark.Relay);
        DrawTrimmed(port.Has(Facility.Relay) ? "Supply the relay with Flux cells." : "Install a relay and supply it with Flux cells.",
            1036, 499, 346, 13, Ink.Text);
        DrawTrimmed("Hold the supplied sector clear of hostiles.", 1036, 520, 346, 13, Ink.Text);
        var link = NeighboringHomeLink(at);
        DrawTrimmed(link is { } neighbor ? $"Adjacent Home link · {campaign.Spec(neighbor).Name}" :
            "No adjacent Home-linked sector", 1036, 542, 346, 13, link is null ? Ink.Amber : Ink.Mint);
        draw.Rect(1035, 568, 349, 1, Ink.Line);

        var ship = FindClaimAssaulter(at);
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
                visible: yard is null ? "NO REACHABLE OWNED SHIPYARD" : $"VIEW {campaign.Spec(yard.Value).Mark} SHIPYARD",
                disabledReason: "NO OWNED SHIPYARD IS REACHABLE FROM THE FLAGSHIP");
        }

        if (!atWar)
            Control(new(1035, 670, 349, 39), "REVIEW WAR TERMS", () => OpenPostureReview(at, port.Owner, Relation.War),
                style: ControlStyle.Secondary, glyph: Mark.Diplomacy);
        Control(new(1035, 713, 171, 35), "OPEN EMBASSY", () => OpenEmbassy(at, port.Owner), glyph: Mark.Diplomacy);
        Control(new(1213, 713, 171, 35), "REVIEW WARRANT", () =>
        {
            OpenPostureReview(at, port.Owner, campaign.Between(Banner.Freehold, port.Owner));
            postureDraft = postureDraft! with { Warrant = true };
        }, glyph: Mark.Found);
        Control(new(1035, 758, 349, 36), "BACK TO SECTOR", () => occupiedClaimReview = null, shortcut: "ESC");
    }

    private void DrawClaimWarrant(PostureDraft draft)
    {
        var sector = campaign.At(draft.Market);
        var terms = campaign.QuoteClaimWarrant(sector.Id);
        var warrant = campaign.GetClaimWarrant(sector.Id);
        draw.Head("Claim warrant", 1035, 238, 32, Ink.Text);
        DrawBannerName(draft.Banner, 1036, 283);
        InspectorFact(320, "Sector", campaign.Spec(sector.Id).Name, Ink.Text);
        InspectorFact(344, "Filing fee", $"{terms.Fee} CR", Ink.Text);
        InspectorFact(368, "Notice", $"{terms.PreparationSeconds}s", Ink.Text);
        InspectorFact(392, "Assault window", $"{terms.WindowSeconds}s", Ink.Text);
        InspectorFact(416, "Damage to this port at war", $"+{terms.SiegeBonusPercent}%", Ink.Text);
        draw.Rect(1035, 446, 349, 1, Ink.Line);
        DrawWrapped("The defender receives the fee and can dispatch a patrol. Capture the port and hold a supplied relay to keep it.",
            1036, 458, 346, 15, Ink.Dim);
        if (campaign.GetClaimBreach(sector.Id) is { } breach)
        {
            InspectorFact(530, "Convoy holding", breach.ConvoyName, Ink.Red);
            InspectorFact(554, "Screen on watch", breach.ScreenName, Ink.Amber);
        }

        if (warrant is not null)
        {
            var now = campaign.State.Tick;
            var atWar = campaign.Between(Banner.Freehold, draft.Banner) == Relation.War;
            var remaining = (int)Math.Ceiling((warrant.ExpiresAt - now) / (double)Campaign.TicksPerSecond);
            var ready = (int)Math.Ceiling((warrant.ReadyAt - now) / (double)Campaign.TicksPerSecond);
            var state = ready > 0 ? $"NOTICE PUBLISHED · READY IN {ready}S" :
                atWar ? $"ASSAULT COORDINATION ACTIVE · {Math.Max(0, remaining)}S" :
                    $"AWAITING WAR · WINDOW CLOSES IN {Math.Max(0, remaining)}S";
            DrawTrimmed(state, 1036, 602, 346, 15, Ink.Amber);
            Control(new(1035, 635, 349, 39), "WITHDRAW WARRANT", () => Apply(new WithdrawClaimWarrant(sector.Id)),
                style: ControlStyle.Hazard);
        }
        else
        {
            if (terms.Blocker is { } blocker) DrawTrimmed(blocker, 1036, 602, 346, 15, Ink.Amber);
            Control(new(1035, 635, 349, 39), $"FILE WARRANT · {terms.Fee} CR", () => Apply(new FileClaimWarrant(sector.Id)),
                terms.Blocker is null, style: ControlStyle.Primary, disabledReason: terms.Blocker);
        }
        Control(new(1035, 709, 349, 42), draft.Embassy ? "BACK TO EMBASSY" : "BACK TO CLAIM OPTIONS",
            () => postureDraft = draft.Embassy ? draft with { Warrant = false } : null, shortcut: "ESC");
    }

    private Ship? FindClaimAssaulter(SectorId target) => campaign.State.Ships.Where(CanPlanClaimAssault)
        .Select(ship =>
        {
            var start = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
            var reachable = campaign.FindLane(start, target, ship.Banner, true, out _, out var hops);
            return (Ship: ship, Hops: reachable ? hops : int.MaxValue);
        })
        .OrderBy(candidate => candidate.Hops > candidate.Ship.Fuel)
        .ThenBy(candidate => candidate.Hops)
        .ThenBy(candidate => candidate.Ship.Id.Value)
        .Select(candidate => candidate.Ship).FirstOrDefault();

    private static string BatteryStatus(Port port) =>
        !port.Has(Facility.Battery) ? "no battery" : port.Stock.Cells > 0 ? "battery supplied" : "battery out of cells";

    private bool CanPlanClaimAssault(Ship ship) =>
        ship is { Alive: true, Banner: Banner.Freehold, Hull: Hull.Escort or Hull.Frigate or Hull.Capital,
            Withdrawal: null, Posting: null, Freight: null, Shipment: null, CrewUnpaid: false } &&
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
