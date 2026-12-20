using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Research note 18 (AAA feature gap): the flagship could not withdraw; losing
// it always meant a loaner rig. With the tow enabled, a yard tug drags the
// wrecked flagship to the nearest owned shipyard instead, keeping its hull,
// fit and cargo, for a fee. The loaner stays the fallback when no owned yard
// is reachable or the fee cannot be paid.
public sealed record SetFlagshipTow(bool Enabled) : FleetOrderCommand;

public sealed record FlagshipTowQuote(SectorId Yard, int Hops, int Fee);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FlagshipTow { get; set; }
}

public sealed partial class Campaign
{
    public const int FlagshipTowBaseFee = 150;
    public const int FlagshipTowHopFee = 50;
    private const float FlagshipTowHull = .1f;

    // The tick of the last tow in this session, so the client can bring the
    // player to the yard. Not saved: a loaded campaign starts at -1.
    public long FlagshipTowedTick { get; private set; } = -1;

    // The nearest owned shipyard a tug can reach from the flagship, ties broken
    // by sector id so the choice is stable.
    public FlagshipTowQuote? QuoteFlagshipTow()
    {
        var ship = Flagship;
        var from = ship.TransitSeconds > 0 ? ship.Next : ship.Sector;
        FlagshipTowQuote? best = null;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !port.Has(Facility.Shipyard) ||
                !FindLane(from, sector.Id, Banner.Freehold, true, out _, out var hops) || best is { } known && hops >= known.Hops) continue;
            best = new(sector.Id, hops, FlagshipTowBaseFee + FlagshipTowHopFee * hops);
        }
        return best;
    }

    private ActionResult ToggleFlagshipTow(SetFlagshipTow command)
    {
        State.FlagshipTow = command.Enabled;
        return ActionResult.Accept(command.Enabled
            ? "Flagship tow enabled. A yard tug will recover a wrecked flagship to the nearest owned yard."
            : "Flagship tow disabled. A wrecked flagship is replaced by a loaner rig.");
    }

    // Called when the flagship's hull reaches zero. Returns false to fall back
    // to the loaner rescue.
    private bool TowFlagshipToYard(Ship ship)
    {
        if (!State.FlagshipTow || ship.Id != State.Flagship) return false;
        if (QuoteFlagshipTow() is not { } tow) return false;
        var faction = Of(Banner.Freehold);
        if (faction.Credits < tow.Fee)
        {
            Report($"No yard tug: the {tow.Fee:N0} cr tow fee is unpaid.", NoticeKind.Alert);
            return false;
        }
        if (TowedCargo is { } tether) tether.Towed = false;
        if (ship.Sector == Flagship.Sector) Emit(NoticeKind.Break, ship.Position, default, ship.Banner, Material.Alloy);
        var lostAt = ship.Sector;
        faction.Credits -= tow.Fee;
        var port = At(tow.Yard).Port!;
        port.Funds = (int)Math.Min(int.MaxValue, (long)port.Funds + tow.Fee);
        RecordEconomy(EconomyEntryKind.VesselRepair, tow.Yard, Banner.Freehold, EconomyAccount.Faction, EconomyAccount.Exchange,
            tow.Fee, ship: ship.Id);
        ship.Sector = tow.Yard;
        ship.Next = tow.Yard;
        ship.TransitSeconds = 0;
        ship.TravelTicks = 0;
        ship.HitPoints = Math.Max(1, (int)MathF.Ceiling(ship.MaximumHull * FlagshipTowHull));
        // The yard splints a broken keel to match the patched hull; torn-off sections wait for a full repair.
        if (ship.Wear is { } wear) wear[(int)HullSection.Keel] = MathF.Min(wear[(int)HullSection.Keel], 1f - FlagshipTowHull);
        ship.Shield = 0;
        ship.ShieldDelay = 0;
        ship.Heat = 0;
        ship.OverheatMask = 0;
        ship.FireCooldown = ship.AuxiliaryCooldown = 0;
        ship.Heading = 0f;
        ship.Position = new(0, 95);
        ship.Velocity = default;
        ship.Assault = null;
        ship.Docked = true;
        ship.Order = Order.StandbyAt(tow.Yard);
        ship.Status = "Towed to the yard · repair before launch";
        State.Wing = default;
        State.WingCommand = null;
        State.Shots.Clear();
        FlagshipTowedTick = State.Tick;
        // Start the hull telemetry afresh so the fatal hit does not read as an ongoing breach at the yard.
        SyncFlagshipBaseline(ship);
        Report($"A yard tug towed {ship.Name} from {Spec(lostAt).Name} to {Spec(tow.Yard).Name}. " +
            $"Fit and {ship.Cargo.Total} t cargo kept; hull {ship.HitPoints}/{ship.MaximumHull}. Tow fee {tow.Fee:N0} cr.", NoticeKind.Alert);
        return true;
    }
}
