namespace FarClaim.Core;

public readonly record struct WakeAwardTerms(int Payout, int Cost, int Discount, Material? Material, int Quantity, SectorId? Buyer);
public readonly record struct WakeAwardOffer(int Payout, int Cost, int Discount, Material? Material,
    int Quantity, SectorId? Buyer, int BuyerValue, string? Blocker)
{
    public WakeAwardTerms Terms => new(Payout, Cost, Discount, Material, Quantity, Buyer);
}

public sealed partial class Campaign
{
    public const int WakeAward = 2;
    private const int StarterDiscountLimit = 12;
    private const int StarterFreightUnits = 5;

    public WakeAwardOffer QuoteWakeAward(AwardUse use)
    {
        const ulong bit = 1UL << WakeAward;
        var earned = State.Progress.Earned & s_charterValidMask;
        var settled = State.Progress.Settled & s_charterValidMask;
        var reserve = At(Catalog.Home).CivilianSpend;
        if ((earned & ~settled & bit) == 0)
            return new(Blocker: "Cash at the Wake is not awaiting filing.", Payout: 0, Cost: 0, Discount: 0,
                Material: null, Quantity: 0, Buyer: null, BuyerValue: 0);

        var (baseReward, dividend, _) = CharterPayout(WakeAward, earned, settled, reserve);
        var payout = baseReward + dividend;
        var offer = new WakeAwardOffer(payout, 0, 0, null, 0, null, 0, null);
        if (reserve < payout || (long)Credits + payout > int.MaxValue)
            return offer with { Blocker = "The civic reserve cannot settle this award." };
        if (use == AwardUse.Cash) return offer;
        if (Flagship.Sector != Catalog.Home || !Flagship.Docked)
            return offer with { Blocker = "Berth at your home port to take local services or freight." };

        var balance = Credits + payout;
        if (use == AwardUse.SurveyArray)
        {
            var fitting = QuoteRefit(Flagship, Module.SurveyArray, balance, 0);
            var discount = Math.Clamp(fitting.NetCost - Catalog.Part(Module.SurveyArray).Price / 3 - 1, 0, StarterDiscountLimit);
            fitting = QuoteRefit(Flagship, Module.SurveyArray, balance, discount);
            return offer with { Cost = fitting.NetCost, Discount = discount, Blocker = fitting.Blocker };
        }

        if (use != AwardUse.SpotFreight) return offer with { Blocker = "Choose a valid award use." };
        return QuoteStarterFreight(offer, balance);
    }

    private WakeAwardOffer QuoteStarterFreight(WakeAwardOffer offer, int balance)
    {
        if (Local.Port is not { } port || !port.Has(Facility.Exchange))
            return offer with { Blocker = "The Wake exchange is closed." };
        if (Flagship.Capacity - Flagship.Cargo.Total < StarterFreightUnits)
            return offer with { Blocker = "Make five tonnes of room for the freight lot." };

        var best = offer with { Blocker = "No affordable lot with a reachable funded buyer." };
        var bestMargin = int.MinValue;
        foreach (var material in Catalog.Materials)
        {
            if (port.MarketStock[material] < StarterFreightUnits) continue;
            var market = BuildContext(Catalog.Home, port, material, Banner.Freehold);
            var buy = EvaluateOrder(market, StarterFreightUnits, buy: true);
            var resale = EvaluateOrder(market with
            {
                Stock = market.Stock - StarterFreightUnits,
                Occupied = market.Occupied - StarterFreightUnits,
                FreeFunds = (int)Math.Min(int.MaxValue, (long)market.FreeFunds + buy.TotalValue),
                Flow = buy.FinalFlow
            }, StarterFreightUnits, buy: false);
            var discount = (int)Math.Clamp(buy.TotalValue - resale.TotalValue - 1, 0, StarterDiscountLimit);
            var cost = (int)buy.TotalValue - discount;
            if (cost > balance) continue;

            foreach (var sector in State.Sectors)
            {
                if (sector.Id == Catalog.Home || !FindLane(Catalog.Home, sector.Id, Banner.Freehold, false, out _, out var hops) || hops > 4)
                    continue;
                var buyer = QuoteBuyer(sector.Id, material, StarterFreightUnits);
                if (buyer.ExecutableUnits != StarterFreightUnits) continue;
                var margin = buyer.ExecutableValue - cost - hops * 3;
                if (margin <= bestMargin) continue;
                bestMargin = margin;
                best = new(offer.Payout, cost, discount, material, StarterFreightUnits,
                    sector.Id, buyer.ExecutableValue, null);
            }
        }
        return best;
    }

    private ActionResult SettleWakeAward(FileCharter filing)
    {
        if (filing.Award != WakeAward || !Enum.IsDefined(filing.Use))
            return ActionResult.Reject("Select a valid use for the Cash at the Wake award.");
        AdvanceCharters();
        var offer = QuoteWakeAward(filing.Use);
        if (offer.Blocker is { } reason) return ActionResult.Reject(reason);
        if (filing.Terms != offer.Terms) return ActionResult.Reject("The award terms changed. Review the current offer.");

        var home = At(Catalog.Home);
        var account = Of(Banner.Freehold);
        home.CivilianSpend -= offer.Payout;
        account.Credits += offer.Payout;
        var purchase = filing.Use switch
        {
            AwardUse.SurveyArray => FitModule(Flagship.Id, Module.SurveyArray, offer.Discount),
            AwardUse.SpotFreight => ExchangeAt(Flagship, Catalog.Home, offer.Material!.Value, offer.Quantity, offer.Discount),
            _ => ActionResult.Accept("Paid in credits.")
        };
        if (!purchase.Ok)
        {
            home.CivilianSpend += offer.Payout;
            account.Credits -= offer.Payout;
            return purchase;
        }

        RecordEconomy(EconomyEntryKind.CharterReward, Catalog.Home, Banner.Freehold, EconomyAccount.Civilian,
            EconomyAccount.Faction, offer.Payout);
        State.Progress.Settled |= 1UL << WakeAward;
        var discount = offer.Discount > 0 ? $" ({offer.Discount} cr Wake discount)" : "";
        return ActionResult.Accept($"Cash at the Wake filed / {offer.Payout} cr. {purchase.Message}{discount}");
    }
}
