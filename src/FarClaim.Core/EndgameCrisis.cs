namespace FarClaim.Core;

public enum CrisisKind { None, RogueSwarm, FluxStorm }
public enum SituationApproach { Contain, Overcharge, Evacuate }
public enum MegastructureKind { JumpGatePair, DeepCoreStripper, GrandDrydock }
public enum VictoryTrack { LogisticsHegemony, TradeAlliance, ConquestHegemony, FrontierPrestige }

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
    public List<MegastructureProject> Megastructures { get; set; } = [];
    public VictoryTrack? AchievedVictory { get; set; }
}

public readonly record struct VictoryAssessment(
    int PrestigePercent,
    bool LogisticsReady,
    bool TradeAllianceReady,
    bool ConquestReady,
    bool PrestigeReady,
    VictoryTrack? AchievedTrack);

public sealed partial class Campaign
{
    public const int MegastructureStageCredits = 600;
    public static readonly Load MegastructureStageCost = new(Alloy: 25, Cells: 15);

    public EndgameState Endgame => State.Endgame ??= new();

    public bool HasJumpGateLink(SectorId a, SectorId b)
    {
        if (State.Endgame is null) return false;
        foreach (var m in State.Endgame.Megastructures)
        {
            if (m.Kind == MegastructureKind.JumpGatePair && m.Complete &&
                ((m.Sector == a && m.LinkedSector == b) || (m.Sector == b && m.LinkedSector == a)))
                return true;
        }
        return false;
    }

    public VictoryAssessment EvaluateVictoryTracks()
    {
        var claims = 0;
        var ownedPorts = 0;
        foreach (var s in State.Sectors)
        {
            if (s.Port is { Owner: Banner.Freehold } p)
            {
                ownedPorts++;
                if (p.Has(Facility.Relay) && p.SupplySeconds > 0) claims++;
            }
        }

        var tradePacts = 0;
        foreach (var r in State.Diplomacy)
            if ((r.A == Banner.Freehold || r.B == Banner.Freehold) && r.Status == Relation.Trade)
                tradePacts++;
        var vassals = State.Strategic?.VassalTributePercent.Count ?? 0;

        var survivingUnalliedRivals = 0;
        foreach (var b in Catalog.Banners)
        {
            if (b == Banner.Freehold) continue;
            var isVassal = State.Strategic?.VassalTributePercent.ContainsKey((int)b) == true;
            var hasPorts = State.Sectors.Any(s => s.Port?.Owner == b);
            if (hasPorts && !isVassal) survivingUnalliedRivals++;
        }

        var completedMegas = State.Endgame?.Megastructures.Count(m => m.Complete) ?? 0;
        var relics = State.Exploration?.Relics.Count ?? 0;
        var crisisDefeated = State.Endgame?.CrisisDefeated == true;
        var fleetCount = State.Ships.Count(s => s.Alive && s.Banner == Banner.Freehold);

        var prestige = Math.Min(100,
            claims * 10 + completedMegas * 25 + relics * 15 + (crisisDefeated ? 35 : 0) + vassals * 15 + Math.Min(15, fleetCount * 3));

        var logisticsReady = State.Progress.Won;
        var tradeReady = tradePacts >= 3 && State.Progress.TradeProfit >= 2000 && State.Progress.Delivered >= 200;
        var conquestReady = ownedPorts >= 9 || survivingUnalliedRivals == 0;
        var prestigeReady = prestige >= 100;

        return new(prestige, logisticsReady, tradeReady, conquestReady, prestigeReady, State.Endgame?.AchievedVictory);
    }

    private ActionResult StartCrisis(TriggerCrisis cmd)
    {
        if (cmd.Kind == CrisisKind.None)
            return ActionResult.Reject("Select an active crisis type.");
        if (!Valid(cmd.Epicenter))
            return ActionResult.Reject("Select a valid epicenter sector.");

        var eg = Endgame;
        eg.Crisis = cmd.Kind;
        eg.CrisisStage = 1;
        eg.SituationProgress = 10;
        eg.CrisisDefeated = false;
        eg.AffectedSectors.Clear();
        eg.AffectedSectors.Add(cmd.Epicenter.Value);
        Report($"FRONTIER CRISIS: {cmd.Kind} detected at {Catalog.Sector(cmd.Epicenter).Name}!", NoticeKind.Alert);
        return ActionResult.Accept($"{cmd.Kind} crisis ignited at {Catalog.Sector(cmd.Epicenter).Name}.");
    }

    private ActionResult ChangeCrisisApproach(SetCrisisApproach cmd)
    {
        var eg = Endgame;
        if (eg.Crisis == CrisisKind.None || eg.CrisisDefeated)
            return ActionResult.Reject("No active crisis situation.");
        eg.Approach = cmd.Approach;
        return ActionResult.Accept($"Crisis Situation approach switched to {cmd.Approach}.");
    }

    private ActionResult PurgeCrisisSector(CounterCrisisSector cmd)
    {
        var eg = Endgame;
        if (eg.Crisis == CrisisKind.None || !eg.AffectedSectors.Contains(cmd.Sector.Value))
            return ActionResult.Reject("Selected sector is not affected by the crisis.");

        var combatPresence = State.Ships.Count(s => s.Alive && s.Banner == Banner.Freehold && s.Sector == cmd.Sector &&
            (s.Hull is Hull.Escort or Hull.Frigate or Hull.Capital));
        if (combatPresence < 1)
            return ActionResult.Reject($"Deploy at least one Freehold combat hull to {Catalog.Sector(cmd.Sector).Name} to purge the crisis.");

        eg.AffectedSectors.Remove(cmd.Sector.Value);
        eg.SituationProgress = Math.Max(0, eg.SituationProgress - 25);
        if (eg.AffectedSectors.Count == 0)
        {
            eg.CrisisDefeated = true;
            eg.CrisisStage = 0;
            Report($"CRISIS DEFEATED: {eg.Crisis} purged from the frontier!", NoticeKind.Claim);
            return ActionResult.Accept($"Purged {Catalog.Sector(cmd.Sector).Name} — {eg.Crisis} crisis defeated!");
        }
        return ActionResult.Accept($"Purged {eg.Crisis} from {Catalog.Sector(cmd.Sector).Name} ({eg.AffectedSectors.Count} sector(s) remain).");
    }

    private ActionResult BuildMegastructureStage(AdvanceMegastructure cmd)
    {
        if (!Valid(cmd.Sector) || At(cmd.Sector).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Select an owned Freehold sector for megastructure construction.");
        if (cmd.Kind == MegastructureKind.JumpGatePair && (cmd.LinkedSector is not { } dst || !Valid(dst) || dst == cmd.Sector || At(dst).Port is not { Owner: Banner.Freehold }))
            return ActionResult.Reject("Jump Gate Pair requires a second distinct owned Freehold sector.");

        var eg = Endgame;
        var project = eg.Megastructures.Find(m => m.Kind == cmd.Kind && m.Sector == cmd.Sector);
        if (project is { Complete: true })
            return ActionResult.Reject($"{cmd.Kind} at {Catalog.Sector(cmd.Sector).Name} is already complete.");
        if (Credits < MegastructureStageCredits || !port.Stock.Covers(MegastructureStageCost))
            return ActionResult.Reject($"Stage requires {MegastructureStageCredits} cr, 25 Alloy, and 15 Cells at {Catalog.Sector(cmd.Sector).Name}.");

        Of(Banner.Freehold).Credits -= MegastructureStageCredits;
        port.Funds += MegastructureStageCredits;
        port.Stock -= MegastructureStageCost;

        if (project is null)
        {
            project = new MegastructureProject { Kind = cmd.Kind, Sector = cmd.Sector, LinkedSector = cmd.LinkedSector, Stage = 1 };
            eg.Megastructures.Add(project);
        }
        else
        {
            project.Stage++;
        }

        return project.Complete
            ? ActionResult.Accept($"Completed Megastructure: {cmd.Kind} at {Catalog.Sector(cmd.Sector).Name}!")
            : ActionResult.Accept($"Advanced {cmd.Kind} at {Catalog.Sector(cmd.Sector).Name} to Stage {project.Stage}/3.");
    }

    private ActionResult ClaimVictoryTrack(RatifyVictoryTrack cmd)
    {
        var eval = EvaluateVictoryTracks();
        var ready = cmd.Track switch
        {
            VictoryTrack.LogisticsHegemony => eval.LogisticsReady,
            VictoryTrack.TradeAlliance => eval.TradeAllianceReady,
            VictoryTrack.ConquestHegemony => eval.ConquestReady,
            VictoryTrack.FrontierPrestige => eval.PrestigeReady,
            _ => false
        };
        if (!ready)
            return ActionResult.Reject($"Victory track {cmd.Track} requirements are not yet met (Prestige {eval.PrestigePercent}%).");

        Endgame.AchievedVictory = cmd.Track;
        State.Progress.Won = true;
        Report($"CHARTER RATIFIED: {cmd.Track} victory achieved!", NoticeKind.Claim);
        return ActionResult.Accept($"Ratified {cmd.Track} victory!");
    }

    internal void StepEndgameCrisisAndMegastructures()
    {
        if (State.Endgame is null) return;
        var eg = State.Endgame;
        var secTick = State.Tick / TicksPerSecond;

        if (secTick % 5 == 0)
        {
            foreach (var m in eg.Megastructures)
            {
                if (!m.Complete || m.Kind != MegastructureKind.DeepCoreStripper) continue;
                if (At(m.Sector).Port is { Owner: Banner.Freehold } p && AvailableCapacity(m.Sector, false) >= 12)
                {
                    p.Stock += new Load(Ore: 8, Ice: 4);
                    RecordStockFlow(p, Material.Ore, StockPool.Depot, 8);
                    RecordStockFlow(p, Material.Ice, StockPool.Depot, 4);
                }
            }
        }

        if (eg.Crisis == CrisisKind.None || eg.CrisisDefeated) return;
        var rate = eg.Approach switch
        {
            SituationApproach.Contain => 1,
            SituationApproach.Overcharge => 2,
            _ => 3
        };
        eg.SituationProgress = Math.Min(100, eg.SituationProgress + rate);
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
                var p = At(new SectorId(sid)).Port;
                if (p is not null && p.SupplySeconds > 0)
                    p.SupplySeconds = Math.Max(0, p.SupplySeconds - 1);
            }
        }
    }

    private void SpreadCrisisToNeighbor(EndgameState eg)
    {
        foreach (var affectedId in eg.AffectedSectors.ToArray())
        {
            foreach (var n in Catalog.Neighbors(new SectorId(affectedId)))
            {
                if (eg.AffectedSectors.Contains(n.Value)) continue;
                eg.AffectedSectors.Add(n.Value);
                Report($"{eg.Crisis} Stage {eg.CrisisStage} spread to {Catalog.Sector(n).Name}!", NoticeKind.Alert);
                return;
            }
        }
    }
}
