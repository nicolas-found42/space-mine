using FarClaim.Core;

namespace FarClaim.Desktop;

// Each open charter names the desk where its requirement is worked, so a requirement row can jump
// straight there instead of leaving the player to find the right screen.
internal sealed partial class FarClaimGame
{
    private readonly record struct CharterDesk(string Name, Deck Deck, ServicePage? Page = null, ChartLayer? Layer = null);

    private static CharterDesk? DeskForCharter(int charter) => charter switch
    {
        0 or 1 => new("COCKPIT", Deck.Cockpit),
        2 or 6 => new("EXCHANGE", Deck.Station, ServicePage.Exchange),
        3 or 7 => new("FITTINGS", Deck.Station, ServicePage.Fittings),
        4 or 14 or 15 => new("SHIPYARD", Deck.Station, ServicePage.Shipyard),
        5 => new("ATLAS", Deck.Atlas, Layer: ChartLayer.Claims),
        8 or 9 or 10 or 11 or 17 => new("FLEET", Deck.Fleet),
        12 or 13 => new("FACILITIES", Deck.Station, ServicePage.Facilities),
        16 or 18 or 20 or 21 => new("ATLAS CLAIMS", Deck.Atlas, Layer: ChartLayer.Claims),
        19 => new("ATLAS DIPLOMACY", Deck.Atlas, Layer: ChartLayer.Claims),
        _ => null // ratification proof is worked on this page
    };

    private void CharterDeskLink(int charter, int y)
    {
        if (DeskForCharter(charter) is not { } desk) return;
        Control(new(812, y - 4, 230, 24), $"OPEN DESK · {Campaign.Charters[charter].Name}", () =>
        {
            if (desk.Page is { } page)
            {
                // Station pages read the docked or selected port; start from the flagship's port.
                selectedSector = campaign.Flagship.Sector;
                service = page;
            }
            if (desk.Layer is { } layer) ChooseAtlasLayer(layer);
            Navigate(desk.Deck);
        }, style: ControlStyle.Tab, glyph: Mark.Transit, visible: $"OPEN {desk.Name}");
    }
}
