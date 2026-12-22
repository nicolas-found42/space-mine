using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum CrisisKind { None, RogueSwarm, FluxStorm, RefugeeEmergency, CommodityShortage, LaborStrike, FuelContamination, PoliticalEmbargo, IndustrialAccident }
public enum SituationApproach { Contain, Overcharge, Evacuate }
public enum MegastructureKind { JumpGatePair, DeepCoreStripper, GrandDrydock }

public sealed class MegastructureProject
{
    public MegastructureKind Kind { get; set; }
    public SectorId Sector { get; set; }
    public SectorId? LinkedSector { get; set; }
    public int Stage { get; set; }
    public bool Complete => Stage >= 3;
}

public sealed class EndgameState
{
    public CrisisKind Crisis { get; set; }
    public int CrisisStage { get; set; }
    public int SituationProgress { get; set; }
    public SituationApproach Approach { get; set; }
    public List<int> AffectedSectors { get; set; } = [];
    public bool CrisisDefeated { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FrontierCrisis { get; set; }
    public List<MegastructureProject> Megastructures { get; set; } = [];
}

public sealed partial class Campaign
{
    // "GrandDrydock" reads as "Grand drydock" in a message.
    private static string Words(Enum value) => string.Concat(value.ToString().Select((letter, index) =>
        index > 0 && char.IsUpper(letter) ? $" {char.ToLowerInvariant(letter)}" : letter.ToString()));

    public const int MegastructureStageCredits = 600;
    public const float GrandDrydockWorkMultiplier = 1.5f;
    public const int JumpGateCooldownTicks = 80;
    public static readonly Load MegastructureStageCost = new(Alloy: 25, Cells: 15);

    public EndgameState Endgame => State.Endgame ??= new();

    public bool HasJumpGateLink(SectorId a, SectorId b)
    {
        if (State.Endgame is null || a == b || !Charted(a) || !Charted(b) ||
            At(a).Port is not { Owner: Banner.Freehold, Integrity: > 0 } ||
            At(b).Port is not { Owner: Banner.Freehold, Integrity: > 0 }) return false;
        foreach (var m in State.Endgame.Megastructures)
        {
            if (m.Kind == MegastructureKind.JumpGatePair && m.Complete &&
                ((m.Sector == a && m.LinkedSector == b) || (m.Sector == b && m.LinkedSector == a)))
                return true;
        }
        return false;
    }

    public bool CanPilotJump(SectorId from, SectorId to) => Linked(from, to) || HasJumpGateLink(from, to);

    public IEnumerable<SectorId> PilotGateDestinations(SectorId at)
    {
        foreach (var lane in Network.Lanes)
        {
            var peer = lane.A == at ? lane.B : lane.B == at ? lane.A : new SectorId(-1);
            if (Charted(peer)) yield return peer;
        }
        if (State.Endgame is null) yield break;
        var seen = new HashSet<SectorId>();
        foreach (var project in State.Endgame.Megastructures)
        {
            if (project is not { Kind: MegastructureKind.JumpGatePair, Complete: true, LinkedSector: { } linked }) continue;
            SectorId? peer = project.Sector == at ? linked : linked == at ? project.Sector : null;
            if (peer is { } paired && !Linked(at, paired) && HasJumpGateLink(at, paired) && seen.Add(paired))
                yield return paired;
        }
    }

    public MegastructureProject? MegastructureAt(MegastructureKind kind, SectorId at) =>
        State.Endgame?.Megastructures.Find(project => project.Kind == kind && project.Sector == at);

    public bool HasGrandDrydock(SectorId at) => Valid(at) &&
        At(at).Port is { Owner: Banner.Freehold, Integrity: > 0 } port && port.Has(Facility.Shipyard) &&
        MegastructureAt(MegastructureKind.GrandDrydock, at) is { Complete: true };

    private const string OpenSectorLockedMessage = "Ratify the Seven-Claim Charter to unlock Open Sector megaprojects and crises.";

    private ActionResult StartCrisis(TriggerCrisis cmd)
    {
        if (!State.Progress.Won)
            return ActionResult.Reject(OpenSectorLockedMessage);
        if (cmd.Kind == CrisisKind.None || !Enum.IsDefined(cmd.Kind))
            return ActionResult.Reject("Select an active crisis type.");
        if (!Charted(cmd.Epicenter))
            return ActionResult.Reject("Select a valid epicenter sector.");

        if (State.Config?.CrisisEnabled == false || State.Config?.PeacefulSandbox == true)
            return ActionResult.Reject("Crises are disabled for this campaign.");
        if (State.Endgame is { Crisis: not CrisisKind.None, CrisisDefeated: false })
            return ActionResult.Reject("Resolve the current crisis before igniting another.");
        StartCrisisAt(cmd.Kind, cmd.Epicenter, frontier: false);
        return ActionResult.Accept($"{cmd.Kind} crisis ignited at {Spec(cmd.Epicenter).Name}.");
    }

    private void IgniteFrontierCrisis(CrisisKind kind, SectorId epicenter) => StartCrisisAt(kind, epicenter, frontier: true);

    private void StartCrisisAt(CrisisKind kind, SectorId epicenter, bool frontier)
    {
        var eg = Endgame;
        eg.Crisis = kind;
        eg.FrontierCrisis = frontier;
        eg.Approach = SituationApproach.Contain;
        eg.CrisisStage = 1;
        eg.SituationProgress = 10;
        eg.CrisisDefeated = false;
        eg.AffectedSectors.Clear();
        eg.AffectedSectors.Add(epicenter.Value);
        Report($"FRONTIER CRISIS: {kind} detected at {Spec(epicenter).Name}! Crew combat hulls or erect batteries to screen infected relays.", NoticeKind.Alert);
    }

    private ActionResult ChangeCrisisApproach(SetCrisisApproach cmd)
    {
        if (!Enum.IsDefined(cmd.Approach)) return ActionResult.Reject("Choose a valid crisis approach.");
        if (!State.Progress.Won && State.Endgame?.FrontierCrisis != true)
            return ActionResult.Reject(OpenSectorLockedMessage);
        var eg = Endgame;
        if (eg.Crisis == CrisisKind.None || eg.CrisisDefeated)
            return ActionResult.Reject("No active crisis situation.");
        eg.Approach = cmd.Approach;
        return ActionResult.Accept($"Crisis Situation approach switched to {cmd.Approach}.");
    }

    private ActionResult PurgeCrisisSector(CounterCrisisSector cmd)
    {
        if (!State.Progress.Won && State.Endgame?.FrontierCrisis != true)
            return ActionResult.Reject(OpenSectorLockedMessage);
        var eg = Endgame;
        if (!Valid(cmd.Sector) || eg.Crisis == CrisisKind.None || eg.CrisisDefeated || !eg.AffectedSectors.Contains(cmd.Sector.Value))
            return ActionResult.Reject("Selected sector is not affected by the crisis.");

        var combatPresence = eg.FrontierCrisis ? Charter_SectorTacticalPresence(cmd.Sector) :
            State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && s.Sector == cmd.Sector &&
                s.TransitSeconds == 0 && s.Hull is Hull.Escort or Hull.Frigate or Hull.Capital);
        if (!combatPresence)
            return ActionResult.Reject($"Deploy a combat screen at {Spec(cmd.Sector).Name} before purging the crisis.");

        eg.AffectedSectors.Remove(cmd.Sector.Value);
        eg.SituationProgress = Math.Max(0, eg.SituationProgress - 25);
        if (eg.AffectedSectors.Count == 0)
        {
            eg.CrisisDefeated = true;
            eg.CrisisStage = 0;
            Report($"CRISIS DEFEATED: {eg.Crisis} purged from the frontier!", NoticeKind.Claim);
            return ActionResult.Accept($"Purged {Spec(cmd.Sector).Name} — {eg.Crisis} crisis defeated!");
        }
        return ActionResult.Accept($"Purged {eg.Crisis} from {Spec(cmd.Sector).Name} ({eg.AffectedSectors.Count} sector(s) remain).");
    }

    private ActionResult BuildMegastructureStage(AdvanceMegastructure cmd)
    {
        if (!State.Progress.Won)
            return ActionResult.Reject(OpenSectorLockedMessage);
        if (!Charted(cmd.Sector) || At(cmd.Sector).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port)
            return ActionResult.Reject("Select an owned Freehold sector for megastructure construction.");
        if (cmd.Kind == MegastructureKind.JumpGatePair && (cmd.LinkedSector is not { } dst || !Charted(dst) || dst == cmd.Sector ||
            At(dst).Port is not { Owner: Banner.Freehold, Integrity: > 0 }))
            return ActionResult.Reject("Jump Gate Pair requires a second distinct owned Freehold sector.");

        if (cmd.Kind == MegastructureKind.GrandDrydock && !port.Has(Facility.Shipyard))
            return ActionResult.Reject("Grand Drydock requires an operational shipyard.");
        var project = MegastructureAt(cmd.Kind, cmd.Sector);
        if (project is not null && cmd.Kind == MegastructureKind.JumpGatePair && cmd.LinkedSector != project.LinkedSector)
            return ActionResult.Reject("The first stage already fixed the second gate's location.");
        if (project is null && cmd.Kind == MegastructureKind.JumpGatePair &&
            State.Endgame?.Megastructures.Any(other => other.Kind == MegastructureKind.JumpGatePair &&
                other.Sector == cmd.LinkedSector && other.LinkedSector == cmd.Sector) == true)
            return ActionResult.Reject("This gate pair is already registered at the other endpoint.");
        if (project is { Complete: true })
            return ActionResult.Reject($"{cmd.Kind} at {Spec(cmd.Sector).Name} is already complete.");
        if (Credits < MegastructureStageCredits || !port.Stock.Covers(MegastructureStageCost))
            return ActionResult.Reject($"Stage requires {MegastructureStageCredits} cr, 25 Alloy, and 15 Cells at {Spec(cmd.Sector).Name}.");

        if ((long)port.Funds + MegastructureStageCredits > int.MaxValue)
            return ActionResult.Reject("The port treasury is full.");
        Of(Banner.Freehold).Credits -= MegastructureStageCredits;
        port.Funds += MegastructureStageCredits;
        port.Stock -= MegastructureStageCost;
        RecordStockFlow(port, Material.Alloy, StockPool.Depot, -MegastructureStageCost.Alloy);
        RecordStockFlow(port, Material.Cells, StockPool.Depot, -MegastructureStageCost.Cells);
        RecordEconomy(EconomyEntryKind.Construction, cmd.Sector, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, MegastructureStageCredits);
        RecordEconomy(EconomyEntryKind.Construction, cmd.Sector, Banner.Freehold, EconomyAccount.Depot,
            EconomyAccount.Consumed, material: Material.Alloy, units: MegastructureStageCost.Alloy);
        RecordEconomy(EconomyEntryKind.Construction, cmd.Sector, Banner.Freehold, EconomyAccount.Depot,
            EconomyAccount.Consumed, material: Material.Cells, units: MegastructureStageCost.Cells);

        if (project is null)
        {
            project = new MegastructureProject { Kind = cmd.Kind, Sector = cmd.Sector, LinkedSector = cmd.LinkedSector, Stage = 1 };
            Endgame.Megastructures.Add(project);
        }
        else
        {
            project.Stage++;
        }

        return project.Complete
            ? ActionResult.Accept($"{Words(cmd.Kind)} complete at {Spec(cmd.Sector).Name}.")
            : ActionResult.Accept($"Advanced {cmd.Kind} at {Spec(cmd.Sector).Name} to Stage {project.Stage}/3.");
    }

    internal void StepEndgameCrisisAndMegastructures()
    {
        if (State.Endgame is null || !State.Progress.Won && !State.Endgame.FrontierCrisis) return;
        var eg = State.Endgame;
        var secTick = State.Tick / TicksPerSecond;

        // Migrated Deep Core Strippers produce only through the finite Phase 5 reserve layer.
        // The fallback path keeps direct legacy-only callers (outside the normal step pipeline)
        // working until the first Phase 5 sync assigns their deterministic starter reserve.
        if (State.Progress.Won && secTick % 5 == 0)
        {
            foreach (var m in eg.Megastructures)
            {
                if (!m.Complete || m.Kind != MegastructureKind.DeepCoreStripper) continue;
                if (State.PhaseFive?.Strippers?.Any(s => s.Sector == m.Sector) == true) continue;
                if (At(m.Sector).Port is { Owner: Banner.Freehold } p && AvailableCapacity(m.Sector, false) >= 12)
                {
                    p.Stock += new Load(Ore: 8, Ice: 4);
                    RecordStockFlow(p, Material.Ore, StockPool.Depot, 8);
                    RecordStockFlow(p, Material.Ice, StockPool.Depot, 4);
                }
            }
        }

        if (eg.Crisis == CrisisKind.None || eg.CrisisDefeated || State.Config?.CrisisEnabled == false || State.Config?.PeacefulSandbox == true) return;
        var rate = eg.Approach switch
        {
            SituationApproach.Contain => 1,
            SituationApproach.Overcharge => 2,
            _ => 3
        };
        // Difference of cumulative rates preserves fractional settings across save boundaries.
        var speed = State.Config?.CrisisStrength ?? 1f;
        var step = (int)(secTick * (double)speed * rate) - (int)((secTick - 1) * (double)speed * rate);
        eg.SituationProgress = Math.Min(100, eg.SituationProgress + step);
        var nextStage = Math.Clamp(1 + eg.SituationProgress / 25, 1, 4);
        if (nextStage > eg.CrisisStage)
        {
            eg.CrisisStage = nextStage;
            SpreadCrisisToNeighbor(eg);
        }

        if (eg.Approach != SituationApproach.Overcharge)
        {
            foreach (var sid in eg.AffectedSectors)
            {
                var sector = new SectorId(sid);
                if (eg.FrontierCrisis && (Charter_SectorTacticalPresence(sector) ||
                    eg.Approach == SituationApproach.Contain && secTick % 2 != 0)) continue;
                var p = At(sector).Port;
                if (p is not null && p.SupplySeconds > 0)
                    p.SupplySeconds = Math.Max(0, p.SupplySeconds - 1);
            }
        }
    }

    private void SpreadCrisisToNeighbor(EndgameState eg)
    {
        foreach (var affectedId in eg.AffectedSectors.ToArray())
        {
            var neighbors = Network.Neighbors(new SectorId(affectedId)).ToArray();
            if (eg.FrontierCrisis)
                neighbors = neighbors.OrderByDescending(n => At(n).Port?.Owner == Banner.Freehold && Supplied(n)).ToArray();
            foreach (var n in neighbors)
            {
                if (!Charted(n) || eg.AffectedSectors.Contains(n.Value) || eg.FrontierCrisis && Charter_SectorTacticalPresence(n)) continue;
                eg.AffectedSectors.Add(n.Value);
                Report($"{eg.Crisis} Stage {eg.CrisisStage} spread to {Spec(n).Name}!", NoticeKind.Alert);
                return;
            }
        }
    }
}
