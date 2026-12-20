using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool companyPlan;
    private int planOffset;
    private bool CanReviewCompany => FirstSaleComplete && FleetLockReason == null && CharterLockReason == null;

    private void ToggleCompanyPlan()
    {
        companyPlan = !companyPlan;
        planOffset = 0;
        focus = -1;
    }

    private bool CanSuggestWorker(Ship ship) => ship.Alive && ship.Banner == Banner.Freehold &&
        ship.Id != campaign.Flagship.Id && ship.Crew >= ship.RequiredCrew && ship.Freight == null &&
        ship.Shipment == null && ship.Withdrawal == null && ship.Posting == null;

    private (Ship Ship, Order Order)? MineDraft(Material material, bool sell)
    {
        var miners = campaign.State.Ships.Where(s => CanSuggestWorker(s) && s.Hull is Hull.Rig or Hull.Miner or Hull.Dredger).ToArray();
        var miner = miners.MinBy(s =>
        {
            if (s.Order.Duty == Duty.Mine && s.Order.Material == material && s.Order.SettleAtExchange == sell &&
                s.Order.Destination == Catalog.Home) return 0;
            if (s.Order.Duty == Duty.Standby) return 1;
            if (material == Material.Silica && s.Order is { Duty: Duty.Mine, Material: Material.Ore, SettleAtExchange: false } &&
                campaign.At(Catalog.Home).Port?.Stock.Alloy > 1) return 2;
            if (miners.Any(other => other != s && other.Order == s.Order)) return 2;
            if (s.Order.Duty == Duty.Haul) return 3;
            return s.Order.SettleAtExchange ? 5 : 4;
        });
        if (miner == null) return null;
        var start = miner.TransitSeconds > 0 ? miner.Next : miner.Sector;
        var belt = campaign.State.Sectors.FirstOrDefault(s => campaign.Charted(s.Id) &&
            s.Rocks.Any(r => r.Material == material && r.Units > 0) &&
            campaign.FindLane(start, s.Id, Banner.Freehold, false, out _, out _) &&
            campaign.FindLane(s.Id, Catalog.Home, Banner.Freehold, false, out _, out _));
        return belt == null ? null : (miner, new Order(Duty.Mine, belt.Id, Catalog.Home, material, sell));
    }

    private void ReviewWork(Ship ship, Order draft)
    {
        if (trainingOpen) LeaveTraining(false);
        Navigate(Deck.Fleet);
        fleetAux = FleetAux.None;
        fleetFilter = FleetFilter.All;
        SelectShip(ship);
        LoadOrderDraft(draft);
    }

    private void DrawCompanyPlan()
    {
        var progress = campaign.State.Progress;
        var home = campaign.At(Catalog.Home).Port;
        var ports = campaign.State.Sectors.Where(s => s.Port is { Owner: Banner.Freehold } p && p.Has(Facility.Relay))
            .OrderBy(s => s.Id.Value).ToArray();
        var fleet = campaign.State.Ships.Where(s => s.Alive && s.Banner == Banner.Freehold).ToArray();
        Surface(new(104, 72, 1232, 750), Cyan);
        Section($"COMPANY PLAN    /    {ribbonClaims} OF 7 LINKED    /    {campaign.AssessCorridor().Crewed}/5 CREWED    /    {progress.Delivered} T    /    {campaign.Credits} CR",
            152, 110, Cyan, Mark.Fleet);
        if (home is { Owner: Banner.Freehold, Level: < 3 } && home.Has(Facility.Refinery))
        {
            var cost = Campaign.UpgradeCost(home.Level);
            DrawTrimmed($"Expand Wake for faster refining · {cost.Alloy} alloy + {cost.Cells} cells + {Campaign.UpgradePrice(home.Level)} cr",
                152, 151, 867, 16, Ink.Text);
            Control(new(1055, 136, 225, 39), "WAKE FACILITIES", () => Visit(11), tint: Cyan);
        }
        else DrawTrimmed("Keep one miner selling ore to cover wages. Check your refinery supplies before building.",
            152, 151, 1134, 16, Ink.Text);
        var y = 190;
        foreach (var job in new[] { (Material.Ore, true, "SELL ORE"), (Material.Ice, false, "MINE ICE"), (Material.Ore, false, "MINE ORE") })
        {
            var (material, sell, label) = job;
            var draft = MineDraft(material, sell);
            var working = fleet.FirstOrDefault(s => s.Order.Duty == Duty.Mine && s.Order.Material == material &&
                s.Order.SettleAtExchange == sell && s.Id != campaign.Flagship.Id);
            var purpose = sell ? "Exchange pays credits as buyers make room." : material == Material.Ice
                ? $"Wake · {home?.Stock.Ice ?? 0} ice → {home?.Stock.Cells ?? 0} cells in stock."
                : $"Wake · {home?.Stock.Ore ?? 0} ore → {home?.Stock.Alloy ?? 0} alloy for ships.";
            Control(new(152, y, 215, 39), label, () =>
            {
                if (draft is { } offer) ReviewWork(offer.Ship, offer.Order);
            }, draft != null, tint: Cyan, disabledReason: "NEED AVAILABLE MINER AND BELT");
            DrawTrimmed(working != null ? $"{working.Name} · {working.Status}" :
                draft is { } d ? $"{d.Ship.Name} · replaces {d.Ship.Order.Duty}" : "No free miner or route",
                386, y + 9, 364, 15, working == null ? Ink.Amber : Ink.Mint);
            DrawTrimmed(purpose, 758, y + 9, 524, 15, Ink.Text);
            y += 48;
        }
        Section($"RELAY DEPOTS    /    HAULS LEAVE {DepotHaulReserve} CELLS AT SOURCE", 152, 354, Ink.Amber, Mark.Relay);
        const int rows = 5;
        planOffset = Math.Clamp(planOffset, 0, Math.Max(0, ports.Length - 1));
        for (var i = planOffset; i < Math.Min(ports.Length, planOffset + rows); i++)
        {
            var sector = ports[i];
            var port = sector.Port!;
            y = 391 + (i - planOffset) * 48;
            var on = campaign.HasUncontestedSupply(sector.Id);
            var supply = SuggestRelaySupply(sector);
            var hauler = CellCarrier(sector.Id);
            var status = sector.HostileSeconds > 0 ? "Contested" : !on ? "Offline" :
                sector.Controller != Banner.Freehold ? $"{sector.ControlSeconds:0}/{Campaign.ClaimThresholdSeconds}" : "Online";
            Control(new(152, y, 232, 39), campaign.Spec(sector.Id).Name, () =>
            {
                LeaveTraining(false);
                ChooseAtlasLayer(ChartLayer.Routes);
                Navigate(Deck.Atlas);
                SelectChartSector(sector.Id);
            }, tint: on ? Ink.Mint : Ink.Amber);
            DrawTrimmed($"{status} · {port.Stock.Cells} cells · {port.SupplySeconds:0}s", 400, y + 10, 270, 15, Ink.Text);
            var reason = hauler != null ? $"{hauler.Name} · {hauler.Status}" : supply.Plan is { } h
                ? $"{h.Ship.Name} from {campaign.Spec(h.Order.Source).Mark} · " +
                  (h.Ship.Order.Duty == Duty.Standby ? "idle" : h.Ship.Order.Duty == Duty.Haul
                      ? $"stops haul to {campaign.Spec(h.Ship.Order.Destination).Mark}" : $"stops {h.Ship.Order.Duty}")
                : supply.Blocker ?? "No route";
            DrawTrimmed(reason, 680, y + 10, 365, RibbonTextSize(reason, 365, 14),
                hauler == null && supply.Plan is { Ship.Order.Duty: not Duty.Standby } ? Ink.Amber : Ink.Dim);
            Control(new(1055, y, 225, 39), $"SUPPLY {campaign.Spec(sector.Id).Mark}", () =>
            {
                if (hauler != null) ReviewWork(hauler, hauler.Order);
                else if (supply.Plan is { } offer) ReviewWork(offer.Ship, offer.Order);
            }, hauler != null || supply.Plan != null, visible: hauler != null ? "CHECK HAUL" : "DRAFT CELL HAUL",
                disabledReason: reason, tint: Cyan);
        }
        if (ports.Length <= 3)
        {
            draw.Rect(152, 543, 1128, 1, Ink.Line);
            DrawTrimmed($"After a cell recharges the relay, hold it for {Campaign.ClaimThresholdSeconds} seconds. Keep cells there for the next cycle.",
                152, 563, 1128, 15, Ink.Text);
            DrawTrimmed("Pick a port for Routes. A new Wren can haul cells while your two miners keep working.",
                152, 597, 1128, 15, Ink.Dim);
        }
        if (ports.Length > rows)
        {
            Control(new(1024, 340, 120, 35), "PREV", () => planOffset -= rows, planOffset > 0,
                disabledReason: planOffset > 0 ? null : "ALREADY AT THE FIRST PAGE");
            Control(new(1160, 340, 120, 35), "MORE", () => planOffset += rows, planOffset + rows < ports.Length,
                disabledReason: planOffset + rows < ports.Length ? null : "NO MORE PORTS");
        }
        var pending = progress.Earned & ~progress.Settled;
        var next = AcquisitionTarget();
        if (progress.CorridorProof is { } proof)
        {
            var targets = $"{campaign.Spec(proof.Offer.First).Name} + {campaign.Spec(proof.Offer.Second).Name}";
            var check = proof.Offer.Mode == CorridorEvidence.ReserveEndurance
                ? $"Recharges {(proof.FirstRecharged ? 1 : 0) + (proof.SecondRecharged ? 1 : 0)}/2" : "Frontier delivery";
            DrawTrimmed($"Hold {progress.CampaignHolds}/{campaign.QuoteRatification(campaign.State.RatificationPath).HoldSeconds}s · {check} · Keep {targets} linked",
                152, 646, 1120, 16, Ink.Text);
        }
        else DrawTrimmed(next == null ? "Use Atlas to find an empty site. Influence grows beside peaceful neighbours." :
            $"At 100 influence you can acquire {campaign.Spec(next.Id).Name}. Supply it after the transfer.", 152, 646, 1120, 16, Ink.Text);
        if (home is { Owner: Banner.Freehold, Level: >= 2 } && campaign.StationUpkeepCost(home) > 0)
        {
            var draft = MineDraft(Material.Silica, false);
            var upkeep = home.Processing.UpkeepUnfunded ? "Treasury short" :
                home.Processing.UpkeepThrottled ? "60% output" : "Wake upkeep";
            DrawTrimmed($"{upkeep} · {home.Stock.Silica} silica, {home.Stock.Alloy} alloy · Uses 1 each in {Math.Max(1, 120 - home.Processing.UpkeepSeconds)}s",
                152, 689, 818, 16, home.Processing.UpkeepThrottled ? Ink.Amber : Ink.Text);
            Control(new(980, 678, 300, 39), "SILICA DRAFT", () =>
            {
                if (draft is { } offer) ReviewWork(offer.Ship, offer.Order);
            }, draft != null, visible: draft is { } silica ? $"SILICA · {silica.Ship.Name}" : "MINE SILICA",
                disabledReason: "NEED A MINER AND SILICA BELT", tint: Cyan);
        }
        else DrawTrimmed($"Transmit replaces the job in amber. Use an empty hold. Aim for 15 cells per relay. Hauls · {progress.HaulDeliveries}",
            152, 686, 1130, 15, Ink.Dim);
        void Visit(int index)
        {
            var link = LessonDestination(index);
            LeaveTraining(false);
            link.Visit();
        }
        Control(new(152, 737, 260, 48), UncrewedShip() != null ? "HIRE CREW" : "WAKE SHIPYARD", () => Visit(20));
        Control(new(428, 737, 260, 48), pending != 0 ? "REVIEW REWARDS" : "CHARTERS", () => Visit(6));
        Control(new(704, 737, 260, 48), next != null ? "OPEN EMBASSY" : "ATLAS", () =>
        {
            LeaveTraining(false);
            Navigate(Deck.Atlas);
            ChooseAtlasLayer(ChartLayer.Claims);
            if (next?.Port is { } p) { SelectChartSector(next.Id); OpenEmbassy(next.Id, p.Owner); }
        });
        Control(new(980, 737, 300, 48), "BACK TO GUIDE", ToggleCompanyPlan, primaryFocus: true,
            style: ControlStyle.Primary, shortcut: controllerActive ? PadLabel(Buttons.B) : null);
    }
}
