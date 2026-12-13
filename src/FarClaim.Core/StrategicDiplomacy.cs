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

public sealed class CollateralCourier
{
    public int Id { get; set; }
    public SectorId Origin { get; set; }
    public SectorId Destination { get; set; }
    public Material Material { get; set; }
    public int Units { get; set; }
    public int Reward { get; set; }
    public int Collateral { get; set; }
    public bool Completed { get; set; }
    public bool Forfeited { get; set; }
}

public sealed class StrategicDiplomacyState
{
    public List<int> ClaimedSectors { get; set; } = [];
    public int[] WarExhaustion { get; set; } = new int[4];
    public long[] TruceUntilTick { get; set; } = new long[4];
    public Dictionary<int, int> VassalTributePercent { get; set; } = [];
    public Dictionary<int, int> CommercialInfluence { get; set; } = [];
    public Dictionary<int, float> RaiderHeat { get; set; } = [];
    public int NextLimitOrderId { get; set; }
    public List<ExchangeLimitOrder> LimitOrders { get; set; } = [];
    public Dictionary<string, List<int>> PriceHistory { get; set; } = [];
    public int NextCourierId { get; set; }
    public List<CollateralCourier> Couriers { get; set; } = [];
    public List<int> MoonDrillSectors { get; set; } = [];
}

public sealed partial class Campaign
{
    public const int ClaimWarrantCost = 120;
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

    private ActionResult SubmitClaimWarrant(FileClaimWarrant cmd)
    {
        if (!Valid(cmd.Sector))
            return ActionResult.Reject("Select a valid sector to claim.");
        var sec = At(cmd.Sector);
        if (sec.Port is { Owner: Banner.Freehold })
            return ActionResult.Reject("Freehold already controls that sector.");
        if (Credits < ClaimWarrantCost)
            return ActionResult.Reject($"Claim Warrant requires {ClaimWarrantCost} cr.");

        var strat = Strategic;
        if (strat.ClaimedSectors.Contains(cmd.Sector.Value))
            return ActionResult.Reject("A Claim Warrant is already filed on that sector.");
        Of(Banner.Freehold).Credits -= ClaimWarrantCost;
        strat.ClaimedSectors.Add(cmd.Sector.Value);
        return ActionResult.Accept($"Filed formal Claim Warrant on {Catalog.Sector(cmd.Sector).Name}.");
    }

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

        if (FindFreeholdRelation(cmd.Target) is { } pair)
        {
            pair.Status = Relation.Neutral;
            pair.ChangedAt = State.Tick;
        }
        strat.WarExhaustion[(int)cmd.Target] = 0;
        strat.TruceUntilTick[(int)cmd.Target] = State.Tick + StatusQuoTruceTicks;
        return ActionResult.Accept($"Enforced Status Quo peace with {Catalog.Faction(cmd.Target).Name} (180s truce).");
    }

    private ActionResult EstablishVassalage(OfferVassalage cmd)
    {
        if (cmd.Target == Banner.Freehold || !Enum.IsDefined(cmd.Target))
            return ActionResult.Reject("Select a foreign banner.");
        if (cmd.TributePercent < 10 || cmd.TributePercent > 25)
            return ActionResult.Reject("Tribute must be between 10% and 25%.");
        var strat = Strategic;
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
        return ActionResult.Accept($"{Catalog.Faction(cmd.Target).Name} signed a Subcontractor Vassal pact ({cmd.TributePercent}% tribute).");
    }

    private ActionResult AttemptCommercialFlip(TriggerCommercialFlip cmd)
    {
        if (!Valid(cmd.Sector) || At(cmd.Sector).Port is not { } port || port.Owner == Banner.Freehold)
            return ActionResult.Reject("Select a foreign outpost.");
        var inf = GetCommercialInfluence(cmd.Sector);
        if (inf < 100)
            return ActionResult.Reject($"Commercial Influence must reach 100 to flip {Catalog.Sector(cmd.Sector).Name} (currently {inf}/100).");

        port.Owner = Banner.Freehold;
        At(cmd.Sector).Controller = Banner.Freehold;
        Strategic.CommercialInfluence[cmd.Sector.Value] = 0;
        return ActionResult.Accept($"{Catalog.Sector(cmd.Sector).Name} peacefully flipped to Freehold via Commercial Influence!");
    }

    private ActionResult RegisterLimitOrder(PlaceLimitOrder cmd)
    {
        if (!Valid(cmd.Sector) || At(cmd.Sector).Port is not { } port || !port.Has(Facility.Exchange))
            return ActionResult.Reject("Select a sector with an Exchange.");
        if (cmd.Units < 1 || cmd.Units > 200 || cmd.LimitPrice < 1)
            return ActionResult.Reject("Limit order units (1..200) and price (>0) must be positive.");

        var strat = Strategic;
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

    private ActionResult CreateCollateralCourier(PostCollateralCourier cmd)
    {
        if (!Valid(cmd.Origin) || !Valid(cmd.Destination) || cmd.Origin == cmd.Destination)
            return ActionResult.Reject("Select distinct origin and destination sectors.");
        if (cmd.Units < 1 || cmd.Reward < 10 || cmd.Collateral < 10)
            return ActionResult.Reject("Courier units, reward, and collateral must be positive.");
        if (Credits < cmd.Reward + cmd.Collateral)
            return ActionResult.Reject($"Need {cmd.Reward + cmd.Collateral:N0} cr to escrow reward and collateral.");

        Of(Banner.Freehold).Credits -= cmd.Reward + cmd.Collateral;
        var strat = Strategic;
        var courier = new CollateralCourier
        {
            Id = ++strat.NextCourierId,
            Origin = cmd.Origin,
            Destination = cmd.Destination,
            Material = cmd.Material,
            Units = cmd.Units,
            Reward = cmd.Reward,
            Collateral = cmd.Collateral
        };
        strat.Couriers.Add(courier);
        return ActionResult.Accept($"Posted collateralized courier #{courier.Id} ({cmd.Units} t {cmd.Material}, {cmd.Collateral:N0} cr escrow).");
    }

    private ActionResult SettleCollateralCourier(ResolveCollateralCourier cmd)
    {
        var strat = Strategic;
        var courier = strat.Couriers.Find(c => c.Id == cmd.CourierId && !c.Completed && !c.Forfeited);
        if (courier is null) return ActionResult.Reject("Active collateral courier not found.");
        if (cmd.Delivered)
        {
            courier.Completed = true;
            Of(Banner.Freehold).Credits += courier.Collateral + courier.Reward;
            if (At(courier.Destination).Port is { Owner: Banner.Freehold } dst)
                dst.Stock = dst.Stock.Add(courier.Material, courier.Units);
            return ActionResult.Accept($"Courier #{courier.Id} delivered; escrow {courier.Collateral:N0} cr + reward {courier.Reward:N0} cr released.");
        }
        else
        {
            courier.Forfeited = true;
            Of(Banner.Freehold).Credits += courier.Reward; // Collateral forfeited on failure.
            return ActionResult.Accept($"Courier #{courier.Id} failed; {courier.Collateral:N0} cr collateral forfeited.");
        }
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
        strat.MoonDrillSectors.Add(cmd.Sector.Value);
        return ActionResult.Accept($"Installed passive Moon Drill at {Catalog.Sector(cmd.Sector).Name}.");
    }

    internal void StepStrategicDiplomacyAndMarkets()
    {
        if (State.Strategic is null) return;
        var strat = State.Strategic;
        StepRaiderHeat(strat);
        StepLimitOrders(strat);
        if ((State.Tick / TicksPerSecond) % 5 == 0)
            StepPassiveDiplomacyAndDrills(strat);
    }

    private void StepRaiderHeat(StrategicDiplomacyState strat)
    {
        foreach (var sector in State.Sectors)
        {
            var haulers = 0;
            var patrols = 0;
            foreach (var ship in State.Ships)
            {
                if (!ship.Alive || ship.Sector != sector.Id) continue;
                if (ship.Order.Duty == Duty.Haul) haulers++;
                if (ship.Order.Duty is Duty.Patrol or Duty.Escort) patrols++;
            }
            var hasBattery = sector.Port?.Has(Facility.Battery) == true;
            var cur = strat.RaiderHeat.TryGetValue(sector.Id.Value, out var h) ? h : 0f;
            var delta = haulers * 2.5f - patrols * 8f - (hasBattery ? 5f : 0f);
            var next = Math.Clamp(cur + delta, 0f, 100f);
            if (next > 0f || cur > 0f) strat.RaiderHeat[sector.Id.Value] = next;
        }
    }

    private void StepLimitOrders(StrategicDiplomacyState strat)
    {
        for (var i = strat.LimitOrders.Count - 1; i >= 0; i--)
        {
            var lo = strat.LimitOrders[i];
            if (lo.UnitsRemaining <= 0) { strat.LimitOrders.RemoveAt(i); continue; }
            var quote = Market(lo.Sector, lo.Material);
            var key = $"{lo.Sector.Value}:{(int)lo.Material}";
            if (!strat.PriceHistory.TryGetValue(key, out var hist))
            {
                hist = [];
                strat.PriceHistory[key] = hist;
            }
            hist.Add(quote.Ask);
            if (hist.Count > 30) hist.RemoveAt(0);

            if (At(lo.Sector).Port is not { } port) continue;
            if (lo.IsBuy && quote.Ask <= lo.LimitPrice && port.MarketStock[lo.Material] > 0 && Credits >= quote.Ask)
            {
                var qty = Math.Min(lo.UnitsRemaining, Math.Min(port.MarketStock[lo.Material], Credits / Math.Max(1, quote.Ask)));
                if (qty > 0)
                {
                    Of(Banner.Freehold).Credits -= qty * quote.Ask;
                    port.Funds += qty * quote.Ask;
                    port.MarketStock = port.MarketStock.Add(lo.Material, -qty);
                    port.Stock = port.Stock.Add(lo.Material, qty);
                    lo.UnitsRemaining -= qty;
                }
            }
            else if (!lo.IsBuy && quote.Bid >= lo.LimitPrice && port.Owner == Banner.Freehold && port.Stock[lo.Material] > 0)
            {
                var qty = Math.Min(lo.UnitsRemaining, port.Stock[lo.Material]);
                if (qty > 0)
                {
                    port.Stock = port.Stock.Add(lo.Material, -qty);
                    Of(Banner.Freehold).Credits += qty * quote.Bid;
                    lo.UnitsRemaining -= qty;
                }
            }
        }
    }

    private void StepPassiveDiplomacyAndDrills(StrategicDiplomacyState strat)
    {
        foreach (var sid in strat.MoonDrillSectors)
        {
            var s = new SectorId(sid);
            if (!ControlsDrill(s) || At(s).Lift != null) continue;
            var p = At(s).Port!;
            var units = Math.Min(3, AvailableCapacity(s, false));
            if (units == 0) continue;
            var ore = Catalog.Sector(s).Ore;
            p.Stock = p.Stock.Add(ore, units);
            RecordStockFlow(p, ore, StockPool.Depot, units);
        }

        foreach (var (_, pct) in strat.VassalTributePercent)
            if (pct > 0) Of(Banner.Freehold).Credits += Math.Max(15, pct * 2);

        foreach (var sector in State.Sectors)
        {
            if (sector.Port is not { Owner: not Banner.Freehold }) continue;
            var adjacentFreehold = 0;
            foreach (var n in Catalog.Neighbors(sector.Id))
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
