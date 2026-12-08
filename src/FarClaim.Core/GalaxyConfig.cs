using System.Numerics;

namespace FarClaim.Core;

public enum SecurityTier { CharteredCore, ContestedFrontier, UnclaimedNull, UnstableDrift }
public enum AtlasLens { Standard, OreRichness, FluxNetwork, CommercialInfluence, RaiderThreat }
public enum OverviewTab { Mining, Combat, Logistics, Structures }
public enum SideObjectiveKind { CoolHeat, RefineSurplusOre, RefuelLowRelay, AssignIdleCrew }

public sealed class CampaignConfig
{
    public int Seed { get; set; } = 41702;
    public float AsteroidRichness { get; set; } = 1.0f;
    public float RivalAggression { get; set; } = 1.0f;
    public bool CrisisEnabled { get; set; } = true;
    public bool Ironman { get; set; }
    public bool PeacefulSandbox { get; set; }
    public List<int> DeadspaceSectors { get; set; } = [];
}

public sealed record TacticalBookmark(int Id, SectorId Sector, string Label, Vector2 Position);
public readonly record struct SideObjective(SideObjectiveKind Kind, string Title, string Hint);
public readonly record struct OverviewRow(string Label, string Category, float Distance, string Detail);
public readonly record struct AtlasLensReading(float Intensity, string Label);

public sealed partial class Campaign
{
    public static Campaign NewConfigured(CampaignConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var campaign = New(config.Seed);
        campaign.State.Config = config;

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
        if (!Valid(sector)) return SecurityTier.UnclaimedNull;
        var hops = SectorTopology.HopDistance(Catalog.Home, sector);
        return hops switch
        {
            <= 1 => SecurityTier.CharteredCore,
            2 => SecurityTier.ContestedFrontier,
            _ => SecurityTier.UnclaimedNull
        };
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
                list.Add(new(SideObjectiveKind.RefuelLowRelay, $"Refuel {Catalog.Sector(sector.Id).Name} Relay",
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
        if (!Valid(cmd.Sector))
            return ActionResult.Reject("Select a valid sector for bookmark.");
        var label = (cmd.Label ?? "").Trim();
        if (label.Length == 0 || label.Length > 32)
            return ActionResult.Reject("Bookmark label must be 1 to 32 characters.");

        State.Bookmarks ??= [];
        var id = State.Bookmarks.Count + 1;
        State.Bookmarks.Add(new TacticalBookmark(id, cmd.Sector, label, cmd.Position));
        return ActionResult.Accept($"Dropped tactical bookmark '{label}' in {Catalog.Sector(cmd.Sector).Name}.");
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
                rows.Add(new($"Rock #{rock.Id.Value}", rock.Material.ToString(), dist, $"{rock.Units}t (G{rock.Grade})"));
            }
        }
        else if (tab == OverviewTab.Combat)
        {
            foreach (var s in State.Ships)
            {
                if (!s.Alive || s.Sector != ship.Sector || s.Id == ship.Id) continue;
                if (!Hostile(ship.Banner, s.Banner) && !s.Order.IsCombat()) continue;
                var dist = Vector2.Distance(ship.Position, s.Position);
                rows.Add(new(s.Name, s.Banner.ToString(), dist, $"{s.HitPoints:0}/{s.MaximumHull} HP"));
            }
        }
        else if (tab == OverviewTab.Logistics)
        {
            foreach (var s in State.Ships)
            {
                if (!s.Alive || s.Sector != ship.Sector || s.Banner != Banner.Freehold || s.Id == ship.Id) continue;
                var dist = Vector2.Distance(ship.Position, s.Position);
                rows.Add(new(s.Name, s.Order.Duty.ToString(), dist, $"{s.Cargo.Total}/{s.Capacity}t"));
            }
        }
        else if (tab == OverviewTab.Structures)
        {
            if (sector.Port is { } p)
                rows.Add(new(Catalog.Sector(sector.Id).Name + " Port", p.Owner.ToString(), ship.Position.Length(), $"L{p.Level} {p.Integrity}/{p.MaximumIntegrity}"));
            if (State.Bookmarks is not null)
                foreach (var bm in State.Bookmarks)
                    if (bm.Sector == ship.Sector)
                        rows.Add(new(bm.Label, "Bookmark", Vector2.Distance(ship.Position, bm.Position), "Saved Vector"));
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
