using System.Text.Json.Serialization;
using System.Text;

namespace FarClaim.Core;

public enum OfficerTask
{
    Extraction, Freight, Assay, Escort, Defense, Repair, Refinery, Recovery, Training, Support, Salvage
}

public sealed class OfficerServiceRecord
{
    public int Extraction { get; set; }
    public int Freight { get; set; }
    public int Assay { get; set; }
    public int Escort { get; set; }
    public int Defense { get; set; }
    public int Repair { get; set; }
    public int Refinery { get; set; }
    public int Recovery { get; set; }
    public int Training { get; set; }
    public int Support { get; set; }
    public int Salvage { get; set; }

    [JsonIgnore]
    public int Total => Extraction + Freight + Assay + Escort + Defense + Repair + Refinery + Recovery +
        Training + Support + Salvage;

    public int For(OfficerTask task) => task switch
    {
        OfficerTask.Extraction => Extraction,
        OfficerTask.Freight => Freight,
        OfficerTask.Assay => Assay,
        OfficerTask.Escort => Escort,
        OfficerTask.Defense => Defense,
        OfficerTask.Repair => Repair,
        OfficerTask.Refinery => Refinery,
        OfficerTask.Recovery => Recovery,
        OfficerTask.Training => Training,
        OfficerTask.Support => Support,
        OfficerTask.Salvage => Salvage,
        _ => 0
    };

    public void Add(OfficerTask task, int units)
    {
        units = Math.Clamp(units, 0, 1000);
        switch (task)
        {
            case OfficerTask.Extraction: Extraction = Math.Min(int.MaxValue - units, Extraction) + units; break;
            case OfficerTask.Freight: Freight = Math.Min(int.MaxValue - units, Freight) + units; break;
            case OfficerTask.Assay: Assay = Math.Min(int.MaxValue - units, Assay) + units; break;
            case OfficerTask.Escort: Escort = Math.Min(int.MaxValue - units, Escort) + units; break;
            case OfficerTask.Defense: Defense = Math.Min(int.MaxValue - units, Defense) + units; break;
            case OfficerTask.Repair: Repair = Math.Min(int.MaxValue - units, Repair) + units; break;
            case OfficerTask.Refinery: Refinery = Math.Min(int.MaxValue - units, Refinery) + units; break;
            case OfficerTask.Recovery: Recovery = Math.Min(int.MaxValue - units, Recovery) + units; break;
            case OfficerTask.Training: Training = Math.Min(int.MaxValue - units, Training) + units; break;
            case OfficerTask.Support: Support = Math.Min(int.MaxValue - units, Support) + units; break;
            case OfficerTask.Salvage: Salvage = Math.Min(int.MaxValue - units, Salvage) + units; break;
        }
    }
}

public sealed class OfficerMemory
{
    private string kind = "";
    private string summary = "";
    public long Tick { get; set; }
    public string Kind { get => kind; set => kind = value ?? ""; }
    public string Summary { get => summary; set => summary = value ?? ""; }
    public int LoyaltyDelta { get; set; }
    public string? SourceId { get; set; }
}

public sealed partial class Officer
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Banner OriginFaction { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SectorId? OriginSector { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfficerTask? PreferredTask { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfficerServiceRecord? Service { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<OfficerMemory>? Memories { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? CreditKeys { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long XpWindowStartedAt { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int XpWindowEarned { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? LastLoyaltyChangeTick { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastLoyaltyDelta { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastLoyaltyReason { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? LastPaymentTick { get; set; }
}

public sealed partial class Campaign
{
    public const int OfficerXpWindowTicks = 60 * TicksPerSecond;
    public const int OfficerXpWindowCap = 30;
    public const int OfficerMemoriesKept = 8;
    public const int OfficerCreditKeysKept = 24;
    public const int OfficerMentorMinimumLevel = 2;

    public static OfficerTask PreferenceForTrait(OfficerTrait trait) => trait switch
    {
        OfficerTrait.PrecisionCutter => OfficerTask.Extraction,
        OfficerTrait.ChiefMetallurgist => OfficerTask.Refinery,
        OfficerTrait.Quartermaster => OfficerTask.Support,
        OfficerTrait.ConvoyRunner => OfficerTask.Freight,
        OfficerTrait.GunneryChief or OfficerTrait.SiegeBreaker => OfficerTask.Defense,
        _ => OfficerTask.Support
    };

    public static OfficerTask TaskForDuty(Duty duty) => duty switch
    {
        Duty.Mine => OfficerTask.Extraction,
        Duty.Haul => OfficerTask.Freight,
        Duty.Salvage => OfficerTask.Salvage,
        Duty.Patrol or Duty.Escort => OfficerTask.Escort,
        Duty.Assault => OfficerTask.Defense,
        _ => OfficerTask.Support
    };

    public OfficerServiceRecord ServiceRecord(Officer officer) => officer.Service ??= new();

    public IReadOnlyList<OfficerMemory> MemoriesOf(Officer officer) =>
        officer.Memories is { } list ? list : Array.Empty<OfficerMemory>();

    public string OfficerOriginLabel(Officer officer) =>
        officer.OriginSector is { } sector ? $"{Catalog.Faction(officer.OriginFaction).Name} · {Catalog.Sector(sector).Name}" :
            Catalog.Faction(officer.OriginFaction).Name;

    public OfficerTask PreferredTaskOf(Officer officer) => officer.PreferredTask ?? PreferenceForTrait(officer.Trait);

    private void InitializeOfficerProfile(Officer officer, Banner originFaction, SectorId originSector)
    {
        officer.OriginFaction = originFaction;
        officer.OriginSector = originSector;
        officer.PreferredTask = PreferenceForTrait(officer.Trait);
        officer.Service = new OfficerServiceRecord();
        officer.Memories ??= [];
        officer.CreditKeys ??= [];
    }

    public Officer? StationChiefAt(SectorId at) =>
        State.Governance?.Officers.Find(o => o.Role == OfficerRole.StationChief && o.AssignedSector == at);

    private void RecordOfficerMemory(Officer officer, string kind, string summary, int loyaltyDelta, string sourceId)
    {
        var memories = officer.Memories ??= [];
        if (loyaltyDelta != 0)
        {
            officer.Loyalty = Math.Clamp(officer.Loyalty + loyaltyDelta, 0, 100);
            officer.LastLoyaltyChangeTick = State.Tick;
            officer.LastLoyaltyDelta = loyaltyDelta;
            officer.LastLoyaltyReason = kind;
        }
        if (memories.Count > 0 && memories[^1].Kind == kind && State.Tick - memories[^1].Tick <= 30 * TicksPerSecond)
        {
            var last = memories[^1];
            last.Tick = State.Tick;
            last.Summary = summary.Length > 96 ? summary[..96] : summary;
            last.LoyaltyDelta = Math.Clamp(last.LoyaltyDelta + loyaltyDelta, -100, 100);
            last.SourceId = sourceId;
            return;
        }
        if (summary.Length > 96) summary = summary[..96];
        if (kind.Length > 24) kind = kind[..24];
        memories.Add(new OfficerMemory
        {
            Tick = State.Tick, Kind = kind, Summary = summary, LoyaltyDelta = loyaltyDelta, SourceId = sourceId
        });
        while (memories.Count > OfficerMemoriesKept) memories.RemoveAt(0);
    }

    private void ChangeOfficerLoyalty(Officer officer, int delta, string reason, string sourceId) =>
        RecordOfficerMemory(officer, reason, reason, delta, sourceId);

    private void CreditOfficerTaskCore(Officer officer, OfficerTask task, string sourceId, int rawXp, string detail)
    {
        var keys = officer.CreditKeys ??= [];
        if (keys.Contains(sourceId, StringComparer.Ordinal)) return;
        keys.Add(sourceId);
        while (keys.Count > OfficerCreditKeysKept) keys.RemoveAt(0);
        ServiceRecord(officer).Add(task, 1);
        if (State.Tick >= officer.XpWindowStartedAt + OfficerXpWindowTicks)
        {
            officer.XpWindowStartedAt = State.Tick;
            officer.XpWindowEarned = 0;
        }
        var preferred = PreferredTaskOf(officer) == task;
        var xp = Math.Clamp(rawXp, 1, 6) + (preferred ? 1 : 0);
        xp = Math.Min(xp, Math.Max(0, OfficerXpWindowCap - officer.XpWindowEarned));
        if (xp <= 0) return;
        officer.XpWindowEarned += xp;
        officer.Xp = (int)Math.Min(int.MaxValue, (long)officer.Xp + xp);
        while (officer.Level < 5 && officer.Xp >= officer.Level * 50)
        {
            officer.Level++;
            RecordOfficerMemory(officer, "Promotion", $"Promoted to level {officer.Level} after verified {task} work.", 2,
                $"promotion:{officer.Id.Value}:{officer.Level}");
            Observe("officer", "promotion", $"officer:{officer.Id.Value}", officer.Name, "", detail,
                $"level={officer.Level - 1}", $"level={officer.Level};xp={officer.Xp}");
        }
    }

    private void CreditOfficerTask(Ship ship, OfficerTask task, string sourceId, int units, string detail)
    {
        if (CaptainOf(ship) is not { } captain) return;
        var raw = 1 + Math.Clamp(units / 6, 0, 4);
        CreditOfficerTaskCore(captain, task, $"{sourceId}:{ship.Id.Value}", raw, detail);
        if (State.Tick - (captain.LastPaymentTick ?? long.MinValue) > 10 * TicksPerSecond || captain.LastPaymentTick is null)
        {
            // A delivered run is a useful career memory even when it does not alter loyalty.
            if (task is OfficerTask.Freight or OfficerTask.Extraction or OfficerTask.Salvage)
                RecordOfficerMemory(captain, "Delivery", detail, 0, sourceId);
            captain.LastPaymentTick = State.Tick;
        }
    }

    private void CreditStationChiefTask(SectorId at, OfficerTask task, string sourceId, int units, string detail)
    {
        if (StationChiefAt(at) is not { } chief) return;
        CreditOfficerTaskCore(chief, task, $"{sourceId}:{at.Value}", 1 + Math.Clamp(units / 4, 0, 3), detail);
        if (task == OfficerTask.Refinery &&
            (chief.LastPaymentTick is null || State.Tick - chief.LastPaymentTick > 30 * TicksPerSecond))
        {
            RecordOfficerMemory(chief, "Production", detail, 0, sourceId);
            chief.LastPaymentTick = State.Tick;
        }
    }

    private void StepOfficerMentoring()
    {
        if (State.Governance is not { Officers.Count: > 1 } gov) return;
        SectorId? LocationOf(Officer officer) =>
            officer.AssignedShip is { } shipId && Find(shipId) is { Alive: true } ship ? ship.Sector : officer.AssignedSector;
        foreach (var senior in gov.Officers)
        {
            if (senior.Level < OfficerMentorMinimumLevel && senior.Xp < OfficerMentorMinimumLevel * 50) continue;
            var seniorLocation = LocationOf(senior);
            if (senior.AssignedShip is null && senior.AssignedSector is null) continue;
            foreach (var junior in gov.Officers)
            {
                if (junior.Id == senior.Id || junior.Level > senior.Level ||
                    junior.Level == senior.Level && junior.Xp >= senior.Xp) continue;
                if (seniorLocation is not { } place || LocationOf(junior) != place) continue;
                CreditOfficerTaskCore(senior, OfficerTask.Training,
                    $"mentor:{senior.Id.Value}:{junior.Id.Value}:{State.Tick / (10 * TicksPerSecond)}", 1,
                    $"Mentored {junior.Name}");
                if (junior.Memories?.LastOrDefault()?.Kind != "Mentored")
                    RecordOfficerMemory(junior, "Mentored", $"Mentored by {senior.Name}.", 1,
                        $"mentored:{senior.Id.Value}:{junior.Id.Value}:{State.Tick}");
            }
        }
    }

    // Wages and missed pay hooks used by fleet pay and later recruitment systems.
    internal void RecordOfficerPaid(Officer officer, int credits, bool onTime)
    {
        if (onTime)
        {
            if (officer.Loyalty < 70) ChangeOfficerLoyalty(officer, 1, "Paid on time", $"pay:{officer.Id.Value}:{State.Tick}");
        }
        else
            ChangeOfficerLoyalty(officer, -4, "Missed pay", $"missed-pay:{officer.Id.Value}:{State.Tick}");
    }

    internal void RecordOfficerShipLost(Ship ship)
    {
        if (CaptainOf(ship) is not { } captain) return;
        captain.Captive = true;
        captain.LostSector = ship.Sector;
        captain.RescueUntilTick = State.Tick + OfficerRescueTicks;
        captain.AssignedShip = null;
        RecordOfficerMemory(captain, "Ship lost", $"{ship.Name} was lost with its post; last seen at {Catalog.Sector(ship.Sector).Name}.", -8,
            $"loss:{captain.Id.Value}:{ship.Id.Value}:{State.Tick}");
    }

    internal void RecordOfficerRecovery(Officer officer, string detail, int loyalty = 2)
    {
        ServiceRecord(officer).Add(OfficerTask.Recovery, 1);
        RecordOfficerMemory(officer, "Recovered", detail, loyalty, $"recovery:{officer.Id.Value}:{State.Tick}");
        CreditOfficerTaskCore(officer, OfficerTask.Recovery, $"recovery:{officer.Id.Value}:{State.Tick}", 2, detail);
    }

    internal static bool ValidOfficerCareer(Officer officer, CampaignState state)
    {
        if (officer.OriginSector is { } origin && (origin.Value < 0 || origin.Value >= state.Sectors.Count)) return false;
        if (officer.PreferredTask is { } pref && !Enum.IsDefined(pref)) return false;
        if (officer.Service is { } service &&
            (service.Extraction < 0 || service.Freight < 0 || service.Assay < 0 || service.Escort < 0 ||
             service.Defense < 0 || service.Repair < 0 || service.Refinery < 0 || service.Recovery < 0 ||
             service.Training < 0 || service.Support < 0 || service.Salvage < 0)) return false;
        if (officer.Memories is { } memories &&
            (memories.Count > OfficerMemoriesKept || memories.Any(m => m is null || m.Tick < 0 || m.Tick > state.Tick ||
                string.IsNullOrWhiteSpace(m.Kind) || m.Kind.Length > 24 || m.Summary is null || m.Summary.Length > 96 ||
                m.LoyaltyDelta is < -100 or > 100))) return false;
        if (officer.CreditKeys is { } keys &&
            (keys.Count > OfficerCreditKeysKept || keys.Any(string.IsNullOrWhiteSpace)))
            return false;
        if (officer.XpWindowStartedAt < 0 || officer.XpWindowStartedAt > state.Tick ||
            officer.XpWindowEarned is < 0 or > OfficerXpWindowCap ||
            officer.LastLoyaltyChangeTick is { } changed && (changed < 0 || changed > state.Tick) ||
            officer.LastLoyaltyReason is { Length: > 64 } ||
            officer.LastPaymentTick is { } paid && (paid < 0 || paid > state.Tick))
            return false;
        return true;
    }
}
