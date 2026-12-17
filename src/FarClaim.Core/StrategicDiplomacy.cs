namespace FarClaim.Core;

public sealed class ExchangeLimitOrder
{
    public int Id { get; set; }
    public SectorId Sector { get; set; }
    public Material Material { get; set; }
    public bool IsBuy { get; set; }
    public int LimitPrice { get; set; }
    public int UnitsRemaining { get; set; }
}

public sealed partial class StrategicDiplomacyState
{
    public int[] WarExhaustion { get; set; } = new int[4];
    public long[] TruceUntilTick { get; set; } = new long[4];
    public Dictionary<int, int> VassalTributePercent { get; set; } = [];
    public Dictionary<int, int> CommercialInfluence { get; set; } = [];
    public Dictionary<int, float> RaiderHeat { get; set; } = [];
    public int NextLimitOrderId { get; set; }
    public List<ExchangeLimitOrder> LimitOrders { get; set; } = [];
    public Dictionary<string, List<int>> PriceHistory { get; set; } = [];
    public List<int> MoonDrillSectors { get; set; } = [];
}

public sealed partial class Campaign
{
    public const long StatusQuoTruceTicks = 180L * TicksPerSecond;
    public const int MoonDrillCost = 320;

    public StrategicDiplomacyState Strategic => State.Strategic ??= new();

    public IReadOnlyList<int> GetPriceHistory(SectorId sector, Material material)
    {
        var key = $"{sector.Value}:{(int)material}";
        return State.Strategic is not null && State.Strategic.PriceHistory.TryGetValue(key, out var list) ? list : [];
    }

    public float GetSectorRaiderHeat(SectorId sector) =>
        State.Strategic is not null && State.Strategic.RaiderHeat.TryGetValue(sector.Value, out var heat) ? heat : 0f;

    public int GetCommercialInfluence(SectorId sector) =>
        State.Strategic is not null && State.Strategic.CommercialInfluence.TryGetValue(sector.Value, out var inf) ? inf : 0;

    private Relations? FindFreeholdRelation(Banner target) =>
        State.Diplomacy.Find(r => (r.A == Banner.Freehold && r.B == target) || (r.A == target && r.B == Banner.Freehold));

    private ActionResult ForceStatusQuoPeace(EnforceStatusQuo cmd)
    {
        if (cmd.Target == Banner.Freehold || !Enum.IsDefined(cmd.Target))
            return ActionResult.Reject("Select a foreign banner.");
        if (Between(Banner.Freehold, cmd.Target) != Relation.War)
            return ActionResult.Reject($"Freehold is not at war with {Catalog.Faction(cmd.Target).Name}.");
        var strat = Strategic;
        if (strat.WarExhaustion[(int)cmd.Target] < 100)
            return ActionResult.Reject($"{Catalog.Faction(cmd.Target).Name} War Exhaustion must reach 100% (currently {strat.WarExhaustion[(int)cmd.Target]}%).");

        ConcludeStatusQuo(cmd.Target);
        return ActionResult.Accept($"Enforced Status Quo peace with {Catalog.Faction(cmd.Target).Name} (180s truce).");
    }

    private void ConcludeStatusQuo(Banner rival)
    {
        if (FindFreeholdRelation(rival) is { } pair)
        {
            pair.Status = Relation.Neutral;
            pair.ChangedAt = State.Tick;
        }
        var strategy = Strategic;
        strategy.WarExhaustion[(int)rival] = 0;
        strategy.TruceUntilTick[(int)rival] = State.Tick + StatusQuoTruceTicks;
        strategy.WarWarnings.Remove(rival);
        strategy.BorderAims.Remove(rival);
    }

    private ActionResult EstablishVassalage(OfferVassalage cmd)
    {
        if (cmd.Target == Banner.Freehold || !Enum.IsDefined(cmd.Target))
            return ActionResult.Reject("Select a foreign banner.");
        if (cmd.TributePercent < 10 || cmd.TributePercent > 25)
            return ActionResult.Reject("Tribute must be between 10% and 25%.");
        var strat = Strategic;
        if (strat.VassalTributePercent.ContainsKey((int)cmd.Target)) return ActionResult.Reject("A subcontractor pact is already active.");
        var exhausted = strat.WarExhaustion[(int)cmd.Target] >= 80;
        var trading = Between(Banner.Freehold, cmd.Target) == Relation.Trade;
        if (!exhausted && !trading)
            return ActionResult.Reject("Vassalage requires Trade posture or >= 80% rival War Exhaustion.");

        if (FindFreeholdRelation(cmd.Target) is { } pair)
        {
            pair.Status = Relation.Trade;
            pair.ChangedAt = State.Tick;
        }
        strat.VassalTributePercent[(int)cmd.Target] = cmd.TributePercent;
        strat.WarExhaustion[(int)cmd.Target] = 0;
        strat.TruceUntilTick[(int)cmd.Target] = State.Tick + StatusQuoTruceTicks;
        return ActionResult.Accept($"{Catalog.Faction(cmd.Target).Name} signed a Subcontractor Vassal pact ({cmd.TributePercent}% tribute).");
    }

    private ActionResult AttemptCommercialFlip(TriggerCommercialFlip cmd)
    {
        if (!Valid(cmd.Sector) || IsDeadspace(cmd.Sector) || At(cmd.Sector).Port is not { } port || port.Owner == Banner.Freehold)
            return ActionResult.Reject("Select a foreign outpost.");
        var inf = GetCommercialInfluence(cmd.Sector);
        if (inf < 100)
            return ActionResult.Reject($"Commercial Influence must reach 100 to flip {Catalog.Sector(cmd.Sector).Name} (currently {inf}/100).");

        if (Hostile(Banner.Freehold, port.Owner) || At(cmd.Sector).HostileSeconds > 0)
            return ActionResult.Reject("Active hostilities prevent the port acquisition.");
        Capture(At(cmd.Sector), port, Banner.Freehold, commercial: true);
        Strategic.CommercialInfluence[cmd.Sector.Value] = 0;
        return ActionResult.Accept($"{Catalog.Sector(cmd.Sector).Name} peacefully flipped to Freehold via Commercial Influence!");
    }

    private ActionResult RegisterLimitOrder(PlaceLimitOrder cmd)
    {
        if (!Valid(cmd.Sector) || At(cmd.Sector).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port ||
            !port.Has(Facility.Exchange))
            return ActionResult.Reject("Select a working Freehold exchange. Limit orders settle against its depot.");
        if (!Enum.IsDefined(cmd.Material) || cmd.Units < 1 || cmd.Units > 200 || cmd.LimitPrice < 1)
            return ActionResult.Reject("Select a material and enter 1–200 t at a positive limit price.");

        var strat = Strategic;
        if (strat.LimitOrders.Count >= 64 || strat.NextLimitOrderId == int.MaxValue)
            return ActionResult.Reject("The limit order registry is full.");
        var order = new ExchangeLimitOrder
        {
            Id = ++strat.NextLimitOrderId,
            Sector = cmd.Sector,
            Material = cmd.Material,
            IsBuy = cmd.IsBuy,
            LimitPrice = cmd.LimitPrice,
            UnitsRemaining = cmd.Units
        };
        strat.LimitOrders.Add(order);
        return ActionResult.Accept($"Placed standing {(cmd.IsBuy ? "BUY" : "SELL")} limit order for {cmd.Units} t {cmd.Material} @ {cmd.LimitPrice} cr.");
    }

    private ActionResult BuildMoonDrill(InstallMoonDrill cmd)
    {
        if (!Valid(cmd.Sector) || At(cmd.Sector).Port is not { Owner: Banner.Freehold } port || !port.Has(Facility.Relay))
            return ActionResult.Reject("Select an owned Freehold sector with a Relay.");
        var strat = Strategic;
        if (strat.MoonDrillSectors.Contains(cmd.Sector.Value))
            return ActionResult.Reject("A passive Moon Drill is already operating in this sector.");
        if (Credits < MoonDrillCost)
            return ActionResult.Reject($"Moon Drill installation requires {MoonDrillCost} cr.");

        Of(Banner.Freehold).Credits -= MoonDrillCost;
        port.Funds += MoonDrillCost;
        RecordEconomy(EconomyEntryKind.Construction, cmd.Sector, Banner.Freehold, EconomyAccount.Faction,
            EconomyAccount.Exchange, MoonDrillCost);
        strat.MoonDrillSectors.Add(cmd.Sector.Value);
        return ActionResult.Accept($"Installed passive Moon Drill at {Catalog.Sector(cmd.Sector).Name}.");
    }

    internal void StepStrategicDiplomacyAndMarkets()
    {
        var strat = Strategic;
        StepClaimWarrants(strat);
        StepBorderOperations();
        StepLaneRaiders(strat);
        StepRaiderFleets(State.Tick / TicksPerSecond);
        StepLimitOrders(strat);
        if ((State.Tick / TicksPerSecond) % 5 == 0)
        {
            StepWarExhaustion(strat);
            StepPassiveDiplomacyAndDrills(strat);
        }
    }

    private ActionResult CancelStandingLimitOrder(CancelLimitOrder command)
    {
        var removed = State.Strategic?.LimitOrders.RemoveAll(order => order.Id == command.Id) ?? 0;
        return removed > 0 ? ActionResult.Accept($"Cancelled limit order {command.Id}. Filled lots remain in the depot.")
            : ActionResult.Reject("That limit order is no longer standing.");
    }

    public int PreviewLimitFill(ExchangeLimitOrder order)
    {
        if (!Valid(order.Sector) || At(order.Sector).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port ||
            !port.Has(Facility.Exchange) || At(order.Sector).HostileSeconds > 0 || IsCorridorContested(order.Sector))
            return 0;
        return EvaluateLimitFill(order, port).FilledUnits;
    }

    private TradeEvaluation EvaluateLimitFill(ExchangeLimitOrder order, Port port)
    {
        var at = order.Sector;
        var material = order.Material;
        var room = order.IsBuy
            ? Math.Min(port.MarketStock[material], AvailableCapacity(at, market: false))
            : Math.Min(Math.Max(0, port.Stock[material] - ExchangeReserve(port, material, underFire: false)),
                MarketIntake(at, material));
        var limit = Math.Min(room, order.UnitsRemaining);
        if (limit <= 0) return default;
        var context = BuildContext(at, port, material, Banner.Freehold);
        var budget = order.IsBuy
            ? Math.Min(Credits, int.MaxValue - port.Funds)
            : Math.Min(context.FreeFunds, int.MaxValue - Credits);
        return EvaluateOrder(context, limit, order.IsBuy, order.LimitPrice, budget);
    }

    private void StepLimitOrders(StrategicDiplomacyState strat)
    {
        // Orders contend in registration order. Each unit is checked at the
        // current marginal quote, including earlier units in this fill.
        foreach (var order in strat.LimitOrders)
        {
            var at = order.Sector;
            if (At(at).Port is not { Owner: Banner.Freehold, Integrity: > 0 } port || !port.Has(Facility.Exchange) ||
                At(at).HostileSeconds > 0 || IsCorridorContested(at)) continue;
            var material = order.Material;
            var fill = EvaluateLimitFill(order, port);
            if (fill.FilledUnits == 0) continue;
            var units = fill.FilledUnits;
            var price = (int)fill.TotalValue;
            var debit = order.IsBuy ? price : -price;
            var stock = order.IsBuy ? units : -units;
            Of(Banner.Freehold).Credits -= debit;
            port.Funds += debit;
            port.MarketStock = port.MarketStock.Add(material, -stock);
            var staged = 0;
            if (order.IsBuy && port.Build is { Phase: YardPhase.AwaitingFunding, Buyer: Banner.Freehold } build)
            {
                staged = Math.Min(units, Math.Max(0, build.Materials[material] - build.StagedInputs[material] - DepotSpendable(port, material, PortSupplyPriority.Industry)));
                if (staged > 0)
                {
                    port.Build = build with { StagedInputs = build.StagedInputs.Add(material, staged) };
                    RecordEconomy(EconomyEntryKind.YardFunding, at, Banner.Freehold, EconomyAccount.Exchange,
                        EconomyAccount.YardReserve, material: material, units: staged);
                }
            }
            port.Stock = port.Stock.Add(material, stock - staged);
            port.MarketVolume += units;
            SetFlow(at, material, fill.FinalFlow);
            RecordStockFlow(port, material, StockPool.Exchange, -stock);
            RecordStockFlow(port, material, StockPool.Depot, stock - staged);
            RecordEconomy(EconomyEntryKind.SpotTrade, at, Banner.Freehold, EconomyAccount.Faction, EconomyAccount.Exchange, debit);
            RecordEconomy(EconomyEntryKind.SpotTrade, at, Banner.Freehold, order.IsBuy ? EconomyAccount.Exchange : EconomyAccount.Depot,
                order.IsBuy ? EconomyAccount.Depot : EconomyAccount.Exchange, material: material, units: units - staged);
            order.UnitsRemaining -= units;
        }
        strat.LimitOrders.RemoveAll(order => order.UnitsRemaining <= 0);

        if (State.Tick % (6L * TicksPerSecond) != 0) return;
        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Integrity: > 0 } port || !port.Has(Facility.Exchange) ||
                (State.Progress.VisitedMask & (1 << sector.Id.Value)) == 0) continue;
            foreach (var material in Catalog.Materials)
            {
                var key = $"{sector.Id.Value}:{(int)material}";
                if (!strat.PriceHistory.TryGetValue(key, out var history)) strat.PriceHistory[key] = history = [];
                history.Add(Market(sector.Id, material).Ask);
                if (history.Count > 30) history.RemoveRange(0, history.Count - 30);
            }
        }
    }

    private void StepPassiveDiplomacyAndDrills(StrategicDiplomacyState strat)
    {
        StepPassiveDrills(strat);

        foreach (var banner in Catalog.Banners)
        {
            if (!strat.VassalTributePercent.TryGetValue((int)banner, out var pct) || pct <= 0) continue;
            if (Hostile(Banner.Freehold, banner))
            {
                strat.VassalTributePercent.Remove((int)banner);
                continue;
            }

            var rival = Of(banner);
            var home = Of(Banner.Freehold);
            var installment = Math.Min(Math.Max(0, (rival.Credits - 550) / 20) * pct / 100,
                int.MaxValue - home.Credits);
            rival.Credits -= installment;
            home.Credits += installment;
            RecordEconomy(EconomyEntryKind.FactionActivity, Catalog.Home, banner, EconomyAccount.Faction,
                EconomyAccount.Faction, installment);
        }

        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: not Banner.Freehold } foreign || Hostile(Banner.Freehold, foreign.Owner)) continue;
            var adjacentFreehold = 0;
            foreach (var n in Network.Neighbors(sector.Id))
                if (At(n).Port is { Owner: Banner.Freehold } np)
                    adjacentFreehold += np.Specialization == HubSpecialization.Sensor ? 12 : 5;
            if (adjacentFreehold > 0)
            {
                var prev = strat.CommercialInfluence.TryGetValue(sector.Id.Value, out var inf) ? inf : 0;
                strat.CommercialInfluence[sector.Id.Value] = Math.Min(100, prev + adjacentFreehold);
            }
        }
    }
}
