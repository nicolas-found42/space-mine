using FarClaim.Core;

namespace FarClaim.Desktop;

// Interface readout checks. Each step reads the strings and hotspots the previous frame drew,
// so a step that changes state is followed by a step that inspects it.
internal sealed partial class FarClaimGame
{
    private void ReadoutProbe(int frame, Action<string> click)
    {
        if (frame == 0) draw.TextLog = [];
        switch (frame)
        {
            case 0:
                campaign = Campaign.New();
                campaign.Flagship.Docked = true;
                campaign.Flagship.Cargo = new(Ore: 8);
                campaign.Local.Port!.MarketStock = new(Ore: 20);
                selectedSector = Catalog.Home;
                commodity = Material.Ore;
                marketQuantity = 5;
                maxMarketLot = false;
                freightBoard = false;
                service = ServicePage.Exchange;
                Navigate(Deck.Station);
                break;
            case 2:
            {
                var buy = campaign.TradeQuote(Catalog.Home, Material.Ore, 5);
                var sale = campaign.TradeQuote(Catalog.Home, Material.Ore, -5);
                Expect($"→ {campaign.Credits - buy:N0} CR", "The purchase preview did not show the balance after buying.");
                Expect($"→ {campaign.Credits + sale:N0} CR", "The sale preview did not show the balance after selling.");
                Console.WriteLine($"Exchange previews show the balance after the trade: {campaign.Credits:N0} CR → " +
                    $"{campaign.Credits - buy:N0} after buying and {campaign.Credits + sale:N0} after selling.");
                captureNext = "160-exchange-balance-preview";
                break;
            }
            case 3:
                // A locked purchase keeps its blocker and draws no balance for a trade that cannot happen.
                campaign.Of(Banner.Freehold).Credits = 0;
                break;
            case 5:
                if (Shown($"→ {-campaign.TradeQuote(Catalog.Home, Material.Ore, 5):N0} CR"))
                    throw new InvalidOperationException("A locked purchase still promised a negative balance.");
                Expect("BUY · BUYING FUNDS 0 CR", "The locked purchase lost its funding blocker.");
                break;
            case 6:
                Console.WriteLine("Interface readout probe passed.");
                draw.TextLog = null;
                Exit();
                break;
        }
        draw.TextLog?.Clear();
    }

    private bool Shown(string fragment) => draw.TextLog?.Exists(text => text.Contains(fragment, StringComparison.Ordinal)) == true;

    private void Expect(string fragment, string failure)
    {
        if (!Shown(fragment)) throw new InvalidOperationException($"{failure} Missing: \"{fragment}\".");
    }
}
