using System.Numerics;

namespace FarClaim.Core;

public enum Branch { Passage, Prospect, Transit, Industry, Security, Diplomacy }
public sealed record Charter(string Name, Branch Branch, int Reward, string Requirement, int Prerequisite = -1);

public sealed partial class Campaign
{
    public static IReadOnlyList<Charter> Charters { get; } =
    [
        new("First echo", Branch.Passage, 60, "Reveal a rock with the survey pulse."),
        new("Weight in the hold", Branch.Passage, 100, "Collect 8 tons of cut material.", 0),
        new("Cash at the Wake", Branch.Passage, 165, "Sell 12 tons at an exchange.", 1),
        new("The rig is yours", Branch.Passage, 115, "Install one component in a shipyard.", 2),
        new("An extra watch", Branch.Passage, 135, "Commission a hull and sign two crew.", 3),
        new("New bearings", Branch.Prospect, 220, "Survey seams in three different sectors.", 0),
        new("Material memory", Branch.Prospect, 280, "Sell 8 t of relics or recover nine trace samples.", 5),
        new("Long-range prospector", Branch.Prospect, 430, "Collect 90 tons and visit five sectors.", 5),
        new("Hand off the line", Branch.Transit, 210, "Have a crew deliver 18 tons to a station.", 4),
        new("Reliable freight", Branch.Transit, 320, "Complete four haul deliveries.", 8),
        new("A running book", Branch.Transit, 420, "Earn 500 credits in automated trade margin.", 9),
        new("Convoy office", Branch.Transit, 580, "Move 210 tons through fleet orders.", 9),
        new("First furnace", Branch.Industry, 240, "Build a refinery and produce six tons.", 4),
        new("Warehouse network", Branch.Industry, 340, "Build a depot and a second operation.", 12),
        new("Slipways", Branch.Industry, 470, "Upgrade one port and commission at least four hulls.", 12),
        new("The keel laid down", Branch.Industry, 700, "Commission a capital ship at a level III yard.", 14),
        new("Under your colors", Branch.Security, 300, "Power a new relay until it claims a sector.", 4),
        new("Escort season", Branch.Security, 380, "Commission an escort or larger and repair a hull.", 16),
        new("A breach held", Branch.Security, 460, "Take a hostile station or disable three enemy ships.", 16),
        new("Mutual charter", Branch.Diplomacy, 300, "Negotiate one new trade posture.", 4),
        new("Borders of the Wake", Branch.Diplomacy, 500, "Sustain four Freehold claims and two trade postures.", 19),
        new("Freehold corridor", Branch.Security, 740, "Hold five supplied sectors with a crewed fleet of five.", 16),
        new("The Far Claim", Branch.Security, 0, "Hold seven connected supplied sectors through 30 economy ticks.", 21)
    ];

    private void AdvanceCharters()
    {
        var logs = State.Progress;
        var fleet = 0;
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Banner == Banner.Freehold && ship.Crew >= ship.RequiredCrew) fleet++;
        var claims = 0;
        foreach (var sector in State.Sectors)
            if (sector.Controller == Banner.Freehold && Supplied(sector.Id)) claims++;
        var relations = 0;
        foreach (var pair in State.Diplomacy)
            if (pair.A == Banner.Freehold && pair.Status == Relation.Trade) relations++;
        Span<bool> observed =
        [
            logs.Surveyed > 0, logs.Collected >= 8, logs.Sold >= 12, logs.Refit > 0,
            logs.Commissioned > 0 && logs.CrewHired >= 2,
            BitOperations.PopCount((uint)logs.SurveyMask) >= 3, logs.RelicsSold >= 8 || logs.Assayed >= 9,
            logs.Collected >= 90 && BitOperations.PopCount((uint)logs.VisitedMask) >= 5,
            logs.Delivered >= 18, logs.HaulDeliveries >= 4, logs.TradeProfit >= 500, logs.Delivered >= 210,
            (logs.FacilityMask & (1 << (int)Facility.Refinery)) != 0 && logs.Smelted >= 6,
            (logs.FacilityMask & (1 << (int)Facility.Depot)) != 0 && logs.FieldPorts >= 1,
            logs.PortUpgrades >= 1 && logs.Commissioned >= 4, logs.LargestHull >= (int)Hull.Capital,
            logs.Charters >= 1, logs.LargestHull >= (int)Hull.Escort && logs.Repairs >= 1,
            logs.Captures > 0 || logs.Defeated >= 3, logs.Treaties > 0, claims >= 4 && relations >= 2,
            claims >= 5 && fleet >= 5, logs.Won
        ];
        for (var i = 0; i < Charters.Count; i++)
        {
            if (!observed[i] || (logs.Earned & (1UL << i)) != 0) continue;
            var requirement = Charters[i].Prerequisite;
            if (requirement >= 0 && (logs.Earned & (1UL << requirement)) == 0) continue;
            logs.Earned |= 1UL << i;
            Report($"Charter earned: {Charters[i].Name}.", NoticeKind.Claim);
        }
    }

    private ActionResult SettleCharter()
    {
        AdvanceCharters();
        var log = State.Progress;
        var available = log.Earned & ~log.Settled;
        if (available == 0) return ActionResult.Reject("No earned charter awards to redeem.");
        var index = BitOperations.TrailingZeroCount(available);
        var charter = Charters[index];
        if (At(Catalog.Home).CivilianSpend < charter.Reward)
            return ActionResult.Reject("The charter office's finite reserve is depleted.");
        At(Catalog.Home).CivilianSpend -= charter.Reward;
        Of(Banner.Freehold).Credits += charter.Reward;
        log.Settled |= 1UL << index;
        return ActionResult.Accept($"{charter.Name} filed / {charter.Reward} cr.");
    }

    public int ConnectedClaims()
    {
        var best = 0;
        var eligible = 0;
        foreach (var sector in State.Sectors)
            if (sector.Controller == Banner.Freehold && Supplied(sector.Id) && sector.HostileSeconds == 0)
                eligible |= 1 << sector.Id.Value;
        while (eligible != 0)
        {
            var group = eligible & -eligible;
            var prior = 0;
            while (prior != group)
            {
                prior = group;
                foreach (var lane in Catalog.Lanes)
                {
                    var a = 1 << lane.A.Value;
                    var b = 1 << lane.B.Value;
                    if ((group & a) != 0 && (eligible & b) != 0) group |= b;
                    if ((group & b) != 0 && (eligible & a) != 0) group |= a;
                }
            }
            best = Math.Max(best, BitOperations.PopCount((uint)group));
            eligible &= ~group;
        }
        return best;
    }

    private void EvaluateVictory()
    {
        var log = State.Progress;
        if (log.Won) return;
        var crewed = 0;
        foreach (var ship in State.Ships)
            if (ship.Alive && ship.Banner == Banner.Freehold && ship.Crew >= ship.RequiredCrew) crewed++;
        var held = ConnectedClaims() >= 7 && crewed >= 5 && log.Delivered >= 100 &&
            (log.Defeated > 0 || log.Treaties >= 2 || log.Captures > 0);
        log.CampaignHolds = held ? log.CampaignHolds + 1 : 0;
        if (log.CampaignHolds < 30) return;
        log.Won = true;
        Report("The Far Claim is ratified. Seven linked sectors answer to the Freehold.", NoticeKind.Claim);
    }
}
