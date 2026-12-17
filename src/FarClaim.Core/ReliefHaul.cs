using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum ReliefPhase { Posted, Loaded, Paid }

// One registry relief run for a ruined Freehold: sealed crates from the refuge berth to a nearby port.
// The crates ride outside the trade hold, so they can never be sold, stored or dumped for cash.
public sealed record ReliefHaul(long Posted, SectorId Refuge, SectorId Destination, int Units, int Pay,
    ReliefPhase Phase = ReliefPhase.Posted, long Loaded = 0);

// Loads the posted relief crates. The posting tick keeps a stale request from accepting a later job.
public sealed record AcceptRelief(long Posted) : Command;

public sealed partial class CampaignState
{
    // Posted at most once per campaign and kept after payment, so the relief cannot be claimed twice.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReliefHaul? Relief { get; set; }
}

public sealed partial class Campaign
{
    // Below this balance after any Freehold hull loss, the registry posts the relief haul.
    public const int ReliefCreditFloor = 50;
    public const int ReliefUnits = 6;
    public const int MaximumReliefPay = 200;

    public static int ReliefPay(int hops) => 80 + 20 * hops;

    public bool CanAcceptRelief => State.Relief is { Phase: ReliefPhase.Posted } relief && Flagship is
        { Alive: true, Docked: true, TransitSeconds: 0 } ship && ship.Sector == relief.Refuge;

    private SectorId? ReliefRefuge()
    {
        if (State.Progress.LastRecovery is { } recovery && Accessible(Banner.Freehold, recovery.Refuge) &&
            At(recovery.Refuge).Port is { } refugePort && refugePort.Has(Facility.Exchange)) return recovery.Refuge;
        if (Accessible(Banner.Freehold, Catalog.Home) && At(Catalog.Home).Port is { } home && home.Has(Facility.Exchange))
            return Catalog.Home;
        return null;
    }

    // Runs once a second. Posting waits until a refuge and a destination one or two hops away exist.
    private void StepReliefHaul()
    {
        if (State.Revocation is not null) return;
        if (State.Relief is { } relief)
        {
            if (relief.Phase != ReliefPhase.Loaded) return;
            // Losing the flagship loses the crates; the registry reissues them at the refuge berth.
            if (State.Progress.LastRecovery is { } lost && lost.At >= relief.Loaded)
            {
                State.Relief = relief with { Phase = ReliefPhase.Posted, Loaded = 0 };
                Report($"Relief crates lost with the ship. The registry reissued them at {Catalog.Sector(relief.Refuge).Name}.",
                    NoticeKind.Alert);
                return;
            }
            if (Flagship is not { Alive: true, Docked: true, TransitSeconds: 0 } ship || ship.Sector != relief.Destination ||
                (long)Credits + relief.Pay > int.MaxValue) return;
            Of(Banner.Freehold).Credits += relief.Pay;
            RecordEconomy(EconomyEntryKind.CharterReward, relief.Destination, Banner.Freehold, EconomyAccount.Natural,
                EconomyAccount.Faction, relief.Pay, ship: ship.Id);
            State.Relief = relief with { Phase = ReliefPhase.Paid };
            Report($"Relief crates delivered to {Catalog.Sector(relief.Destination).Name}. The registry paid {relief.Pay:N0} cr.",
                NoticeKind.Trade);
            return;
        }
        if (Credits >= ReliefCreditFloor || Of(Banner.Freehold).Losses == 0 || ReliefRefuge() is not { } refuge) return;
        SectorId? destination = null;
        var best = int.MaxValue;
        foreach (var sector in State.Sectors)
        {
            if (sector.Id == refuge || sector.Port is not { } port || !port.Has(Facility.Exchange) ||
                !Accessible(Banner.Freehold, sector.Id) ||
                !FindLane(refuge, sector.Id, Banner.Freehold, false, out _, out var hops) || hops is < 1 or > 2 || hops >= best)
                continue;
            destination = sector.Id;
            best = hops;
        }
        if (destination is not { } target) return;
        var pay = ReliefPay(best);
        State.Relief = new(Math.Max(1, State.Tick), refuge, target, ReliefUnits, pay);
        Report($"Registry relief: dock at {Catalog.Sector(refuge).Name} and carry {ReliefUnits} t of sealed crates to " +
            $"{Catalog.Sector(target).Name} for {pay:N0} cr. Open the freight office to accept.", NoticeKind.Claim);
    }

    private ActionResult AcceptReliefHaul(AcceptRelief cmd)
    {
        if (State.Relief is not { Phase: ReliefPhase.Posted } relief || relief.Posted != cmd.Posted)
            return ActionResult.Reject("There is no matching relief haul to accept.");
        if (!CanAcceptRelief)
            return ActionResult.Reject($"Dock the flagship at {Catalog.Sector(relief.Refuge).Name} to load the relief crates.");
        State.Relief = relief with { Phase = ReliefPhase.Loaded, Loaded = State.Tick };
        return ActionResult.Accept($"Relief crates sealed aboard. Dock at {Catalog.Sector(relief.Destination).Name} " +
            $"to collect {relief.Pay:N0} cr.");
    }

    private static bool ValidRelief(CampaignState state) => state.Relief is not { } relief ||
        relief.Posted >= 1 && relief.Posted <= state.Tick && Valid(relief.Refuge) && Valid(relief.Destination) &&
        relief.Refuge != relief.Destination && relief.Units is >= 1 and <= 20 && relief.Pay is >= 1 and <= MaximumReliefPay &&
        Enum.IsDefined(relief.Phase) &&
        (relief.Phase == ReliefPhase.Posted ? relief.Loaded == 0 : relief.Loaded >= relief.Posted && relief.Loaded <= state.Tick);
}
