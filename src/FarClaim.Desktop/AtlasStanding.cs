using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private enum NodeStanding { None, Secured, Contender, UnknownThreat }

    // A contender mark is drawn only when a live signal shows an at-war hull in the sector.
    // A stale signal, or a live one with no identifiable hull, stays a neutral threat mark so
    // the atlas never names a side it cannot see.
    private NodeStanding AssessStanding(Sector sector, out Banner? contender)
    {
        contender = null;
        var signal = atlasBoard.Telemetry.Read(sector.Id);
        if (signal.Contested)
        {
            if (signal.Live)
            {
                var local = sector.Port?.Owner ?? sector.Controller ?? Banner.Freehold;
                contender = campaign.State.Ships.FirstOrDefault(ship => ship.Alive && ship.Sector == sector.Id &&
                    ship.TransitSeconds == 0 && campaign.Between(local, ship.Banner) == Relation.War)?.Banner;
            }
            return contender is null ? NodeStanding.UnknownThreat : NodeStanding.Contender;
        }
        return sector.Controller == Banner.Freehold && campaign.HasUncontestedSupply(sector.Id)
            ? NodeStanding.Secured : NodeStanding.None;
    }

    private static string? StandingText(NodeStanding standing, Banner? contender) => standing switch
    {
        NodeStanding.Secured => "SECURED · SUPPLIED AND UNCONTESTED",
        NodeStanding.Contender => $"UNDER FIRE · {Catalog.Faction(contender!.Value).ShortName}",
        NodeStanding.UnknownThreat => "UNDER FIRE · SIDE UNKNOWN",
        _ => null
    };

    // A secured node needs no extra mark; its text says so. Threats get a badge at the upper left, clear of the layer pills on the right.
    private void DrawNodeStanding(Vector2 position, NodeStanding standing, Banner? contender)
    {
        if (standing is NodeStanding.None or NodeStanding.Secured) return;
        var badge = position + new Vector2(-27, -27);
        Dot(badge, 10, Ink.Raised);
        if (contender is { } banner) Glyph(banner, badge, 6.5f, AtlasBoard.BannerColor(banner));
        else DrawMark(Mark.Warning, badge, 6.5f, Ink.Text);
    }
}
