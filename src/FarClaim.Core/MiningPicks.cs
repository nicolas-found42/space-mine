namespace FarClaim.Core;

// Research note 06: a crewed miner can be told to prefer bulk or intact
// material for the current order. Grade, the default, keeps the existing
// choice: the highest-grade rock of the ordered material. Bulk cuts the
// lowest-grade, largest rock first and leaves high-grade rock intact for core
// cuts, relic seams and deep surveys.
public enum MiningPick { Grade, Bulk }

public sealed partial class Campaign
{
    public static bool IsDefinedPick(MiningPick pick) => unchecked((uint)pick) <= (uint)MiningPick.Bulk;

    private Rock? BulkMiningTarget(SectorId at, Ship ship)
    {
        Rock? bulk = null;
        foreach (var rock in At(at).Rocks)
        {
            if (rock.Material != ship.Order.Material) continue;
            if (rock.Priority && ship.Banner == Banner.Freehold) return rock;
            if (bulk is null || rock.Grade < bulk.Grade || rock.Grade == bulk.Grade && rock.Units > bulk.Units) bulk = rock;
        }
        return bulk;
    }

    private static bool ValidPicks(Ship ship) =>
        IsDefinedPick(ship.Order.Pick) && (ship.SuspendedOrder is not { } suspended || IsDefinedPick(suspended.Pick)) &&
        (ship.UnpaidOrder is not { } unpaid || IsDefinedPick(unpaid.Pick)) &&
        (ship.Posting?.Retained is not { } retained || IsDefinedPick(retained.Pick));

    private static void ValidateMiningPicks(CampaignState state)
    {
        foreach (var ship in state.Ships)
            if (!ValidPicks(ship))
                throw new InvalidDataException("Save has an unknown mining pick.");
        foreach (var squad in state.Squadrons ?? [])
            if (squad is not null && !IsDefinedPick(squad.StandingOrder.Pick))
                throw new InvalidDataException("Save has an unknown mining pick.");
    }
}
