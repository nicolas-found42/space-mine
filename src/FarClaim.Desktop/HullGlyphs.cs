using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Research note 13: below 16 projected pixels a hull's signature cuts no longer survive
    // sampling, so the contact hands off to its fixed-size banner glyph. It returns to art only
    // above 19 px, so a contact near the threshold does not flicker. Selection is unchanged.
    internal const float GlyphEnterPixels = 16, GlyphExitPixels = 19;
    private const float GlyphRadius = 7;
    private readonly HashSet<ShipId> glyphHulls = [];

    private float ProjectedScale => viewport.Width > 0 ? viewport.Width / (float)Width : 1;

    private bool ShowsHullGlyph(Ship ship, float size)
    {
        var projected = size * FlightZoom * ProjectedScale;
        var glyph = glyphHulls.Contains(ship.Id) ? projected < GlyphExitPixels : projected < GlyphEnterPixels;
        if (glyph) glyphHulls.Add(ship.Id);
        else glyphHulls.Remove(ship.Id);
        return glyph;
    }

    private void DrawHullGlyph(Ship ship, Vector2 position, Vector2 aim, Color tint)
    {
        var pixel = 1 / FlightZoom;
        var radius = GlyphRadius * pixel;
        // A dark plate keeps the mark at contrast over bright nebula and planet limbs.
        draw.Circle(position, radius * .75f, Ink.Alpha(Ink.Background, 215), radius * 1.5f, 40);
        draw.Circle(position, radius * 1.5f, Ink.Alpha(tint, 150), 1.2f * pixel, 20);
        Glyph(ship.Banner, position, radius, tint, pixel);
        draw.Line(position + aim * (radius * 1.5f), position + aim * (radius * 2.3f), tint, 1.6f * pixel);
    }

    private void StageDistantHulls()
    {
        campaign = Campaign.New(41702);
        effects.Clear();
        toastSeconds = 0;
        SelectShip(campaign.Flagship);
        Navigate(Deck.Cockpit);
        flightClock.Reset();
        campaign.Local.Rocks.Clear();
        var pilot = campaign.Flagship;
        pilot.Position = new(-1300, 300);
        pilot.Velocity = default;
        var spots = new System.Numerics.Vector2[] { new(-740, 130), new(-760, 450), new(-1860, 440), new(-1840, 150) };
        foreach (var banner in Catalog.Banners)
        {
            campaign.State.Ships.Add(new()
            {
                Id = new(campaign.State.NextShip++), Banner = banner, Hull = Hull.Rig, Name = $"Distant {banner}",
                Sector = Catalog.Home, Next = Catalog.Home, Crew = Catalog.Ship(Hull.Rig).Crew, Position = spots[(int)banner],
                Heading = (int)banner * MathF.PI / 4, HitPoints = Catalog.Ship(Hull.Rig).HullPoints,
                Order = new(Duty.Standby, Catalog.Home, Catalog.Home)
            });
        }
        camera = X(pilot.Position);
        glyphHulls.Clear();
    }

    // The probe sets projected sizes rather than zooms, so compact and reduced viewports
    // test the same 16 and 19 px thresholds.
    private float HullGlyphZoom(float pixels)
    {
        var rig = campaign.State.Ships.First(ship => ship.Name.StartsWith("Distant ", StringComparison.Ordinal));
        var hud = Math.Clamp(1 + FlightHudOffset / 730f, .6f, 1f);
        return pixels / (Campaign.ShipRadius(rig) * 2.7f * ProjectedScale * hud);
    }

    private void VerifyHullGlyphs(int expected, string stage)
    {
        var distant = campaign.State.Ships.Where(ship => ship.Name.StartsWith("Distant ", StringComparison.Ordinal)).ToList();
        var shown = distant.Count(ship => glyphHulls.Contains(ship.Id));
        if (shown != expected)
            throw new InvalidOperationException($"{stage}: {shown} of {distant.Count} distant hulls showed the banner glyph, expected {expected}.");
    }
}
