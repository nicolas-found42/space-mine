using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static Vector2 MapPoint(SectorId id)
    {
        var point = Catalog.Sector(id).Map;
        return new(71 + point.X * 920, 234 + point.Y * 565);
    }

    private void DrawAtlas()
    {
        Heading("Sector atlas", campaign.State.Progress.Won ? "THE FAR CLAIM RATIFIED  /  SEVEN LINKED SECTORS" :
            "Inspect claims, stock positions, or the movement of real cargo.");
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
            if (layer == ChartLayer.Claims && common is not null)
                draw.Line(start, stop, Ink.Alpha(tint, 38), 16);
            if (a.HostileSeconds > 0 || b.HostileSeconds > 0)
                draw.Dash(start, stop, Ink.Alpha(Ink.Red, 170), 12, 2);
            else draw.Line(start, stop, tint, common is null ? 1.3f : 2);
        }
        if (layer == ChartLayer.Routes) DrawRouteLines();
        foreach (var sector in campaign.State.Sectors) DrawMapSector(sector);
        if (layer == ChartLayer.Markets)
        {
            Label("MARKET FILTER", 64, 797, Ink.Amber);
            CycleMaterial(214, 779, commodity, item => commodity = item);
            Label("ASK / available spot / no exchange marked with a dash", 506, 795);
        }
        else
        {
            var legendX = 69;
            foreach (var banner in Catalog.Banners)
            {
                Glyph(banner, new(legendX + 10, 808), 8, Procedural.Banners[(int)banner]);
                Label(Catalog.Faction(banner).ShortName, legendX + 29, 799);
                legendX += 192;
            }
            if (layer == ChartLayer.Routes) Label("ARROWS / LOADED", 814, 800, Ink.Mint);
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
            draw.Text("CONTEST", position.X + 21, position.Y - 31, 12, Ink.Red);
        }
        if (id == campaign.Flagship.Sector) draw.Text("YOU", position.X - 18, position.Y - 39, 13, Ink.Amber);
        draw.Center(spec.Name, position + new Vector2(0, 25), 15, selected ? Ink.Text : Ink.Dim);
        if (layer == ChartLayer.Markets)
        {
            var ask = campaign.Market(id, commodity).Ask;
            var stock = sector.Port?.MarketStock[commodity] ?? 0;
            var label = sector.Port is { } port && port.Has(Facility.Exchange) ? $"{ask}c / {stock}t" : "—";
            draw.Center(label, position + new Vector2(0, 44), 13, Ink.Amber);
        }
        else if (layer == ChartLayer.Routes)
        {
            var ships = 0;
            foreach (var ship in campaign.State.Ships)
                if (ship.Alive && ship.Sector == id && ship.TransitSeconds == 0) ships++;
            if (ships != 0) draw.Center($"{ships} SHIP{(ships == 1 ? "" : "S")}", position + new Vector2(0, 44), 12, Ink.Mint);
        }
        nextHotspots.Add(new(new((int)position.X - 36, (int)position.Y - 20, 72, 63),
            () => selectedSector = id, true));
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
        Label(sector.HostileSeconds > 0 ? "CONTESTED / activity on approach" :
            sector.Controller is null ? "NO REGISTERED CLAIM" : campaign.Supplied(id) ? "SUPPLIED RELAY" : "RELAY SUPPLY EXPIRED",
            1036, 356, sector.HostileSeconds > 0 ? Ink.Red : Ink.Mint);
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
        {
            Label("SECTOR MOVEMENTS", 1036, 411, Ink.Amber);
            var y = 442;
            foreach (var ship in campaign.State.Ships)
            {
                if (!ship.Alive || ship.Sector != id && ship.Next != id && ship.Shipment?.Destination != id) continue;
                Label(Trim($"{ship.Name} / {ship.Status}", 350, 15), 1036, y, Procedural.Banners[(int)ship.Banner]);
                y += 27;
                if (y > 582) break;
            }
            if (y == 442) Label("No registered movements.", 1036, y);
        }
        else
        {
            Label("BELT", 1036, 411, Ink.Amber);
            Label(Campaign.MaterialName(spec.Ore) + " / " + Campaign.MaterialName(spec.Trace), 1036, 441);
            if (port is not null)
            {
                Label($"STATION {port.Level} / {port.Integrity} INTEGRITY", 1036, 480);
                Label($"RELAY BUFFER {port.SupplySeconds}s / {Math.Min(16, sector.ControlSeconds)}/16 HOLD", 1036, 513);
                Label($"STOCK {port.Occupied}/{port.Capacity} T", 1036, 546);
            }
        }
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
}
