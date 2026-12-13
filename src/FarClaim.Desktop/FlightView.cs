using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle DockAction = new(1040, 814, 340, 38);
    private const int BerthRingBounds = Campaign.BerthRadius + 3;
    private const int BerthBeaconBounds = 24;

    private readonly (Vector2 Point, byte Tone, byte Layer)[] stars = MakeStars();
    private readonly record struct SectorVista(Vector2 Anchor, float Diameter, float Drift, float Glow);
    private readonly record struct HullSockets(Vector2 Scanner, Vector2 Tool, Vector2 Gun, Vector2 Cargo, Vector2 Engine);

    private static readonly HullSockets[] Sockets =
    [
        new(new(-.14f, -.30f), new(.33f, -.16f), new(.29f, .17f), new(-.17f, .34f), new(-.32f, .16f)),
        new(new(-.11f, -.29f), new(.29f, -.11f), new(.34f, .12f), new(-.07f, .32f), new(-.40f, .13f)),
        new(new(-.21f, -.29f), new(.30f, -.17f), new(.29f, .20f), new(-.14f, .31f), new(-.36f, .10f)),
        new(new(-.18f, -.34f), new(.24f, -.20f), new(.26f, .23f), new(-.15f, .36f), new(-.33f, .23f))
    ];

    private static readonly SectorVista[] Vistas =
    [
        new(new(305, 350), 345, .062f, .26f), // Needle's Wake, burnt moon
        new(new(1136, 281), 264, .048f, .28f), // Glass Orchard, fractured moon
        new(new(283, 412), 298, .057f, .17f),
        new(new(1131, 396), 306, .058f, .27f),
        new(new(1129, 393), 376, .044f, .32f),
        new(new(278, 411), 274, .072f, .29f),
        new(new(1082, 444), 146, .035f, .12f),
        new(new(1150, 335), 288, .048f, .20f),
        new(new(289, 341), 386, .051f, .29f),
        new(new(1132, 320), 183, .055f, .14f),
        new(new(327, 342), 252, .064f, .26f),
        new(new(267, 458), 232, .045f, .16f)
    ];

    private static (Vector2 Point, byte Tone, byte Layer)[] MakeStars()
    {
        var random = new Random(25001);
        var stars = new (Vector2 Point, byte Tone, byte Layer)[480];
        for (var i = 0; i < stars.Length; i++)
        {
            var magnitude = random.NextSingle();
            stars[i] = (new(random.NextSingle() * (Width + 160), random.NextSingle() * (Height + 160)),
                (byte)(20 + 166 * magnitude * magnitude), (byte)(i % 4));
        }
        return stars;
    }

    private void DrawSky()
    {
        var id = campaign.Flagship.Sector;
        var sector = Catalog.Sector(id);
        var vista = Vistas[id.Value];
        var motionCamera = reducedMotion ? Vector2.Zero : camera;
        draw.Begin();
        var skyDrift = Vector2.Clamp(motionCamera * .024f, new(-94, -66), new(94, 66));
        draw.Sprite(art.Sky(sector.Biome), new Vector2(Width / 2f, Height / 2f) - skyDrift,
            Width + 204, Height + 144, 0, Color.White);
        foreach (var star in stars)
        {
            var depth = star.Layer * .046f + .018f;
            var x = Loop(star.Point.X + id.Value * 113 - motionCamera.X * depth, Width + 160) - 80;
            var y = Loop(star.Point.Y + id.Value * 69 - motionCamera.Y * depth, Height + 160) - 80;
            var clr = star.Layer == 0 ? new Color(238, 200, 152, (int)star.Tone) : new Color(171, 202, 230, (int)star.Tone);
            var side = star.Layer >= 2 && star.Tone > 125 ? 1.65f : 1f;
            draw.Rect(x, y, side, side, clr);
            if (star.Layer == 3 && star.Tone > 166) draw.Glow(new(x, y), 10, Ink.Alpha(clr, 36));
        }
        if (id.Value == 1)
            DrawDistantBody(Biome.Cinders, new(new(337, 287), 99, .025f, .09f), motionCamera);
        DrawDistantBody(sector.Biome, vista, motionCamera);
        draw.Vignette(Width, Height, Ink.Alpha(Color.White, 130));
        draw.End();
    }

    private void DrawDistantBody(Biome biome, SectorVista vista, Vector2 motionCamera)
    {
        var margin = vista.Diameter * .5f + 10;
        var at = Vector2.Clamp(vista.Anchor - motionCamera * vista.Drift,
            new(FlightSafe.Left + margin, FlightSafe.Top + margin),
            new(FlightSafe.Right - margin, FlightSafe.Bottom - margin));
        draw.Glow(at, vista.Diameter * 1.30f, Ink.Alpha(Procedural.Biomes[(int)biome], (int)(vista.Glow * 110)));
        draw.Sprite(art.Planet(biome), at, vista.Diameter, vista.Diameter, 0, Color.White);
    }

    private static float Loop(float point, float cycle) => point - MathF.Floor(point / cycle) * cycle;

    private void DrawBerthClamps()
    {
        var remaining = clampLeft / ClampSeconds;
        var distance = reducedMotion ? clamping ? 0 : 1 : MathHelper.SmoothStep(0, 1, clamping ? remaining : 1 - remaining);
        var pilot = campaign.Flagship;
        var center = clamping ? new Vector2(Width / 2, 115) : Project(pilot.Position);
        var span = clamping ? (Math.Clamp((int)draw.Mono.Measure(toast, 17) + 54, 282, 1240) / 2f) + 3 :
            Campaign.ShipRadius(pilot) * zoom + 13;
        var depth = clamping ? 19 : span * .74f;
        var edges = new Vector2(span + distance * 17, depth);
        if (!clamping && (!FlightSafe.Contains((center - edges).ToPoint()) || !FlightSafe.Contains((center + edges).ToPoint()))) return;
        var ink = Ink.Alpha(clamping ? Ink.Mint : Ink.Amber, reducedMotion ? 216 : (int)(216 * Math.Min(1, remaining * 4)));
        for (var side = -1; side <= 1; side += 2)
        {
            var rail = center + new Vector2(side * edges.X, 0);
            var upper = rail - new Vector2(0, edges.Y);
            var lower = rail + new Vector2(0, edges.Y);
            draw.Line(upper, lower, ink, 2.4f);
            draw.Line(upper, upper - new Vector2(side * 12, 0), ink, 2.4f);
            draw.Line(lower, lower - new Vector2(side * 12, 0), ink, 2.4f);
        }
    }

    private void DrawFlight()
    {
        var current = campaign.Local;
        var ship = campaign.Flagship;
        var spec = Catalog.Sector(current.Id);
        PrepareFlightLayout(current, ship);
        draw.Begin(WorldMatrix);
        var gridAlpha = compressedContacts || zoom < .85f ? 24 : 8;
        for (var n = -2200; n <= 2200; n += 220)
        {
            draw.Line(new(n, -2200), new(n, 2200), Ink.Alpha(Ink.Faint, gridAlpha), 0.62f);
            draw.Line(new(-2200, n), new(2200, n), Ink.Alpha(Ink.Faint, gridAlpha), 0.62f);
        }
        draw.Circle(Vector2.Zero, Campaign.Radius, Ink.Alpha(Ink.Dim, 72), 2.3f, 96);
        if (current.Port is { } port)
        {
            var radius = VisibleStationRadius(port, current, ship);
            berthCuePresented = radius > 0;
            if (radius > BerthRingBounds) DrawStationModel(port, current);
            else if (radius > 0) DrawBerthApproach(port, radius == BerthRingBounds);
        }
        else berthCuePresented = false;
        foreach (var lane in Catalog.Lanes)
        {
            var at = lane.A == current.Id ? lane.B : lane.B == current.Id ? lane.A : new SectorId(-1);
            if (!Campaign.Valid(at)) continue;
            var point = Campaign.Gate(current.Id, at);
            if (!ClearFlightBounds(point, 211)) continue;
            var color = at == selectedJump ? Ink.Amber : Ink.Faint;
            var center = X(point);
            draw.Circle(center, Campaign.JumpRadius * 0.79f, Ink.Alpha(color, 118), 1.6f);
            draw.Circle(center, 62, Ink.Alpha(color, 100), 3, 24);
            draw.Glow(center, 380, Ink.Alpha(color, 38));
            draw.Dash(center - Vector2.Normalize(center) * 210, center, Ink.Alpha(color, 120), 19, 1.6f);
            draw.Center($"LANE / {Catalog.Sector(at).Mark}", center + new Vector2(0, -22), 18, color);
        }
        foreach (var rock in current.Rocks)
        {
            if (!ClearFlightBounds(rock.Position, rock.Radius * 1.85f)) continue;
            var point = X(rock.Position);
            var radius = rock.Radius;
            var tint = rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint;
            draw.Sprite(art.Rock(spec.Biome, rock.Id.Value), point, radius * 2.45f, radius * 2.45f,
                rock.Id.Value * .67f, Color.White);
            if (!rock.Scanned) continue;
            DrawAssayedSeam(rock, point, tint);
            if (compressedContacts || Numerics.DistanceSquared(ship.Position, rock.Position) >= 640 * 640) continue;
            draw.Dash(point + new Vector2(radius + 5, -radius + 9), point + new Vector2(radius + 5, radius - 3),
                Ink.Alpha(tint, 120), 9, 1.15f);
        }
        foreach (var debris in current.Flotsam)
        {
            if (!ClearFlightBounds(debris.Position, 24)) continue;
            var point = X(debris.Position);
            var color = Procedural.Materials[(int)debris.Material];
            var upper = point + new Vector2(-1, -7);
            var lower = point + new Vector2(2, 6);
            var left = point + new Vector2(-6, 0);
            var right = point + new Vector2(6, -2);
            draw.Glow(point, 30, Ink.Alpha(color, 88));
            draw.Line(left, upper, Ink.Mix(color, Ink.Text, .36f), 1.9f);
            draw.Line(upper, right, color, 2);
            draw.Line(right, lower, color, 2);
            draw.Line(lower, left, Ink.Alpha(color, 190), 1.5f);
        }
        foreach (var (contact, _) in detailContacts) DrawShipModel(contact, false);
        DrawShipModel(ship, true);
        var shotsDrawn = 0;
        var shotLimit = compressedContacts ? 18 : 240;
        foreach (var shot in campaign.State.Shots)
        {
            if (shotsDrawn >= shotLimit) break;
            if (!ClearFlightBounds(shot.Position, 48)) continue;
            if (compressedContacts && Numerics.DistanceSquared(shot.Position, ship.Position) > 470 * 470) continue;
            shotsDrawn++;
            DrawProjectile(shot, compressedContacts);
        }
        draw.End();
        draw.Begin(WorldMatrix, BlendState.Additive);
        effects.Draw(draw, WorldMatrix, FlightSafe, compressedContacts);
        draw.End();
        if (deck != Deck.Cockpit) return;
        sortieTargetPresented = false;
        lockedGateCuePresented = false;
        draw.Begin();
        DrawContactMarkers();
        DrawStationCallout(current);
        var sortie = SortieTaskFor(ship, current);
        DrawWaypoint(ship, current, sortie);
        if (sortie == SortieTask.Complete) DrawFlightLabels(ship, current);
        draw.End();
    }

    private void DrawAssayedSeam(Rock rock, Vector2 point, Color tint)
    {
        var heading = rock.Id.Value * .67f;
        var axis = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var across = new Vector2(-axis.Y, axis.X);
        var stretch = rock.Radius * .54f;
        var start = point - axis * stretch - across * (.22f * stretch);
        var notch = point - axis * (.27f * stretch) + across * (.19f * stretch);
        var ridge = point + axis * (.33f * stretch) - across * (.05f * stretch);
        var end = point + axis * stretch + across * (.25f * stretch);
        var pressure = (int)Math.Min(96, rock.Fracture * 9);
        draw.Glow(notch, rock.Radius * 1.15f, Ink.Alpha(tint, 34 + pressure));
        var seam = Ink.Alpha(tint, 123 + pressure);
        draw.Line(start, notch, seam, 1.7f);
        draw.Line(notch, ridge, seam, 2.3f);
        draw.Line(ridge, end, seam, 1.5f);
        if (!compressedContacts && rock.TraceRemaining > 0)
            draw.Line(ridge, ridge + across * (.34f * stretch), Ink.Mix(tint, Ink.Text, .42f), 1.45f);
    }

    private void DrawProjectile(Projectile shot, bool sparse)
    {
        var point = X(shot.Position);
        var velocity = X(shot.Velocity);
        if (velocity.LengthSquared() == 0) return;
        var axis = Vector2.Normalize(velocity);
        var across = new Vector2(-axis.Y, axis.X);
        var tint = Procedural.Banners[(int)shot.Banner];
        if (sparse)
        {
            var tail = point - axis * 13;
            switch (shot.Banner)
            {
                case Banner.Meridian:
                    draw.Line(tail + across * 2.2f, point, tint, 1.25f);
                    draw.Line(tail - across * 2.2f, point, tint, 1.25f);
                    break;
                case Banner.Cinder:
                    draw.Line(tail + across * 3.5f, point, tint, 1.8f);
                    draw.Line(tail - across * 3.5f, point, tint, 1.8f);
                    break;
                case Banner.Vesper:
                    var angle = MathF.Atan2(axis.Y, axis.X);
                    draw.Arc(tail, 4, angle - .95f, 1.9f, tint, 1.6f, 6);
                    draw.Line(point - axis * 6, point, tint, 1.5f);
                    break;
                default:
                    draw.Line(tail, point, tint, 2.6f);
                    break;
            }
            draw.Line(point - .8f * axis, point + 2 * axis, Ink.Mix(tint, Color.White, .66f), 1.5f);
            return;
        }

        var core = Ink.Mix(tint, Color.White, .72f);
        switch (shot.Banner)
        {
            case Banner.Freehold:
                draw.Line(point - axis * 26, point, Ink.Alpha(tint, 110), 5);
                draw.Line(point - axis * 17, point, core, 1.7f);
                break;
            case Banner.Meridian:
                var rear = point - axis * 30;
                draw.Line(rear + across * 4, point, tint, 1.6f);
                draw.Line(rear - across * 4, point, tint, 1.6f);
                draw.Line(point - axis * 13, point, core, 1.4f);
                break;
            case Banner.Cinder:
                var tail = point - axis * 17;
                draw.Line(tail + across * 5, point, Ink.Alpha(tint, 185), 3);
                draw.Line(tail - across * 5, point, Ink.Alpha(tint, 185), 3);
                draw.Line(point - axis * 7, point + axis * 3, core, 2.8f);
                break;
            case Banner.Vesper:
                var tipAngle = MathF.Atan2(axis.Y, axis.X);
                draw.Arc(point - axis * 5, 7, tipAngle - 1.18f, 2.36f, core, 1.8f, 14);
                draw.Arc(point - axis * 15, 11, tipAngle - .83f, 1.66f, tint, 1.65f, 14);
                draw.Line(point - axis * 34, point - axis * 12, Ink.Alpha(tint, 105), 2.4f);
                break;
        }
        draw.Glow(point, 21, Ink.Alpha(tint, 100));
    }

    private void DrawFlightLabels(Ship ship, Sector sector)
    {
        if (compressedContacts) return;
        var shown = 0;
        foreach (var rock in sector.Rocks)
        {
            if (!rock.Scanned || Numerics.DistanceSquared(ship.Position, rock.Position) > 640 * 640 ||
                !ClearFlightBounds(rock.Position, rock.Radius * 1.85f)) continue;
            var label = rock.TraceRemaining == 0 ? $"{rock.Units:00} t {ShortMaterial(rock.Material)}" :
                $"{rock.Units:00} t {ShortMaterial(rock.Material)} · TRACE";
            var at = Project(rock.Position);
            var width = (int)Math.Ceiling(draw.Mono.Measure(label, 14)) + 12;
            var box = new Rectangle((int)at.X - width / 2, (int)(at.Y + rock.Radius * 1.44f * zoom + 10), width, 21);
            if (!Reserve(box, 4)) continue;
            draw.Box(box, Ink.Alpha(Ink.Background, 198));
            draw.Center(label, new(box.Center.X, box.Top + 3), 14, Procedural.Materials[(int)rock.Material]);
            if (++shown == 8) break;
        }
    }

    private static float StationRadius(Port port) => Math.Max((218 + port.Level * 25) * .72f, Campaign.BerthRadius + 32);

    private float VisibleStationRadius(Port port, Sector sector, Ship ship)
    {
        var fullRadius = StationRadius(port);
        if (ClearFlightBounds(Numerics.Zero, fullRadius)) return fullRadius;
        if (!ShowDockAction(ship, sector)) return 0;
        if (ClearFlightBounds(Numerics.Zero, BerthRingBounds)) return BerthRingBounds;
        return ClearFlightBounds(Numerics.Zero, BerthBeaconBounds) ? BerthBeaconBounds : 0;
    }

    private void DrawBerthApproach(Port port, bool showRing)
    {
        var paint = Procedural.Banners[(int)port.Owner];
        if (showRing) draw.Circle(Vector2.Zero, Campaign.BerthRadius, Ink.Alpha(paint, 160), 1.5f, 48);
        draw.Circle(Vector2.Zero, 21, paint, 1.6f, 24);
        Glyph(port.Owner, Vector2.Zero, 10, paint);
    }

    private void DrawStationModel(Port port, Sector current)
    {
        var paint = Procedural.Banners[(int)port.Owner];
        var size = 218 + port.Level * 25;
        draw.Circle(Vector2.Zero, Campaign.BerthRadius, Ink.Alpha(paint, 145), 1.4f, 48);
        draw.Circle(Vector2.Zero, Campaign.BerthRadius + 18, Ink.Alpha(paint, 49), 1.2f, 48);
        if (ClearFlightBounds(Numerics.Zero, 224)) draw.Glow(Vector2.Zero, 445, Ink.Alpha(paint, 42));
        var original = port.FrameOrigin ?? port.Owner;
        var rotation = reducedMotion ? 0 : worldTime * .075f;
        draw.Sprite(art.Station(original), Vector2.Zero, size, size, rotation, Color.White);
        foreach (var facility in Catalog.Facilities)
        {
            if (!port.Has(facility)) continue;
            var angle = (int)facility * MathF.PI / 3 + rotation;
            var axis = X(Campaign.Unit(angle));
            var mount = axis * (size * .47f);
            draw.Sprite(art.PortModule(original, facility), mount, size * .32f, size * .32f, angle, Color.White);
            if (facility == Facility.Refinery && port.Processing.LastRefinedAt >= 0 &&
                campaign.State.Tick - port.Processing.LastRefinedAt < Campaign.TicksPerSecond)
                draw.Glow(mount + axis * 12, 37, Ink.Alpha(Ink.Mint, 112));
        }
        draw.Circle(Vector2.Zero, 21, Ink.Background, 20f, 20);
        Glyph(port.Owner, Vector2.Zero, 12, paint);
        if (current.HostileSeconds > 0)
            draw.Circle(Vector2.Zero, Campaign.BerthRadius + 29, Ink.Alpha(Ink.Red, 145), 2.6f, 24);
    }

    private void DrawStationCallout(Sector sector)
    {
        if (sector.Port is not { } port) return;
        var radius = StationRadius(port);
        if (!ClearFlightBounds(Numerics.Zero, radius)) return;
        var position = Project(Numerics.Zero);
        var distance = radius * zoom + 118;
        ReadOnlySpan<Vector2> sides = [new(1, 0), new(-1, 0), new(0, 1)];
        var name = PortName(sector.Id);
        var width = (int)MathF.Ceiling(draw.Mono.Measure(name, 17)) + 28;
        foreach (var offset in sides)
        {
            var center = position + offset * distance;
            var card = new Rectangle((int)center.X - width / 2, (int)center.Y - 24, width, 48);
            if (!Reserve(card, 7)) continue;
            var ownerColor = Procedural.Banners[(int)port.Owner];
            draw.Box(new(card.X + 2, card.Y + 3, card.Width, card.Height), Ink.Shadow);
            draw.GradRect(card, Ink.CardTop, Ink.Inset);
            draw.Outline(card, Ink.BorderBright);
            draw.Rect(card.X + 1, card.Y + 1, Math.Max(0, card.Width - 2), 2, ownerColor);
            draw.CornerBrackets(card, ownerColor, 6, 1);
            draw.Center(name, new(card.Center.X, card.Top + 8), 17, ownerColor);
            draw.Center($"BERTH {port.Level} / {port.Integrity}/{port.MaximumIntegrity}", new(card.Center.X, card.Top + 28), 13, Ink.Dim);
            break;
        }
    }

    private void DrawShipModel(Ship ship, bool player)
    {
        var position = X(ship.Position);
        var aim = X(Campaign.Unit(ship.Heading));
        var tint = Procedural.Banners[(int)ship.Banner];
        var size = Campaign.ShipRadius(ship) * (player ? 3.1f : 2.7f);
        if (!ship.Docked && (!compressedContacts || player) && ClearFlightBounds(ship.Position, size * 1.56f))
            DrawDrive(ship, position, aim, size, tint, player);
        DrawShipAssembly(ship, position, size, ship.Heading, player || !compressedContacts);
        if (ship.ShieldDelay > 164 && ship.Shield > 0 && (!compressedContacts || player))
            draw.Circle(position, size * .57f, Ink.Alpha(tint, (ship.ShieldDelay - 164) * 3), 2, 24);
        if (player)
        {
            draw.Circle(position, size * .67f, Ink.Alpha(tint, 86), 1.25f, 24);
            var carat = position + aim * (size * .84f);
            draw.Line(carat - aim * 9, carat, tint, 1.4f);
        }
    }

    private void DrawDrive(Ship ship, Vector2 center, Vector2 forward, float size, Color tint, bool player)
    {
        var output = ship.DriveOutput;
        var socket = Sockets[(int)ship.Banner].Engine;
        var rear = center + forward * (socket.X * size);
        var across = new Vector2(-forward.Y, forward.X);
        var flank = across * (socket.Y * size);
        if (output.Thrust > .025f)
        {
            var length = size * (.12f + output.Thrust * (reducedMotion ? .36f : .66f));
            var core = Ink.Mix(tint, Ink.Text, .48f);
            for (var side = -1; side <= 1; side += 2)
            {
                var throat = rear + flank * side;
                var tail = throat - forward * length;
                switch (ship.Banner)
                {
                    case Banner.Cinder:
                        tail = rear - forward * length;
                        draw.Line(throat, tail, Ink.Alpha(tint, 157), size * .044f);
                        break;
                    case Banner.Vesper:
                        draw.Line(throat, Vector2.Lerp(throat, tail, .64f), Ink.Alpha(tint, 120), size * .044f);
                        draw.Line(Vector2.Lerp(throat, tail, .54f), tail + across * (size * .12f * side),
                            Ink.Alpha(tint, 92), size * .022f);
                        break;
                    case Banner.Meridian:
                        draw.Line(throat, Vector2.Lerp(throat, tail, .59f), Ink.Alpha(tint, 153), size * .066f);
                        draw.Line(Vector2.Lerp(throat, tail, .72f), tail, Ink.Alpha(tint, 109), size * .044f);
                        break;
                    default:
                        draw.Line(throat, tail, Ink.Alpha(tint, 140), size * .061f);
                        break;
                }
                draw.Line(throat, Vector2.Lerp(throat, tail, .31f), core, size * .027f);
            }
            if (!reducedMotion)
            {
                draw.Glow(rear, size * .91f, Ink.Alpha(tint, (int)(78 * output.Thrust)));
                effects.Exhaust(rear + flank, forward, tint, output.Thrust);
            }
        }
        else if (player && ship.Velocity.LengthSquared() > 120 * 120 && !reducedMotion)
        {
            var drift = Vector2.Normalize(X(ship.Velocity));
            draw.Line(rear, rear - drift * (size * .22f), Ink.Alpha(Ink.Dim, 68), 1.25f);
        }

        if (output.Brake > .08f && (player || !reducedMotion))
        {
            var length = size * (.09f + output.Brake * .18f);
            var nozzle = center + forward * (size * .27f);
            draw.Line(nozzle + flank, nozzle + flank + forward * length + across * (length * .51f), Ink.Amber, 1.7f);
            draw.Line(nozzle - flank, nozzle - flank + forward * length - across * (length * .51f), Ink.Amber, 1.7f);
        }
    }

    private void DrawShipAssembly(Ship ship, Vector2 center, float size, float heading, bool detail)
    {
        draw.Sprite(art.Ship(ship.Banner, ship.Hull), center, size, size, heading, Color.White);
        if (!detail) return;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading)) * size;
        var across = new Vector2(-forward.Y, forward.X);
        var sockets = Sockets[(int)ship.Banner];
        var tint = Procedural.Banners[(int)ship.Banner];
        Vector2 At(Vector2 point) => center + forward * point.X + across * point.Y;
        if (ship.Fit.Scanner == Module.SurveyArray)
        {
            var mount = At(sockets.Scanner);
            var tip = mount - across * .13f;
            draw.Line(At(new(sockets.Scanner.X, sockets.Scanner.Y * .54f)), mount, tint, size * .041f);
            draw.Line(mount, tip, Ink.Mint, size * .026f);
            draw.Line(tip - forward * .07f, tip + forward * .07f, Ink.Mint, size * .018f);
            draw.Glow(tip, size * .15f, Ink.Alpha(Ink.Mint, 76));
        }
        if (ship.Fit.Beam != Module.StarterBeam)
        {
            var mount = At(sockets.Tool);
            draw.Line(mount, mount + forward * .15f, Ink.Alpha(tint, 192), size * .06f);
            draw.Line(mount + forward * .12f, mount + forward * .18f, Ink.Text, size * .034f);
        }
        if (ship.Fit.Gun == Module.ArcLance)
        {
            var mount = At(sockets.Gun);
            draw.Line(mount, mount + forward * .20f, tint, size * .052f);
            draw.Line(mount + forward * .10f, mount + forward * .24f, Ink.Text, size * .022f);
        }
        if (ship.Fit.Hold != Module.Rack || ship.Cargo.Total > ship.Capacity / 2)
        {
            var cargo = At(sockets.Cargo);
            var support = At(new(sockets.Cargo.X, sockets.Cargo.Y * .57f));
            draw.Line(support - forward * .099f, cargo - forward * .099f, tint, size * .047f);
            draw.Line(support + forward * .039f, cargo + forward * .039f, tint, size * .047f);
            draw.Line(cargo - forward * .17f, cargo + forward * .09f, Ink.Alpha(tint, 170), size * .064f);
            draw.Line(cargo - forward * .14f, cargo + forward * .043f, Ink.Text, size * .018f);
        }
    }

    private enum SortieTask { Complete, Survey, Cut, Collect, Berth, Sell, Depart, FindExchange }

    private SortieTask SortieTaskFor(Ship ship, Sector sector)
    {
        var sold = campaign.State.Progress.Sold;
        if (sold >= Campaign.FirstSaleTons || compressedContacts) return SortieTask.Complete;
        var canSellHere = sector.Port is { } port && port.Has(Facility.Exchange) && campaign.Accessible(ship.Banner, sector.Id);
        if (ship.Docked)
            return ship.Cargo.Total == 0 ? SortieTask.Depart : canSellHere ? SortieTask.Sell : SortieTask.FindExchange;
        if (ship.Cargo.Total > 0 && (sold + ship.Cargo.Total >= Campaign.FirstSaleTons || ship.Cargo.Total == ship.Capacity))
            return canSellHere ? SortieTask.Berth : SortieTask.FindExchange;
        if (LooseSample(ship, sector) is not null) return SortieTask.Collect;
        return sector.Rocks.Any(rock => rock.Scanned) ? SortieTask.Cut : SortieTask.Survey;
    }

    private static Flotsam? LooseSample(Ship ship, Sector sector)
    {
        if (ship.Cargo.Total >= ship.Capacity) return null;
        var nearest = sector.Flotsam.MinBy(sample => Numerics.DistanceSquared(sample.Position, ship.Position));
        return nearest is not null && Numerics.DistanceSquared(nearest.Position, ship.Position) < 350 * 350 ? nearest : null;
    }

    private void DrawWaypoint(Ship ship, Sector sector, SortieTask sortie)
    {
        if (constructionAnchor == sector.Id && sector.Port is null)
        {
            DrawWaypointMarker(ship, Numerics.Zero, "ORBITAL ANCHOR", 16, true);
            return;
        }
        if (LockedGate(ship) is { } gate)
        {
            lockedGateCuePresented = DrawWaypointMarker(ship, gate, Catalog.Sector(selectedJump).Mark, 211, false, Campaign.JumpRadius);
            return;
        }
        if (sortie == SortieTask.Cut)
        {
            var aimed = campaign.AimedRock();
            var rock = aimed is { Scanned: true } ? aimed : sector.Rocks.Where(rock => rock.Scanned)
                .MinBy(rock => Numerics.DistanceSquared(ship.Position, rock.Position));
            if (rock is not null)
                DrawWaypointMarker(ship, rock.Position, aimed == rock ? "CUTTER ON SEAM" : "SURVEYED SEAM", rock.Radius, true);
            return;
        }
        if (sortie == SortieTask.Collect)
        {
            if (LooseSample(ship, sector) is { } sample)
                DrawWaypointMarker(ship, sample.Position, "LOOSE ORE", 18, true);
            return;
        }
        if (sortie == SortieTask.Berth)
        {
            DrawWaypointMarker(ship, Numerics.Zero, "EXCHANGE BERTH", Campaign.BerthRadius, !berthCuePresented);
            return;
        }
        if (sortie != SortieTask.Complete) return;
        if (sector.Port is not null && !berthCuePresented)
            DrawWaypointMarker(ship, Numerics.Zero, "BERTH", Campaign.BerthRadius, true);
        else if (sector.Port is not null && ship.Position.LengthSquared() > 670 * 670)
            DrawWaypointMarker(ship, Numerics.Zero, "ANCHOR", 212, false);
        else if (selectedJump != sector.Id && Campaign.Connected(sector.Id, selectedJump))
            DrawWaypointMarker(ship, Campaign.Gate(sector.Id, selectedJump), Catalog.Sector(selectedJump).Mark, 211, false);
    }

    private Numerics? LockedGate(Ship ship) => laneLocked && !ship.Docked && Campaign.Connected(ship.Sector, selectedJump)
        ? Campaign.Gate(ship.Sector, selectedJump) : null;

    private bool DrawWaypointMarker(Ship ship, Numerics target, string label, float targetRadius, bool markVisible, float arrivalRadius = 0)
    {
        var pt = Project(target);
        if (markVisible && ClearFlightBounds(target, targetRadius * 1.24f + 8))
        {
            var radius = (targetRadius * 1.24f + 6) * zoom;
            ReadOnlySpan<Vector2> corners = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
            foreach (var corner in corners)
            {
                var edge = pt + corner * radius;
                var arm = MathF.Min(11, radius / 2);
                draw.Line(edge, edge - new Vector2(corner.X * arm, 0), Ink.Amber, 1.6f);
                draw.Line(edge, edge - new Vector2(0, corner.Y * arm), Ink.Amber, 1.6f);
            }
            sortieTargetPresented = true;
            return true;
        }
        if (!markVisible && ClearFlightBounds(target, targetRadius)) return true;

        var origin = Project(ship.Position);
        var delta = pt - origin;
        if (delta.LengthSquared() < 1) return false;
        var direction = Vector2.Normalize(delta);
        var pin = Vector2.Clamp(origin + direction * 500, new(115, 225), new(1327, 633));
        var distance = Numerics.Distance(target, ship.Position);
        var range = arrivalRadius > 0 ? MathF.Max(0, MathF.Ceiling(distance - arrivalRadius)) : distance;
        var labelText = $"{label} {range:0} u";
        var width = (int)MathF.Ceiling(draw.Mono.Measure(labelText, 15)) + 39;
        ReadOnlySpan<Vector2> shifts = [Vector2.Zero, new(0, -48), new(0, 48), new(-110, 0), new(110, 0)];
        foreach (var shift in shifts)
        {
            var at = pin + shift;
            var box = new Rectangle((int)at.X - width / 2, (int)at.Y - 16, width, 33);
            if (!Reserve(box, 8)) continue;
            draw.Box(box, Ink.Alpha(Ink.Background, 238));
            draw.Outline(box, Ink.Border);
            var tip = new Vector2(box.Left + 15, box.Center.Y);
            var normal = new Vector2(-direction.Y, direction.X);
            draw.Line(tip - direction * 7 + normal * 5, tip, Ink.Amber, 1.65f);
            draw.Line(tip - direction * 7 - normal * 5, tip, Ink.Amber, 1.65f);
            draw.Text(labelText, box.Left + 29, box.Top + 7, 15, Ink.Amber);
            sortieTargetPresented = markVisible;
            return true;
        }
        return false;
    }

    private void DrawCockpit()
    {
        var ship = campaign.Flagship;
        var sector = campaign.Local;
        var tint = Procedural.Banners[(int)ship.Banner];
        var console = new Rectangle(32, 735, 1376, 136);
        draw.BevelPanel(console, Ink.PanelTop, Ink.PanelBottom, Ink.BorderBright, Ink.Amber, corners: true, grid: false, shadow: true);
        draw.Rect(40, 736, 1360, 2, Ink.Alpha(Ink.Amber, 75));

        // Bay 1: Ship identity & flight telemetry
        draw.Card(new(46, 748, 286, 110), Ink.CardTop, Ink.Inset, Ink.Border, tint, 3);
        draw.Head(ship.Name, 60, 755, 32, Ink.Text);
        draw.Text($"{Catalog.Ship(ship.Hull).Name.ToUpperInvariant()} / HELM", 60, 793, 14, Ink.Amber);
        draw.Rect(60, 816, 256, 1, Ink.Line);
        var heading = ((int)(ship.Heading * 180 / MathF.PI) + 360) % 360;
        draw.Text($"VEL {ship.Velocity.Length():000} U/S", 60, 825, 14, Ink.Text);
        draw.Right($"HDG {heading:000} DEG", 316, 825, 14, Ink.Cyan);

        // Bay 2: Vital gauges (Hull, Shield, Hold, Heat)
        var hullFrac = ship.HitPoints / Math.Max(1f, ship.MaximumHull);
        var hullCritical = hudBump > .15f || hullFrac < 0.35f;
        Gauge("HULL", $"{ship.HitPoints:0}/{ship.MaximumHull}", 355, 757, hullFrac,
            hullCritical ? Ink.Red : Ink.Mint, hullCritical);
        Gauge("SHIELD", $"{ship.Shield:0}/{ship.MaximumShield}", 355, 812, ship.Shield / Math.Max(1f, ship.MaximumShield), Ink.Cyan);
        Gauge("HOLD", $"{ship.Cargo.Total}/{ship.Capacity} T", 610, 757, (float)ship.Cargo.Total / Math.Max(1, ship.Capacity), tint);
        var output = FlightPerformance.ThrustOutput(ship.Heat);
        var thermal = output < .995f ? $"{ship.Heat:0}% / MAX {output:0%}" : $"{ship.Heat:0}%";
        var heatHot = output < .995f || ship.Heat >= 85f;
        Gauge("HEAT", thermal, 610, 812, ship.Heat / 100f, heatHot ? Ink.Red : Ink.Amber, heatHot);
        if (ship.OverheatMask != 0 || ship.RepairPaste > 0)
            draw.Text($"OVH:{Convert.ToString(ship.OverheatMask, 2)}  PASTE:{ship.RepairPaste}", 610, 847, 11, ship.OverheatMask != 0 ? Ink.Red : Ink.Dim);

        // Bay 3: Sculpted radar housing
        draw.Rect(855, 748, 1, 110, Ink.Line);
        DrawRadar(938, 802, sector, ship);
        draw.Rect(1020, 748, 1, 110, Ink.Line);

        // Bay 4: Mission / Berth Action
        if (ShowDockAction(ship, sector)) DrawDockAction(ship, sector);
        else
        {
            var instruction = FlightInstruction(ship, sector);
            draw.Text(instruction.Topic, 1040, 755, 14, Ink.Amber);
            draw.Head(instruction.Action, 1040, 775, 25, Ink.Text);
            draw.Text(instruction.Hint, 1040, 816, 13, Ink.Dim);
        }
        DrawRadioAlert(sector);
        DrawOutliner();
        if (ShowCharterAward)
            Button(CharterAction, "CHARTER AWARD [F3]", () => Navigate(Deck.Charter), true, true);
    }

    private bool outlinerOpen = true;

    private void DrawOutliner()
    {
        var snap = campaign.GetOutlinerSnapshot();
        if (snap.Squadrons.Count == 0 && snap.Ships.Count == 0 && snap.Relays.Count <= 1) return;
        var x = 1144;
        var y = 84;
        var w = 264;
        if (!outlinerOpen)
        {
            Button(new(x + w - 122, y, 122, 26), "OUTLINER [+]", () => outlinerOpen = true, true, false);
            return;
        }
        var rows = Math.Min(snap.Squadrons.Count, 3) + Math.Min(snap.Ships.Count, 4) + Math.Min(snap.Relays.Count, 3);
        var h = 44 + rows * 20 + (snap.Squadrons.Count > 0 ? 18 : 0) + (snap.Ships.Count > 0 ? 18 : 0) + (snap.Relays.Count > 0 ? 18 : 0);
        RectPanel(new(x, y, w, h));
        draw.Rect(x + 1, y + 1, w - 2, 2, Ink.Alpha(Ink.Amber, 120));
        draw.Text("OUTLINER", x + 12, y + 8, 13, Ink.Amber);
        Button(new(x + w - 42, y + 4, 34, 22), "[-]", () => outlinerOpen = false, true, false);
        var cy = y + 32;
        if (snap.Squadrons.Count > 0)
        {
            draw.SectionRule(x + 12, cy, w - 24, "SQUADRONS", Ink.Cyan);
            cy += 16;
            for (var i = 0; i < Math.Min(snap.Squadrons.Count, 3); i++)
            {
                var sq = snap.Squadrons[i];
                var q = sq.Queued > 0 ? $" +{sq.Queued}" : "";
                draw.Text($"{sq.Name}", x + 12, cy, 12, Ink.Text);
                draw.Right($"{sq.ActiveMembers}/{sq.TargetCount}{q}", x + w - 12, cy, 12, sq.ActiveMembers < sq.TargetCount ? Ink.Amber : Ink.Mint);
                cy += 20;
            }
        }
        if (snap.Ships.Count > 0)
        {
            draw.SectionRule(x + 12, cy, w - 24, "FLEET", Ink.Amber);
            cy += 16;
            for (var i = 0; i < Math.Min(snap.Ships.Count, 4); i++)
            {
                var sh = snap.Ships[i];
                draw.Text($"{sh.Name}", x + 12, cy, 12, sh.NeedsAttention ? Ink.Red : Ink.Text);
                draw.Right(sh.Duty.ToString().ToUpperInvariant(), x + w - 12, cy, 11, Ink.Dim);
                cy += 20;
            }
        }
        if (snap.Relays.Count > 0)
        {
            draw.SectionRule(x + 12, cy, w - 24, "RELAYS", Ink.Mint);
            cy += 16;
            for (var i = 0; i < Math.Min(snap.Relays.Count, 3); i++)
            {
                var r = snap.Relays[i];
                draw.Text(r.Name, x + 12, cy, 12, r.Critical ? Ink.Red : Ink.Text);
                draw.Right($"{r.SupplySeconds}s", x + w - 12, cy, 12, r.Critical ? Ink.Red : Ink.Mint);
                cy += 20;
            }
        }
    }

    private void DrawDockAction(Ship ship, Sector sector)
    {
        draw.Text("BERTH", 1040, 755, 14, Ink.Amber);
        draw.Head(PortName(sector.Id), 1040, 774, 25, Ink.Text);
        if (ship.Docked)
        {
            draw.BadgeRight(1380, 754, "CLAMPS LOCKED", Ink.Mint, true);
            Button(DockAction, "OPEN STATION SERVICES [F4]", () => Navigate(Deck.Station), true, true);
        }
        else
        {
            var inRing = ship.Position.LengthSquared() <= Campaign.BerthRadius * Campaign.BerthRadius;
            var slowEnough = ship.Velocity.LengthSquared() <= Campaign.MaximumDockSpeed * Campaign.MaximumDockSpeed;
            var accessible = campaign.Accessible(ship.Banner, sector.Id);
            var canDock = inRing && slowEnough && accessible;
            var badge = !accessible ? ("CLOSED", Ink.Red) : !inRing ? ("OUT OF RING", Ink.Dim) :
                !slowEnough ? ("BRAKE TO DOCK", Ink.Amber) : ("READY", Ink.Mint);
            draw.BadgeRight(1380, 754, badge.Item1, badge.Item2, canDock);
            var label = !accessible ? "BERTH CLOSED" : !inRing ? "APPROACH RING · SPACE BRAKES" :
                !slowEnough ? $"SPACE TO BRAKE · {Campaign.MaximumDockSpeed} U/S LIMIT" : "REQUEST DOCK [E]";
            Button(DockAction, label, ToggleHelmBerth, canDock, canDock);
        }
    }

    private void DrawRadioAlert(Sector sector)
    {
        foreach (var notice in campaign.State.Log)
        {
            if (campaign.State.Tick - notice.Tick > 6 * Campaign.TicksPerSecond) break;
            if (notice.Kind != NoticeKind.Alert || toastSeconds > 0 && notice.Text == toast) continue;
            DrawRadioLine("RADIO", notice.Text);
            return;
        }
        if (campaign.HasCriticalRelayReserve(sector.Id) && sector.Port is { } port)
        {
            var status = port.SupplySeconds > 0 ? $"relay has {port.SupplySeconds}s of reserve" : "relay is offline";
            DrawRadioLine("RELAY", $"{Catalog.Sector(sector.Id).Name} {status}. Deliver flux cells to its depot.");
        }
    }

    private void DrawRadioLine(string label, string message)
    {
        draw.Text(label, 53, 878, 13, Ink.Red);
        var width = draw.Mono.Measure(message, 15);
        var size = Math.Min(15, 1245 * 15 / Math.Max(1, width));
        draw.Text(message, 116, 877, size, Ink.Dim);
    }

    private (string Topic, string Action, string Hint) FlightInstruction(Ship ship, Sector sector)
    {
        if (LockedGate(ship) is { } gate)
        {
            var direction = gate - ship.Position;
            var bearing = ((int)MathF.Round(MathF.Atan2(direction.Y, direction.X) * 180 / MathF.PI) + 360) % 360;
            var remaining = MathF.Ceiling(direction.Length() - Campaign.JumpRadius);
            var hint = remaining > 0 ? $"{remaining:0} U TO GATE · BEARING {bearing:000}" : "IN RANGE · J JUMPS";
            return ("LOCKED GATE", Catalog.Sector(selectedJump).Name, hint);
        }
        if (constructionAnchor == sector.Id && campaign.AssessAnchor(sector.Id) is { } approach)
        {
            if (!approach.InRange) return ("CONSTRUCTION", "Approach the anchor", $"{approach.Distance} u away · build within {Campaign.AnchorRange} u");
            if (!approach.BelowSpeedLimit) return ("CONSTRUCTION", "Brake near the anchor", $"SPACE brakes · {Campaign.AnchorSpeed} u/s limit");
            return ("CONSTRUCTION", "Ready to place an orbital", "F4 · Facilities");
        }
        if (compressedContacts) return ("TACTICAL VIEW", "Fleet contacts", "Wheel up for local detail · TAB atlas");
        return SortieTaskFor(ship, sector) switch
        {
            SortieTask.Survey => ("FIRST SORTIE", "Scan nearby rocks", "Q · survey pulse"),
            SortieTask.Cut => ("FIRST SORTIE", "Cut a surveyed seam",
                mouseSteering ? "Hold R or click and hold on the seam" : "Aim the bow, then hold R"),
            SortieTask.Collect => ("FIRST SORTIE", "Collect loose ore", "Thrust toward the sample · W"),
            SortieTask.Berth => ("FIRST SALE", "Return to the exchange", "SPACE brakes · E requests dock"),
            SortieTask.Sell => ("FIRST SALE", "Sell your cargo", "Open Exchange · Sell Hold"),
            SortieTask.Depart => ("FIRST SORTIE", "Leave the berth", "E · release clamps"),
            SortieTask.FindExchange => ("FIRST SALE", "Find an open exchange",
                ship.Docked ? "E to depart · TAB to check markets" : "TAB · check markets"),
            _ => ship.Docked
                ? ("BERTH SECURE", "Station services", "F4 for market, fitting, and yard")
                : ("FLIGHT CONTROLS", Catalog.Sector(ship.Sector).Name, "TAB atlas  ·  C lock gate  ·  J jump")
        };
    }

    private void DrawRadar(float x, float y, Sector sector, Ship ship)
    {
        var center = new Vector2(x, y);
        draw.Glow(center, 102, Ink.Alpha(Ink.Cyan, 24));
        draw.Circle(center, 47, Ink.BorderBright, 1.8f);
        draw.Circle(center, 44, Ink.Inset, 6f);
        draw.Circle(center, 27, Ink.Alpha(Ink.Border, 160), 1.0f, 24);
        draw.Line(center + new Vector2(-47, 0), center + new Vector2(47, 0), Ink.Alpha(Ink.Line, 175));
        draw.Line(center + new Vector2(0, -47), center + new Vector2(0, 47), Ink.Alpha(Ink.Line, 175));
        // Cardinal housing ticks
        for (var i = 0; i < 4; i++)
        {
            var a = i * MathF.PI * 0.5f;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            draw.Line(center + dir * 43, center + dir * 49, Ink.Amber, 1.4f);
        }
        if (!reducedMotion)
        {
            var sweep = worldTime * 1.4f;
            var tip = center + new Vector2(MathF.Cos(sweep), MathF.Sin(sweep)) * 43f;
            draw.Line(center, tip, Ink.Alpha(Ink.Cyan, 78), 1.4f);
        }
        foreach (var rock in sector.Rocks)
        {
            var point = center + X(rock.Position) / 52f;
            draw.Rect(point.X, point.Y, 1.8f, 1.8f, rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint);
        }
        var player = center + X(ship.Position) / 52f;
        Span<Vector2> pips = stackalloc Vector2[20];
        var occupied = 0;
        foreach (var (contact, _, _, _) in contacts)
        {
            var offset = X(contact.Position) / 52f;
            var reach = offset.LengthSquared();
            if (reach > 42 * 42) offset *= 42f / MathF.Sqrt(reach);
            var pip = center + offset;
            if (Vector2.DistanceSquared(player, pip) < 9 * 9 ||
                sector.Port is not null && offset.LengthSquared() < 8 * 8) continue;

            var separated = true;
            foreach (var previous in pips[..occupied])
                if (Vector2.DistanceSquared(pip, previous) < 6 * 6) { separated = false; break; }
            if (!separated) continue;

            var pipColor = Procedural.Banners[(int)contact.Banner];
            draw.Rect(pip.X - 2f, pip.Y - 2f, 4, 4, pipColor);
            pips[occupied++] = pip;
            if (occupied == pips.Length) break;
        }
        if (sector.Port is { } port) Glyph(port.Owner, center, 4.6f, Procedural.Banners[(int)port.Owner]);
        draw.Circle(player, 3.4f, Ink.Text, 1.5f, 12);
        draw.Line(player, player + X(Campaign.Unit(ship.Heading)) * 7, Ink.Text, 1.6f);
    }

    private void Gauge(string label, string readout, float x, float y, float amount, Color color, bool critical = false)
    {
        if (probeDirectory is not null && draw.Mono.Measure(label, 14) + draw.Mono.Measure(readout, 15) > 203)
            throw new InvalidOperationException($"The cockpit gauge {label} could not fit its reading {readout}.");
        draw.Text(label, x, y, 14, critical ? Ink.Red : Ink.Dim);
        draw.Right(readout, x + 209, y, 15, critical ? Ink.Red : Ink.Text);
        var phase = reducedMotion ? 0f : worldTime * 24f;
        draw.SegmentedBar(x, y + 20, 209, 9, amount, color, Ink.Inset, 10, critical, phase);
    }

    private void Bar(float x, float y, float width, float height, float fraction, Color tint)
    {
        draw.Rect(x, y, width, height, Ink.Line);
        draw.Rect(x, y, width * Math.Clamp(fraction, 0, 1), height, tint);
    }

    private static string PortName(SectorId id) => id == Catalog.Home ? "Wake Exchange" : Catalog.Sector(id).Name + " Orbital";
    private static string ShortMaterial(Material material) => material switch
    {
        Material.Ice => "ICE", Material.Alloy => "ALLOY", Material.Cells => "CELLS",
        Material.Relics => "RELIC", Material.Silica => "SILICA", _ => "ORE"
    };
}
