namespace FarClaim.Core;

public enum BorderAimKind { ScreenedPassages, RelayOffline }

public sealed record CharterBondedPassage(ShipId Ship, SectorId Port) : Command;
public sealed record SetBorderAim(Banner Rival, SectorId Port, BorderAimKind Kind) : Command;
public sealed record WithdrawBorderAim(Banner Rival) : Command;
public sealed record SettleBorderAim(Banner Rival) : Command;

public sealed record PassageBond(ShipId Ship, SectorId Port, Banner Host, Load Manifest, long Deadline, int HeldCredits);
public sealed record BorderAim(Banner Rival, SectorId Port, BorderAimKind Kind, int Progress, long StartedAt)
{
    public const int WindowSeconds = 180;
    public const int WithdrawalPenalty = 2;
    public const int FailurePenalty = 5;
    public int SecondsLeft(long tick) => Math.Max(0, WindowSeconds - (int)((tick - StartedAt) / Campaign.TicksPerSecond));
    public int Target => Kind == BorderAimKind.ScreenedPassages ? 2 : 20;
    public bool Complete => Progress >= Target;
}
public readonly record struct BondedPassageTerms(int Bond, int ServiceFee, string? Blocker);

public sealed partial class StrategicDiplomacyState
{
    public Dictionary<int, PassageBond> PassageBonds { get; set; } = [];
    public Dictionary<Banner, BorderAim> BorderAims { get; set; } = [];

    internal bool HasValidBorderOperations(long tick) => PassageBonds is { Count: <= Campaign.MaximumShips } &&
        PassageBonds.All(pair => pair.Value is { } bond && bond.Ship.Value == pair.Key && pair.Key > 0 &&
            bond.Port.Value >= 0 && bond.Port.Value < Catalog.SectorCount && Rival(bond.Host) &&
            bond.HeldCredits == Campaign.PassageBondCredits && bond.Deadline >= 0 && bond.Deadline <= tick + Campaign.PassageBondLifetime &&
            Catalog.Materials.All(material => bond.Manifest[material] is >= 0 and <= 10000) && bond.Manifest.Total > 0) &&
        BorderAims is { Count: <= 3 } &&
        BorderAims.All(pair => pair.Value is { } aim && Rival(pair.Key) && aim.Rival == pair.Key &&
            aim.Port.Value >= 0 && aim.Port.Value < Catalog.SectorCount && Enum.IsDefined(aim.Kind) &&
            aim.Progress >= 0 && aim.Progress <= aim.Target && aim.StartedAt >= 0 && aim.StartedAt <= tick);
}

public sealed partial class Campaign
{
    public const int PassageBondCredits = 100;
    public const int PassageServiceFee = 15;
    public const int PassageBondLifetime = 90 * TicksPerSecond;

    public PassageBond? GetPassageBond(ShipId ship) => State.Strategic?.PassageBonds.GetValueOrDefault(ship.Value);
    public BorderAim? GetBorderAim(Banner rival) => State.Strategic?.BorderAims.GetValueOrDefault(rival);

    public BondedPassageTerms QuoteBondedPassage(ShipId id, SectorId at)
    {
        var port = Valid(at) ? At(at).Port : null;
        var ship = Find(id);
        return new(PassageBondCredits, PassageServiceFee, BondedPassageBlocker(id, at, port, ship));
    }

    private string? BondedPassageBlocker(ShipId id, SectorId at, Port? port, Ship? ship)
    {
        if (port is null || port.Owner == Banner.Freehold || !Accessible(Banner.Freehold, at) ||
            Between(Banner.Freehold, port.Owner) != Relation.Neutral)
            return "Choose a neutral port.";
        if (ship is not { Alive: true, Banner: Banner.Freehold, Withdrawal: null } || !EligibleRaiderTarget(ship) ||
            !BondDestination(ship, at) || ship.Sector == at && ship.TransitSeconds == 0)
            return "Choose a loaded Freehold freighter already bound for this approach.";
        if (GetPassageBond(id) is not null)
            return "That freighter already has an active passage bond.";
        if (Credits < PassageBondCredits)
            return $"A passage bond requires {PassageBondCredits} cr.";
        return null;
    }

    private static bool BondDestination(Ship ship, SectorId at) =>
        ship.Freight is { Phase: FreightPhase.Loaded } freight ? freight.Terms.Destination == at :
        ship.Order is { Duty: Duty.Haul } order && order.Destination == at;

    private ActionResult FundBondedPassage(CharterBondedPassage command)
    {
        var terms = QuoteBondedPassage(command.Ship, command.Port);
        if (terms.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var ship = Find(command.Ship)!;
        var port = At(command.Port).Port!;
        Of(Banner.Freehold).Credits -= terms.Bond;
        RecordEconomy(EconomyEntryKind.FactionActivity, command.Port, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Escrow, terms.Bond, ship: ship.Id);
        Strategic.PassageBonds.Add(ship.Id.Value,
            new(ship.Id, command.Port, port.Owner, ship.Cargo, State.Tick + PassageBondLifetime, terms.Bond));
        return ActionResult.Accept($"{ship.Name} posted a {terms.Bond} cr passage bond; fee on arrival {terms.ServiceFee} cr.");
    }

    private bool PassageHostMatches(PassageBond bond, Port? host) =>
        host?.Owner == bond.Host && Between(Banner.Freehold, bond.Host) == Relation.Neutral;

    private bool HasProtectedPassage(Ship ship, SectorId sector)
    {
        if (GetPassageBond(ship.Id) is not { } bond || bond.Port != sector ||
            bond.Deadline <= State.Tick || !BondDestination(ship, sector) || !ship.Cargo.Covers(bond.Manifest)) return false;
        return PassageHostMatches(bond, At(sector).Port);
    }

    private void SettlePassageBond(PassageBond bond, Port? host, int fee, string outcome)
    {
        if (!Strategic.PassageBonds.Remove(bond.Ship.Value)) return;
        if (host is null) fee = 0;
        var freehold = Of(Banner.Freehold);
        freehold.Credits = SafeAdd(freehold.Credits, bond.HeldCredits - fee);
        if (host is not null) host.Funds = SafeAdd(host.Funds, fee);
        RecordEconomy(EconomyEntryKind.FactionActivity, bond.Port, Banner.Freehold, EconomyAccount.Escrow,
            EconomyAccount.Faction, bond.HeldCredits - fee, ship: bond.Ship);
        if (fee > 0 && host is not null)
            RecordEconomy(EconomyEntryKind.FactionActivity, bond.Port, Banner.Freehold, EconomyAccount.Escrow,
                EconomyAccount.Exchange, fee, ship: bond.Ship);
        Report(outcome, NoticeKind.Info);
    }

    private void StepBorderOperations()
    {
        if (State.Strategic is not { } strategy) return;
        foreach (var pair in strategy.PassageBonds)
        {
            var bond = pair.Value;
            var host = At(bond.Port).Port;
            var ship = Find(bond.Ship);
            if (!PassageHostMatches(bond, host))
                SettlePassageBond(bond, null, 0, "Passage bond refunded after port access changed.");
            else if (ship is not { Alive: true } || !ship.Cargo.Covers(bond.Manifest) || !BondDestination(ship, bond.Port) ||
                bond.Deadline <= State.Tick)
                SettlePassageBond(bond, host, bond.HeldCredits, "Passage bond forfeited after loss, diversion or expiry.");
        }

        foreach (var pair in strategy.BorderAims)
        {
            var aim = pair.Value;
            if (!Hostile(Banner.Freehold, aim.Rival))
            {
                strategy.BorderAims.Remove(pair.Key);
                continue;
            }
            if (aim.Complete) continue;
            if (aim.SecondsLeft(State.Tick) == 0)
            {
                strategy.BorderAims.Remove(pair.Key);
                AdjustStanding(aim.Rival, -BorderAim.FailurePenalty, "Border objective failed");
                Report($"Objective at {Catalog.Sector(aim.Port).Name} expired. Standing -{BorderAim.FailurePenalty}.", NoticeKind.Alert);
                continue;
            }
            if (aim.Kind != BorderAimKind.RelayOffline) continue;
            var port = At(aim.Port).Port;
            var offline = port?.Owner == Banner.Freehold || port?.Owner == aim.Rival && !Supplied(aim.Port);
            var progress = offline ? aim.Progress + 1 : 0;
            if (progress != aim.Progress) strategy.BorderAims[pair.Key] = aim with { Progress = progress };
        }
    }

    private void WitnessBorderArrival(Ship ship, SectorId from)
    {
        if (ship.Banner != Banner.Freehold || State.Strategic is not { } strategy) return;
        if (GetPassageBond(ship.Id) is { } bond && HasProtectedPassage(ship, ship.Sector))
            SettlePassageBond(bond, At(bond.Port).Port, PassageServiceFee,
                $"{ship.Name} completed bonded passage. {bond.HeldCredits - PassageServiceFee} cr returned.");

        if (from == ship.Sector || !EligibleRaiderTarget(ship) || At(ship.Sector).HostileSeconds > 0) return;
        foreach (var banner in Catalog.Banners)
        {
            if (GetBorderAim(banner) is not { Kind: BorderAimKind.ScreenedPassages, Complete: false } aim ||
                aim.SecondsLeft(State.Tick) == 0 || aim.Port != ship.Sector || !Hostile(Banner.Freehold, banner)) continue;
            var screened = Screened(Banner.Freehold, ship.Sector) ||
                State.Ships.Any(escort => escort.Order.Ward == ship.Id && AssessWard(escort).Condition == WardCondition.Ready);
            if (screened) strategy.BorderAims[banner] = aim with { Progress = aim.Progress + 1 };
        }
    }

    public SectorId? FindBorderScreenPort(SectorId foreignPort)
    {
        if (!Valid(foreignPort)) return null;
        foreach (var site in Network.Neighbors(foreignPort))
            if (At(site).Port?.Owner == Banner.Freehold) return site;
        return null;
    }

    private ActionResult StartBorderAim(SetBorderAim command)
    {
        if (!Enum.IsDefined(command.Rival) || !Enum.IsDefined(command.Kind) || !Valid(command.Port) ||
            !Hostile(Banner.Freehold, command.Rival))
            return ActionResult.Reject("Choose a valid wartime border objective.");
        if (GetBorderAim(command.Rival) is not null)
            return ActionResult.Reject("Withdraw the current objective before choosing another.");
        var port = At(command.Port).Port;
        var validPort = command.Kind == BorderAimKind.RelayOffline
            ? port?.Owner == command.Rival && port.Has(Facility.Relay)
            : port?.Owner == Banner.Freehold && Network.Neighbors(command.Port).ToArray().Any(site =>
                At(site).Port?.Owner == command.Rival);
        if (!validPort) return ActionResult.Reject("Choose a rival relay or an owned port on that rival's frontier.");
        Strategic.BorderAims.Add(command.Rival, new(command.Rival, command.Port, command.Kind, 0, State.Tick));
        return ActionResult.Accept($"Border objective recorded at {Catalog.Sector(command.Port).Name}.");
    }

    private ActionResult EndBorderAim(Banner rival, bool settle)
    {
        if (!Enum.IsDefined(rival) || GetBorderAim(rival) is not { } aim)
            return ActionResult.Reject("There is no active border objective.");
        if (settle && (!aim.Complete || !Hostile(Banner.Freehold, rival)))
            return ActionResult.Reject("Complete the objective during war before seeking terms.");
        Strategic.BorderAims.Remove(rival);
        if (!settle)
        {
            AdjustStanding(rival, -BorderAim.WithdrawalPenalty, "Border objective withdrawn");
            return ActionResult.Accept($"Border objective withdrawn. Standing -{BorderAim.WithdrawalPenalty}.");
        }
        ConcludeStatusQuo(rival);
        return ActionResult.Accept($"Border objective acknowledged by {Catalog.Faction(rival).Name}; a 180s truce is in force.");
    }
}
