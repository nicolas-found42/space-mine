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
    public int ExtraCopies { get; init; }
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
                missing = missing.Add(material, Math.Max(0, project.Materials[material] - port.Stock[material]));
            var needed = Math.Max(0, project.Price - Of(project.Buyer).Credits);
            if (condition == YardCondition.Working)
                condition = missing.Total > 0 ? YardCondition.MissingInputs : needed > 0 ? YardCondition.MissingFunds :
                    (long)port.Funds + project.Price > int.MaxValue ? YardCondition.TreasuryFull : YardCondition.Working;
            return new(project, missing, needed, 0, condition);
        }

        if (condition == YardCondition.Working && project.Phase == YardPhase.ReadyToLaunch && State.Ships.Count >= MaximumShips)
            condition = YardCondition.RegistryFull;
        return new(project, default, 0, condition == YardCondition.Working ? YardWorkRate(port) : 0, condition);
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
        var target = hull switch
        {
            Hull.Rig => 18, Hull.Miner => 30, Hull.Hauler => 68, Hull.Escort => 84, Hull.Frigate => 138, _ => 240
        };
        var project = new YardProject(new(State.NextYardProject++), buyer, hull, spec.Materials,
            design is { } fit ? DesignPrice(hull, fit) : spec.Price, target,
            0, YardPhase.AwaitingFunding, squadron) { Design = design, ExtraCopies = copies - 1 };
        port.Build = project;
        TryFundYardHull(port, at, project);
        return ActionResult.Accept($"{spec.Name} queued at {Catalog.Sector(at).Name}.");
    }

    private ActionResult CancelYardHull(Banner buyer, SectorId at, YardProjectId id)
    {
        if (!Valid(at) || At(at).Port is not { Build: { } project } port || project.Id != id || project.Buyer != buyer)
            return ActionResult.Reject("Select your current yard project.");
        if (project.Phase != YardPhase.AwaitingFunding)
        {
            if (project.ExtraCopies == 0)
                return ActionResult.Reject("Construction has begun. The materials are already in the hull.");
            port.Build = project with { ExtraCopies = 0 };
            return ActionResult.Accept("Cancelled unstarted copies. The current hull will finish.");
        }
        port.Build = null;
        return ActionResult.Accept("Unfunded yard order cancelled.");
    }

    private void TryFundYardHull(Port port, SectorId at, YardProject project)
    {
        if (AssessYard(at).Condition != YardCondition.Working) return;
        FundHull(port, at, project.Buyer, project.Hull, project.Materials, project.Price);
        port.Build = project with { Phase = YardPhase.Building };
        if (project.Buyer == Banner.Freehold)
            Report($"{Catalog.Ship(project.Hull).Name} materials committed at {Catalog.Sector(at).Name}.", NoticeKind.Info);
    }

    private static int YardWorkRate(Port port) =>
        4 + (int)MathF.Floor(Math.Clamp(port.Processing.DrydockReadiness, 0, 1) * 8);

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
        var ship = LaunchHull(port, sector.Id, project.Buyer, project.Hull);
        if (project.Design is { } fit)
        {
            ship.Fit = fit;
            ship.Shield = ship.MaximumShield;
        }
        // Each keel has its own funding cycle. Unstarted copies can still be cancelled.
        port.Build = project.ExtraCopies > 0
            ? project with { ExtraCopies = project.ExtraCopies - 1, Work = 0, Phase = YardPhase.AwaitingFunding }
            : null;
        if (project.Buyer == Banner.Freehold)
        {
            if (project.Squadron is { } squadId)
                OnSquadronHullLaunched(squadId, ship);
            Report($"{ship.Name} launched at {Catalog.Sector(sector.Id).Name}. Recruit crew in Fleet.", NoticeKind.Claim);
        }
        else
            ship.Order = RivalHullOrder(ship, sector.Id, port);
    }

    private void CaptureYardProject(Sector sector, Port port)
    {
        if (port.Build is not { } project) return;
        port.Build = null;
        if (project.Phase == YardPhase.AwaitingFunding) return;
        foreach (var material in Catalog.Materials)
        {
            var units = project.Materials[material];
            if (units > 0) AddDebris(sector, default, default, material, units);
        }
        if (project.Buyer == Banner.Freehold)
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
        var hullScale = 1.0 + Math.Max(0, (int)hull) * 0.6;
        PulseFlow(sector, Material.Alloy, Math.Min(0.45, 0.14 * hullScale));
        PulseFlow(sector, Material.Cells, Math.Min(0.35, 0.10 * hullScale));
        PulseFlow(sector, Material.Ore, Math.Min(0.25, 0.08 * hullScale));
        AddLaborPressure(sector, 0.10 * hullScale);
    }

    private Ship LaunchHull(Port port, SectorId sector, Banner buyer, Hull hull)
    {
        var ship = NewShip(buyer, hull, sector);
        port.LastLaunchedHull = ship.Id;
        if (buyer == Banner.Freehold)
        {
            State.Progress.Commissioned++;
            State.Progress.LargestHull = Math.Max(State.Progress.LargestHull, (int)hull);
        }
        return ship;
    }
}
