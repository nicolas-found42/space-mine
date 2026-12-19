using System.Numerics;

namespace FarClaim.Core;

public enum SecurityTier { CharteredCore, ContestedFrontier, UnclaimedNull, UnstableDrift }
public enum AtlasLens { Standard, OreRichness, FluxNetwork, CommercialInfluence, RaiderThreat }
public enum OverviewTab { Mining, Combat, Logistics, Structures }
public enum SideObjectiveKind { CoolHeat, RefineSurplusOre, RefuelLowRelay, AssignIdleCrew }

public sealed partial class CampaignConfig
{
    public SectorSpec[]? Geography { get; set; }
    public int Seed { get; set; } = 41702;
    public float AsteroidRichness { get; set; } = 1.0f;
    public float RivalAggression { get; set; } = 1.0f;
    public int SecurityRadius { get; set; } = 1;
    public int RivalCount { get; set; } = 3;
    public float CrisisStrength { get; set; } = 1f;
    public bool CrisisEnabled { get; set; } = true;
    public bool Ironman { get; set; }
    public bool PeacefulSandbox { get; set; }
    public List<int> Uncharted { get; set; } = [];
    public List<int> DeadspaceSectors { get; set; } = [];
}

public sealed record TacticalBookmark(int Id, SectorId Sector, string Label, Vector2 Position);
public readonly record struct SideObjective(SideObjectiveKind Kind, string Title, string Hint);
public enum OverviewContactKind { Rock, Vessel, Port, Bookmark }
public readonly record struct OverviewContact(OverviewContactKind Kind, int Id);
public readonly record struct OverviewRow(string Label, string Category, float Distance, string Detail,
    OverviewContact Contact, Vector2 Position, Banner? Affiliation = null);
public readonly record struct AtlasLensReading(float Intensity, string Label);

public sealed partial class Campaign
{
    public static Campaign NewConfigured(CampaignConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (config.Uncharted is null || config.DeadspaceSectors is null ||
            (config.Lanes is null) != (config.Geography is null))
            throw new ArgumentException("A custom chart needs both sectors and lanes.", nameof(config));
        var chart = config.Lanes is null ? GenerateChart(config.Seed, Catalog.SectorCount, 0) : config;
        var copy = new CampaignConfig()
        {
            Seed = config.Seed, AsteroidRichness = config.AsteroidRichness, RivalAggression = config.RivalAggression,
            SecurityRadius = config.SecurityRadius, RivalCount = config.RivalCount, CrisisStrength = config.CrisisStrength,
            CrisisEnabled = config.CrisisEnabled, Ironman = config.Ironman, PeacefulSandbox = config.PeacefulSandbox,
            RelaxedDeadlines = config.RelaxedDeadlines,
            Geography = chart.Geography?.ToArray(), Lanes = chart.Lanes?.ToList(), LaneRevision = config.LaneRevision,
            Uncharted = [.. config.Uncharted], DeadspaceSectors = [.. config.DeadspaceSectors]
        };
        if (!ValidConfig(copy, out var network))
            throw new ArgumentException("Invalid or disconnected campaign chart.", nameof(config));
        var campaign = new Campaign(new() { Seed = config.Seed, Random = MixSeed(config.Seed), Config = copy })
        {
            laneNetwork = network
        };
        campaign.Populate();
        // Inactive houses retain public ports and treaty access, but field no competing fleet.
        if (config.RivalCount < 3)
        {
            campaign.State.Ships.RemoveAll(s => (int)s.Banner > config.RivalCount);
            foreach (var pair in campaign.State.Diplomacy)
                if ((int)pair.A > config.RivalCount || (int)pair.B > config.RivalCount) pair.Status = Relation.Neutral;
            campaign.InitializeTelemetry();
        }
        foreach (var id in config.Uncharted) campaign.At(new(id)).Rocks.Clear();
        foreach (var ship in campaign.State.Ships)
            if (!campaign.Charted(ship.Order.Source) || !campaign.Charted(ship.Order.Destination))
                ship.Order = ship.Order with { Source = ship.Sector, Destination = ship.Sector };

        var richness = Math.Clamp(config.AsteroidRichness, 0.5f, 2.0f);
        if (MathF.Abs(richness - 1f) > 0.01f)
        {
            foreach (var sector in campaign.State.Sectors)
                foreach (var rock in sector.Rocks)
                    rock.Units = Math.Max(1, (int)MathF.Round(rock.Units * richness));
        }

        if (config.PeacefulSandbox)
        {
            foreach (var rel in campaign.State.Diplomacy)
                if (rel.Status == Relation.War) rel.Status = Relation.Neutral;
        }

        return campaign;
    }

    public bool IsDeadspace(SectorId sector) =>
        State.Config is { DeadspaceSectors: { Count: > 0 } ds } && ds.Contains(sector.Value);

    public bool IsIronman => State.Config?.Ironman == true;

    public SecurityTier GetSecurityTier(SectorId sector)
    {
        if (IsDeadspace(sector)) return SecurityTier.UnstableDrift;
        if (!Charted(sector)) return SecurityTier.UnclaimedNull;
        var radius = State.Config?.SecurityRadius ?? 1;
        var hops = Network.HopDistance(Catalog.Home, sector);
        if (State.Config?.Uncharted.Count > 0 &&
            !FindLane(Catalog.Home, sector, Banner.Freehold, true, out _, out hops)) return SecurityTier.UnclaimedNull;
        if (hops <= radius) return SecurityTier.CharteredCore;
        return hops == radius + 1 ? SecurityTier.ContestedFrontier : SecurityTier.UnclaimedNull;
    }

    public IReadOnlyList<SideObjective> EvaluateSideObjectives()
    {
        var list = new List<SideObjective>(4);
        var ship = Flagship;

        if (ship.Heat >= 70f)
            list.Add(new(SideObjectiveKind.CoolHeat, "Vent Thermal Load", "Release thrust or pause cutting to cool below 70% heat."));
        if (ship.Cargo.Ore >= 10)
            list.Add(new(SideObjectiveKind.RefineSurplusOre, "Refine Raw Ore", "Dock at a Refinery or Exchange to convert raw ore into Alloy or credits."));

        foreach (var sector in State.Sectors)
        {
            if (sector.Port is { Owner: Banner.Freehold, SupplySeconds: > 0 and < 8 } p && p.Has(Facility.Relay))
            {
                list.Add(new(SideObjectiveKind.RefuelLowRelay, $"Refuel {Spec(sector.Id).Name} Relay",
                    $"Only {p.SupplySeconds}s of flux reserve left — dispatch a hauler with Cells."));
                break;
            }
        }

        foreach (var s in State.Ships)
        {
            if (s.Alive && s.Banner == Banner.Freehold && s.Id != State.Flagship && s.Crew >= s.RequiredCrew && s.Order.Duty == Duty.Standby)
            {
                list.Add(new(SideObjectiveKind.AssignIdleCrew, $"Assign {s.Name}",
                    "Crewed hull is standing by — set a Mine, Haul, or Patrol standing order."));
                break;
            }
        }

        return list;
    }

    private ActionResult AddTacticalBookmark(DropBookmark cmd)
    {
        if (!Charted(cmd.Sector) || !Finite(cmd.Position) || State.Bookmarks?.Count >= 128)
            return ActionResult.Reject("Use a charted position and keep at most 128 saved fixes.");
        var label = (cmd.Label ?? "").Trim();
        if (label.Length == 0 || label.Length > 32)
            return ActionResult.Reject("Bookmark label must be 1 to 32 characters.");

        State.Bookmarks ??= [];
        var id = Enumerable.Range(1, 128).First(i => !State.Bookmarks.Any(b => b.Id == i));
        State.Bookmarks.Add(new TacticalBookmark(id, cmd.Sector, label, cmd.Position));
        return ActionResult.Accept($"Dropped tactical bookmark '{label}' in {Spec(cmd.Sector).Name}.");
    }

    public bool TryGetOverviewPosition(OverviewContact contact, out Vector2 position, out string label)
    {
        var ship = Flagship;
        var sector = Local;
        switch (contact.Kind)
        {
            case OverviewContactKind.Rock when sector.Rocks.Find(rock => rock.Id.Value == contact.Id && rock.Units > 0) is { } rock:
                position = rock.Position;
                label = $"Rock #{rock.Id.Value}";
                return true;
            case OverviewContactKind.Vessel when Find(new ShipId(contact.Id)) is { Alive: true, TransitSeconds: 0 } vessel &&
                vessel.Id != ship.Id && vessel.Sector == sector.Id:
                position = vessel.Position;
                label = vessel.Name;
                return true;
            case OverviewContactKind.Port when contact.Id == sector.Id.Value && sector.Port is not null:
                position = Vector2.Zero;
                label = Spec(sector.Id).Name + " Port";
                return true;
            case OverviewContactKind.Bookmark when State.Bookmarks?.Find(bookmark => bookmark.Id == contact.Id &&
                bookmark.Sector == sector.Id) is { } bookmark:
                position = bookmark.Position;
                label = bookmark.Label;
                return true;
            default:
                position = default;
                label = "";
                return false;
        }
    }

    public IReadOnlyList<OverviewRow> GetSectorOverview(OverviewTab tab, bool sortFrozen = false)
    {
        var ship = Flagship;
        var sector = At(ship.Sector);
        var rows = new List<OverviewRow>();

        if (tab == OverviewTab.Mining)
        {
            foreach (var rock in sector.Rocks)
            {
                if (rock.Units <= 0) continue;
                var dist = Vector2.Distance(ship.Position, rock.Position);
                rows.Add(new($"Rock #{rock.Id.Value}", rock.Scanned ? rock.Material.ToString() : "Unsurveyed", dist,
                    rock.Scanned ? $"{rock.Units}t (G{rock.Grade})" : "Scan to identify",
                    new(OverviewContactKind.Rock, rock.Id.Value), rock.Position));
            }
        }
        else if (tab == OverviewTab.Combat)
        {
            foreach (var s in State.Ships)
            {
                if (!s.Alive || s.Sector != ship.Sector || s.Id == ship.Id || s.TransitSeconds > 0) continue;
                if (!Hostile(ship.Banner, s.Banner) && !s.Order.IsCombat()) continue;
                var dist = Vector2.Distance(ship.Position, s.Position);
                rows.Add(new(s.Name, s.Banner.ToString(), dist, $"{s.HitPoints:0}/{s.MaximumHull} HP",
                    new(OverviewContactKind.Vessel, s.Id.Value), s.Position, s.Banner));
            }
        }
        else if (tab == OverviewTab.Logistics)
        {
            foreach (var s in State.Ships)
            {
                if (!s.Alive || s.Sector != ship.Sector || s.Banner != Banner.Freehold || s.Id == ship.Id) continue;
                var dist = Vector2.Distance(ship.Position, s.Position);
                rows.Add(new(s.Name, s.Order.Duty.ToString(), dist, $"{s.Cargo.Total}/{s.Capacity}t",
                    new(OverviewContactKind.Vessel, s.Id.Value), s.Position, s.Banner));
            }
        }
        else if (tab == OverviewTab.Structures)
        {
            if (sector.Port is { } p)
                rows.Add(new(Spec(sector.Id).Name + " Port", p.Owner.ToString(), ship.Position.Length(), $"L{p.Level} {p.Integrity}/{p.MaximumIntegrity}",
                    new(OverviewContactKind.Port, sector.Id.Value), Vector2.Zero, p.Owner));
            if (State.Bookmarks is not null)
                foreach (var bm in State.Bookmarks)
                    if (bm.Sector == ship.Sector)
                        rows.Add(new(bm.Label, "Bookmark", Vector2.Distance(ship.Position, bm.Position), "Saved Vector",
                            new(OverviewContactKind.Bookmark, bm.Id), bm.Position));
        }

        if (!sortFrozen)
            rows.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        return rows;
    }

    public AtlasLensReading GetAtlasLensReading(SectorId sector, AtlasLens lens)
    {
        if (!Valid(sector)) return new(0f, "");
        var sec = At(sector);
        return lens switch
        {
            AtlasLens.OreRichness => new(Math.Clamp(sec.Rocks.Sum(r => r.Units) / 800f, 0f, 1f), $"{sec.Rocks.Sum(r => r.Units)}t"),
            AtlasLens.FluxNetwork => sec.Port is { } p && p.Has(Facility.Relay)
                ? new(Math.Clamp(p.SupplySeconds / 30f, 0f, 1f), $"{p.SupplySeconds}s")
                : new(0f, "NO RELAY"),
            AtlasLens.CommercialInfluence => new(Math.Clamp(GetCommercialInfluence(sector) / 100f, 0f, 1f), $"{GetCommercialInfluence(sector)}%"),
            AtlasLens.RaiderThreat => new(Math.Clamp(GetSectorRaiderHeat(sector) / 100f, 0f, 1f), $"HEAT {GetSectorRaiderHeat(sector):0}"),
            _ => new(0f, GetSecurityTier(sector).ToString())
        };
    }
}
