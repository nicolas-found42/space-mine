namespace FarClaim.Core;

public sealed record FileClaimWarrant(SectorId Sector) : Command;
public sealed record WithdrawClaimWarrant(SectorId Sector) : Command;

public sealed record ClaimWarrant(SectorId Sector, Banner Respondent, long FiledAt, long ReadyAt, long ExpiresAt);
public readonly record struct ClaimWarrantTerms(int Fee, int PreparationSeconds, int WindowSeconds, int SiegeBonusPercent, string? Blocker);

public sealed record ClaimBreach(SectorId Sector, ShipId Convoy, ShipId Screen, string ConvoyName,
    string ScreenName, long ReportedAt);

public sealed partial class StrategicDiplomacyState
{
    public Dictionary<int, ClaimWarrant> ClaimWarrants { get; set; } = [];
    public Dictionary<int, ClaimBreach> ClaimBreaches { get; set; } = [];

    internal bool HasValidClaimWarrants(long tick) => ClaimWarrants is { Count: <= Catalog.SectorCount } &&
        ClaimWarrants.All(pair => pair.Value is { } warrant && pair.Key == warrant.Sector.Value &&
            pair.Key >= 0 && pair.Key < Catalog.SectorCount && Rival(warrant.Respondent) &&
            warrant.FiledAt >= 0 && warrant.FiledAt <= tick && warrant.ReadyAt >= warrant.FiledAt &&
            warrant.ExpiresAt >= warrant.ReadyAt &&
            warrant.ReadyAt - warrant.FiledAt == Campaign.ClaimWarrantPreparation * Campaign.TicksPerSecond &&
            warrant.ExpiresAt - warrant.ReadyAt == Campaign.ClaimWarrantWindow * Campaign.TicksPerSecond) &&
        ClaimBreaches is { Count: <= Catalog.SectorCount } &&
        ClaimBreaches.All(pair => pair.Value is { } breach && pair.Key == breach.Sector.Value &&
            pair.Key >= 0 && pair.Key < Catalog.SectorCount && breach.Convoy.Value > 0 && breach.Screen.Value > 0 &&
            breach.Convoy != breach.Screen && !string.IsNullOrEmpty(breach.ConvoyName) && !string.IsNullOrEmpty(breach.ScreenName) &&
            breach.ReportedAt >= 0 && breach.ReportedAt <= tick);
}

public sealed partial class Campaign
{
    public const int ClaimWarrantCost = 120;
    public const int ClaimWarrantPreparation = 30;
    public const int ClaimWarrantWindow = 180;
    public const int ClaimWarrantSiegeBonus = 15;

    public ClaimWarrant? GetClaimWarrant(SectorId at) => State.Strategic?.ClaimWarrants.GetValueOrDefault(at.Value);
    public ClaimBreach? GetClaimBreach(SectorId at) => State.Strategic?.ClaimBreaches.GetValueOrDefault(at.Value);

    public ClaimWarrantTerms QuoteClaimWarrant(SectorId at)
    {
        var port = Valid(at) ? At(at).Port : null;
        var blocker = State.Config?.PeacefulSandbox == true ? "Claim warrants are unavailable in peaceful sandbox." :
            !Charted(at) || IsDeadspace(at) || port is not { Owner: not Banner.Freehold, Integrity: > 0 }
                ? "Select a charted foreign port with an operable hull." :
            GetClaimWarrant(at) is not null ? "A warrant has already been filed here." :
            Credits < ClaimWarrantCost ? $"Reserve {ClaimWarrantCost} cr to file the notice." : null;
        return new(ClaimWarrantCost, ClaimWarrantPreparation, ClaimWarrantWindow, ClaimWarrantSiegeBonus, blocker);
    }

    private ActionResult SubmitClaimWarrant(FileClaimWarrant command)
    {
        var terms = QuoteClaimWarrant(command.Sector);
        if (terms.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var port = At(command.Sector).Port!;
        if (port.Funds > int.MaxValue - terms.Fee) return ActionResult.Reject("The respondent cannot accept the filing fee.");
        Of(Banner.Freehold).Credits -= terms.Fee;
        port.Funds += terms.Fee;
        RecordEconomy(EconomyEntryKind.FactionActivity, command.Sector, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, terms.Fee);
        var ready = State.Tick + terms.PreparationSeconds * (long)TicksPerSecond;
        Strategic.ClaimWarrants.Add(command.Sector.Value,
            new(command.Sector, port.Owner, State.Tick, ready, ready + terms.WindowSeconds * (long)TicksPerSecond));
        Report($"{Catalog.Faction(port.Owner).Name} received a territorial warrant at {Catalog.Sector(command.Sector).Name}.", NoticeKind.Alert);
        return ActionResult.Accept($"Claim warrant filed for {terms.Fee} cr. Siege coordination opens in {terms.PreparationSeconds}s during war.");
    }

    private ActionResult RevokeClaimWarrant(WithdrawClaimWarrant command)
    {
        if (State.Strategic?.ClaimWarrants.Remove(command.Sector.Value) != true)
            return ActionResult.Reject("No active warrant exists on this port.");
        return ActionResult.Accept("Claim warrant withdrawn. The filing fee has been paid.");
    }

    private void StepClaimWarrants(StrategicDiplomacyState strategy)
    {
        foreach (var pair in strategy.ClaimWarrants)
        {
            var warrant = pair.Value;
            if (State.Tick >= warrant.ExpiresAt || At(warrant.Sector).Port?.Owner != warrant.Respondent ||
                !Charted(warrant.Sector) || IsDeadspace(warrant.Sector) || State.Config?.PeacefulSandbox == true)
                strategy.ClaimWarrants.Remove(pair.Key);
        }
    }

    private float ClaimWarrantDamageFactor(SectorId at, Banner owner) =>
        GetClaimWarrant(at) is { } warrant && warrant.Respondent == owner && State.Tick >= warrant.ReadyAt &&
        State.Tick < warrant.ExpiresAt && Hostile(Banner.Freehold, owner) ? 1f + ClaimWarrantSiegeBonus / 100f : 1f;

    private void ReportTradeBreach(Sector sector, List<Ship> ships, bool contested)
    {
        if (sector.Port is null) return;
        if (!contested)
        {
            if (sector.HostileSeconds == 0) State.Strategic?.ClaimBreaches.Remove(sector.Id.Value);
            return;
        }
        if (GetClaimBreach(sector.Id) is not null) return;

        Ship? waiting = null;
        Ship? screen = null;
        foreach (var convoy in ships)
        {
            if (!convoy.Alive || convoy.Banner != Banner.Freehold || convoy.Docked || convoy.Cargo.Total == 0 ||
                convoy.Order.Duty is not (Duty.Haul or Duty.Mine) && convoy.Freight is not { Phase: FreightPhase.Loaded }) continue;
            var target = convoy.Freight?.Terms.Destination ?? convoy.Shipment?.Destination ?? convoy.Order.Destination;
            if (target == sector.Id || !Valid(target) ||
                Accessible(convoy.Banner, target) && FindLane(sector.Id, target, convoy.Banner, false, out _, out _)) continue;
            foreach (var guard in ships)
                if (guard.Alive && !guard.Docked && guard.Id != convoy.Id && guard.Banner == convoy.Banner &&
                    guard.Order.Duty is Duty.Patrol or Duty.Escort && Protects(guard, sector.Id) &&
                    (screen is null || guard.Id.Value < screen.Id.Value))
                    screen = guard;
            if (screen is null) continue;
            waiting = convoy;
            break;
        }

        if (waiting is null || screen is null) return;
        var record = new ClaimBreach(sector.Id, waiting.Id, screen.Id, waiting.Name, screen.Name, State.Tick);
        Strategic.ClaimBreaches[sector.Id.Value] = record;
        Report($"{waiting.Name}: Trade route blocked at {Catalog.Sector(sector.Id).Name}; holding cargo aboard.", NoticeKind.Alert);
        Report($"{screen.Name}: Keeping the convoy covered until the approach clears.", NoticeKind.Claim);
    }
}
