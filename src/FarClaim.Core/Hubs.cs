namespace FarClaim.Core;

public enum HubSpecialization { None, Industrial, Bastion, Sensor, Logistics }

public readonly record struct SupplyLineBonus(int ConnectedSpecializedHubs, float HullMultiplier, float ShieldMultiplier, int PartTier);

public sealed partial class Campaign
{
    public const int HubSpecCredits = 180;
    public const int HubSpecAlloy = 4;
    public const int DefaultReinforcementSeconds = 60;

    private ActionResult ConfigureHubSpecialization(SetHubSpecialization cmd)
    {
        if (!Valid(cmd.At) || At(cmd.At).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Relay))
            return ActionResult.Reject("Select an owned Freehold sector with an active Relay.");
        if (!Enum.IsDefined(cmd.Spec)) return ActionResult.Reject("Select a listed hub specialization.");
        if (port.Specialization == cmd.Spec)
            return ActionResult.Reject($"{Catalog.Sector(cmd.At).Name} already has the {cmd.Spec} specialization.");

        if (cmd.Spec != HubSpecialization.None)
        {
            if (Credits < HubSpecCredits || port.Stock.Alloy < HubSpecAlloy)
                return ActionResult.Reject($"Specialization needs {HubSpecCredits} cr and {HubSpecAlloy} Alloy at the hub.");
            if ((long)port.Funds + HubSpecCredits > int.MaxValue)
                return ActionResult.Reject("The port treasury cannot receive the specialization fee.");
            Of(Banner.Freehold).Credits -= HubSpecCredits;
            port.Funds += HubSpecCredits;
            port.Stock = port.Stock.Add(Material.Alloy, -HubSpecAlloy);
            RecordStockFlow(port, Material.Alloy, StockPool.Depot, -HubSpecAlloy);
            RecordEconomy(EconomyEntryKind.StationConstruction, cmd.At, port.Owner, EconomyAccount.Faction,
                EconomyAccount.Exchange, HubSpecCredits);
            RecordEconomy(EconomyEntryKind.StationConstruction, cmd.At, port.Owner, EconomyAccount.Depot,
                EconomyAccount.Consumed, material: Material.Alloy, units: HubSpecAlloy);
        }

        port.Specialization = cmd.Spec;
        if (cmd.Spec == HubSpecialization.Bastion)
            port.ReinforcementArmed = true;
        return ActionResult.Accept($"{Catalog.Sector(cmd.At).Name} specialized as {cmd.Spec} Hub.");
    }

    private ActionResult SetCoreDepotFlag(DesignateCoreDepot cmd)
    {
        if (!Valid(cmd.At) || At(cmd.At).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Depot))
            return ActionResult.Reject("Select an owned Freehold port with a Depot.");
        port.IsCoreDepot = cmd.IsCore;
        return ActionResult.Accept(cmd.IsCore
            ? $"{Catalog.Sector(cmd.At).Name} designated as a Core Depot (auto-receiving feeder output)."
            : $"{Catalog.Sector(cmd.At).Name} returned to standard outpost status.");
    }

    private ActionResult SetReinforcementArmed(ArmReinforcement cmd)
    {
        if (!Valid(cmd.At) || At(cmd.At).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Relay))
            return ActionResult.Reject("Select an owned Freehold sector with a Relay.");
        port.ReinforcementArmed = cmd.Armed;
        return ActionResult.Accept(cmd.Armed
            ? $"{Catalog.Sector(cmd.At).Name} siege reinforcement timer armed ({DefaultReinforcementSeconds}s window at 25% hull)."
            : $"{Catalog.Sector(cmd.At).Name} siege reinforcement timer disarmed.");
    }

    public SupplyLineBonus EvaluateSupplyLineBonus(SectorId yardSector)
    {
        if (!Valid(yardSector) || At(yardSector).Port is not { Owner: Banner.Freehold })
            return new(0, 1f, 1f, 1);

        var visited = new HashSet<int> { yardSector.Value };
        var queue = new Queue<SectorId>();
        queue.Enqueue(yardSector);
        var specialized = 0;

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            var port = At(cur).Port;
            if (port is { Owner: Banner.Freehold } && port.Specialization != HubSpecialization.None && HasUncontestedSupply(cur))
                specialized++;

            foreach (var next in Network.Neighbors(cur))
            {
                if (!visited.Add(next.Value)) continue;
                if (At(next).Port is { Owner: Banner.Freehold } && HasUncontestedSupply(next))
                    queue.Enqueue(next);
            }
        }

        var hullMult = 1f + Math.Min(0.30f, specialized * 0.08f);
        var shieldMult = 1f + Math.Min(0.30f, specialized * 0.08f);
        var tier = specialized >= 4 ? 3 : specialized >= 2 ? 2 : 1;
        return new(specialized, hullMult, shieldMult, tier);
    }

    internal void StepHubsAndFeeders()
    {
        // Tick down siege reinforcement timers and run Core Depot auto-feeder transfers.
        List<SectorId>? cores = null;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { } port) continue;
            if (port.ReinforcedSeconds > 0)
            {
                port.ReinforcedSeconds--;
                if (port.ReinforcedSeconds == 0 && port.Owner == Banner.Freehold)
                    Report($"{Catalog.Sector(sector.Id).Name} reinforcement window expired — station is vulnerable.", NoticeKind.Alert);
            }
            if (port.Owner == Banner.Freehold && port.IsCoreDepot && port.Has(Facility.Depot) &&
                port.Integrity > 0 && sector.HostileSeconds == 0 && !IsCorridorContested(sector.Id))
            {
                cores ??= [];
                cores.Add(sector.Id);
            }
        }

        if (cores is null || cores.Count == 0) return;

        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: Banner.Freehold, IsCoreDepot: false } port ||
                !HasUncontestedSupply(sector.Id)) continue;
            SectorId? bestCore = null;
            var bestHops = int.MaxValue;
            foreach (var coreId in cores)
            {
                if (FindLane(sector.Id, coreId, Banner.Freehold, false, out _, out var hops) && hops > 0 && hops < bestHops)
                {
                    bestCore = coreId;
                    bestHops = hops;
                }
            }
            if (bestCore is null) continue;
            var corePort = At(bestCore.Value).Port!;
            var room = AvailableCapacity(bestCore.Value, market: false);
            if (room <= 0) continue;

            foreach (var mat in new[] { Material.Ore, Material.Ice, Material.Silica })
            {
                var reserve = port.Has(Facility.Refinery) && mat is (Material.Ore or Material.Ice) ? 24 : 20;
                var surplus = Math.Min(port.Stock[mat] - reserve, DepotSpendable(port, mat, PortSupplyPriority.Market));
                if (surplus <= 0) continue;
                var throughput = port.Specialization == HubSpecialization.Logistics ||
                    corePort.Specialization == HubSpecialization.Logistics ? 3 : 2;
                var move = Math.Min(throughput, Math.Min(surplus, room));
                if (move <= 0) break;
                port.Stock = port.Stock.Add(mat, -move);
                corePort.Stock = corePort.Stock.Add(mat, move);
                RecordCharterFeederTransfer(move);
                RecordStockFlow(port, mat, StockPool.Depot, -move);
                RecordStockFlow(corePort, mat, StockPool.Depot, move);
                RecordEconomy(EconomyEntryKind.FeederTransfer, sector.Id, port.Owner, EconomyAccount.Depot,
                    EconomyAccount.Vessel, material: mat, units: move);
                RecordEconomy(EconomyEntryKind.FeederTransfer, bestCore.Value, port.Owner, EconomyAccount.Vessel,
                    EconomyAccount.Depot, material: mat, units: move);
                room -= move;
                if (room <= 0) break;
            }
        }
    }
}
