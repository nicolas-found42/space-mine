using FarClaim.Core;

namespace FarClaim.Desktop;

// Research note 18 (AAA feature gap): the flagship's Fleet tactics panel can
// opt in to a yard tow that keeps its fit and cargo when it is wrecked.
internal sealed partial class FarClaimGame
{
    private Campaign? towCampaign;
    private long towSeen = -1;

    // After a tow the flagship is docked at the yard on a tenth of its hull:
    // open its Fleet orders, where the repair quote is.
    private void OpenTowedFlagship()
    {
        if (!ReferenceEquals(towCampaign, campaign))
        {
            towCampaign = campaign;
            towSeen = campaign.FlagshipTowedTick;
            return;
        }
        if (campaign.FlagshipTowedTick == towSeen) return;
        towSeen = campaign.FlagshipTowedTick;
        var flagship = campaign.Flagship;
        EndDesign();
        selectedSector = flagship.Sector;
        selectedJump = FirstLane(selectedSector);
        laneLocked = false;
        claimCourse = null;
        constructionAnchor = null;
        camera = X(flagship.Position);
        effects.Clear();
        flightClock.Reset();
        hudBump = 0;
        fleetAux = FleetAux.None;
        fleetFilter = FleetFilter.All;
        showCrewPostings = false;
        SelectShip(flagship);
        Navigate(Deck.Fleet);
    }

    private void DrawFlagshipTow(int y)
    {
        var enabled = campaign.State.FlagshipTow;
        Control(new(489, y, 435, 32), enabled ? "FLAGSHIP TOW: ON" : "FLAGSHIP TOW: OFF",
            () => Apply(new SetFlagshipTow(!enabled)), true, enabled, ControlStyle.Toggle, glyph: Mark.Yard,
            accessibleText: "Toggle the yard tow that recovers a wrecked flagship with its fit and cargo");
        var quote = campaign.QuoteFlagshipTow();
        var text = quote is { } tow
            ? $"ON LOSS · TOW TO {Catalog.Sector(tow.Yard).Mark} · {tow.Hops} HOPS · {tow.Fee:N0} CR · FIT AND CARGO KEPT"
            : "NO OWNED YARD IN REACH · A LOANER RIG REPLACES A WRECKED FLAGSHIP";
        DrawTrimmed(enabled ? text : "OFF · A LOANER RIG REPLACES A WRECKED FLAGSHIP", 937, y + 9, 432, 12,
            enabled && quote is not null ? Ink.Mint : Ink.Dim);
    }
}
