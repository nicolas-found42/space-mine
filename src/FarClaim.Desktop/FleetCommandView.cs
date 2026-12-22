using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool fleetOutlinerExpanded;
    private bool flightTacticsExpanded;
    private static readonly Rectangle FlightTacticsPanel = new(1056, CommandAlertBottom, 352, 188);
    private bool confirmDoctrineReset;
    private int fleetOfficerOffset;
    private int focusCandidateOffset;
    private OperatingPolicy draftPolicy;
    private ExecutiveDirective draftDirective;

    private void DrawFleetCommandOverlay()
    {
        if (deck == Deck.Cockpit)
            Control(new(1096, 17, 122, 50), "TACTICS", () =>
            {
                flightTacticsExpanded = !flightTacticsExpanded;
                fleetOutlinerExpanded = false;
            }, true, flightTacticsExpanded, ControlStyle.Tab);
        // A practice drill has no deck tabs, so the outliner sits beside tactics.
        Control(practice is null ? new(CommandToggle.Right + 94, 17, 328 - CommandToggle.Right - 94, 50) : new(1226, 17, 122, 50), "OUTLINER", () =>
        {
            fleetOutlinerExpanded = !fleetOutlinerExpanded;
            flightTacticsExpanded = false;
        }, true, fleetOutlinerExpanded, ControlStyle.Tab);

        if (flightTacticsExpanded && deck == Deck.Cockpit)
        {
            var panel = FlightTacticsPanel;
            Popover(panel);
            DrawTacticalFocus(campaign.Flagship.Sector, 1072, panel.Y + 14, 320);
            Control(new(1072, panel.Bottom - 50, 320, 34), "OPEN FLEET TACTICS", () =>
            {
                flightTacticsExpanded = false;
                fleetAux = FleetAux.Tactics;
                Navigate(Deck.Fleet);
            }, FleetLockReason is null, disabledReason: FleetLockReason);
        }
        else if (fleetOutlinerExpanded) DrawFleetCommandOutliner();
    }

    private void DrawFleetCommandOutliner()
    {
        var snap = campaign.GetOutlinerSnapshot();
        var rows = 31 * (Math.Min(snap.Squadrons.Count, 2) + Math.Min(snap.Relays.Count, 2)) +
            43 * Math.Min(snap.Ships.Count, 4) + 21 * Math.Min(snap.Alerts.Count, 2) +
            (campaign.State.TenderGroups?.Exists(group => group.Voyage is not null) == true ? 31 : 0);
        var panel = new Rectangle(1010, CommandAlertBottom, 398, 54 + rows);
        Popover(panel);
        Section("FLEET OUTLINER", panel.X + 12, panel.Y + 12);
        var y = panel.Y + 42;
        const int x = 1022;
        const int width = 368;
        foreach (var wing in snap.Squadrons.OrderBy(wing => wing.ActiveMembers >= wing.TargetCount).Take(2))
        {
            Control(new(x, y, width, 27), $"{wing.Name} · {wing.ActiveMembers}/{wing.TargetCount} (+{wing.Queued} queued)",
                () => { fleetAux = FleetAux.Squadrons; Navigate(Deck.Fleet); fleetOutlinerExpanded = false; },
                FleetLockReason is null, disabledReason: FleetLockReason);
            y += 31;
        }
        foreach (var entry in snap.Ships.OrderByDescending(ship => ship.NeedsAttention)
            .ThenByDescending(ship => ship.Duty == Duty.Haul).Take(4))
        {
            var attention = entry.NeedsAttention ? Ink.Amber : Ink.Dim;
            Control(new(x, y, width, 27), $"{entry.Name} · {entry.Duty} · {campaign.Spec(entry.Sector).Mark}", () =>
            {
                if (campaign.Find(entry.Id) is not { Alive: true } ship) return;
                Navigate(Deck.Fleet);
                fleetFilter = FleetFilter.All;
                fleetOffset = Math.Max(0, Array.IndexOf(OwnedFleet(), ship));
                SelectShip(ship);
                fleetOutlinerExpanded = false;
            }, FleetLockReason is null, disabledReason: FleetLockReason);
            DrawTrimmed(entry.Status, x + 14, y + 28, width - 24, 13, attention);
            y += 43;
        }
        foreach (var relay in snap.Relays.OrderByDescending(relay => relay.Critical).Take(2))
        {
            Control(new(x, y, width, 27), $"{relay.Name} · {relay.SupplySeconds}s reserve · {relay.IntegrityPercent}% hull", () =>
            {
                ChooseAtlasLayer(ChartLayer.Claims);
                SelectChartSector(relay.Sector);
                Navigate(Deck.Atlas);
                if (stackedAtlas && !atlasDossier) SetAtlasDossier(true);
                fleetOutlinerExpanded = false;
            }, true);
            y += 31;
        }
        if (campaign.State.TenderGroups?.FindIndex(group => group.Voyage is not null) is >= 0 and var movingIndex)
        {
            var tender = campaign.State.TenderGroups[movingIndex];
            var status = campaign.DepotTenderStatus(tender, tender.Voyage!);
            Control(new(x, y, width, 27), $"{tender.Name} · {status}", () =>
            {
                tenderIndex = movingIndex;
                tenderRouteIndex = 0;
                fleetAux = FleetAux.Tenders;
                Navigate(Deck.Fleet);
                fleetOutlinerExpanded = false;
            }, FleetLockReason is null, disabledReason: FleetLockReason);
            y += 31;
        }
        foreach (var alert in snap.Alerts.Take(2))
        {
            DrawTrimmed(alert, x, y, width, 13, Ink.Amber);
            y += 21;
        }
    }

    private void DrawFleetTactics(Ship ship)
    {
        var sector = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        DrawTrimmed("Standing combat orders for this ship.", 489, 526, 880, 15, Ink.Dim);
        Cycler(new(489, 552, 282, 36), $"STANCE · {HumanName(ship.Doctrine)}", () =>
            Apply(new SetShipDoctrine(ship.Id, NextEnum(ship.Doctrine), ship.Role, ship.Drones)));
        Cycler(new(783, 552, 282, 36), $"ROLE · {HumanName(ship.Role)}", () =>
            Apply(new SetShipDoctrine(ship.Id, ship.Doctrine, NextEnum(ship.Role), ship.Drones)));
        Cycler(new(1077, 552, 292, 36), $"DRONES · {HumanName(ship.Drones)}", () =>
            Apply(new SetShipDoctrine(ship.Id, ship.Doctrine, ship.Role, NextEnum(ship.Drones))));
        var roleEffect = ship.Role switch
        {
            FleetRole.EwarWebber => "Webber slows nearby hostiles to 60% speed.",
            FleetRole.EwarJammer => "Jammer disperses local shots and cuts remote attack strength.",
            FleetRole.RepairTender => "Tender repairs the ward or the most damaged nearby ally.",
            FleetRole.DroneCarrier => "Choose a drone mission. Select None to recall drones.",
            _ => "The stance changes which hostiles crew weapons prioritize."
        };
        DrawTrimmed(roleEffect, 489, 595, 880, 13, Ink.Dim);
        DrawTacticalFocus(sector, 489, 620, 880);
        if (ship.Id != campaign.State.Flagship) DrawRaiderHunt(ship, 755);
        else DrawFlagshipTow(795);
        if (ship.Id == campaign.State.Flagship &&campaign.FindWithdrawalYard(ship) is { } yard)
        {
            if (yard == sector)
            {
                Control(new(489, 755, 435, 32), ship.Docked ? "OPEN REPAIR YARD" : "RETURN TO HELM FOR DOCKING", () =>
                {
                    if (ship.Docked) OpenLocalStation();
                    else Navigate(Deck.Cockpit);
                });
            }
            else if (campaign.FindLane(sector, yard, ship.Banner, false, out var first, out var hops))
            {
                Control(new(489, 755, 540, 32), $"PLOT REPAIR YARD · {campaign.Spec(yard).Mark} · {HopCount(hops)}", () =>
                {
                    Navigate(Deck.Cockpit);
                    LockLane(first);
                }, true);
            }
        }
    }

    private void DrawTacticalFocus(SectorId sector, int x, int y, int width)
    {
        var enemies = campaign.State.Ships.Where(ship => ship is { Alive: true, Docked: false, TransitSeconds: 0 } &&
            ship.Sector == sector && campaign.Between(Banner.Freehold, ship.Banner) == Relation.War)
            .OrderBy(ship => ship.Id.Value).ToArray();
        var focus = campaign.GetFocusTarget(sector);
        var paused = campaign.State.TacticalPaused;
        var focusName = focus is { } target ? campaign.Find(target)?.Name : null;
        DrawTrimmed($"{campaign.Spec(sector).Name} · Focus fire: {focusName ?? "none"}",
            x, y, width, 14, focusName is null ? Ink.Dim : Ink.Text);
        Control(new(x, y + 25, width / 2 - 4, 34), "PAUSE FOR ORDERS",
            () => Apply(new SetTacticalPause(!paused)), true, paused, ControlStyle.Toggle,
            visible: width < 400 ? "PAUSE" : null, accessibleText: paused ? "Resume the simulation" : "Pause the simulation to give orders");
        Control(new(x + width / 2 + 4, y + 25, width / 2 - 4, 34), "CLEAR FOCUS",
            () => Apply(new SetFocusTarget(sector, null)), focus is not null,
            disabledReason: focus is null ? "NO FOCUS TARGET SET" : null);
        if (enemies.Length == 0)
        {
            DrawTrimmed("No hostile targets in this sector.", x, y + 72, width, 13, Ink.Dim);
            return;
        }

        var candidate = enemies[Math.Clamp(focusCandidateOffset, 0, enemies.Length - 1)];
        Control(new(x, y + 66, width - 102, 34), $"FOCUS · {candidate.Name}",
            () => Apply(new SetFocusTarget(sector, candidate.Id)), true, focus == candidate.Id);
        Control(new(x + width - 94, y + 66, 94, 34), "NEXT", () =>
            focusCandidateOffset = (Array.IndexOf(enemies, candidate) + 1) % enemies.Length, enemies.Length > 1,
            disabledReason: enemies.Length <= 1 ? "ONLY ONE TARGET IN RANGE" : null);
    }

    private void DrawCompanyDoctrine(Ship ship)
    {
        var gov = campaign.State.Governance ?? new CompanyGovernance();
        var branchNames = new[] { "EXTRACTION", "LOGISTICS", "SECURITY", "DIPLOMACY" };
        var effects = new[] { "+10% crew cut per rank", "−8% lane travel per rank", "+6% weapon damage per rank",
            "−4% envoy fee, +1 authority/5 s" };
        Fact(489, 521, 280, "Operational data", $"{gov.OperationalData}");
        Fact(789, 521, 280, "Reset debt", $"{gov.RespecDebt}", gov.RespecDebt > 0 ? Ink.Amber : null);
        Fact(1089, 521, 280, "Charter authority", $"{gov.CharterAuthority}");
        for (var i = 0; i < branchNames.Length; i++)
        {
            var branch = (DoctrineBranch)i;
            var rank = campaign.GetDoctrineRank(branch);
            var cost = 100 * (rank + 1);
            var blocker = rank == Campaign.MaxDoctrineRank ? "MAXIMUM RANK" :
                gov.RespecDebt > 0 ? "CLEAR RESET DEBT" :
                gov.OperationalData < cost ? $"NEED {cost} DATA" : null;
            var x = 489 + i * 222;
            Control(new(x, 547, 213, 38), $"{branchNames[i]} {rank}/{Campaign.MaxDoctrineRank}",
                () => Apply(new UnlockDoctrineRank(branch)), blocker is null,
                disabledReason: blocker, visible: blocker is null ? $"{branchNames[i]} +1 · {cost} DATA" : null);
            DrawTrimmed(effects[i], x, 591, 213, 13, Ink.Dim);
        }
        Control(new(489, 616, 435, 33), confirmDoctrineReset ? "CONFIRM RESET · HALF COST BECOMES DEBT" : "RESET DOCTRINES",
            () =>
            {
                if (confirmDoctrineReset) Apply(new RespecDoctrines());
                confirmDoctrineReset = !confirmDoctrineReset;
            }, gov.DoctrineRanks.Any(rank => rank > 0), confirmDoctrineReset,
            disabledReason: gov.DoctrineRanks.Any(rank => rank > 0) ? null : "NO DOCTRINE RANKS TO RESET");
        var autoRepair = gov.FlagshipAutoRepair;
        Control(new(932, 616, 437, 33), autoRepair ? "PAID FLAGSHIP YARD REPAIR · ON" : "PAID FLAGSHIP YARD REPAIR · OFF",
            () => Apply(new SetFlagshipAutoRepair(!autoRepair)), true, autoRepair, ControlStyle.Toggle);
        Cycler(new(489, 662, 410, 32), $"DRAFT POLICY · {HumanName(draftPolicy)}", () => draftPolicy = NextEnum(draftPolicy));
        Control(new(909, 662, 460, 32), $"ADOPT POLICY · CURRENT {HumanName(gov.Policy)}",
            () => Apply(new SetOperatingPolicy(draftPolicy)), gov.Policy != draftPolicy,
            disabledReason: gov.Policy == draftPolicy ? "THAT POLICY IS ALREADY ACTIVE" : null);
        var policyEffect = draftPolicy switch
        {
            OperatingPolicy.QuotaOverdrive => "+25% crew cut, +15% hull damage taken.",
            OperatingPolicy.HullConservation => "−20% hull damage taken.",
            OperatingPolicy.HazardPay => "15 cr per crew pay cycle, +2 officer loyalty every 5 s.",
            OperatingPolicy.LeanMargins => "9 cr per crew pay cycle, −2 officer loyalty every 5 s.",
            _ => "Standard extraction, wages and hull damage."
        };
        DrawTrimmed(policyEffect, 489, 701, 880, 13, Ink.Dim);

        var sector = ship.Sector;
        var port = campaign.At(sector).Port;
        var directiveBlocker = gov.CharterAuthority < Campaign.DirectiveAuthorityCost ? "INSUFFICIENT AUTHORITY" : draftDirective switch
        {
            ExecutiveDirective.EmergencyOverclock when port is not { Owner: Banner.Freehold, Build.Phase: YardPhase.Building }
                => "NEED AN ACTIVE FREEHOLD BUILD",
            ExecutiveDirective.RequisitionConvoy when port is not { Owner: Banner.Freehold } => "NEED A FREEHOLD PORT",
            _ => null
        };
        Cycler(new(489, 725, 410, 32), $"DIRECTIVE · {HumanName(draftDirective)}", () => draftDirective = NextEnum(draftDirective));
        Control(new(909, 725, 460, 32), $"ISSUE TO {campaign.Spec(sector).Mark} · {Campaign.DirectiveAuthorityCost} AUTHORITY",
            () => Apply(new IssueDirective(draftDirective, sector)), directiveBlocker is null, disabledReason: directiveBlocker);
        var directiveEffect = draftDirective switch
        {
            ExecutiveDirective.EmergencyOverclock => "+40 shipyard work. Station chief loses 5 loyalty.",
            ExecutiveDirective.RequisitionConvoy => "Mobilizes a funded supplier convoy: 12 alloy and 6 cells travel physically with an available carrier.",
            _ => "Survey the sector and reveal its resource seams."
        };
        DrawTrimmed(directiveEffect, 489, 768, 880, 13, Ink.Dim);
    }

    private static string HopCount(int hops) => Counted(hops, "HOP");

    // The noun is written the way the label is, in capitals or in prose.
    private static string Counted(int amount, string noun) =>
        amount == 1 ? $"1 {noun}" : $"{amount} {noun}{(char.IsUpper(noun[^1]) ? "S" : "s")}";

    private static string HumanName<T>(T value) where T : Enum
    {
        var name = value.ToString();
        return string.Concat(name.Select((letter, index) => index > 0 && char.IsUpper(letter) ? $" {letter}" : letter.ToString()))
            .ToUpperInvariant();
    }
}
