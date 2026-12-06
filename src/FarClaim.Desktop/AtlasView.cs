using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle AtlasPlot = new(38, 218, 960, 590);
    private readonly List<Rectangle> atlasForeground = new(48);
    private int atlasLayoutChecks;
    private readonly HashSet<SectorId> atlasCorridorLinks = [];

    private static Vector2 MapPoint(SectorId id)
    {
        var point = Catalog.Sector(id).Map;
        return new(71 + point.X * 920, 234 + point.Y * 565);
    }

    private void DrawAtlas()
    {
        atlasForeground.Clear();
        atlasCorridorLinks.Clear();
        Heading("Sector atlas", campaign.State.Progress.Won
            ? $"THE FAR CLAIM RATIFIED  /  {campaign.ConnectedClaims()} CURRENTLY LINKED"
            : "Inspect claims, stock positions, or the movement of real cargo.");
        Button(new(1022, 142, 112, 39), "CLAIMS", () => layer = ChartLayer.Claims, true, layer == ChartLayer.Claims);
        Button(new(1142, 142, 112, 39), "ROUTES", () => layer = ChartLayer.Routes, true, layer == ChartLayer.Routes);
        Button(new(1263, 142, 142, 39), "MARKETS", () => layer = ChartLayer.Markets, true, layer == ChartLayer.Markets);
        RectPanel(new(38, 218, 960, 625));
        RectPanel(new(1014, 218, 391, 625));
        for (var n = 0; n < 10; n++) draw.Rect(62 + n * 94, 232, 1, 561, Ink.Alpha(Ink.Line, 112));
        for (var n = 0; n < 7; n++) draw.Rect(63, 257 + n * 79, 914, 1, Ink.Alpha(Ink.Line, 112));
        foreach (var sector in campaign.State.Sectors)
        {
            var spot = MapPoint(sector.Id);
            if (sector.Controller is not { } owner) continue;
            var tint = Procedural.Banners[(int)owner];
            if (layer == ChartLayer.Claims)
            {
                draw.Glow(spot, 228, Ink.Alpha(tint, 44));
                draw.Circle(spot, 42, Ink.Alpha(tint, 82), 1, 48);
            }
        }
        foreach (var lane in Catalog.Lanes)
        {
            var a = campaign.At(lane.A);
            var b = campaign.At(lane.B);
            var start = MapPoint(lane.A);
            var stop = MapPoint(lane.B);
            var common = a.Controller.HasValue && a.Controller == b.Controller ? a.Controller : null;
            var tint = common is { } owner ? Ink.Alpha(Procedural.Banners[(int)owner], 122) : Ink.Border;
            if (layer == ChartLayer.Claims && common is not null &&
                campaign.HasUncontestedSupply(a.Id) && campaign.HasUncontestedSupply(b.Id))
            {
                draw.Line(start, stop, Ink.Alpha(tint, 38), 16);
                if (probeDirectory is not null)
                {
                    atlasCorridorLinks.Add(a.Id);
                    atlasCorridorLinks.Add(b.Id);
                }
            }
            if (a.HostileSeconds > 0 || b.HostileSeconds > 0)
                draw.Dash(start, stop, Ink.Alpha(Ink.Red, 170), 12, 2);
            else draw.Line(start, stop, tint, common is null ? 1.3f : 2);
        }
        if (layer == ChartLayer.Routes) DrawRouteLines();
        foreach (var sector in campaign.State.Sectors) DrawMapSector(sector);
        if (probeDirectory is not null) atlasLayoutChecks++;
        if (layer == ChartLayer.Markets)
        {
            Label("MARKET FILTER", 64, 812, Ink.Amber);
            CycleMaterial(214, 797, commodity, item => commodity = item);
            Label("ASK / available spot / no exchange marked with a dash", 506, 812);
        }
        else
        {
            var legendX = 69;
            foreach (var banner in Catalog.Banners)
            {
                Glyph(banner, new(legendX + 10, 818), 8, Procedural.Banners[(int)banner]);
                Label(Catalog.Faction(banner).ShortName, legendX + 29, 809);
                legendX += 192;
            }
            if (layer == ChartLayer.Routes) Label("ARROWS / LOADED", 814, 810, Ink.Mint);
            else
            {
                DrawOfflineRelay(new(811, 818), 7);
                Label("RELAY OFFLINE", 830, 810, Ink.Amber);
            }
        }
        DrawSectorInspector(campaign.At(selectedSector));
    }

    private void DrawMapSector(Sector sector)
    {
        var id = sector.Id;
        var position = MapPoint(id);
        var spec = Catalog.Sector(id);
        var selected = id == selectedSector;
        var found = sector.Controller ?? sector.Port?.Owner;
        var tint = found is { } owner ? Procedural.Banners[(int)owner] : Ink.Faint;
        var spot = new Rectangle((int)position.X - 19, (int)position.Y - 19, 38, 38);
        CheckAtlasMark(new((int)position.X - 33, (int)position.Y - 33, 66, 66));
        draw.Box(spot, selected ? Ink.Raised : Ink.Background);
        draw.Outline(spot, selected ? Ink.Text : Ink.Alpha(tint, 160));
        if (selected) draw.Circle(position, 27, Ink.Alpha(tint, 198), 1.6f, 24);
        if (found is { } banner) Glyph(banner, position, 9.5f, tint);
        else
        {
            draw.Line(position - new Vector2(6, 0), position + new Vector2(6, 0), tint, 1.5f);
            draw.Line(position - new Vector2(0, 6), position + new Vector2(0, 6), tint, 1.5f);
        }
        if (sector.HostileSeconds > 0)
        {
            draw.Circle(position, 32, Ink.Alpha(Ink.Red, 205), 2, 24);
            DrawAtlasLabel("CONTEST", position + new Vector2(28, -49), 12, Ink.Red, centered: false);
        }
        else if (layer == ChartLayer.Claims && sector.Port is { Owner: Banner.Freehold } relay &&
            relay.Has(Facility.Relay) && !campaign.Supplied(id))
            DrawOfflineRelay(position, 30);
        if (id == campaign.Flagship.Sector) DrawAtlasLabel("YOU", position - new Vector2(0, 52), 13, Ink.Amber);
        DrawAtlasLabel(spec.Name, position + new Vector2(0, 36), 15, selected ? Ink.Text : Ink.Dim);
        if (layer == ChartLayer.Markets)
        {
            var ask = campaign.Market(id, commodity).Ask;
            var stock = sector.Port?.MarketStock[commodity] ?? 0;
            var label = sector.Port is { } port && port.Has(Facility.Exchange) ? $"{ask}c / {stock}t" : "—";
            DrawAtlasLabel(label, position + new Vector2(0, 55), 13, Ink.Amber);
        }
        else if (layer == ChartLayer.Routes)
        {
            var ships = 0;
            foreach (var ship in campaign.State.Ships)
                if (ship.Alive && ship.Sector == id && ship.TransitSeconds == 0) ships++;
            if (ships != 0) DrawAtlasLabel($"{ships} SHIP{(ships == 1 ? "" : "S")}", position + new Vector2(0, 55), 12, Ink.Mint);
        }
        nextHotspots.Add(new(new((int)position.X - 36, (int)position.Y - 20, 72, 74),
            () => selectedSector = id, true));
    }

    private void DrawAtlasLabel(string label, Vector2 position, float size, Color tint, bool centered = true)
    {
        var width = draw.Mono.Measure(label, size);
        var left = centered ? position.X - width / 2 : position.X;
        CheckAtlasMark(new((int)MathF.Floor(left), (int)MathF.Floor(position.Y),
            (int)MathF.Ceiling(width), (int)MathF.Ceiling(draw.Mono.LineHeight(size))));
        draw.Text(label, left, position.Y, size, tint);
    }

    private void CheckAtlasMark(Rectangle bounds)
    {
        if (probeDirectory is null) return;
        if (!AtlasPlot.Contains(bounds) || atlasForeground.Any(mark => mark.Intersects(bounds)))
            throw new InvalidOperationException($"An atlas marker or label crossed another mark or the plot bounds: {bounds}.");
        atlasForeground.Add(bounds);
    }

    private void DrawRouteLines()
    {
        var drawn = 0;
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || ship.Id == campaign.Flagship.Id ||
                ship.Order.Duty is Duty.Standby or Duty.Patrol || drawn >= 45) continue;
            var source = ship.Sector;
            var dest = ship.TransitSeconds > 0 ? ship.Next : ship.Shipment?.Destination ?? ship.ProspectingSector ?? ship.Order.Source;
            if (source == dest || !campaign.FindLane(source, dest, ship.Banner, ship.Order.Duty == Duty.Assault, out var hop, out _))
                continue;
            var a = MapPoint(source);
            var b = MapPoint(hop);
            var axis = Vector2.Normalize(b - a);
            var side = new Vector2(-axis.Y, axis.X) * (2 + (int)ship.Banner * 3);
            var tint = Procedural.Banners[(int)ship.Banner];
            var arrow = Vector2.Lerp(a, b, .64f) + side;
            var active = ship.Shipment is not null;
            draw.Dash(a + side + axis * 18, b + side - axis * 23, Ink.Alpha(tint, active ? 205 : 80), 13, active ? 2.15f : 1);
            if (active)
            {
                draw.Line(arrow - axis * 9 + side * .37f, arrow, tint, 2);
                draw.Line(arrow - axis * 9 - side * .37f, arrow, tint, 2);
            }
            drawn++;
        }
    }

    private void DrawSectorInspector(Sector sector)
    {
        var id = sector.Id;
        var spec = Catalog.Sector(id);
        draw.Head(spec.Name, 1035, 245, 38, Ink.Text);
        Label($"{spec.Biome.ToString().ToUpperInvariant()}  /  {spec.Mark}", 1036, 299, Ink.Amber);
        var port = sector.Port;
        Label(port is null ? "UNCHARTERED ANCHOR" : Catalog.Faction(port.Owner).Name, 1036, 328);
        var (relayStatus, relayTone) = RelayStatus(sector);
        Label(relayStatus, 1036, 356, relayTone);
        draw.Rect(1035, 390, 348, 1, Ink.Line);
        if (layer == ChartLayer.Markets && port is not null && port.Has(Facility.Exchange))
        {
            Label("GOOD", 1036, 410, Ink.Amber);
            draw.Right("BID/ASK", 1268, 410, 14, Ink.Amber);
            draw.Right("STOCK + IN", 1381, 410, 14, Ink.Amber);
            var y = 439;
            foreach (var material in Catalog.Materials)
            {
                var quote = campaign.Market(id, material);
                var inv = campaign.Inventory(id, material);
                Label(ShortMaterial(material), 1036, y, Procedural.Materials[(int)material]);
                draw.Right($"{quote.Bid}/{quote.Ask}", 1268, y, 15, Ink.Text);
                draw.Right($"{inv.OnHand} +{inv.Inbound}", 1381, y, 15, Ink.Text);
                y += 29;
            }
        }
        else if (layer == ChartLayer.Routes)
            DrawSectorMovements(sector);
        else
            DrawClaimDetails(sector, spec);
        if (layer == ChartLayer.Claims && port is { Owner: Banner.Freehold } owned && owned.Has(Facility.Relay))
            Button(new(1035, 658, 349, 36), "VIEW SUPPLY ROUTES", () => layer = ChartLayer.Routes);
        if (port is { Owner: not Banner.Freehold } foreign)
        {
            var status = campaign.Between(Banner.Freehold, foreign.Owner);
            Label($"{status.ToString().ToUpperInvariant()} POSTURE", 1036, 629, status == Relation.War ? Ink.Red : Ink.Mint);
            Button(new(1035, 658, 164, 36), "OPEN TRADE", () => Apply(new SetRelation(foreign.Owner, Relation.Trade)), status != Relation.Trade);
            Button(new(1210, 658, 174, 36), status == Relation.War ? "NEGOTIATE" : "DECLARE WAR",
                () => Apply(new SetRelation(foreign.Owner, status == Relation.War ? Relation.Neutral : Relation.War)));
        }
        Button(new(1035, 709, 349, 42), port is null ? "ANCHOR / CONSTRUCTION" : "OPEN STATION RECORD",
            () => { service = port is null ? ServicePage.Facilities : ServicePage.Exchange; Navigate(Deck.Station); });
        Button(new(1035, 771, 349, 42), "LOCK LANE / RETURN TO FLIGHT", () =>
        {
            selectedJump = id;
            Navigate(Deck.Cockpit);
            Toast("Lane locked · " + spec.Name, true);
        }, Campaign.Connected(campaign.Flagship.Sector, id), Campaign.Connected(campaign.Flagship.Sector, id));
    }
    private (string Text, Color Tone) RelayStatus(Sector sector)
    {
        if (sector.HostileSeconds > 0) return ("CONTESTED / HOSTILE ACTIVITY", Ink.Red);
        if (sector.Port is not { } port || !port.Has(Facility.Relay)) return ("NO RELAY BUILT", Ink.Dim);
        if (port.Integrity <= 0) return ("RELAY OFFLINE / HULL DISABLED", Ink.Red);
        if (!campaign.Supplied(sector.Id))
            return port.Stock.Cells == 0 ? ("RELAY OFFLINE / OUT OF CELLS", Ink.Red) : ("RELAY RECHARGING", Ink.Amber);
        if (port.Stock.Cells == 0) return ("RELAY RUNNING ON RESERVE", Ink.Amber);
        return sector.Controller == port.Owner ? ("SUPPLIED RELAY", Ink.Mint) : ("RELAY REGISTERING CLAIM", Ink.Amber);
    }

    private void DrawOfflineRelay(Vector2 position, float radius)
    {
        draw.Arc(position, radius, .23f, MathF.PI - .46f, Ink.Amber, 1.6f, 16);
        draw.Arc(position, radius, MathF.PI + .23f, MathF.PI - .46f, Ink.Amber, 1.6f, 16);
    }

    private void DrawClaimDetails(Sector sector, SectorSpec spec)
    {
        Label("BELT", 1036, 411, Ink.Amber);
        Label(Campaign.MaterialName(spec.Ore) + " / " + Campaign.MaterialName(spec.Trace), 1036, 439);
        if (sector.Port is not { } port) return;
        Label($"STATION {port.Level} / {port.Integrity}/{port.MaximumIntegrity} INTEGRITY", 1036, 477);
        if (!port.Has(Facility.Relay)) return;

        var supply = campaign.Inventory(sector.Id, Material.Cells);
        Label("RELAY CHARGE", 1036, 506);
        draw.Right($"{port.SupplySeconds}s", 1381, 506, 15, port.SupplySeconds == 0 ? Ink.Red : Ink.Text);
        Label("DEPOT FLUX CELLS", 1036, 532);
        draw.Right($"{supply.Private} t   +{supply.PrivateInbound} t booked", 1381, 532, 15,
            supply.Private == 0 ? Ink.Amber : Ink.Text);
        var registered = sector.Controller == port.Owner;
        var limit = registered ? Campaign.MaximumClaimStrength : Campaign.ClaimThresholdSeconds;
        Label(registered ? "CLAIM STRENGTH" : "CLAIM REGISTRATION", 1036, 558);
        draw.Right($"{Math.Min(sector.ControlSeconds, limit)}/{limit}", 1381, 558, 15, Ink.Text);
        if (port.Owner != Banner.Freehold) return;
        var guidance = port.Integrity <= 0 ? "Deliver alloy for hull repairs." :
            sector.HostileSeconds > 0 ? "Secure the sector to restore control." :
            supply.Private == 0 ? "Deliver flux cells to the depot." : null;
        if (guidance is not null) Label(guidance, 1036, 607, Ink.Amber);
    }

    private bool IsRelayFreighter(Ship ship, SectorId at) =>
        ship.Banner == Banner.Freehold && (ship.Shipment is { Material: Material.Cells, Sale: false } cargo && cargo.Destination == at ||
            ship.Order is { Duty: Duty.Haul, Material: Material.Cells, SettleAtExchange: false } order && order.Destination == at);

    private void DrawSectorMovements(Sector sector)
    {
        var ownedRelay = sector.Port is { Owner: Banner.Freehold } port && port.Has(Facility.Relay);
        var id = sector.Id;
        var y = 442;
        if (ownedRelay)
        {
            Label("FLUX CELLS TO DEPOT", 1036, 411, Ink.Amber);
            var stock = campaign.Inventory(id, Material.Cells);
            draw.Right($"+{stock.PrivateInbound} t booked", 1381, 411, 14, Ink.Mint);
            foreach (var ship in campaign.State.Ships)
            {
                if (!ship.Alive || ship.Id == campaign.Flagship.Id || !IsRelayFreighter(ship, id)) continue;
                var freighter = ship;
                Button(new(1036, y, 345, 29), $"OPEN ORDER / {freighter.Name}", () =>
                {
                    SelectShip(freighter);
                    Navigate(Deck.Fleet);
                });
                Label(Trim(ship.Status, 345, 15), 1036, y + 30, ship.Voyage == Voyage.Waiting ? Ink.Amber : Ink.Dim);
                y += 52;
                if (y >= 546) break;
            }
            if (y == 442)
            {
                Label("No cell hauler assigned.", 1036, y);
                y += 30;
            }
            Label("OTHER MOVEMENTS", 1036, y + 3, Ink.Amber);
            y += 27;
        }
        else Label("SECTOR MOVEMENTS", 1036, 411, Ink.Amber);

        var first = y;
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || (ownedRelay && IsRelayFreighter(ship, id)) ||
                ship.Sector != id && (ship.TransitSeconds == 0 || ship.Next != id) && ship.Shipment?.Destination != id)
                continue;
            Label(Trim($"{ship.Name} / {ship.Status}", 345, 15), 1036, y, Procedural.Banners[(int)ship.Banner]);
            y += 27;
            if (y > 628) break;
        }
        if (y == first) Label("No other movements.", 1036, y);
    }

}
