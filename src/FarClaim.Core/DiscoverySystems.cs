using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum DiscoveryKind { DerelictHulk, VolatileVein, PrecursorVault, SignalCache, AbandonedStation, IceField, NavigationBeacon, DistressSignal }
public enum DiscoveryStatus { Reported, Verified, Reserved, Exhausted, Abandoned, Transferred }
public enum SiteAction { Strip, Tow, Study, Careful, Rush, Concession, Share, Stabilize, Decode, Investigate, Evade, Dismantle, Restore, RefitLab, Map, Outpost, Survey, License, Scout, Recover, Escort }
public enum ArtifactHostKind { Ship, Port, Relay, Lab }
public enum TechnologyField { Extraction, Defense, Drives, Shielding, Sensors, Refining, Maintenance, Command }
public enum OfficerRecovery { Pickup, Contracted, Ransom, Abandon }

public sealed class DiscoverySite
{
    public int Id { get; set; }
    public int Generation { get; set; }
    public SectorId Sector { get; set; }
    public DiscoveryKind Kind { get; set; }
    public DiscoveryStatus Status { get; set; }
    public int Remaining { get; set; }
    public int Reserved { get; set; }
    public Banner Discoverer { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Banner? RightsOwner { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SiteAction? ReservedAction { get; set; }
    public long DiscoveredTick { get; set; }
    public long ExpiryTick { get; set; }
    public int ActiveProject { get; set; }
    public int SeedUnits { get; set; }
}

public sealed class ArtifactPlacement
{
    public RelicKind Relic { get; set; }
    public ArtifactHostKind Host { get; set; }
    public SectorId Sector { get; set; }
    public long InstalledTick { get; set; }
}

public sealed class TechnologyProject
{
    public int Id { get; set; }
    public TechnologyField Field { get; set; }
    public Hull Hull { get; set; }
    public SectorId Lab { get; set; }
    public long StartedTick { get; set; }
    public long ReadyTick { get; set; }
    public bool Complete { get; set; }
    public bool Active { get; set; }
}

public readonly record struct SiteQuote(int Id, DiscoveryStatus Status, int Remaining, int Reserved, Banner? RightsOwner,
    string Outcomes, string? Blocker);
public readonly record struct TechnologyQuote(int Cost, int Data, int Seconds, string? Blocker);

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextDiscoverySiteId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<DiscoverySite>? DiscoverySites { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<ArtifactPlacement>? ArtifactPlacements { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int NextTechnologyId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TechnologyProject>? TechnologyProjects { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TechnologyField>? UnlockedTechnologies { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? SurveyedLanes { get; set; }
}

public sealed partial class Officer
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Captive { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SectorId? LostSector { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long RescueUntilTick { get; set; }
}

public sealed partial class Campaign
{
    public const int DiscoverySiteMaximum = 64;
    public const int SurveyedLaneTravelSeconds = 5;
    public const long OfficerRescueTicks = 180L * TicksPerSecond;
    public const int TechnologySeconds = 40;

    public DiscoverySite? FindSite(int id) => State.DiscoverySites?.Find(s => s.Id == id);
    public IReadOnlyList<DiscoverySite> DiscoverySites => State.DiscoverySites ?? [];

    public SiteQuote QuoteSite(int id)
    {
        if (FindSite(id) is not { } site) return new(id, default, 0, 0, null, "", "Select a discovery site.");
        var outcomes = site.Kind switch
        {
            DiscoveryKind.DerelictHulk => "strip / tow / study / concession",
            DiscoveryKind.VolatileVein => "careful / rush / concession",
            DiscoveryKind.PrecursorVault => "share / study / stabilize",
            DiscoveryKind.SignalCache => "decode / investigate / evade",
            DiscoveryKind.AbandonedStation => "dismantle / restore / refitlab",
            DiscoveryKind.IceField => "map / outpost",
            DiscoveryKind.NavigationBeacon => "survey / license",
            DiscoveryKind.DistressSignal => "scout / recover / escort / evade",
            _ => ""
        };
        var blocker = site.Status switch
        {
            DiscoveryStatus.Reported => "Verify the site from observation range before committing.",
            DiscoveryStatus.Verified => null,
            DiscoveryStatus.Reserved => null,
            _ => $"Site is {site.Status.ToString().ToLowerInvariant()}."
        };
        return new(site.Id, site.Status, site.Remaining, site.Reserved, site.RightsOwner, outcomes, blocker);
    }

    private void EnsureDiscoverySite(SectorId sector)
    {
        if (!Valid(sector) || !Charted(sector) || IsDeadspace(sector)) return;
        var list = State.DiscoverySites ??= [];
        if (list.Count >= DiscoverySiteMaximum || list.Any(s => s.Sector == sector)) return;
        var generation = State.Seed * 17 + sector.Value;
        var units = 3 + (generation & 3);
        var kind = (DiscoveryKind)((sector.Value + Math.Abs(State.Seed)) % 8);
        list.Add(new DiscoverySite
        {
            Id = ++State.NextDiscoverySiteId, Generation = generation, Sector = sector, Kind = kind,
            Status = DiscoveryStatus.Reported, Remaining = units, SeedUnits = units, Discoverer = Banner.Freehold,
            DiscoveredTick = State.Tick, ExpiryTick = State.Tick + 600L * TicksPerSecond
        });
        EmitFact(SettlementFactKind.SurveyObserved, $"site:{sector.Value}", $"site:{sector.Value}:{generation}",
            actor: Banner.Freehold.ToString(), receiver: sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: units, origin: Flagship.Sector, destination: sector, detail: $"kind={kind};generation={generation}");
    }

    private ActionResult VerifyDiscoverySiteAction(VerifySite cmd)
    {
        if (FindSite(cmd.Id) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Status != DiscoveryStatus.Reported) return ActionResult.Reject("Site is already verified or closed.");
        if (!Charted(site.Sector)) return ActionResult.Reject("Site sector is no longer charted.");
        var telemetry = new RelayTelemetry();
        telemetry.Refresh(this);
        var observed = Flagship.Sector == site.Sector || TryGetScoutReport(site.Sector, out _) || telemetry.Read(site.Sector).Observed;
        if (!observed) return ActionResult.Reject("Site is outside observation range; probe, scout or visit before verifying.");
        site.Status = DiscoveryStatus.Verified;
        EmitFact(SettlementFactKind.DiscoveryVerified, $"site:{site.Id}", $"site:{site.Id}:verified:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: site.Remaining, detail: $"kind={site.Kind};generation={site.Generation}");
        return ActionResult.Accept($"Verified {site.Kind} site {site.Id} in {Spec(site.Sector).Name}: {site.Remaining} units.");
    }

    private ActionResult ChooseDiscoveryOutcomeAction(ChooseSite cmd)
    {
        if (FindSite(cmd.Id) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Status is not (DiscoveryStatus.Verified or DiscoveryStatus.Reserved))
            return ActionResult.Reject("Verify the site before committing an outcome.");
        if (site.Status == DiscoveryStatus.Reserved && site.ReservedAction == cmd.Action)
            return ActionResult.Reject("That outcome is already reserved at this site.");
        var valid = site.Kind switch
        {
            DiscoveryKind.DerelictHulk => cmd.Action is SiteAction.Strip or SiteAction.Tow or SiteAction.Study or SiteAction.Concession,
            DiscoveryKind.VolatileVein => cmd.Action is SiteAction.Careful or SiteAction.Rush or SiteAction.Concession,
            DiscoveryKind.PrecursorVault => cmd.Action is SiteAction.Share or SiteAction.Study or SiteAction.Stabilize,
            DiscoveryKind.SignalCache => cmd.Action is SiteAction.Decode or SiteAction.Investigate or SiteAction.Evade,
            DiscoveryKind.AbandonedStation => cmd.Action is SiteAction.Dismantle or SiteAction.Restore or SiteAction.RefitLab,
            DiscoveryKind.IceField => cmd.Action is SiteAction.Map or SiteAction.Outpost,
            DiscoveryKind.NavigationBeacon => cmd.Action is SiteAction.Survey or SiteAction.License,
            DiscoveryKind.DistressSignal => cmd.Action is SiteAction.Scout or SiteAction.Recover or SiteAction.Escort or SiteAction.Evade,
            _ => false
        };
        if (!valid) return ActionResult.Reject($"{cmd.Action} is not an outcome for {site.Kind}.");
        var requiresBuyer = cmd.Action is SiteAction.Concession or SiteAction.License or SiteAction.Map;
        if (requiresBuyer && (cmd.Buyer is not { } buyer || buyer == Banner.Freehold || !Enum.IsDefined(buyer)))
            return ActionResult.Reject($"{cmd.Action} requires a named foreign buyer.");
        if (site.Status == DiscoveryStatus.Reserved) return ActionResult.Reject("Another outcome already claimed this finite site.");
        if (State.Tick >= site.ExpiryTick) return ActionResult.Reject("The site lead has expired.");
        site.ReservedAction = cmd.Action;
        site.Reserved = Math.Min(site.Remaining, 3);
        site.Status = DiscoveryStatus.Reserved;

        // Immediate, once-only outcomes consume the finite site under stable identity.
        if (requiresBuyer || cmd.Action is SiteAction.Restore or SiteAction.Outpost or
            SiteAction.Survey or SiteAction.License or SiteAction.RefitLab or SiteAction.Share)
        {
            var price = 45 + site.Remaining * 12;
            if (cmd.Buyer is { } purchaser)
            {
                if (State.Factions.FirstOrDefault(f => f.Banner == purchaser) is not { } faction || faction.Credits < price)
                    return ActionResult.Reject("Buyer cannot fund this acquisition.");
                faction.Credits -= price;
                Of(Banner.Freehold).Credits = checked(Of(Banner.Freehold).Credits + price);
                site.RightsOwner = purchaser;
                site.Status = DiscoveryStatus.Transferred;
            }
            else
            {
                if (!ApplySiteRight(site, cmd.Action)) return ActionResult.Reject("Site action prerequisites are unmet.");
                site.Status = DiscoveryStatus.Exhausted;
            }
            site.Reserved = 0;
            EmitFact(SettlementFactKind.DiscoveryVerified, $"site:{site.Id}", $"site:{site.Id}:{cmd.Action}:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: site.Remaining, cost: price, detail: $"kind={site.Kind};action={cmd.Action};generation={site.Generation}");
            return ActionResult.Accept($"Site {site.Id} {cmd.Action}: executed once in {Spec(site.Sector).Name}.");
        }
        return ActionResult.Accept($"Reserved {site.Kind} site {site.Id} for {cmd.Action} ({site.Reserved} units) in {Spec(site.Sector).Name}.");
    }

    private bool ApplySiteRight(DiscoverySite site, SiteAction action)
    {
        switch (site.Kind)
        {
            case DiscoveryKind.AbandonedStation when action == SiteAction.Restore:
                if (At(site.Sector).Port is not null || Flagship.Sector != site.Sector) return false;
                At(site.Sector).Port = new Port
                {
                    Owner = Banner.Freehold, Facilities = Facilities.Relay | Facilities.Depot, Integrity = 140, Level = 1,
                    SupplySeconds = 10, Stock = new(Alloy: 10, Cells: 10)
                };
                At(site.Sector).Controller = Banner.Freehold;
                return true;
            case DiscoveryKind.AbandonedStation when action == SiteAction.RefitLab:
                if (Flagship.Sector != site.Sector || !Valid(site.Sector)) return false;
                if (At(site.Sector).Port is { Owner: Banner.Freehold } labPort) labPort.Processing.SensorKits += 0;
                return true;
            case DiscoveryKind.NavigationBeacon when action == SiteAction.Survey:
                if (Flagship.Sector != site.Sector) return false;
                var home = Catalog.Home;
                if (site.Sector != home) (State.SurveyedLanes ??= []).Add($"{Math.Min(home.Value, site.Sector.Value)}:{Math.Max(home.Value, site.Sector.Value)}");
                return true;
            case DiscoveryKind.IceField when action == SiteAction.Outpost:
                if (Flagship.Sector != site.Sector) return false;
                if (At(site.Sector).Port is not { } port) port = At(site.Sector).Port = new Port
                {
                    Owner = Banner.Freehold, Facilities = Facilities.Depot | Facilities.Relay, Integrity = 130,
                    Level = 1, SupplySeconds = 8, Stock = new(Cells: 8)
                };
                port.Stock = port.Stock.Add(Material.Ice, site.Remaining);
                return true;
            case DiscoveryKind.PrecursorVault when action == SiteAction.Share:
                if (Flagship.Sector != site.Sector) return false;
                PremiumVaultStudy(site);
                return true;
            case DiscoveryKind.PrecursorVault when action == SiteAction.Stabilize:
                if (Flagship.Sector != site.Sector) return false;
                var relic = (RelicKind)(site.Id % 4);
                if (!Exploration.Relics.Contains(relic)) Exploration.Relics.Add(relic);
                return true;
            default:
                return false;
        }
    }

    private void PremiumVaultStudy(DiscoverySite site)
    {
        if (Flagship.Sector != site.Sector) return;
        Flagship.Cargo = Flagship.Cargo.Add(Material.Relics, Math.Min(2, Math.Max(0, Flagship.Capacity - Flagship.Cargo.Total)));
        AwardOperationalData(15);
    }

    private ActionResult WorkDiscoverySiteAction(WorkSite cmd)
    {
        if (FindSite(cmd.Id) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Status != DiscoveryStatus.Reserved || site.Reserved <= 0)
            return ActionResult.Reject("Reserve an outcome before working the site.");
        if (Flagship.Sector != site.Sector || Flagship.TransitSeconds > 0)
            return ActionResult.Reject("Visit the site to perform physical work.");
        var action = site.ReservedAction ?? SiteAction.Strip;
        var units = 1;
        switch (site.Kind)
        {
            case DiscoveryKind.VolatileVein when action == SiteAction.Careful:
                if (Flagship.Capacity - Flagship.Cargo.Total < 1) return ActionResult.Reject("Hold is full.");
                Flagship.Cargo = Flagship.Cargo.Add(Material.Silica, 1);
                break;
            case DiscoveryKind.VolatileVein when action == SiteAction.Rush:
                if (Flagship.Capacity - Flagship.Cargo.Total < 2) return ActionResult.Reject("Hold is full.");
                Flagship.Cargo = Flagship.Cargo.Add(Material.Silica, 2);
                Flagship.HitPoints = Math.Max(1, Flagship.HitPoints - Flagship.MaximumHull * 0.08f);
                site.Reserved = Math.Max(0, site.Reserved - 1);
                break;
            case DiscoveryKind.SignalCache when action == SiteAction.Investigate:
                Flagship.HitPoints = Math.Max(1, Flagship.HitPoints - Flagship.MaximumHull * 0.12f);
                Flagship.Cargo = Flagship.Cargo.Add(Material.Cells, 1);
                break;
            case DiscoveryKind.DistressSignal when action == SiteAction.Evade:
                AdjustStanding(Banner.Cinder, 1, "Evaded distress ambush");
                break;
            case DiscoveryKind.DistressSignal when action == SiteAction.Recover || action == SiteAction.Escort:
                Flagship.Cargo = Flagship.Cargo.Add(Material.Alloy, 1);
                AdjustStanding(Banner.Meridian, 1, "Recovered distress survivors");
                break;
            case DiscoveryKind.DerelictHulk when action is SiteAction.Study or SiteAction.Tow:
                if (!ApplyStudy(site)) return ActionResult.Reject("Study could not reserve a blueprint sample.");
                units = site.Reserved;
                break;
            case DiscoveryKind.DerelictHulk:
                if (Flagship.Capacity - Flagship.Cargo.Total < 1) return ActionResult.Reject("Hold is full.");
                Flagship.Cargo = Flagship.Cargo.Add(Material.Alloy, 1);
                break;
            case DiscoveryKind.PrecursorVault:
                if (Flagship.Capacity - Flagship.Cargo.Total < 1) return ActionResult.Reject("Hold is full.");
                Flagship.Cargo = Flagship.Cargo.Add(Material.Relics, 1);
                break;
            default:
                if (Flagship.Capacity - Flagship.Cargo.Total < 1) return ActionResult.Reject("Hold is full.");
                Flagship.Cargo = Flagship.Cargo.Add(Material.Ore, 1);
                break;
        }
        site.Remaining = Math.Max(0, site.Remaining - units);
        site.Reserved = Math.Max(0, site.Reserved - units);
        if (site.Remaining == 0 || site.Reserved == 0)
        {
            site.Status = site.Remaining == 0 ? DiscoveryStatus.Exhausted : DiscoveryStatus.Abandoned;
            site.Reserved = 0;
        }
        EmitFact(SettlementFactKind.SalvageCompleted, $"site:{site.Id}", $"site:{site.Id}:work:{State.Tick}:{action}",
            actor: Banner.Freehold.ToString(), receiver: site.Sector.Value.ToString(), beneficiary: Banner.Freehold,
            quantity: units, detail: $"kind={site.Kind};action={action};remaining={site.Remaining}");
        return ActionResult.Accept($"Worked {site.Kind} site {site.Id} ({action}); {site.Remaining} units remain.");
    }

    private bool ApplyStudy(DiscoverySite site)
    {
        var hull = Catalog.Hulls[site.Id % Catalog.Hulls.Length];
        var bp = HullBlueprint(hull);
        if (bp is { IsOriginal: true }) return true;
        if (bp is null) Exploration.Blueprints.Add(new BlueprintRecord { Hull = hull, IsOriginal = false, RunsRemaining = 1 });
        else bp.RunsRemaining += 1;
        return true;
    }

    private ActionResult AbandonDiscoverySiteAction(AbandonSite cmd)
    {
        if (FindSite(cmd.Id) is not { } site) return ActionResult.Reject("Select a discovery site.");
        if (site.Status is DiscoveryStatus.Exhausted or DiscoveryStatus.Transferred or DiscoveryStatus.Abandoned)
            return ActionResult.Reject("Site is already closed.");
        site.Status = DiscoveryStatus.Abandoned;
        site.Reserved = 0;
        site.RightsOwner = null;
        return ActionResult.Accept($"Abandoned site {site.Id}; only its unspent balance remains in place and no reward was granted.");
    }

    // ---------- collectible artifact hosts ----------
    public ArtifactPlacement? ArtifactHost(RelicKind kind) => State.ArtifactPlacements?.Find(p => p.Relic == kind);

    public bool OwnsRelic(RelicKind kind) => Exploration.Relics.Contains(kind) || ArtifactHost(kind) is not null;

    private ActionResult RelocateArtifactAction(RelocateArtifact cmd)
    {
        if (!OwnsRelic(cmd.Relic)) return ActionResult.Reject("That artifact is not owned.");
        if (!Enum.IsDefined(cmd.Host)) return ActionResult.Reject("Choose a valid artifact host.");
        if (cmd.Host != ArtifactHostKind.Ship)
        {
            if (cmd.Sector is not { } sector || !Valid(sector) || At(sector).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port)
                return ActionResult.Reject("Installed artifacts need an owned Freehold host port.");
            if (cmd.Host == ArtifactHostKind.Relay && !port.Has(Facility.Relay))
                return ActionResult.Reject("Relay host requires a relay facility.");
            if (cmd.Host == ArtifactHostKind.Lab && !Supplied(sector))
                return ActionResult.Reject("Lab host requires a supplied port.");
        }
        var placements = State.ArtifactPlacements ??= [];
        placements.RemoveAll(p => p.Relic == cmd.Relic);
        if (cmd.Host == ArtifactHostKind.Ship) Exploration.Relics.Add(cmd.Relic);
        else
        {
            Exploration.Relics.Remove(cmd.Relic);
            placements.Add(new ArtifactPlacement
            {
                Relic = cmd.Relic, Host = cmd.Host, Sector = cmd.Sector ?? Catalog.Home, InstalledTick = State.Tick
            });
        }
        EmitFact(SettlementFactKind.OwnershipChanged, $"artifact:{cmd.Relic}", $"artifact:{cmd.Relic}:{cmd.Host}:{State.Tick}",
            actor: Banner.Freehold.ToString(), receiver: (cmd.Sector?.Value ?? Catalog.Home.Value).ToString(),
            beneficiary: Banner.Freehold, quantity: 1, detail: $"relic={cmd.Relic};host={cmd.Host}");
        return ActionResult.Accept($"{cmd.Relic} installed at {cmd.Host}; previous carried effect replaced and cooldown unchanged.");
    }

    private bool ActiveCarriedRelic(RelicKind kind) =>
        Exploration.Relics.Contains(kind) || ArtifactHost(kind) is { Host: ArtifactHostKind.Ship };

    // ---------- technology projects ----------
    public TechnologyQuote QuoteTechnologyProject(TechnologyField field, Hull hull, SectorId lab)
    {
        if (!Enum.IsDefined(field) || !Enum.IsDefined(hull)) return new(0, 0, 0, "Choose a valid field and hull.");
        if (!Valid(lab) || At(lab).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !Supplied(lab))
            return new(0, 0, 0, "Technology work needs a supplied owned laboratory port.");
        if (State.TechnologyProjects?.Any(p => p.Active) == true)
            return new(0, 0, 0, "One technology project is already active.");
        var cost = 120 + Catalog.HullTier(hull) * 30;
        var data = 30 + Catalog.HullTier(hull) * 5;
        if (Credits < cost) return new(cost, data, TechnologySeconds, $"Technology project needs {cost} cr.");
        if (Governance.OperationalData < data)
            return new(cost, data, TechnologySeconds, $"Technology project needs {data} Operational Data.");
        return new(cost, data, TechnologySeconds, null);
    }

    private ActionResult StartTechnologyAction(StartTechnology cmd)
    {
        var quote = QuoteTechnologyProject(cmd.Field, cmd.Hull, cmd.Lab);
        if (quote.Blocker is { } blocker) return ActionResult.Reject(blocker);
        Of(Banner.Freehold).Credits -= quote.Cost;
        PayCivic(EconomyEntryKind.Services, cmd.Lab, Banner.Freehold, EconomyAccount.Faction, quote.Cost);
        Governance.OperationalData -= quote.Data;
        var project = new TechnologyProject
        {
            Id = ++State.NextTechnologyId, Field = cmd.Field, Hull = cmd.Hull, Lab = cmd.Lab,
            StartedTick = State.Tick, ReadyTick = State.Tick + TechnologySeconds * TicksPerSecond, Active = true
        };
        (State.TechnologyProjects ??= []).Add(project);
        return ActionResult.Accept($"Started {cmd.Field} research for {Catalog.Ship(cmd.Hull).Name} at {Spec(cmd.Lab).Name} " +
            $"({quote.Seconds}s, {quote.Cost} cr, {quote.Data} Operational Data).");
    }

    private ActionResult CancelTechnologyAction(CancelTechnology cmd)
    {
        var project = State.TechnologyProjects?.Find(p => p.Id == cmd.Id && p.Active);
        if (project is null) return ActionResult.Reject("Select an active technology project.");
        project.Active = false;
        return ActionResult.Accept($"Technology project {project.Id} cancelled; research already spent is not refunded.");
    }

    public bool HasTechnology(TechnologyField field) => State.UnlockedTechnologies?.Contains(field) == true;

    public int TechnologyBonus(TechnologyField field, int baseValue) => field switch
    {
        TechnologyField.Extraction when HasTechnology(field) => baseValue + 1,
        TechnologyField.Drives when HasTechnology(field) => baseValue + 2,
        TechnologyField.Sensors when HasTechnology(field) => baseValue + 1,
        TechnologyField.Refining when HasTechnology(field) => baseValue + 1,
        _ => baseValue
    };

    internal void StepDiscoverySystems()
    {
        foreach (var site in State.DiscoverySites ?? [])
        {
            if (site.Status == DiscoveryStatus.Reported && State.Tick > site.ExpiryTick)
                site.Status = DiscoveryStatus.Abandoned;
        }
        foreach (var project in State.TechnologyProjects ?? [])
        {
            if (!project.Active || State.Tick < project.ReadyTick) continue;
            if (!Supplied(project.Lab))
            {
                project.ReadyTick = State.Tick + TicksPerSecond;
                continue;
            }
            project.Active = false;
            project.Complete = true;
            var unlocked = State.UnlockedTechnologies ??= [];
            if (!unlocked.Contains(project.Field)) unlocked.Add(project.Field);
            GrantBlueprint(project.Hull, isOriginal: false, runs: 1);
            EmitFact(SettlementFactKind.DiscoveryVerified, $"tech:{project.Field}", $"tech:{project.Field}:{State.Tick}",
                actor: Banner.Freehold.ToString(), receiver: project.Lab.Value.ToString(), beneficiary: Banner.Freehold,
                quantity: 1, detail: $"field={project.Field};hull={project.Hull};prototype_run=1");
            Report($"{project.Field} technology matured into a prototype run for {Catalog.Ship(project.Hull).Name}.", NoticeKind.Trade);
        }
    }

    private ActionResult RecoverOfficerAction(RecoverLostOfficer cmd)
    {
        var officer = FindOfficer(cmd.Officer);
        if (officer is null || !officer.Captive) return ActionResult.Reject("No captive or missing officer matches that record.");
        if (State.Tick > officer.RescueUntilTick)
        {
            officer.Captive = false;
            return ActionResult.Reject("The rescue window has closed; the officer is lost.");
        }
        if (!Enum.IsDefined(cmd.Method)) return ActionResult.Reject("Choose a valid recovery method.");
        switch (cmd.Method)
        {
            case OfficerRecovery.Pickup:
                if (officer.LostSector is not { } lost || Flagship.Sector != lost || Flagship.TransitSeconds > 0)
                    return ActionResult.Reject("Fly the flagship to the last observed location to pick up the officer.");
                break;
            case OfficerRecovery.Contracted:
                if (Credits < 90) return ActionResult.Reject("Contracted rescue needs 90 cr.");
                Of(Banner.Freehold).Credits -= 90;
                PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, 90);
                break;
            case OfficerRecovery.Ransom:
                if (Credits < 150) return ActionResult.Reject("Ransom needs 150 cr.");
                Of(Banner.Freehold).Credits -= 150;
                PayCivic(EconomyEntryKind.Services, Catalog.Home, Banner.Freehold, EconomyAccount.Faction, 150);
                break;
        }
        officer.Captive = false;
        officer.AssignedShip = null;
        officer.LostSector = null;
        officer.RescueUntilTick = 0;
        AdjustStanding(Banner.Cinder, cmd.Method == OfficerRecovery.Ransom ? -2 : 1, "Officer recovery");
        RecordOfficerMemory(officer, cmd.Method == OfficerRecovery.Contracted ? "Rescue" : "Recovery",
            $"Recovered by {cmd.Method}", 1, $"recover:{officer.Id.Value}:{State.Tick}");
        return ActionResult.Accept($"{officer.Name} recovered by {cmd.Method}; history retained and ship slot vacant for reassignment.");
    }

    internal static bool ValidDiscoverySystems(CampaignState state)
    {
        if (state.NextDiscoverySiteId < 0 || state.NextTechnologyId < 0) return false;
        if (state.DiscoverySites is { } sites)
        {
            if (sites.Count > DiscoverySiteMaximum) return false;
            var ids = new HashSet<int>();
            foreach (var s in sites)
                if (s is null || s.Id <= 0 || s.Id > state.NextDiscoverySiteId || !ids.Add(s.Id) ||
                    !Valid(s.Sector) || !Enum.IsDefined(s.Kind) || !Enum.IsDefined(s.Status) ||
                    s.Remaining < 0 || s.Reserved < 0 || s.Reserved > s.Remaining || s.Generation < 0 ||
                    s.DiscoveredTick < 0 || s.DiscoveredTick > state.Tick || s.ExpiryTick < s.DiscoveredTick ||
                    !Enum.IsDefined(s.Discoverer) || s.ReservedAction is { } action && !Enum.IsDefined(action))
                    return false;
        }
        if (state.ArtifactPlacements is { } placements)
        {
            if (placements.Count > 16 || placements.Any(p => p is null || !Enum.IsDefined(p.Relic) ||
                !Enum.IsDefined(p.Host) || p.Host == ArtifactHostKind.Ship || !Valid(p.Sector) ||
                p.InstalledTick < 0 || p.InstalledTick > state.Tick))
                return false;
            if (placements.Select(p => p.Relic).Distinct().Count() != placements.Count) return false;
            if (state.Exploration?.Relics is { } carried && placements.Any(p => carried.Contains(p.Relic))) return false;
        }
        if (state.TechnologyProjects is { } tech)
        {
            if (tech.Count > 64 || tech.Any(p => p is null || p.Id <= 0 || p.Id > state.NextTechnologyId ||
                !Enum.IsDefined(p.Field) || !Enum.IsDefined(p.Hull) || !Valid(p.Lab) ||
                p.StartedTick < 0 || p.StartedTick > state.Tick || p.ReadyTick < p.StartedTick ||
                p.Active && p.Complete)) return false;
        }
        if (state.UnlockedTechnologies is { } unlocked &&
            (unlocked.Count > 8 || unlocked.Distinct().Count() != unlocked.Count || unlocked.Any(t => !Enum.IsDefined(t))))
            return false;
        if (state.SurveyedLanes is { } lanes && (lanes.Count > 32 || lanes.Any(l => string.IsNullOrWhiteSpace(l) || l.Length > 16)))
            return false;
        return true;
    }
}
