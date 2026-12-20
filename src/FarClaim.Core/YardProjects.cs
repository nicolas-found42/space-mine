using System.Text.Json.Serialization;

namespace FarClaim.Core;

public readonly record struct YardProjectId(int Value);
public enum YardPhase { AwaitingFunding, Building, ReadyToLaunch }
public enum YardCondition { Idle, MissingInputs, MissingFunds, TreasuryFull, Working, HaltedBySiege, Damaged, RegistryFull, AccessClosed }
public sealed record YardProject(YardProjectId Id, Banner Buyer, Hull Hull, Load Materials, int Price, int WorkTarget,
    int Work, YardPhase Phase,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    SquadronId? Squadron = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Fitting? Design { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Load StagedInputs { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ExtraCopies { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int BlueprintME { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int BlueprintTE { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ReservedCopyRuns { get; init; }
}
public readonly record struct YardAssessment(YardProject? Project, Load Missing, int MissingCredits, int WorkPerSecond,
    YardCondition Condition);

public sealed partial class Campaign
{
    private const int MinimumYardConditionPercent = 25;

    public YardAssessment AssessYard(SectorId at)
    {
        if (!Valid(at) || At(at).Port is not { Build: { } project } port) return default;
        var condition = project.Buyer != port.Owner && !Accessible(project.Buyer, at) ? YardCondition.AccessClosed :
            At(at).HostileSeconds > 0 ? YardCondition.HaltedBySiege :
            port.Integrity * 100 < port.MaximumIntegrity * MinimumYardConditionPercent ? YardCondition.Damaged :
            YardCondition.Working;
        if (project.Phase == YardPhase.AwaitingFunding)
        {
            var missing = new Load();
            foreach (var material in Catalog.Materials)
                missing = missing.Add(material, Math.Max(0, project.Materials[material] - project.StagedInputs[material] - DepotSpendable(port, material, PortSupplyPriority.Industry)));
            var needed = Math.Max(0, project.Price - Of(project.Buyer).Credits);
            if (condition == YardCondition.Working)
                condition = missing.Total > 0 ? YardCondition.MissingInputs : needed > 0 ? YardCondition.MissingFunds :
                    (long)port.Funds + project.Price > int.MaxValue ? YardCondition.TreasuryFull : YardCondition.Working;
            return new(project, missing, needed, 0, condition);
        }

        if (condition == YardCondition.Working && project.Phase == YardPhase.ReadyToLaunch && State.Ships.Count >= MaximumShips)
            condition = YardCondition.RegistryFull;
        return new(project, default, 0, condition == YardCondition.Working ? YardWorkRate(at, port) : 0, condition);
    }

    private ActionResult QueueYardHull(Banner buyer, Hull hull, SectorId at, SquadronId? squadron = null,
        Fitting? design = null, int copies = 1)
    {
        if (!Valid(at) || !Enum.IsDefined(hull) || At(at).Port is not { } port ||
            !port.Has(Facility.Shipyard) || (port.Owner != buyer && (buyer != Banner.Freehold || !IsHostedYard(at))))
            return ActionResult.Reject("An owned or available host shipyard is required.");
        if (port.Owner != buyer && (!Flagship.Docked || Flagship.Sector != at))
            return ActionResult.Reject("Dock at the host yard to order a hull there.");
        if (port.Build is not null) return ActionResult.Reject("The yard is occupied by another project.");
        if (hull == Hull.Frigate && port.Level < 2 || hull == Hull.Capital && port.Level < 3)
            return ActionResult.Reject("The yard needs level II for frigates or level III for capitals.");
        if (State.NextYardProject == int.MaxValue) return ActionResult.Reject("Shipyard project register is full.");

        var spec = Catalog.Ship(hull);
        var blueprint = buyer == Banner.Freehold ? HullBlueprint(hull) : null;
        var copyRuns = ReservedRuns(blueprint, copies);
        var me = copyRuns > 0 ? CopyMaterialEfficiency : blueprint?.MaterialEfficiency ?? 0;
        var te = copyRuns > 0 ? CopyTimeEfficiency : blueprint?.TimeEfficiency ?? 0;
        var project = new YardProject(new(State.NextYardProject++), buyer, hull, HullInputs(hull, design, me),
            design is { } fit ? DesignPrice(hull, fit) : spec.Price, HullWork(hull, design, te),
            0, YardPhase.AwaitingFunding, squadron)
        {
            Design = design, ExtraCopies = copies - 1, BlueprintME = me, BlueprintTE = te, ReservedCopyRuns = copyRuns
        };
        if (copyRuns > 0) blueprint!.RunsRemaining -= copyRuns;
        port.Build = project;
        TryFundYardHull(port, at, project);
        return ActionResult.Accept($"{spec.Name} queued at {Spec(at).Name}.");
    }

    private static int ReservedRuns(BlueprintRecord? blueprint, int count) =>
        blueprint is { IsOriginal: false, RunsRemaining: > 0 } ? Math.Min(count, blueprint.RunsRemaining) : 0;

    public Load QuoteHullInputs(Hull hull, Fitting? design = null) => QuoteBatchInputs(hull, design, 1);

    public Load QuoteBatchInputs(Hull hull, Fitting? design, int count)
    {
        var blueprint = HullBlueprint(hull);
        var runs = ReservedRuns(blueprint, count);
        return HullInputs(hull, design, CopyMaterialEfficiency) * runs +
            HullInputs(hull, design, blueprint?.MaterialEfficiency ?? 0) * (count - runs);
    }

    public int QuoteHullWork(Hull hull, Fitting? design = null)
    {
        var blueprint = HullBlueprint(hull);
        var te = ReservedRuns(blueprint, 1) > 0 ? CopyTimeEfficiency : blueprint?.TimeEfficiency ?? 0;
        return HullWork(hull, design, te);
    }

    private static Load HullInputs(Hull hull, Fitting? design, int me)
    {
        var materials = Catalog.Ship(hull).Materials + (design?.Frame.ConstructionExtras() ?? default);
        int Scale(int units) => units == 0 ? 0 : Math.Max(1, (units * (100 - me * 2) + 50) / 100);
        return materials with { Alloy = Scale(materials.Alloy), Cells = Scale(materials.Cells) };
    }

    private static int HullWork(Hull hull, Fitting? design, int te)
    {
        var target = hull switch
        {
            Hull.Rig => 18, Hull.Miner => 30, Hull.Hauler => 68, Hull.Escort => 84, Hull.Frigate => 138,
            Hull.Surveyor => 35, Hull.Dredger => 78, Hull.Lighter => 104, _ => 240
        };
        target += (design?.Frame.Layout.Panels ?? 0) * 2;
        return Math.Max(1, target * (100 - te * 2) / 100);
    }

    private ActionResult CancelYardHull(Banner buyer, SectorId at, YardProjectId id)
    {
        if (!Valid(at) || At(at).Port is not { Build: { } project } port || project.Id != id || project.Buyer != buyer)
            return ActionResult.Reject("Select your current yard project.");
        if (project.Phase != YardPhase.AwaitingFunding)
        {
            if (project.ExtraCopies == 0)
                return ActionResult.Reject("Construction has begun. The materials are already in the hull.");
            var reservedForCurrent = project.ReservedCopyRuns > 0 ? 1 : 0;
            RestoreBlueprintRuns(project, project.ReservedCopyRuns - reservedForCurrent);
            port.Build = project with { ExtraCopies = 0, ReservedCopyRuns = reservedForCurrent };
            return ActionResult.Accept("Cancelled unstarted copies. The current hull will finish.");
        }
        RestoreBlueprintRuns(project, project.ReservedCopyRuns);
        port.Stock += project.StagedInputs;
        foreach (var material in Catalog.Materials)
            RecordEconomy(EconomyEntryKind.YardFunding, at, buyer, EconomyAccount.YardReserve, EconomyAccount.Depot,
                material: material, units: project.StagedInputs[material]);
        port.Build = null;
        return ActionResult.Accept(project.StagedInputs.Total > 0
            ? "Unfunded yard order cancelled. Staged inputs released to the depot."
            : "Unfunded yard order cancelled.");
    }

    private void TryFundYardHull(Port port, SectorId at, YardProject project)
    {
        if (AssessYard(at).Condition != YardCondition.Working) return;
        FundHull(port, at, project.Buyer, project.Hull, project.Materials - project.StagedInputs, project.Price);
        foreach (var material in Catalog.Materials)
            RecordEconomy(EconomyEntryKind.YardFunding, at, project.Buyer, EconomyAccount.YardReserve, EconomyAccount.Industry,
                material: material, units: project.StagedInputs[material]);
        port.Build = project with { Phase = YardPhase.Building, StagedInputs = default };
        if (project.Buyer == Banner.Freehold)
            Report($"{Catalog.Ship(project.Hull).Name} materials committed at {Spec(at).Name}.", NoticeKind.Info);
    }

    private int YardWorkRate(SectorId at, Port port)
    {
        var readiness = 4 + (int)MathF.Floor(Math.Clamp(port.Processing.DrydockReadiness, 0, 1) * 8);
        var throughput = EvaluateSupplyLineBonus(at).HullMultiplier * UpkeepOutputFactor(port, port.Processing, Facility.Shipyard);
        if (HasGrandDrydock(at)) throughput *= GrandDrydockWorkMultiplier;
        return Math.Max(1, (int)MathF.Round(readiness * throughput));
    }

    private void OperateYardBuild(Sector sector, Port port, int seconds)
    {
        if (port.Build is not { } project) return;
        if (project.Phase == YardPhase.AwaitingFunding)
        {
            TryFundYardHull(port, sector.Id, project);
            return;
        }
        var assessment = AssessYard(sector.Id);
        if (assessment.Condition != YardCondition.Working) return;

        var progress = Math.Min(project.WorkTarget, project.Work + assessment.WorkPerSecond * seconds);
        if (progress < project.WorkTarget || State.Ships.Count >= MaximumShips)
        {
            port.Build = project with { Work = progress, Phase = progress == project.WorkTarget ? YardPhase.ReadyToLaunch : YardPhase.Building };
            return;
        }
        var ship = LaunchHull(port, sector.Id, project.Buyer, project.Hull, project.Materials);
        if (project.Design is { } fit)
        {
            ship.Fit = fit;
            ship.Shield = ship.MaximumShield;
        }
        // Each keel has its own funding cycle. Unstarted copies can still be cancelled.
        port.Build = project.ExtraCopies > 0 ? AdvanceYardBatch(project) : null;
        EmitFact(SettlementFactKind.YardCompleted, $"yard:{sector.Id.Value}:{project.Id.Value}",
            $"yard:{project.Id.Value}:launched", actor: project.Buyer.ToString(),
            receiver: sector.Id.Value.ToString(), beneficiary: project.Buyer,
            quantity: 1, cost: project.Price, ship: ship.Id, origin: sector.Id, destination: sector.Id,
            detail: $"hull={project.Hull};keel={project.ExtraCopies + 1};design={(project.Design is null ? 0 : 1)}");
        if (project.Buyer == Banner.Freehold)
        {
            if (project.Squadron is { } squadId)
                OnSquadronHullLaunched(squadId, ship);
            Report($"{ship.Name} launched at {Spec(sector.Id).Name}. Recruit crew in Fleet.", NoticeKind.Claim);
        }
        else
            ship.Order = RivalHullOrder(ship, sector.Id, port);
    }

    // Scenario and desktop-probe fixture helper: queues normally, then settles funding
    // and construction without advancing the simulation clock. Never called by gameplay.
    internal void CompleteQueuedHullForSetup(SectorId at)
    {
        if (!Valid(at) || At(at).Port is not { Build: { } project } port)
            throw new InvalidOperationException("No queued yard project to complete.");
        if (project.Phase == YardPhase.AwaitingFunding)
        {
            TryFundYardHull(port, at, project);
            project = port.Build is { } funded ? funded : throw new InvalidOperationException("The queued yard project vanished while funding.");
            if (project.Phase == YardPhase.AwaitingFunding)
                throw new InvalidOperationException($"The yard project at {at} could not be funded for fixture setup.");
        }
        port.Build = project with { Work = project.WorkTarget, Phase = YardPhase.ReadyToLaunch };
        OperateYardBuild(At(at), port, 0);
        if (port.Build is not null && port.Build.Id == project.Id)
            throw new InvalidOperationException($"The yard project at {at} did not launch during fixture setup.");
    }

    private static YardProject AdvanceYardBatch(YardProject project)
    {
        var remaining = Math.Max(0, project.ReservedCopyRuns - 1);
        var exhausted = remaining == 0 && project.ReservedCopyRuns > 0;
        return project with
        {
            ExtraCopies = project.ExtraCopies - 1, Work = 0, Phase = YardPhase.AwaitingFunding,
            ReservedCopyRuns = remaining, BlueprintME = exhausted ? 0 : project.BlueprintME,
            BlueprintTE = exhausted ? 0 : project.BlueprintTE,
            Materials = exhausted ? HullInputs(project.Hull, project.Design, 0) : project.Materials,
            WorkTarget = exhausted ? HullWork(project.Hull, project.Design, 0) : project.WorkTarget
        };
    }

    private void RestoreBlueprintRuns(YardProject project, int runs)
    {
        if (runs > 0 && HullBlueprint(project.Hull) is { IsOriginal: false } blueprint)
            blueprint.RunsRemaining += runs;
    }

    private void CaptureYardProject(Sector sector, Port port)
    {
        if (port.Build is not { } project) return;
        port.Build = null;
        var spent = project.Phase != YardPhase.AwaitingFunding && project.ReservedCopyRuns > 0 ? 1 : 0;
        RestoreBlueprintRuns(project, project.ReservedCopyRuns - spent);
        var salvage = project.Phase == YardPhase.AwaitingFunding ? project.StagedInputs : project.Materials;
        foreach (var material in Catalog.Materials)
        {
            var units = salvage[material];
            if (units <= 0) continue;
            AddDebris(sector, default, default, material, units);
            RecordEconomy(EconomyEntryKind.YardFunding, sector.Id, project.Buyer,
                project.Phase == YardPhase.AwaitingFunding ? EconomyAccount.YardReserve : EconomyAccount.Industry,
                EconomyAccount.Debris, material: material, units: units);
        }
        if (project.Buyer == Banner.Freehold && salvage.Total > 0)
            Report($"The {Catalog.Ship(project.Hull).Name} was lost with its yard. Construction materials are salvage.", NoticeKind.Alert);
    }

    private void FundHull(Port port, SectorId sector, Banner buyer, Hull hull, Load materials, int price)
    {
        var faction = Of(buyer);
        faction.Credits -= price;
        faction.FleetSpend += price;
        faction.DockyardStarts++;
        port.Funds += price;
        port.Stock -= materials;
        RecordDepotUse(port, materials);
        RecordEconomy(EconomyEntryKind.YardFunding, sector, buyer, EconomyAccount.Faction, EconomyAccount.Exchange, price);
        foreach (var material in Catalog.Materials)
            RecordEconomy(EconomyEntryKind.YardFunding, sector, buyer, EconomyAccount.Depot, EconomyAccount.Industry,
                material: material, units: materials[material]);
        var hullScale = 1.0 + Math.Max(0, Catalog.HullTier(hull)) * 0.6;
        PulseFlow(sector, Material.Alloy, Math.Min(0.45, 0.14 * hullScale));
        PulseFlow(sector, Material.Cells, Math.Min(0.35, 0.10 * hullScale));
        PulseFlow(sector, Material.Ore, Math.Min(0.25, 0.08 * hullScale));
        AddLaborPressure(sector, 0.10 * hullScale);
    }

    private Ship LaunchHull(Port port, SectorId sector, Banner buyer, Hull hull, Load paidMaterials)
    {
        var ship = NewShip(buyer, hull, sector);
        ship.ConstructionBill = paidMaterials;
        port.LastLaunchedHull = ship.Id;
        if (buyer == Banner.Freehold)
        {
            State.Progress.Commissioned++;
            State.Progress.LargestHull = Math.Max(State.Progress.LargestHull, Catalog.HullTier(hull));
        }
        return ship;
    }
}
