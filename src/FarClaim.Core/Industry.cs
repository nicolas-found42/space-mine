using System.Numerics;

namespace FarClaim.Core;

public readonly record struct AnchorApproach(int Distance, int Speed, bool InRange, bool BelowSpeedLimit)
{
    public bool Ready => InRange && BelowSpeedLimit;
}

public sealed partial class Campaign
{
    public const int AnchorRange = 450;
    private const float AnchorRangeSq = AnchorRange * AnchorRange;
    public const int AnchorSpeed = 110;
    private const float AnchorSpeedSq = AnchorSpeed * AnchorSpeed;

    private const int MaxPortLevel = 3;
    public const int ClaimThresholdSeconds = 16;
    public const int MaximumClaimStrength = 22;
    public const int ClaimSupplyGraceSeconds = 60;

    // Thermal hysteresis band prevents rapid furnace throttling oscillation.
    private const float ThermalThrottleOn = 0.92f;
    private const float ThermalThrottleOff = 0.70f;
    private const float OptimalThermalLow = 0.45f;
    private const float OptimalThermalPeak = 0.65f;
    private const float OptimalThermalHigh = 0.82f;

    // Super-linear expansion scaling: Tier II matches baseline (9/4, 480), Tier III reflects heavier structural trusses.
    public static Load UpgradeCost(int level)
    {
        var l = Math.Clamp(level, 1, 16);
        var tierDelta = l - 1;
        return new(
            Alloy: l * 9 + tierDelta * tierDelta * 3,
            Cells: l * 4 + tierDelta * tierDelta * 2);
    }

    public static int UpgradePrice(int level)
    {
        var l = Math.Clamp(level, 1, 16);
        var tierDelta = l - 1;
        return 480 * l + tierDelta * tierDelta * 140;
    }

    public AnchorApproach? AssessAnchor(SectorId at)
    {
        var ship = Flagship;
        if (!Valid(at) || IsDeadspace(at) || ship.Sector != at || At(at).Port is not null ||
            !DomainGuard.IsFinite(ship.Position) || !DomainGuard.IsFinite(ship.Velocity)) return null;
        var distance = ship.Position.LengthSquared();
        var speed = ship.Velocity.LengthSquared();
        if (!float.IsFinite(distance) || !float.IsFinite(speed)) return null;
        return new((int)Math.Min(int.MaxValue, Math.Ceiling(Math.Sqrt(distance))), (int)Math.Min(int.MaxValue, Math.Ceiling(Math.Sqrt(speed))),
            distance <= AnchorRangeSq, speed <= AnchorSpeedSq);
    }

    public int FacilityBuildPrice(SectorId at, Facility facility)
    {
        if (!Valid(at) || !Enum.IsDefined(facility)) return 0;
        var count = At(at).Port is { } port ? Catalog.CountFacilities(port.Facilities) : 0;
        return Catalog.Station(facility).AdjustedBuildPrice(count);
    }

    private ActionResult BuildPlayer(SectorId at, Facility facility)
    {
        if (!Valid(at) || !Enum.IsDefined(facility)) return ActionResult.Reject("Select a facility and sector.");
        var ship = Flagship;
        var sector = At(at);
        var port = sector.Port;
        if (port is null)
        {
            if (IsDeadspace(at)) return ActionResult.Reject("Deadspace drift cannot hold an orbital anchor.");
            if (ship.Sector != at)
                return ActionResult.Reject("Carry the kit into the sector. Brake near the orbital anchor.");
            if (AssessAnchor(at) is not { } approach)
                return ActionResult.Reject("Stabilize navigation telemetry before deploying an orbital anchor.");
            if (!approach.InRange)
                return ActionResult.Reject($"Close within {AnchorRange} u of the orbital anchor ({approach.Distance} u out).");
            if (!approach.BelowSpeedLimit)
                return ActionResult.Reject($"Brake to {AnchorSpeed} u/s near the orbital anchor ({approach.Speed} u/s drift).");
        }
        if (port is { Owner: not Banner.Freehold })
            return ActionResult.Reject("The foreign station contests this anchor.");

        var carrier = ship.Sector == at && (port is null || ship.Docked) ? ship : null;
        if (port is not null && !port.Has(facility) && carrier is null && ship.Sector == at && !ship.Docked)
        {
            var spec = Catalog.Station(facility);
            var price = FacilityBuildPrice(at, facility);
            if (Of(Banner.Freehold).Credits >= price &&
                !port.Stock.Covers(spec.Cost) &&
                (port.Stock + ship.Cargo).Covers(spec.Cost))
            {
                return ActionResult.Reject($"Dock to supply {spec.Name} construction materials from flagship cargo.");
            }
        }

        var result = Build(Banner.Freehold, at, facility, carrier);
        if (result.Ok)
        {
            var bit = (int)facility;
            if ((uint)bit < 32u) State.Progress.FacilityMask |= 1 << bit;
            if (port is null) State.Progress.FieldPorts++;
        }
        return result;
    }

    private ActionResult Build(Banner owner, SectorId at, Facility facility, Ship? carrier = null)
    {
        if (!Valid(at) || !Enum.IsDefined(facility))
            return ActionResult.Reject("Select a facility and sector.");

        var sector = At(at);
        var port = sector.Port;
        var spec = Catalog.Station(facility);
        if (port is null && IsDeadspace(at)) return ActionResult.Reject("Deadspace drift cannot hold an orbital anchor.");

        if (port is not null && port.Owner != owner)
            return ActionResult.Reject("The port belongs to another banner.");
        if (port is not null && port.Has(facility))
            return ActionResult.Reject($"{spec.Name} is already online at {Catalog.Sector(at).Name}.");
        if (port is not null && port.Integrity <= 0)
            return ActionResult.Reject("Station hull is disabled; repair before installing new facilities.");

        var treasury = Of(owner);
        // Hub congestion pricing: each existing facility raises the next installation's price.
        var price = FacilityBuildPrice(at, facility);
        if (port is not null && (long)port.Funds + price > int.MaxValue)
            return ActionResult.Reject("The station treasury cannot receive the construction fee.");
        var warehouse = port?.Stock ?? default;
        var hold = carrier?.Cargo ?? default;

        // Validate credits and every required material atomically before mutating any state.
        var usable = carrier?.Freight is { Phase: FreightPhase.Loaded } reserved
            ? hold.Add(reserved.Terms.Material, -reserved.Terms.Units) : hold;
        var combined = warehouse + usable;
        var materialsCovered = combined.Covers(spec.Cost);
        if (materialsCovered)
        {
            foreach (var material in Catalog.Materials)
            {
                var required = Math.Max(0, spec.Cost[material]);
                var fromDepot = port is null ? 0 : DepotSpendable(port, material, PortSupplyPriority.Industry);
                var available = (long)fromDepot + Math.Max(0, usable[material]);
                if (available < required)
                {
                    materialsCovered = false;
                    break;
                }
            }
        }

        if (treasury.Credits < price || !materialsCovered)
            return ActionResult.Reject($"Needs {spec.Cost.Alloy} alloy, {spec.Cost.Cells} cells and {price} cr here.");

        foreach (var material in Catalog.Materials)
        {
            var required = Math.Max(0, spec.Cost[material]);
            if (required == 0) continue;
            var availableStock = port is null ? 0 : DepotSpendable(port, material, PortSupplyPriority.Industry);
            var fromStock = Math.Min(availableStock, required);
            var fromHold = required - fromStock;
            if (fromStock > 0)
            {
                warehouse = warehouse.Add(material, -fromStock);
                RecordStockFlow(port!, material, StockPool.Depot, -fromStock);
                RecordEconomy(EconomyEntryKind.StationConstruction, at, owner, EconomyAccount.Depot,
                    EconomyAccount.Consumed, material: material, units: fromStock);
            }
            if (fromHold > 0)
            {
                hold = hold.Add(material, -fromHold);
                RecordEconomy(EconomyEntryKind.StationConstruction, at, owner, EconomyAccount.Vessel,
                    EconomyAccount.Consumed, material: material, units: fromHold, ship: carrier?.Id);
            }
        }

        if (carrier is not null)
        {
            TrackProofDischarge(carrier, at, Material.Cells, carrier.Cargo.Cells - hold.Cells, intoDepot: false);
            carrier.Cargo = hold;
        }
        treasury.Credits -= price;
        RecordEconomy(EconomyEntryKind.StationConstruction, at, owner, EconomyAccount.Faction, EconomyAccount.Exchange, price);

        var isNewPort = port is null;
        if (port is null)
        {
            port = new() { Owner = owner, Funds = price, Stock = warehouse };
            sector.Port = port;
            sector.ControlSeconds = 0;
            sector.Controller = null;

            var sectorState = sector.Jurisdiction;
            sectorState.ControlAccumulator = 0f;
            sectorState.JammingPressure = sector.HostileSeconds > 0 ? 0.35f : 0f;
            sectorState.CivicConfidence = sector.HostileSeconds > 0 ? 0.45f : 0.72f;
            sectorState.LastPortOwner = owner;
        }
        else
        {
            port.Stock = warehouse;
            port.Funds = SafeAdd(port.Funds, price);
        }

        var priorMax = Math.Max(0, port.MaximumIntegrity);
        var damage = Math.Clamp(priorMax - port.Integrity, 0, priorMax);
        port.Facilities |= Catalog.Flag(facility);
        var updatedMax = Math.Max(0, port.MaximumIntegrity);
        port.Integrity = Math.Clamp(updatedMax - damage, 0, updatedMax);

        var portState = port.Processing;
        if (facility == Facility.Shipyard)
            portState.DrydockReadiness = Math.Max(portState.DrydockReadiness, 0.65f);
        else if (facility == Facility.Refinery)
            portState.ThermalLoad = Math.Max(portState.ThermalLoad, 0.20f);
        else if (isNewPort)
            portState.IndustrialWear = 0f;

        return ActionResult.Accept($"{spec.Name} online at {Catalog.Sector(at).Name}.");
    }

    private ActionResult UpgradePort(SectorId id)
    {
        if (!Valid(id) || At(id).Port is not { Owner: Banner.Freehold } port)
            return ActionResult.Reject("Select a Freehold station.");

        var result = ExpandPort(id, port);
        if (result.Ok)
        {
            State.Progress.PortUpgrades++;
            return result;
        }

        if (port.Level < MaxPortLevel &&
            port.Integrity > 0 &&
            (port.MaximumIntegrity <= 0 || port.Integrity * 4 >= port.MaximumIntegrity) &&
            Flagship.Sector == id)
        {
            var cost = UpgradeCost(port.Level);
            var price = UpgradePrice(port.Level);
            if (Of(Banner.Freehold).Credits >= price &&
                !port.Stock.Covers(cost) &&
                (port.Stock + Flagship.Cargo).Covers(cost))
            {
                return ActionResult.Reject($"Transfer expansion materials ({cost.Alloy} alloy, {cost.Cells} cells) into station stock.");
            }
        }

        return result;
    }

    private ActionResult ExpandPort(SectorId at, Port port)
    {
        if (port.Level >= MaxPortLevel) return ActionResult.Reject("Station is level III.");
        if (port.Integrity <= 0 || (port.MaximumIntegrity > 0 && port.Integrity * 4 < port.MaximumIntegrity))
            return ActionResult.Reject("Stabilize hull integrity above 25% before expanding.");

        var currentLevel = Math.Max(1, port.Level);
        var cost = UpgradeCost(currentLevel);
        var price = UpgradePrice(currentLevel);
        var account = Of(port.Owner);
        if (!port.Stock.Covers(cost) || account.Credits < price)
        {
            var shortAlloy = Math.Max(0, cost.Alloy - port.Stock.Alloy);
            var shortCells = Math.Max(0, cost.Cells - port.Stock.Cells);
            var shortCredits = Math.Max(0, price - account.Credits);
            return ActionResult.Reject(
                $"Expansion needs {cost.Alloy} alloy, {cost.Cells} cells and {price} cr (short {shortAlloy} alloy, {shortCells} cells, {shortCredits} cr).");
        }

        account.Credits -= price;
        port.Funds = SafeAdd(port.Funds, price);
        port.Stock -= cost;
        RecordDepotUse(port, cost);
        RecordEconomy(EconomyEntryKind.Construction, at, port.Owner, EconomyAccount.Faction, EconomyAccount.Exchange, price);
        RecordEconomy(EconomyEntryKind.Construction, at, port.Owner, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Alloy, units: cost.Alloy);
        RecordEconomy(EconomyEntryKind.Construction, at, port.Owner, EconomyAccount.Depot, EconomyAccount.Consumed,
            material: Material.Cells, units: cost.Cells);
        var prevIntegrity = Math.Max(0, port.Integrity);
        port.Level = currentLevel + 1;
        port.FrameOrigin = null;
        var maxIntegrity = Math.Max(0, port.MaximumIntegrity);
        port.Integrity = maxIntegrity > 0 ? Math.Clamp(prevIntegrity + 50, 0, maxIntegrity) : prevIntegrity + 50;

        // Structural refit cleans industrial wear, eases thermal load, and upgrades service bays.
        var state = port.Processing;
        state.IndustrialWear = Math.Max(0f, state.IndustrialWear - 0.25f);
        state.ThermalLoad = Math.Max(0f, state.ThermalLoad - 0.15f);
        if (state.ThermalLoad <= ThermalThrottleOff) state.ThermalThrottled = false;
        if (port.Has(Facility.Shipyard))
            state.DrydockReadiness = Math.Min(1f, state.DrydockReadiness + 0.20f);

        return ActionResult.Accept($"Station expanded to level {port.Level}.");
    }

    private void OperatePort(Sector sector, long clock)
    {
        if (sector.Port is not { } port) return;

        var portState = port.Processing;
        var sectorState = sector.Jurisdiction;
        var dt = AdvanceClock(ref portState.LastOperateClock, clock);
        if (dt == 0) return;

        // Seed phase offsets lazily on first simulation tick so stations stagger deterministically.
        if (portState.ExchangeCycles == 0 && portState.ExchangeWork == 0f && portState.MaintenanceWork == 0f && portState.RepairWork == 0f)
        {
            portState.ExchangeWork = PositiveMod(clock - sector.Id.Value, 6) / 6f;
            portState.RepairWork = PositiveMod(clock - sector.Id.Value, 9) / 9f;
            portState.MaintenanceWork = PositiveMod(clock, 20) / 20f;
            if (port.Has(Facility.Shipyard) && port.MaintenancePaid > 0)
                portState.DrydockReadiness = 0.75f;
        }

        var level = Math.Max(1, port.Level);
        var hullRatio = ComputeHullRatio(port);
        var underFire = sector.HostileSeconds > 0;
        var relayOnline = port.Has(Facility.Relay) && port.SupplySeconds > 0 && port.Integrity > 0;

        UpdateCivicConfidence(sectorState, level, hullRatio, underFire, relayOnline, dt);
        OperateFacilityUpkeep(sector.Id, port, portState, level, dt);
        OperateShipyardMaintenance(sector.Id, port, portState, dt);
        OperateRefinery(sector.Id, port, portState, level, hullRatio, underFire, relayOnline, dt);
        OperateSensorLine(sector.Id, port, portState, level, relayOnline, underFire, dt);
        OperateExchange(sector, port, portState, sectorState, level, underFire, dt);
        OperateHullRepairs(port, portState, level, underFire, dt);
        OperateYardBuild(sector, port, dt);
    }

    private void OperateShipyardMaintenance(SectorId at, Port port, PortProcessing state, int dt)
    {
        if (!port.Has(Facility.Shipyard) || port.Integrity <= 0)
        {
            state.DrydockReadiness = Math.Max(0f, state.DrydockReadiness - 0.02f * dt);
            return;
        }

        state.MaintenanceWork = Math.Min(2f, state.MaintenanceWork + (dt / 20f));
        var upkeepFactor = UpkeepOutputFactor(port, state, Facility.Shipyard);
        while (state.MaintenanceWork >= 1f)
        {
            state.MaintenanceWork -= 1f;
            if (port.Stock.Cells > 3 && port.Stock.Silica > 1 &&
                DepotSpendable(port, Material.Cells, PortSupplyPriority.Survival) > 0 &&
                DepotSpendable(port, Material.Silica, PortSupplyPriority.Survival) > 0)
            {
                port.Stock = port.Stock.Add(Material.Cells, -1).Add(Material.Silica, -1);
                RecordDepotUse(port, new(Silica: 1, Cells: 1));
                RecordEconomy(EconomyEntryKind.StationUpkeep, at, port.Owner, EconomyAccount.Depot,
                    EconomyAccount.Consumed, material: Material.Cells, units: 1);
                RecordEconomy(EconomyEntryKind.StationUpkeep, at, port.Owner, EconomyAccount.Depot,
                    EconomyAccount.Consumed, material: Material.Silica, units: 1);
                port.MaintenancePaid++;
                state.DrydockReadiness = Math.Min(1f, state.DrydockReadiness + 0.35f * upkeepFactor);
                state.IndustrialWear = Math.Max(0f, state.IndustrialWear - 0.12f * upkeepFactor);
            }
            else
            {
                state.DrydockReadiness = Math.Max(0f, state.DrydockReadiness - 0.25f);
            }
        }
    }

    private void OperateRefinery(
        SectorId at,
        Port port,
        PortProcessing state,
        int level,
        float hullRatio,
        bool underFire,
        bool relayOnline,
        int dt)
    {
        if (!port.Has(Facility.Refinery))
        {
            state.ThermalLoad = Math.Max(0f, state.ThermalLoad - 0.06f * dt);
            if (state.ThermalLoad <= ThermalThrottleOff) state.ThermalThrottled = false;
            return;
        }

        // Disabled hull halts smelting while radiators bleed residual heat.
        if (port.Integrity <= 0)
        {
            state.ThermalLoad = Math.Max(0f, state.ThermalLoad - 0.08f * dt);
            if (state.ThermalLoad <= ThermalThrottleOff) state.ThermalThrottled = false;
            return;
        }

        var cap = ProductCap(port);
        var alloyStock = port.Stock.Alloy;
        if (alloyStock < 0) alloyStock = 0;
        var cellsStock = port.Stock.Cells;
        if (cellsStock < 0) cellsStock = 0;
        var oreSpend = DepotSpendable(port, Material.Ore, PortSupplyPriority.Industry);
        var iceSpend = DepotSpendable(port, Material.Ice, PortSupplyPriority.Industry);
        var canSmeltAlloy = oreSpend >= 2 && alloyStock < cap;
        var canSmeltCells = iceSpend >= 2 && cellsStock < cap;
        var activeLines = (canSmeltAlloy ? 1 : 0) + (canSmeltCells ? 1 : 0);

        // Smooth nonlinear degradation below 75% hull integrity; avoids abrupt binary cliff.
        var hullEff = hullRatio >= 0.75f
            ? 1f
            : 0.25f + 0.75f * (hullRatio / 0.75f) * (hullRatio / 0.75f);

        // Furnace thermal curve: cold warm-up -> resonant peak band -> heat stress -> hysteresis throttle.
        float thermalEff;
        if (state.ThermalThrottled)
        {
            thermalEff = 0.45f;
        }
        else if (state.ThermalLoad < OptimalThermalLow)
        {
            thermalEff = 0.72f + 0.28f * (state.ThermalLoad / OptimalThermalLow);
        }
        else if (state.ThermalLoad <= OptimalThermalHigh)
        {
            var delta = (state.ThermalLoad - OptimalThermalPeak) / 0.20f;
            thermalEff = 1.15f - 0.15f * Math.Min(1f, delta * delta);
        }
        else
        {
            var overheatFrac = (state.ThermalLoad - OptimalThermalHigh) / (ThermalThrottleOn - OptimalThermalHigh);
            thermalEff = 1f - 0.20f * Math.Clamp(overheatFrac, 0f, 1f);
        }

        var wearEff = 1f - 0.35f * state.IndustrialWear;
        var gridEff = relayOnline ? 1.10f : 1f;
        var combatEff = underFire ? 0.68f : 1f;
        // Single active line redirects unused bus power for +25% throughput.
        var focusBoost = activeLines == 1 ? 1.25f : 1f;
        var upkeepFactor = UpkeepOutputFactor(port, state, Facility.Refinery);
        if (port.Owner == Banner.Freehold) upkeepFactor *= OfficerRefineryMultiplier(at);
        if (IndustrialHubActive(at, port, relayOnline, underFire))
            upkeepFactor /= Catalog.IndustrialHubBatchTime;
        var baseRate = 0.25f * level * hullEff * thermalEff * wearEff * gridEff * combatEff * focusBoost * upkeepFactor;

        var smeltedThisStep = 0;
        if (canSmeltAlloy)
        {
            var backpressure = StorageBackpressure(alloyStock, cap);
            var work = Math.Min(2f, state.AlloyWork + baseRate * backpressure * dt);
            while (work >= 1f && oreSpend >= 2 && alloyStock < cap)
            {
                Refine(at, port, Material.Ore, 2, Material.Alloy);
                work -= 1f;
                oreSpend -= 2;
                alloyStock++;
                smeltedThisStep++;
            }
            state.AlloyWork = work;
        }
        else
        {
            state.AlloyWork = Math.Min(state.AlloyWork, 0.5f);
        }

        if (canSmeltCells)
        {
            var backpressure = StorageBackpressure(cellsStock, cap);
            var work = Math.Min(2f, state.CellsWork + baseRate * backpressure * dt);
            while (work >= 1f && iceSpend >= 2 && cellsStock < cap)
            {
                Refine(at, port, Material.Ice, 2, Material.Cells);
                work -= 1f;
                iceSpend -= 2;
                cellsStock++;
                smeltedThisStep++;
            }
            state.CellsWork = work;
        }
        else
        {
            state.CellsWork = Math.Min(state.CellsWork, 0.5f);
        }

        // Coupled thermal balance: active heat scales with wear & combat; radiators scale with temperature & shipyard coolant.
        var heatGain = activeLines == 0
            ? 0f
            : (0.032f + 0.018f * activeLines)
              * (1f + 0.45f * state.IndustrialWear)
              * (underFire ? 1.25f : 1f)
              * (state.ThermalThrottled ? 0.45f : 1f);
        var cooling = (state.ThermalThrottled ? 0.075f : 0.048f)
                      + 0.035f * state.ThermalLoad
                      + 0.012f * state.DrydockReadiness;

        state.ThermalLoad = Math.Clamp(state.ThermalLoad + (heatGain - cooling) * dt, 0f, 1f);
        if (!state.ThermalThrottled && state.ThermalLoad >= ThermalThrottleOn)
            state.ThermalThrottled = true;
        else if (state.ThermalThrottled && state.ThermalLoad <= ThermalThrottleOff)
            state.ThermalThrottled = false;

        // Industrial wear increases with smelting and combat vibration; cleared by idle crew & shipyard servicing.
        var wearDelta = smeltedThisStep * (relayOnline ? 0.0040f : 0.0048f)
                        + (underFire ? 0.0025f * dt : 0f)
                        - (activeLines == 0 ? 0.0025f : 0.0008f) * dt
                        - 0.009f * state.DrydockReadiness * dt;
        state.IndustrialWear = Math.Clamp(state.IndustrialWear + wearDelta, 0f, 1f);
    }

    private void OperateExchange(
        Sector sector,
        Port port,
        PortProcessing portState,
        SectorJurisdiction sectorState,
        int level,
        bool underFire,
        int dt)
    {
        if (!port.Has(Facility.Exchange) || port.Integrity <= 0) return;

        portState.ExchangeWork = Math.Min(2f, portState.ExchangeWork + (dt / 6f));
        while (portState.ExchangeWork >= 1f)
        {
            portState.ExchangeWork -= 1f;
            portState.ExchangeCycles++;

            // Dynamic market cap grows modestly with station tier while respecting MarketIntake bounds.
            var marketTarget = 20 + level * 3;
            foreach (var material in Catalog.Materials)
            {
                var reserve = ExchangeReserve(port, material, underFire);

                var currentMarket = Math.Max(0, port.MarketStock[material]);
                if (currentMarket >= marketTarget) continue;

                var surplus = Math.Max(0, port.Stock[material] - reserve);
                // Deadband prevents 1-unit churn around strategic reserve unless market stall is empty.
                if (surplus == 0 || (surplus == 1 && currentMarket > 0)) continue;

                var intakeRoom = Math.Max(0, MarketIntake(sector.Id, material));
                var depthRoom = marketTarget - currentMarket;
                var listing = Math.Min(Math.Min(3 + level, Math.Min(intakeRoom, depthRoom)), surplus);
                if (listing <= 0) continue;

                port.Stock = port.Stock.Add(material, -listing);
                port.MarketStock = port.MarketStock.Add(material, listing);
                RecordStockFlow(port, material, StockPool.Depot, -listing);
                RecordStockFlow(port, material, StockPool.Exchange, listing);
            }

            var confidence = sectorState.CivicConfidence;
            var oreRate = ScaleDemand(2 + level, confidence, minFloor: 1);
            var iceRate = ScaleDemand(1 + level, confidence, minFloor: 1);
            var silicaRate = ScaleDemand(1 + level, confidence, minFloor: underFire ? 0 : 1);

            ConsumeCivilian(sector, port, Material.Ore, oreRate);
            ConsumeCivilian(sector, port, Material.Silica, silicaRate);
            ConsumeCivilian(sector, port, Material.Ice, iceRate);

            // Non-essential relics and industrial alloy demand pauses during active hostile fire.
            if (!underFire)
            {
                var relicRate = confidence >= 1.12f ? 2 : 1;
                ConsumeCivilian(sector, port, Material.Relics, relicRate);
                if ((portState.ExchangeCycles & 1) == 0)
                {
                    var alloyRate = ScaleDemand(level, confidence, minFloor: 1);
                    ConsumeCivilian(sector, port, Material.Alloy, alloyRate);
                }
            }
        }
    }

    private void OperateHullRepairs(
        Port port,
        PortProcessing state,
        int level,
        bool underFire,
        int dt)
    {
        var missing = port.MaximumIntegrity - port.Integrity;
        if (missing <= 0)
        {
            state.RepairWork = 0f;
            return;
        }

        // Disabled stations cannot self-repair while actively under fire.
        if (port.Integrity <= 0 && underFire) return;

        var speedFactor = (1f + 0.12f * (level - 1) + 0.35f * state.DrydockReadiness)
                          * (underFire ? 0.50f : 1f)
                          * (port.Integrity <= 0 ? 0.40f : 1f)
                          * UpkeepOutputFactor(port, state, Facility.Shipyard);
        state.RepairWork = Math.Min(2f, state.RepairWork + (dt / 9f) * speedFactor);

        while (state.RepairWork >= 1f && port.Integrity < port.MaximumIntegrity)
        {
            if (DepotSpendable(port, Material.Alloy, PortSupplyPriority.Survival) <= 0)
            {
                state.RepairWork = 0.99f;
                break;
            }

            missing = port.MaximumIntegrity - port.Integrity;
            // Conserve scarce alloy rather than spending a full ingot on minor hull scratches.
            if (port.Stock.Alloy <= 3 && missing < 10 && port.Integrity * 2 >= port.MaximumIntegrity)
            {
                state.RepairWork = 0.99f;
                break;
            }

            state.RepairWork -= 1f;
            var repairYield = underFire
                ? 14
                : (state.DrydockReadiness >= 0.50f ? 24 : 20);

            port.Stock = port.Stock.Add(Material.Alloy, -1);
            RecordStockFlow(port, Material.Alloy, StockPool.Depot, -1);
            port.Integrity = Math.Min(port.MaximumIntegrity, port.Integrity + repairYield);
            state.IndustrialWear = Math.Max(0f, state.IndustrialWear - 0.03f);
            state.ThermalLoad = Math.Max(0f, state.ThermalLoad - 0.02f);
        }
    }

    private void Refine(SectorId at, Port port, Material raw, int quantity, Material product)
    {
        if (quantity <= 0) return;
        port.Stock = port.Stock.Add(raw, -quantity).Add(product, 1);
        RecordStockFlow(port, raw, StockPool.Depot, -quantity);
        RecordEconomy(EconomyEntryKind.FeedstockConsumed, at, port.Owner, EconomyAccount.Depot, EconomyAccount.Industry,
            material: raw, units: quantity);
        RecordEconomy(EconomyEntryKind.ProductMade, at, port.Owner, EconomyAccount.Industry, EconomyAccount.Depot,
            material: product, units: 1);
        port.IndustrialCycles++;
        port.Processing.LastRefinedAt = State.Tick;
        if (port.Owner == Banner.Freehold)
        {
            State.Progress.Smelted++;
            if (State.Governance is { Officers.Count: > 0 })
                CreditStationChiefTask(at, OfficerTask.Refinery, $"refinery:{at.Value}:{port.IndustrialCycles}",
                    1, $"Refined {MaterialName(raw)} into {MaterialName(product)}");
            if (port.Specialization == HubSpecialization.Industrial && port.Has(Facility.Relay) &&
                port.SupplySeconds > 0 && port.Integrity > 0 && !IsCorridorContested(at))
            {
                port.HubEvidence = Math.Min(100000, port.HubEvidence + 1);
                ConsumeSettlementFactForBranch(Branch.Industry, 1, $"Hub batch {Catalog.Sector(at).Name}");
            }
        }
        EmitFact(SettlementFactKind.RefineryBatch, $"refinery:{at.Value}",
            $"refinery:{at.Value}:{port.IndustrialCycles}:{product}",
            actor: port.Owner.ToString(), receiver: at.Value.ToString(), beneficiary: port.Owner,
            quantity: 1, cost: quantity, origin: at, destination: at, material: product,
            detail: $"feedstock={raw}:{quantity}");
    }

    private void ConsumeCivilian(Sector sector, Port port, Material material, int rate)
    {
        if (rate <= 0 || sector.CivilianSpend <= 0) return;
        var available = Math.Max(0, port.MarketStock[material]);
        var maxQuantity = Math.Min(available, rate);
        if (maxQuantity <= 0) return;

        // Enforce strict financial conservation: never transfer goods for less than their market cost.
        var quantity = 0;
        var value = 0;
        for (var q = maxQuantity; q >= 1; q--)
        {
            var cost = Cost(port, material, q, false);
            if (cost > 0 && cost <= sector.CivilianSpend && (long)port.Funds + cost <= int.MaxValue)
            {
                quantity = q;
                value = cost;
                break;
            }
        }

        if (quantity == 0) return;

        sector.CivilianSpend -= value;
        port.Funds = SafeAdd(port.Funds, value);
        port.MarketStock = port.MarketStock.Add(material, -quantity);
        RecordStockFlow(port, material, StockPool.Exchange, -quantity);
        RecordEconomy(EconomyEntryKind.CivilianDemand, sector.Id, port.Owner, EconomyAccount.Civilian, EconomyAccount.Exchange,
            value);
        RecordEconomy(EconomyEntryKind.CivilianDemand, sector.Id, port.Owner, EconomyAccount.Exchange, EconomyAccount.Consumed,
            material: material, units: quantity);
    }

    public bool Supplied(SectorId id) =>
        Valid(id) && At(id).Port is { SupplySeconds: > 0, Integrity: > 0 } port && port.Has(Facility.Relay);

    public bool HasUncontestedSupply(SectorId id) => Supplied(id) && At(id).HostileSeconds == 0 && !IsCorridorContested(id);

    private void ResolveClaim(Sector sector, long clock)
    {
        var sectorState = sector.Jurisdiction;
        if (sector.Port is not { } port || !port.Has(Facility.Relay))
        {
            sector.Controller = null;
            sector.ControlSeconds = 0;
            sectorState.ControlAccumulator = 0f;
            sectorState.JammingPressure = 0f;
            sectorState.LastPortOwner = null;
            return;
        }

        if (sectorState.LastPortOwner != port.Owner)
        {
            sectorState.ControlAccumulator = 0f;
            sectorState.LastPortOwner = port.Owner;
        }

        var portState = port.Processing;
        var dt = AdvanceClock(ref portState.LastClaimClock, clock);
        if (dt == 0) return;

        var level = Math.Max(1, port.Level);
        var hullRatio = ComputeHullRatio(port);

        var stressed = RelayStressActive(sector.Id);
        if (port.SupplySeconds > 0)
        {
            portState.RelayStressDrain = stressed ? portState.RelayStressDrain + 0.5f * dt : 0f;
            var stressDrain = (int)portState.RelayStressDrain;
            portState.RelayStressDrain -= stressDrain;
            port.SupplySeconds = Math.Max(0, port.SupplySeconds - dt - stressDrain);
        }
        else portState.RelayStressDrain = 0f;

        // Damaged relays leak capacitor charge; healthy relays cycle cells on schedule or low-charge hysteresis.
        if (port.Integrity > 0)
        {
            if (hullRatio < 0.50f && port.SupplySeconds > 0)
            {
                portState.RelayCapacitorLeak += (0.50f - hullRatio) * 0.45f * dt;
                if (portState.RelayCapacitorLeak >= 1f)
                {
                    var extraDrain = (int)MathF.Truncate(portState.RelayCapacitorLeak);
                    portState.RelayCapacitorLeak -= extraDrain;
                    port.SupplySeconds = Math.Max(0, port.SupplySeconds - extraDrain);
                }
            }
            else
            {
                portState.RelayCapacitorLeak = 0f;
            }

            if (portState.RelayRechargeCooldown > 0)
                portState.RelayRechargeCooldown = Math.Max(0, portState.RelayRechargeCooldown - dt);

            var scheduledCycle = PositiveMod(clock, 16) == PositiveMod(sector.Id.Value, 16) && port.SupplySeconds <= 6;
            var lowChargeTrigger = port.SupplySeconds <= 2 && portState.RelayRechargeCooldown == 0;
            if (DepotSpendable(port, Material.Cells, PortSupplyPriority.Survival) > 0 && (scheduledCycle || lowChargeTrigger))
            {
                port.Stock = port.Stock.Add(Material.Cells, -1);
                WitnessRelayRecharge(sector, port);
                RecordStockFlow(port, Material.Cells, StockPool.Depot, -1);
                var chargeSeconds = hullRatio >= 0.60f
                    ? 18 + Math.Min(2, level - 1)
                    : (int)MathF.Round(12f + 6f * (hullRatio / 0.60f));
                port.SupplySeconds = Math.Max(port.SupplySeconds, chargeSeconds);
                RecordEconomy(EconomyEntryKind.FeedstockConsumed, sector.Id, port.Owner, EconomyAccount.Depot, EconomyAccount.Consumed,
                    material: Material.Cells, units: 1);
                portState.RelayRechargeCooldown = stressed ? 8 : 12;
            }
        }
        else
        {
            portState.RelayCapacitorLeak = 0f;
        }

        // Starter relays retain a short commissioning reserve while intact.
        if (clock < 16 && sector.Controller == port.Owner && port.Integrity > 0)
            port.SupplySeconds = Math.Max(4, port.SupplySeconds);

        var contested = sector.HostileSeconds > 0 || IsCorridorContested(sector.Id);
        var relayOnline = port.SupplySeconds > 0 && port.Integrity > 0;

        // A completed claim survives a bounded supply outage: disabled or
        // isolated relays keep eligibility for the supply grace period while
        // their owner can repair or resupply. A restored relay resets grace and
        // begins a new sole-eligibility hold.
        var supplyGrace = Campaign.ClaimSupplyGraceSeconds;
        var sustaining = sector.Controller == port.Owner && sector.Controller is not null;
        var supplyOutage = sustaining && !relayOnline;
        if (supplyOutage)
            sectorState.SupplyGraceSeconds = Math.Min(supplyGrace + 1,
                sectorState.SupplyGraceSeconds + Math.Max(1, (int)MathF.Round(dt)));
        else sectorState.SupplyGraceSeconds = 0;
        if (sustaining && relayOnline && !contested)
            sectorState.SoleHoldSeconds = Math.Min(3600, sectorState.SoleHoldSeconds + Math.Max(1, (int)MathF.Floor(dt)));
        else if (!sustaining || contested) sectorState.SoleHoldSeconds = 0;
        var withinGrace = supplyOutage && sectorState.SupplyGraceSeconds <= supplyGrace;

        // Jamming pressure ramps under sustained hostile activity and clears with inertia afterward.
        sectorState.JammingPressure = contested
            ? Math.Min(1f, sectorState.JammingPressure + 0.18f * dt)
            : Math.Max(0f, sectorState.JammingPressure - 0.14f * dt);

        float controlRate;
        if (relayOnline && !contested)
        {
            var signalStrength = 0.75f + 0.25f * hullRatio + 0.08f * (level - 1);
            controlRate = signalStrength * (1f - 0.45f * sectorState.JammingPressure);
        }
        else if (contested && !relayOnline)
        {
            controlRate = withinGrace ? 0f : -1.45f;
        }
        else if (contested)
        {
            // Higher-tier powered relays resist brief skirmish blips before losing signal lock.
            controlRate = -(0.65f + 0.45f * sectorState.JammingPressure) / (1f + 0.10f * (level - 1));
        }
        else if (withinGrace)
        {
            // Within the grace window the claim holds while the relay is dead or starved.
            controlRate = 0f;
        }
        else
        {
            controlRate = port.Integrity <= 0 ? -1.25f : -1.0f;
        }

        sectorState.ControlAccumulator = Math.Clamp(sectorState.ControlAccumulator + controlRate * dt, -4f, 4f);
        var wholeDelta = (int)MathF.Truncate(sectorState.ControlAccumulator);
        if (wholeDelta != 0)
        {
            sectorState.ControlAccumulator -= wholeDelta;
            sector.ControlSeconds = Math.Clamp(sector.ControlSeconds + wholeDelta, 0, MaximumClaimStrength);
        }

        // Prevent accumulator windup at clamp boundaries.
        if ((sector.ControlSeconds == 0 && sectorState.ControlAccumulator < 0f) ||
            (sector.ControlSeconds == MaximumClaimStrength && sectorState.ControlAccumulator > 0f))
        {
            sectorState.ControlAccumulator = 0f;
        }

        var previousController = sector.Controller;
        if (sector.ControlSeconds == 0)
        {
            sector.Controller = null;
            if (previousController == Banner.Freehold)
            {
                var cause = port.Integrity <= 0
                    ? "station hull disabled"
                    : contested && port.SupplySeconds <= 0
                        ? "hostile jamming and depleted relay cells"
                        : contested
                            ? "sustained hostile jamming"
                            : "depleted relay fuel cells";
                Report($"Freehold relay claim lost at {Catalog.Sector(sector.Id).Name} ({cause}).", NoticeKind.Claim);
            }
        }

        if (sector.ControlSeconds < ClaimThresholdSeconds || sector.Controller == port.Owner) return;

        sector.Controller = port.Owner;
        if (port.Owner == Banner.Freehold)
        {
            State.Progress.Charters++;
            Report($"Relay recognizes the Freehold claim at {Catalog.Sector(sector.Id).Name}.", NoticeKind.Claim);
            if (sector.Id == Flagship.Sector) Emit(NoticeKind.Claim, Vector2.Zero, default, port.Owner);
        }
        else
        {
            Of(port.Owner).Expansion++;
        }
    }

    private static void UpdateCivicConfidence(
        SectorJurisdiction state,
        int level,
        float hullRatio,
        bool underFire,
        bool relayOnline,
        int dt)
    {
        var target = 0.85f
                     + (relayOnline ? 0.20f : 0f)
                     + 0.08f * (level - 1)
                     - (underFire ? 0.50f : 0f)
                     - 0.35f * (1f - hullRatio);
        target = Math.Clamp(target, 0.15f, 1.25f);

        // Asymmetric economic inertia: merchant confidence collapses fast under fire and recovers gradually.
        var blend = target < state.CivicConfidence ? 0.08f : 0.025f;
        var step = Math.Min(1f, blend * dt);
        state.CivicConfidence = Math.Clamp(state.CivicConfidence + (target - state.CivicConfidence) * step, 0.15f, 1.25f);
    }

    private static int AdvanceClock(ref long lastClock, long clock)
    {
        if (lastClock == long.MinValue || clock < lastClock)
        {
            lastClock = clock;
            return 1;
        }
        if (clock == lastClock) return 1;
        var delta = clock - lastClock;
        lastClock = clock;
        return delta > 16 ? 16 : (int)delta;
    }

    private static float ComputeHullRatio(Port port)
    {
        if (port.Integrity <= 0) return 0f;
        if (port.MaximumIntegrity <= 0) return 1f;
        return Math.Clamp((float)port.Integrity / port.MaximumIntegrity, 0f, 1f);
    }

    private static float StorageBackpressure(int stock, int cap)
    {
        if (cap <= 0 || stock >= cap) return 0f;
        var fill = (float)stock / cap;
        if (fill <= 0.75f) return 1f;
        return 1f - 0.55f * ((fill - 0.75f) / 0.25f);
    }

    private static int ProductCap(Port port) => 105 + Math.Max(1, port.Level) * 20;

    private static int ScaleDemand(int baseRate, float confidence, int minFloor)
    {
        if (baseRate <= 0) return 0;
        var scaled = (int)MathF.Round(baseRate * confidence);
        return Math.Max(minFloor, scaled);
    }

    private static int PositiveMod(long value, int modulus)
    {
        var rem = (int)(value % modulus);
        return rem < 0 ? rem + modulus : rem;
    }

    private static int SafeAdd(int a, int b)
    {
        var sum = (long)a + b;
        if (sum >= int.MaxValue) return int.MaxValue;
        if (sum <= 0) return 0;
        return (int)sum;
    }

}
