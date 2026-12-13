using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle DockControl = new(1040, 814, 340, 38);
    private Rectangle DockAction => new(DockControl.X, DockControl.Y + FlightHudOffset, DockControl.Width, DockControl.Height);
    private const int BerthRingBounds = Campaign.BerthRadius + 3;
    private const int BerthBeaconBounds = 24;
    private bool berthRangePresented;

    private readonly (Vector2 Point, byte Tone, byte Layer)[] stars = MakeStars();
    private readonly record struct SectorVista(Vector2 Anchor, float Diameter, float Drift, float Glow);
    private readonly record struct HullSockets(Vector2 Scanner, Vector2 Tool, Vector2 Gun, Vector2 Cargo, Vector2 Engine);
    private static readonly Vector2 PlantSocket = new(-.105f, .151f);
    private bool driftVectorShown;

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
        draw.Sprite(art.Sky(sector.Biome), new Vector2(Width / 2f, canvasHeight / 2f) - skyDrift,
            Width + 204, canvasHeight + 144, 0, Color.White);
        var nebula = sector.Biome switch
        {
            Biome.Veil => new Color(101, 183, 255, 143),
            Biome.Gas => new Color(110, 234, 207, 149),
            Biome.Shards => new Color(168, 191, 255, 116),
            Biome.Dark => new Color(176, 137, 224, 93),
            _ => new Color(255, 218, 185, 184)
        };
        var field = Math.Max(Width + 120, (canvasHeight + 90) * 2);
        var center = new Vector2(Width / 2f, canvasHeight / 2f) - skyDrift * .54f;
        draw.Sprite(art.Wake, center, field, field / 2f, id.Value % 2 * MathF.PI, nebula);
        foreach (var star in stars)
        {
            var depth = star.Layer * .046f + .018f;
            var x = Loop(star.Point.X + id.Value * 113 - motionCamera.X * depth, Width + 160) - 80;
            var y = Loop(star.Point.Y * (canvasHeight + 160f) / (Height + 160) + id.Value * 69 - motionCamera.Y * depth,
                canvasHeight + 160) - 80;
            var clr = star.Layer == 0 ? new Color(238, 200, 152, (int)star.Tone) : new Color(171, 202, 230, (int)star.Tone);
            var side = star.Layer >= 2 && star.Tone > 125 ? 1.65f : 1f;
            draw.Rect(x, y, side, side, clr);
            if (star.Layer == 3 && star.Tone > 166) draw.Glow(new(x, y), 10, Ink.Alpha(clr, 36));
        }
        if (id.Value == 1)
            DrawDistantBody(Biome.Cinders, new(new(337, 287), 99, .025f, .09f), motionCamera);
        DrawDistantBody(sector.Biome, vista, motionCamera);
        draw.Vignette(Width, canvasHeight, Color.White);
        draw.End();
    }

    private void DrawDistantBody(Biome biome, SectorVista vista, Vector2 motionCamera)
    {
        var margin = vista.Diameter * .5f + 10;
        var anchor = new Vector2(vista.Anchor.X, vista.Anchor.Y * FlightHeight / Height);
        var at = Vector2.Clamp(anchor - motionCamera * vista.Drift,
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
            Campaign.ShipRadius(pilot) * FlightZoom + 13;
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
        driftVectorShown = false;
        berthRangePresented = false;
        PrepareFlightLayout(current, ship);
        var sceneryBounds = new Rectangle(0, 84, Width, FlightSafe.Bottom - 84);
        GraphicsDevice.ScissorRectangle = ScenePixels(sceneryBounds);
        draw.Begin(WorldMatrix, scissor: true);
        var gridAlpha = compressedContacts || FlightZoom < .85f ? 24 : 8;
        for (var n = -2200; n <= 2200; n += 220)
        {
            draw.Line(new(n, -2200), new(n, 2200), Ink.Alpha(Ink.Faint, gridAlpha), 0.62f);
            draw.Line(new(-2200, n), new(2200, n), Ink.Alpha(Ink.Faint, gridAlpha), 0.62f);
        }
        if (campaign.Current is { } stream) DrawStream(stream);
        draw.Circle(Vector2.Zero, Campaign.Radius, Ink.Alpha(Ink.Dim, 72), 2.3f, 96);
        if (current.Port is { } port)
        {
            var radius = VisibleStationRadius(port, current, ship);
            berthCuePresented = radius > 0;
            if (sceneryBounds.Intersects(WorldBox(Numerics.Zero, StationRadius(port))))
            {
                DrawStationModel(port, current);
                DrawBerthApproach(ship, current);
            }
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
            var locked = laneLocked && at == selectedJump;
            draw.Circle(center, locked ? Campaign.JumpRadius : Campaign.JumpRadius * .79f,
                Ink.Alpha(color, locked ? 205 : 118), locked ? 2.8f : 1.6f);
            draw.Circle(center, 62, Ink.Alpha(color, 100), 3, 24);
            draw.Glow(center, 380, Ink.Alpha(color, 38));
            draw.Dash(center - Vector2.Normalize(center) * 210, center, Ink.Alpha(color, 120), 19, 1.6f);
            draw.Center(locked ? $"JUMP ENVELOPE / {Catalog.Sector(at).Mark}" : $"LANE / {Catalog.Sector(at).Mark}",
                center + new Vector2(0, -22), 18, color);
        }
        foreach (var rock in current.Rocks)
        {
            // Scissor partial silhouettes just like stations. A large outcrop
            // remains solid even when one edge extends behind the cockpit.
            if (!sceneryBounds.Intersects(WorldBox(rock.Position, rock.Bounds + Campaign.CloudRadius + 65))) continue;
            var point = X(rock.Position);
            var radius = rock.Bounds;
            var tint = rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint;
            if (rock is { Scanned: true, Material: Material.Ice } && !compressedContacts)
                DrawVapor(rock);
            DrawStone(spec.Biome, rock, point, radius * 2.45f);
            if (!rock.Scanned) continue;
            if (rock.Body == null && rock.Radius < 50) DrawAssayedSeam(rock, point, tint);
            if (compressedContacts || Numerics.DistanceSquared(ship.Position, rock.Position) >= 640 * 640) continue;
            if (!ClearFlightBounds(rock.Position, radius + 6)) continue;
            draw.Dash(point + new Vector2(radius + 5, -radius + 9), point + new Vector2(radius + 5, radius - 3),
                Ink.Alpha(tint, 120), 9, 1.15f);
        }
        if (campaign.State.Tender is { } trip && trip.Sector == current.Id)
        {
            var destination = trip.Bay == LaunchBay.Pod ? Numerics.Zero : campaign.Find(trip.Carrier)?.Position ?? trip.Start;
            var progress = (float)(campaign.State.Tick - trip.Departed) / trip.Duration;
            var location = Numerics.Lerp(trip.Start, destination, trip.Target == null ? progress : 1 - progress);
            var point = X(location);
            draw.Circle(point, 9, Ink.Amber, 2, 6);
            draw.Line(point, point + new Vector2(4, 0), Procedural.Materials[(int)trip.Material], 4);
        }
        foreach (var debris in current.Flotsam)
        {
            if (!sceneryBounds.Intersects(WorldBox(debris.Position, debris.Body?.Extent ?? 24))) continue;
            var point = X(debris.Position);
            var color = Procedural.Materials[(int)debris.Material];
            if (debris.Body is { } piece)
            {
                draw.Glow(point, 2 * piece.Extent + 18, Ink.Alpha(color, 98));
                DrawPiece(spec.Biome, debris.Material, point, piece, 1);
                continue;
            }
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
        anchorRangePresented = false;
        lockedGateCuePresented = false;
        draw.Begin();
        DrawContactMarkers();
        DrawHelm();
        DrawDriftWarning(ship);
        DrawStreamReport(ship);
        var sortie = SortieTaskFor(ship, current);
        var needsCourseCue = claimCourse is not null || constructionAnchor == current.Id;
        if (needsCourseCue) DrawWaypoint(ship, current, sortie);
        DrawBerthRange(ship, current);
        DrawStationCallout(current);
        if (!needsCourseCue) DrawWaypoint(ship, current, sortie);
        if (!compressedContacts) DrawDriftVector(ship);
        if (sortie == SortieTask.Complete) DrawFlightLabels(ship, current);
        draw.End();
    }

    private void DrawDriftVector(Ship ship)
    {
        var velocity = X(ship.Velocity);
        var speed = velocity.Length();
        if (ship.Docked || speed < 8f) return;
        var axis = velocity / speed;
        var side = new Vector2(-axis.Y, axis.X);
        var center = Project(ship.Position);
        var start = center + axis * (Math.Max(pilotHit.Width, pilotHit.Height) * .52f + 4);
        var finish = start + axis * Math.Clamp(speed * .34f, 18, 77);
        if (!FlightSafe.Contains(start.ToPoint()) || !Reserve(Around(finish, 12), 4)) return;
        draw.Dash(start, finish, Ink.Background, 8, 4);
        draw.Dash(start, finish, Cyan, 8, 1.8f);
        draw.Line(finish - axis * 8 - side * 4, finish, Cyan, 2);
        draw.Line(finish - axis * 8 + side * 4, finish, Cyan, 2);
        driftVectorShown = true;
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
        var accent = FlightEffects.ToolColor(shot.Emitter, tint);
        switch (shot.Emitter)
        {
            case Module.PrismDriver:
                draw.Polyline([point + axis * 5, point + across * 4, point - axis * 12, point - across * 4],
                    accent, 1.8f, closed: true);
                draw.Line(point - axis * 16, point, core, 1.6f);
                return;
            case Module.StasisOrb:
                draw.Glow(point, 30, Ink.Alpha(accent, 110));
                draw.Circle(point, 7, accent, 1.4f, 16);
                draw.Circle(point, 3, core, 2, 10);
                return;
            case Module.ShieldLeech:
                var heading = MathF.Atan2(axis.Y, axis.X);
                draw.Arc(point, 7, heading + 1.8f, 2.68f, accent, 2, 12);
                draw.Arc(point - axis * 7, 8, heading + 1.8f, 2.68f, accent, 1.5f, 12);
                draw.Line(point - axis * 6, point + axis * 3, core, 2);
                return;
        }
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
                !ClearFlightBounds(rock.Position, rock.Bounds * 1.85f)) continue;
            var label = rock.TraceRemaining == 0 ? $"{rock.Units:00} t {ShortMaterial(rock.Material)}" :
                $"{rock.Units:00} t {ShortMaterial(rock.Material)} · TRACE";
            var at = Project(rock.Position);
            var width = (int)Math.Ceiling(draw.Mono.Measure(label, 14)) + 12;
            var box = new Rectangle((int)at.X - width / 2, (int)(at.Y + rock.Bounds * 1.44f * FlightZoom + 10), width, 21);
            if (!Reserve(box, 4)) continue;
            draw.Box(box, Ink.Alpha(Ink.Background, 198));
            draw.Center(label, new(box.Center.X, box.Top + 3), 14, Procedural.Materials[(int)rock.Material]);
            if (++shown == 8) break;
        }
    }

    private static float StationRadius(Port port) => Math.Max((218 + port.Level * 25) * .72f, Campaign.BerthRadius + 32);
    private float StationAngle => reducedMotion ? 0 : worldTime * .075f;

    private float VisibleStationRadius(Port port, Sector sector, Ship ship)
    {
        var fullRadius = StationRadius(port);
        if (ClearFlightBounds(Numerics.Zero, fullRadius)) return fullRadius;
        if (!ShowDockAction(ship, sector)) return 0;
        if (ClearFlightBounds(Numerics.Zero, BerthRingBounds)) return BerthRingBounds;
        return ClearFlightBounds(Numerics.Zero, BerthBeaconBounds) ? BerthBeaconBounds : 0;
    }

    private void DrawStationModel(Port port, Sector current)
    {
        var paint = Procedural.Banners[(int)port.Owner];
        var size = 218 + port.Level * 25;
        var beacon = campaign.Accessible(Banner.Freehold, current.Id) ? Cyan : Ink.Red;
        draw.Circle(Vector2.Zero, Campaign.BerthRadius, Ink.Alpha(beacon, 125), 1.4f, 64);
        draw.Circle(Vector2.Zero, Campaign.BerthRadius + 18, Ink.Alpha(paint, 49), 1.2f, 48);
        if (ClearFlightBounds(Numerics.Zero, 224)) draw.Glow(Vector2.Zero, 445, Ink.Alpha(paint, 42));
        var original = port.FrameOrigin ?? port.Owner;
        var rotation = StationAngle;
        var home = current.Id == Catalog.Home && original == Banner.Freehold;
        if (home)
        {
            draw.Sprite(art.Exchange, Vector2.Zero, size, size, 0, Color.White);
            for (var i = 0; i < 12; i++)
                draw.Arc(Vector2.Zero, Campaign.BerthRadius - 5, i * MathF.PI / 6, .34f, Ink.Alpha(beacon, 218), 2);
        }
        else draw.Sprite(art.Station(original, current.Id == Catalog.Home), Vector2.Zero, size, size, rotation, Color.White);
        foreach (var facility in Catalog.Facilities)
        {
            if (!port.Has(facility)) continue;
            var angle = (int)facility * MathF.PI / 3 + rotation;
            var axis = X(Campaign.Unit(angle));
            var mount = axis * (size * .47f);
            if (home)
            {
                var light = axis * (size * .48f);
                draw.Glow(light, 21, Ink.Alpha(Cyan, 155));
                draw.Circle(light, 2, Ink.Text, 2, 8);
            }
            else draw.Sprite(art.PortModule(original, facility), mount, size * .32f, size * .32f, angle, Color.White);
            if (facility == Facility.Refinery && port.Processing.LastRefinedAt >= 0 &&
                campaign.State.Tick - port.Processing.LastRefinedAt < Campaign.TicksPerSecond)
                draw.Glow(mount + axis * 12, 37, Ink.Alpha(Ink.Mint, 112));
        }
        if (current.HostileSeconds > 0)
            draw.Circle(Vector2.Zero, Campaign.BerthRadius + 29, Ink.Alpha(Ink.Red, 145), 2.6f, 24);
    }

    private void DrawBerthApproach(Ship ship, Sector sector)
    {
        var distanceSquared = ship.Position.LengthSquared();
        if (ship.Docked || distanceSquared < 1 || !ShowDockAction(ship, sector) ||
            !campaign.Accessible(ship.Banner, sector.Id)) return;
        var angle = MathF.Atan2(ship.Position.Y, ship.Position.X);
        const float opening = .19f;
        const float radius = Campaign.BerthRadius;
        var ready = distanceSquared <= radius * radius &&
            ship.Velocity.LengthSquared() <= Campaign.MaximumDockSpeed * Campaign.MaximumDockSpeed;
        var tint = ready ? Ink.Mint : Ink.Amber;
        draw.Arc(Vector2.Zero, radius, angle - opening, opening * 2, Ink.Alpha(tint, 202), 2.2f, 14);
        for (var sign = -1; sign <= 1; sign += 2)
        {
            var axis = X(Campaign.Unit(angle + sign * opening));
            var entry = axis * radius;
            draw.Line(entry, entry + axis * 9, tint, 1.6f);
        }
    }

    private void DrawBerthRange(Ship ship, Sector sector)
    {
        var distance = ship.Position.Length();
        if (sector.Port is not { } port || ship.Docked || distance < 1 || !ShowDockAction(ship, sector) ||
            !campaign.Accessible(ship.Banner, sector.Id)) return;
        var edge = Project(ship.Position * (Campaign.BerthRadius / distance));
        if (!BerthMarkerOnscreen(edge)) return;

        var gap = GapToBerthRing(distance);
        var speed = ship.Velocity.Length();
        var needsBrake = speed > Campaign.MaximumDockSpeed;
        var label = gap > 0 ? $"{gap} U TO BERTH RING" : needsBrake ? $"BRAKE · {MathF.Ceiling(speed):0} U/S" : "DOCK READY";
        var tint = gap > 0 || needsBrake ? Ink.Amber : Ink.Mint;
        var width = (int)MathF.Ceiling(draw.Mono.Measure(label, 17)) + 22;
        var radial = X(ship.Position) / distance;
        var cross = new Vector2(radial.Y, -radial.X);
        var pilot = Project(ship.Position);
        var mid = Vector2.Lerp(edge, pilot, .5f);
        var right = (int)MathF.Round(pilot.X + width * .38f);
        var station = WorldBox(Numerics.Zero, StationRadius(port));
        var nearEdge = edge + radial * (37 + MathF.Abs(radial.X) * width * .5f);
        ReadOnlySpan<Vector2> points = [nearEdge + cross * 33, nearEdge - cross * 33, mid + cross * 60, mid - cross * 60,
            edge + radial * (55 + MathF.Abs(radial.X) * width * .5f),
            edge + cross * (40 + MathF.Abs(cross.X) * width * .5f),
            edge - cross * (40 + MathF.Abs(cross.X) * width * .5f), new(right, pilotHit.Top - 43),
            new(right, pilotHit.Bottom + 43), new(pilotHit.Right + width / 2 + 32, pilot.Y - 42),
            new(pilotHit.Left - width / 2 - 32, pilot.Y - 42), new(station.Center.X, station.Top - 47),
            new(station.Center.X, station.Bottom + 47), new(station.Right + width / 2 + 44, station.Center.Y),
            new(station.Left - width / 2 - 44, station.Center.Y)];
        foreach (var point in points)
        {
            var rect = new Rectangle((int)MathF.Round(point.X) - width / 2, (int)MathF.Round(point.Y) - 13, width, 26);
            if (!Reserve(rect, 6)) continue;
            var end = new Vector2(Math.Clamp(edge.X, rect.Left, rect.Right), Math.Clamp(edge.Y, rect.Top, rect.Bottom));
            var lead = end - edge;
            if (lead.LengthSquared() > 36 && !pilotHit.Contains(edge.ToPoint()))
            {
                draw.Circle(edge, 3, tint, 1.6f, 12);
                draw.Line(edge + Vector2.Normalize(lead) * 4, end, Ink.Alpha(tint, 150), 1.4f);
            }
            CutFill(rect, 5, Instrument);
            CutOutline(rect, 5, Ink.Alpha(tint, 155));
            draw.Center(label, new(rect.Center.X, rect.Top + 4), 17, tint);
            berthRangePresented = true;
            break;
        }
    }

    private static int GapToBerthRing(float distance) => Math.Max(0, (int)MathF.Ceiling(distance - Campaign.BerthRadius));

    private bool BerthMarkerOnscreen(Vector2 point) =>
        point.X is >= 4 and < Width - 4 && point.Y >= FlightSafe.Top + 4 && point.Y < FlightSafe.Bottom - 4;

    private void DrawStationCallout(Sector sector)
    {
        if (sector.Port is not { } port) return;
        var radius = StationRadius(port);
        var position = Project(Numerics.Zero);
        if (!FlightSafe.Contains(position.ToPoint())) return;
        var distance = radius * FlightZoom + 118;
        ReadOnlySpan<Vector2> sides = [new(1, 0), new(-1, 0), new(0, 1)];
        var name = PortName(sector.Id);
        var width = Math.Max(172, (int)MathF.Ceiling(draw.Display.Measure(name, 23)) + 51);
        foreach (var offset in sides)
        {
            var center = position + offset * distance;
            var card = new Rectangle((int)center.X - width / 2, (int)center.Y - 24, width, 48);
            var aim = position + offset * (radius * FlightZoom + 2);
            if (!FlightSafe.Contains(aim.ToPoint()) || !Reserve(card, 7)) continue;
            var tint = Procedural.Banners[(int)port.Owner];
            var edge = center - offset * (offset.X == 0 ? card.Height / 2f : card.Width / 2f);
            if (Vector2.Dot(edge - aim, offset) > 16f)
            {
                draw.Line(aim + offset * 4, edge, Ink.Alpha(tint, 159));
                draw.Circle(aim, 3, tint, 1.3f, 12);
            }
            CutFill(card, 5, Instrument);
            CutOutline(card, 5, Ink.Alpha(tint, 145));
            Glyph(port.Owner, new(card.Left + 20, card.Top + 18), 7, tint);
            draw.Head(name, card.Left + 35, card.Top + 3, 23, Ink.Text);
            draw.Center($"BERTH {port.Level} · {port.Integrity}/{port.MaximumIntegrity}", new(card.Center.X, card.Top + 28), 14, tint);
            break;
        }
    }

    private void DrawShipModel(Ship ship, bool player)
    {
        var position = X(ship.Position);
        var aim = X(Campaign.Unit(ship.Heading));
        var tint = Procedural.Banners[(int)ship.Banner];
        var size = Campaign.ShipRadius(ship) * (player ? 3.55f : 2.7f);
        if (!ship.Docked && (!compressedContacts || player) && ClearFlightBounds(ship.Position, size * 1.56f))
            DrawDrive(ship, position, aim, size, Procedural.Pigment(ship.Fit.Paintwork.Trail, tint), player);
        DrawShipAssembly(ship, position, size, ship.Heading, player || !compressedContacts);
        if (ship.ShieldDelay > 164 && ship.Shield > 0 && (!compressedContacts || player))
            draw.Circle(position, size * .57f, Ink.Alpha(tint, (ship.ShieldDelay - 164) * 3), 2, 24);
        if (player)
        {
            var across = new Vector2(-aim.Y, aim.X);
            draw.Circle(position, size * .63f, Ink.Alpha(tint, 113), 1.3f, 36);
            draw.Arc(position, size * .63f, ship.Heading - .56f, 1.12f, tint, 2);
            var carat = position + aim * (size * .83f);
            draw.Polyline([carat - aim * 7 + across * 6, carat, carat - aim * 7 - across * 6], Ink.Background, 5);
            draw.Polyline([carat - aim * 7 + across * 6, carat, carat - aim * 7 - across * 6], tint, 2);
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

        if (Math.Abs(output.Strafe) > .025f)
        {
            var jet = -across * Math.Sign(output.Strafe);
            var start = center + jet * (size * .27f);
            for (var side = -1; side <= 1; side += 2)
            {
                var nozzle = start + forward * (size * .12f * side);
                draw.Line(nozzle, nozzle + jet * (size * Math.Abs(output.Strafe) * .66f), Cyan, 1.7f);
            }
        }
        if (output.Reverse > .025f)
            draw.Line(center + forward * (size * .31f), center + forward * (size * (.31f + output.Reverse * .36f)), Cyan, 1.7f);
        if (output.Brake > .08f && (player || !reducedMotion))
        {
            var length = size * (.09f + output.Brake * .18f);
            var nozzle = center + forward * (size * .27f);
            draw.Line(nozzle + flank, nozzle + flank + forward * length + across * (length * .51f), Ink.Amber, 1.7f);
            draw.Line(nozzle - flank, nozzle - flank + forward * length - across * (length * .51f), Ink.Amber, 1.7f);
        }
    }

    private void DrawShipAssembly(Ship ship, Vector2 center, float size, float heading, bool detail,
        bool engineering = false, Fitting? proposedFit = null)
    {
        var texture = art.PaintedHull(ship.Banner, ship.Hull, ship.Fit.Paintwork, engineering);
        draw.Sprite(texture, center, size, size, heading, Color.White);
        if (!detail) return;
        var fit = proposedFit ?? ship.Fit;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading)) * size;
        var across = new Vector2(-forward.Y, forward.X);
        if (ship.Fit.Frame != default) DrawFramePlates(ship.Fit.Frame, center, forward, across, size);
        if (ship.Fit.Paintwork != default) DrawLivery(ship.Fit.Paintwork, center, forward, across, size);
        if (ship.Fit.Paintwork.Details != default)
            DrawHullDetails(ship, center, forward, across, size);
        if (ship.Banner == Banner.Freehold && campaign.WingCrest(ship.Id) is var crest && crest != Insignia.None)
            DrawBadge(crest, center + forward * .20f, forward, across, size, Ink.Amber);
        if (ship.Fit.Rigs != default)
        {
            DrawUtilityMount(ship.Fit.Rigs.Port, center, forward, -across, size, ship.Fit.Rigs.PortOffline, ship.Heat >= 60);
            DrawUtilityMount(ship.Fit.Rigs.Starboard, center, forward, across, size, ship.Fit.Rigs.StarboardOffline, ship.Heat >= 60);
        }
        var sockets = Sockets[(int)ship.Banner];
        var tint = Procedural.Banners[(int)ship.Banner];
        Vector2 At(Vector2 point) => center + forward * point.X + across * point.Y;
        if (fit.Scanner == Module.SurveyArray)
        {
            var mount = At(sockets.Scanner);
            var tip = mount - across * .13f;
            draw.Line(At(new(sockets.Scanner.X, sockets.Scanner.Y * .54f)), mount, tint, size * .041f);
            draw.Line(mount, tip, Ink.Mint, size * .026f);
            draw.Line(tip - forward * .07f, tip + forward * .07f, Ink.Mint, size * .018f);
            draw.Glow(tip, size * .15f, Ink.Alpha(Ink.Mint, 76));
        }
        if (fit.Beam != Module.StarterBeam)
        {
            var mount = At(sockets.Tool);
            var color = FlightEffects.ToolColor(fit.Beam, Ink.Text);
            draw.Line(mount, mount + forward * .15f, Ink.Alpha(tint, 192), size * .06f);
            if (fit.Beam == Module.ForkCutter)
            {
                for (var side = -1; side <= 1; side += 2)
                {
                    var prong = mount + across * (side * .032f);
                    draw.Line(prong + forward * .09f, prong + forward * .19f, color, size * .023f);
                }
            }
            else draw.Line(mount + forward * .12f, mount + forward * .18f, color, size * .034f);
        }
        if (fit.Gun == Module.ArcLance)
        {
            var mount = At(sockets.Gun);
            draw.Line(mount - forward * .043f, mount + forward * .065f, Ink.Background, size * .099f);
            draw.Line(mount - forward * .031f, mount + forward * .052f, tint, size * .080f);
            for (var side = -1; side <= 1; side += 2)
            {
                var barrel = mount + across * (side * .026f);
                draw.Line(barrel + forward * .025f, barrel + forward * .166f, Ink.Dim, size * .025f);
                draw.Line(barrel + forward * .103f, barrel + forward * .167f, Ink.Text, size * .014f);
            }
            draw.Line(mount - across * .031f, mount + across * .031f, Cyan, size * .015f);
        }
        else if (fit.Gun is Module.PrismDriver or Module.StasisOrb or Module.ShieldLeech)
        {
            var mount = At(sockets.Gun);
            var color = FlightEffects.ToolColor(fit.Gun, tint);
            draw.Line(mount - forward * .02f, mount + forward * .085f, Ink.Background, size * .093f);
            var tip = mount + forward * .08f;
            if (fit.Gun == Module.PrismDriver)
                for (var i = -1; i <= 1; i++)
                    draw.Line(mount, tip + across * (i * .05f), color, size * .018f);
            else if (fit.Gun == Module.StasisOrb)
                draw.Circle(tip, size * .046f, color, size * .017f, 12);
            else
                draw.Arc(tip, size * .05f, heading + 1.2f, 3.88f, color, size * .021f, 12);
        }
        if (fit.Hold != Module.Rack || ship.Cargo.Total > ship.Capacity / 2)
        {
            var cargo = At(sockets.Cargo);
            var support = At(new(sockets.Cargo.X, sockets.Cargo.Y * .57f));
            draw.Line(support - forward * .099f, cargo - forward * .099f, tint, size * .047f);
            draw.Line(support + forward * .039f, cargo + forward * .039f, tint, size * .047f);
            draw.Line(cargo - forward * .17f, cargo + forward * .09f, Ink.Alpha(tint, 170), size * .064f);
            draw.Line(cargo - forward * .14f, cargo + forward * .043f, Ink.Text, size * .018f);
        }
        if (engineering && Catalog.Ship(ship.Hull).SupportsSlot(Slot.Plant))
        {
            // The engineering plate is drawn at heading zero. An exposed socket and a fitted process plant have different faces.
            var mount = At(PlantSocket);
            var bay = new Rectangle((int)(mount.X - size * .116f), (int)(mount.Y - size * .072f),
                (int)(size * .232f), (int)(size * .144f));
            var fitted = fit.Plant.HasValue;
            var fractionator = fit.Plant == Module.Fractionator;
            CutFill(bay, 5, Ink.Background);
            CutOutline(bay, 5, Ink.Mix(Cyan, Ink.Dim, .44f));
            for (var pipe = 0; pipe < 3; pipe++)
            {
                var x = bay.Left + 8 + pipe * (bay.Width - 16) / 3f;
                if (fractionator)
                    draw.Circle(new(x + 4, bay.Center.Y), (bay.Height - 12) * .32f, Cyan, 2, 12);
                else draw.Rect(x, bay.Top + 6, fitted ? 8 : 2, bay.Height - 12, fitted ? Ink.Amber : Ink.Raised);
            }
            if (!fitted)
                draw.Line(new(bay.Left + 7, bay.Bottom - 7), new(bay.Right - 7, bay.Bottom - 7), Ink.Dim, 1.3f);
        }
    }

    private enum SortieTask { Complete, Survey, Cut, Collect, Berth, Sell, Depart, FindExchange }

    private SortieTask SortieTaskFor(Ship ship, Sector sector)
    {
        var sold = campaign.State.Progress.Sold;
        if (sold >= Campaign.FirstSaleTons || compressedContacts) return SortieTask.Complete;
        var canSellHere = sector.Port is { } port && port.Has(Facility.Exchange) && campaign.Accessible(ship.Banner, sector.Id);
        if (ship.Docked)
            return ship.Payload == 0 ? SortieTask.Depart : canSellHere ? SortieTask.Sell : SortieTask.FindExchange;
        if (ship.Payload > 0 && (sold + ship.Payload >= Campaign.FirstSaleTons || ship.Cargo.Total == ship.Capacity))
            return canSellHere ? SortieTask.Berth : SortieTask.FindExchange;
        if (LooseSample(ship, sector) is not null) return SortieTask.Collect;
        return sector.Rocks.Any(rock => rock.Scanned) ? SortieTask.Cut : SortieTask.Survey;
    }

    private static Flotsam? LooseSample(Ship ship, Sector sector)
    {
        if (ship.Cargo.Total >= ship.Capacity) return null;
        var nearest = sector.Flotsam.Where(f => ship.Fit.CargoGear.Intake(ship, f.Material) > 0).MinBy(sample => Numerics.DistanceSquared(sample.Position, ship.Position));
        return nearest is not null && Numerics.DistanceSquared(nearest.Position, ship.Position) < 350 * 350 ? nearest : null;
    }

    private void DrawWaypoint(Ship ship, Sector sector, SortieTask sortie)
    {
        if (ClaimCourseInterrupted) return;
        if (constructionAnchor == sector.Id && sector.Port is null)
        {
            anchorRangePresented = DrawWaypointMarker(ship, Numerics.Zero, "ORBITAL ANCHOR", 16, true,
                Campaign.AnchorRange, showRangeAtTarget: true);
            return;
        }
        if (LockedGate(ship) is { } gate)
        {
            lockedGateCuePresented = DrawWaypointMarker(ship, gate, Catalog.Sector(selectedJump).Mark, 211, false,
                Campaign.JumpRadius, showRangeAtTarget: claimCourse is not null);
            DrawLaneDirector(ship, gate);
            return;
        }
        if (sortie is SortieTask.Cut or SortieTask.Complete && ship.Cargo.Total < ship.Capacity &&
            sector.Rocks.Find(r => r.Priority) is { } marked)
        {
            DrawWaypointMarker(ship, marked.Position, $"PROBE #{marked.Id.Value}", marked.Bounds, true, seam: marked);
            return;
        }
        if (sortie == SortieTask.Survey)
        {
            var candidate = sector.Rocks.MinBy(rock => Numerics.DistanceSquared(ship.Position, rock.Position));
            if (candidate is not null)
                DrawWaypointMarker(ship, candidate.Position, "SURVEY TARGET [Q]", candidate.Radius, true);
            return;
        }
        if (sortie == SortieTask.Cut)
        {
            var aimed = campaign.AimedRock();
            var rock = aimed is { Scanned: true } ? aimed : sector.Rocks.Where(rock => rock.Scanned)
                .MinBy(rock => Numerics.DistanceSquared(ship.Position, rock.Position));
            if (rock is not null)
                DrawWaypointMarker(ship, rock.Position, aimed == rock ? "CUTTER ON SEAM" : "SURVEYED SEAM", rock.Bounds, true, seam: rock);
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
            if (berthRangePresented) sortieTargetPresented = true;
            else DrawWaypointMarker(ship, Numerics.Zero, "BERTH RING", Campaign.BerthRadius, !berthCuePresented,
                Campaign.BerthRadius, rangeBeforeLabel: true);
            return;
        }
        if (sortie != SortieTask.Complete) return;
        if (sector.Port is not null && !berthCuePresented && !berthRangePresented)
            DrawWaypointMarker(ship, Numerics.Zero, "BERTH RING", Campaign.BerthRadius, true, Campaign.BerthRadius,
                rangeBeforeLabel: true);
        else if (sector.Port is not null && ship.Position.LengthSquared() > 670 * 670)
            DrawWaypointMarker(ship, Numerics.Zero, "ANCHOR", 212, false);
        else if (selectedJump != sector.Id && Campaign.Connected(sector.Id, selectedJump))
            DrawWaypointMarker(ship, Campaign.Gate(sector.Id, selectedJump), Catalog.Sector(selectedJump).Mark, 211, false);
    }

    private void DrawLaneDirector(Ship ship, Numerics gate)
    {
        var origin = Project(ship.Position);
        var offset = Project(gate) - origin;
        var distance = offset.Length();
        if (!(distance > 20)) return;
        var direction = offset / distance;
        var point = origin + direction * 101;
        if (!Reserve(Around(point, 23), 3)) return;
        var cross = new Vector2(-direction.Y, direction.X);
        var ahead = point + direction * 9;
        var back = point - direction * 10;
        draw.Line(back - cross * 9, ahead, Ink.Background, 5);
        draw.Line(back + cross * 9, ahead, Ink.Background, 5);
        var tint = Numerics.DistanceSquared(ship.Position, gate) <= Campaign.JumpRadius * Campaign.JumpRadius ? Ink.Mint : Ink.Amber;
        draw.Line(back - cross * 9, ahead, tint, 2.5f);
        draw.Line(back + cross * 9, ahead, tint, 2.5f);
        draw.Line(back, point, tint, 2);
    }

    private Numerics? LockedGate(Ship ship) => laneLocked && !ship.Docked && Campaign.Connected(ship.Sector, selectedJump)
        ? Campaign.Gate(ship.Sector, selectedJump) : null;

    private bool DrawWaypointMarker(Ship ship, Numerics target, string label, float targetRadius, bool markVisible,
        float arrivalRadius = 0, Rock? seam = null, bool showRangeAtTarget = false, bool rangeBeforeLabel = false)
    {
        var pt = Project(target);
        // At close range the whole survey bracket may not fit. Keep the
        // centre unobscured so the pilot can see the fracture propagation.
        if (seam != null && targetRadius * FlightZoom > FlightSafe.Height * .30f && FlightSafe.Contains(pt))
        {
            sortieTargetPresented = true;
            return true;
        }
        var visible = (markVisible || showRangeAtTarget) && ClearFlightBounds(target, targetRadius * 1.24f + 8);
        var radius = (targetRadius * 1.24f + 6) * FlightZoom;
        if (visible && markVisible)
        {
            ReadOnlySpan<Vector2> corners = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
            foreach (var corner in corners)
            {
                var edge = pt + corner * radius;
                var arm = MathF.Min(11, radius / 2);
                draw.Line(edge, edge - new Vector2(corner.X * arm, 0), Ink.Amber, 1.6f);
                draw.Line(edge, edge - new Vector2(0, corner.Y * arm), Ink.Amber, 1.6f);
            }
            if (seam is { Scanned: true })
            {
                var artColor = Procedural.Materials[(int)seam.Material];
                DrawMark(CommodityMarks[(int)seam.Material], pt + new Vector2(-radius + 9, -radius + 8), 6, artColor);
                if (seam.TraceRemaining > 0)
                    DrawMark(Mark.Relics, pt + new Vector2(radius - 9, -radius + 8), 5, Ink.Mint);
                var sweep = Math.Clamp(seam.Fracture / Campaign.Hardness(seam), 0, 1) * MathHelper.PiOver2;
                draw.Arc(pt, radius - 1, MathHelper.PiOver4, sweep, artColor, 2.3f, 14);
            }
            sortieTargetPresented = true;
            if (!showRangeAtTarget) return true;
        }
        if (!markVisible && !showRangeAtTarget && ClearFlightBounds(target, targetRadius)) return true;

        var origin = Project(ship.Position);
        var delta = pt - origin;
        if (!visible && delta.LengthSquared() < 1) return false;
        var direction = delta.LengthSquared() >= 1 ? Vector2.Normalize(delta) : new Vector2(0, -1);
        var distance = Numerics.Distance(target, ship.Position);
        var range = arrivalRadius > 0 ? MathF.Max(0, MathF.Ceiling(distance - arrivalRadius)) : distance;
        var labelText = rangeBeforeLabel ? $"{range:0} U TO {label}" :
            showRangeAtTarget ? $"{label} · {range:0} U" : $"{label} {range:0} u";
        var width = (int)MathF.Ceiling(draw.Mono.Measure(labelText, 15)) + 39;
        var margin = new Vector2(width / 2f + 10, 27);
        var min = new Vector2(FlightSafe.Left, FlightSafe.Top) + margin;
        var max = new Vector2(FlightSafe.Right, FlightSafe.Bottom) - margin;
        var pin = visible ? pt : Vector2.Clamp(origin + direction * 500, min, max);
        var edgeOffset = radius + 28;
        var nearX = Math.Clamp(pt.X, FlightSafe.Left + width / 2f, FlightSafe.Right - width / 2f) - pt.X;
        var across = new Vector2(-direction.Y, direction.X);
        ReadOnlySpan<Vector2> shifts = visible
            ? [new(nearX, -edgeOffset), new(nearX, edgeOffset), new(-width / 2f - edgeOffset, 0), new(width / 2f + edgeOffset, 0)]
            : [Vector2.Zero, -across * 52, across * 52, -direction * 116, direction * 116,
                -across * 104, across * 104, -direction * 220, -direction * 220 - across * 52, -direction * 220 + across * 52];
        foreach (var shift in shifts)
        {
            var at = visible ? pin + shift : Vector2.Clamp(pin + shift, min, max);
            var box = new Rectangle((int)at.X - width / 2, (int)at.Y - 16, width, 33);
            if (!Reserve(box, 8)) continue;
            if (visible)
            {
                var edge = Vector2.Clamp(pt, new(box.Left, box.Top), new(box.Right, box.Bottom));
                var marker = pt + Vector2.Normalize(edge - pt) * radius;
                draw.Line(marker, edge, Ink.Alpha(Ink.Amber, 140), 1.25f);
            }
            CutFill(box, 6, Instrument);
            CutOutline(box, 6, Ink.Alpha(Ink.Amber, 123));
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

    private static readonly float ThermalRedline = (Enumerable.Range(0, 101)
        .First(heat => FlightPerformance.ThrustOutput(heat) < 1f) - 1) / 100f;

    private void DrawCockpit()
    {
        var ship = campaign.Flagship;
        var sector = campaign.Local;
        var tint = Procedural.Banners[(int)ship.Banner];
        Surface(new(32, 733, 192, 138), Cyan);
        Surface(new(236, 733, 749, 138), tint);
        Surface(new(997, 733, 411, 138), sector.Port is { } port ? Procedural.Banners[(int)port.Owner] : tint);
        DrawRadar(new(102, 802), sector, ship);
        draw.Text("SCOPE", 162, 760, 13, Cyan);
        draw.Head("2.6K", 162, 780, 23, Ink.Text);
        draw.Text("U RANGE", 162, 805, 10, Ink.Dim);
        if (!ship.Docked)
        {
            Keycap("O", 160, 827, Cyan);
            draw.Text("NAV", 190, 832, 13, Cyan);
        }

        var nameSize = Math.Clamp(31 * 126 / Math.Max(1, draw.Display.Measure(ship.Name, 31)), 19, 31);
        var fit = draw.Display.Fit(ship.Name, nameSize, 127);
        var callsign = fit == ship.Name.Length ? ship.Name : ship.Name[..Math.Max(0, fit - 2)] + "…";
        draw.Head(callsign, 253, 743, nameSize, Ink.Text);
        draw.Text(Trim(Catalog.Ship(ship.Hull).Name.ToUpperInvariant(), 122, 13), 254, 781, 13, tint);
        var mode = ship.Docked ? "BERTHED" : ship.DriveOutput.Brake > 0 ? "BRAKE" :
            ship.DriveOutput.Boosting ? "BOOST" : ship.TravelTicks == Campaign.TravelSpool ? "TRAVEL" :
            ship.TravelTicks > 0 ? $"I {ship.TravelTicks * 100 / Campaign.TravelSpool}%" :
            ship.DriveOutput.Reverse > 0 ? "REVERSE" : ship.DriveOutput.Thrust > 0 ? "THRUST" :
            Math.Abs(ship.DriveOutput.Strafe) > .025f ? "STRAFE" : "COAST";
        if (!ship.Docked) draw.Text($"L {flightAssist.ToString().ToUpperInvariant()}", 321, 800, 11, Cyan);
        var modeTint = mode == "BRAKE" ? Ink.Amber : mode == "COAST" ? Ink.Dim : Ink.Mint;
        draw.Rect(254, 804, 6, 6, modeTint);
        draw.Text(mode, 267, 800, 12, modeTint);
        draw.Head($"{ship.Velocity.Length():000}", 253, 814, 34, Ink.Text);
        draw.Text("U/S", 328, 829, 12, Ink.Dim);
        DrawCompass(ship);
        var shed = Campaign.Suspended(ship);
        draw.Text($"[B] {ship.Fit.Tune.Power.ToString().ToUpperInvariant()}" +
            (shed == HeatGuard.Manual ? "" : $" · LIMIT {shed.ToString().ToUpperInvariant()}"), 253, 851, 11,
            shed == HeatGuard.Manual ? Ink.Mint : Ink.Red);
        draw.Rect(482, 754, 1, 94, Ink.Line);

        var hull = ship.HitPoints / ship.MaximumHull;
        var hullTint = hull < .30f || hudBump > .15f ? Ink.Red : hull < .65f ? Ink.Amber : Ink.Mint;
        Gauge("HULL", $"{ship.HitPoints:0}/{ship.MaximumHull}", 503, 751, hull, hullTint);
        Gauge("SHIELD", $"{ship.Shield:0}/{ship.MaximumShield}", 503, 805,
            ship.MaximumShield == 0 ? 0 : ship.Shield / ship.MaximumShield, Cyan);
        Gauge(ship.Packed.Total == 0 ? "HOLD" : $"HOLD +{ship.Packed.Total} V", $"{ship.Cargo.Total}/{ship.Capacity} T", 750, 751, 0, tint);
        var offset = 750f;
        foreach (var material in Catalog.Materials)
        {
            var width = 209f * ship.Cargo[material] / Math.Max(1, ship.Capacity);
            draw.Rect(offset, 771, Math.Max(0, width - 1), 11, Procedural.Materials[(int)material]);
            offset += width;
        }
        var output = FlightPerformance.ThrustOutput(ship.Heat);
        var thermal = output < .995f;
        Gauge("HEAT", $"{ship.Heat:0}%", 750, 805, ship.Heat / 100, thermal ? Ink.Red : Ink.Amber);
        draw.Rect(750 + 209 * ThermalRedline, 822, 2, 17, Ink.Red);
        if (thermal)
        {
            var warning = new Rectangle(750, 841, 209, 23);
            CutFill(warning, 5, Ink.Red);
            DrawMark(Mark.Warning, new(764, 852), 7, Ink.Background);
            draw.Text($"THRUST LIMITED  {output:0%}", 781, 845, 14, Ink.Background);
        }

        if (ship.OverheatMask != 0 || ship.RepairPaste > 0)
            draw.Text($"OVH {Convert.ToString(ship.OverheatMask, 2)}  PASTE {ship.RepairPaste}", 503, 843, 11, ship.OverheatMask != 0 ? Ink.Red : Ink.Dim);

        if (campaign.State.PulseTarget == null && campaign.NearbyCloud() is { } cloud &&
            !ShowDockAction(ship, sector) && LockedGate(ship) == null && constructionAnchor != sector.Id)
            DrawScoop(ship, cloud);
        else if (campaign.AimedRock() is { Scanned: true } target &&
            (campaign.State.PulseTarget != null || LockedGate(ship) is null && !ShowDockAction(ship, sector) &&
                constructionAnchor != sector.Id && SortieTaskFor(ship, sector) is SortieTask.Cut or SortieTask.Complete))
            DrawCoreReadout(target);
        else if (LockedGate(ship) is { } gate) DrawGateCard(ship, gate);
        else if (ShowDockAction(ship, sector)) DrawDockAction(ship, sector);
        else if (constructionAnchor == sector.Id && campaign.AssessAnchor(sector.Id) is { } anchor) DrawAnchorCard(ship, anchor);
        else
        {
            var instruction = FlightInstruction(ship, sector);
            var task = SortieTaskFor(ship, sector);
            var topic = task is SortieTask.Survey or SortieTask.Cut or SortieTask.Collect
                ? $"FIRST SORTIE · {Math.Max(0, Campaign.FirstSaleTons - campaign.State.Progress.Sold - ship.Payload)} T TO LOAD"
                : instruction.Topic;
            Section(topic, 1015, 750, Ink.Amber, Mark.Charter);
            draw.Head(instruction.Action, 1015, 777, 30, Ink.Text);
            var binding = task switch
            {
                SortieTask.Survey => "Q", SortieTask.Cut => "R", SortieTask.Collect => "W",
                SortieTask.Berth => "E", SortieTask.Depart => "E", SortieTask.FindExchange => "TAB",
                _ => null
            };
            var detail = task == SortieTask.Survey ? "Pulse survey scanner" :
                task == SortieTask.Cut ? (mouseSteering ? "Hold or aim with left mouse" : "Aim the bow and hold") : instruction.Hint;
            var textX = 1015;
            if (binding is not null)
            {
                Keycap(binding, textX, 818, Ink.Amber);
                textX += KeyWidth(binding) + 9;
            }
            DrawTrimmed(detail, textX, 819, 1384 - textX, 16, Ink.Text);
        }
        DrawRadioAlert(sector);
    }

    private static int CompassDegrees(int degrees) => (degrees % 360 + 360) % 360;

    private void DrawAnchorCard(Ship ship, AnchorApproach anchor)
    {
        var bearing = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(MathF.Atan2(-ship.Position.Y, -ship.Position.X))));
        Section("CONSTRUCTION ANCHOR", 1015, 749, Cyan, Mark.Found);
        draw.Head("Deploy an orbital", 1015, 771, 28, Ink.Text);
        if (!anchor.InRange) draw.Right($"BRG {bearing:000} DEG", 1381, 776, 13, Cyan);
        draw.Text(anchor.InRange ? "WITHIN RANGE" : $"{anchor.Distance - Campaign.AnchorRange} U TO LIMIT",
            1015, 802, 13, anchor.InRange ? Ink.Mint : Ink.Amber);
        draw.Right($"DRIFT {anchor.Speed}/{Campaign.AnchorSpeed} U/S MAX", 1380, 802, 13,
            anchor.BelowSpeedLimit ? Ink.Mint : Ink.Amber);
        var label = anchor.Ready ? "OPEN FACILITIES" : !anchor.InRange ? "APPROACH ANCHOR" : "BRAKE AT ANCHOR";
        Control(new(1040, 826, 340, 30), label, OpenLocalStation, anchor.Ready, style: ControlStyle.Primary,
            glyph: Mark.Found, shortcut: anchor.Ready ? "F4" : null, yHitOffset: FlightHudOffset);
    }

    private void DrawCompass(Ship ship)
    {
        var center = new Vector2(427, 794);
        var speed = ship.Velocity.Length();
        var normal = Campaign.DescribeFlight(ship.Hull, ship.Fit, ship.Payload).MaximumSpeed;
        const float start = MathF.PI * .75f;
        const float span = MathF.PI * 1.5f;
        draw.Circle(center, 33, Ink.Background, 5);
        draw.Arc(center, 40, start, span, Ink.BorderBright, 4);
        draw.Arc(center, 40, start, span * Math.Min(1, speed / normal), speed > normal ? Ink.Amber : Cyan, 4);
        draw.Arc(center, 46, start, span * Math.Min(1, Campaign.MaximumDockSpeed / normal), Ink.Mint, 2, 20);
        for (var i = 0; i < 24; i++)
        {
            var axis = X(Campaign.Unit(i * MathHelper.Pi / 12));
            var major = i % 6 == 0;
            draw.Line(center + axis * (major ? 23 : 29), center + axis * 33, major ? Ink.Text : Ink.BorderBright, 2);
        }
        var bow = X(Campaign.Unit(ship.Heading));
        var across = new Vector2(-bow.Y, bow.X);
        draw.Polyline([center - bow * 11 - across * 10, center + bow * 18, center - bow * 11 + across * 10, center],
            Ink.Amber, 2, closed: true);
        if (speed > 1)
            draw.Circle(center + X(ship.Velocity) / speed * 24, 3, Cyan, 3, 12);
        var heading = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(ship.Heading)));
        draw.Center($"HDG {heading:000}", new(center.X, 840), 14, Ink.Text);
    }

    private void DrawGateCard(Ship ship, Numerics gate)
    {
        if (ClaimCourseInterrupted && claimCourse is { } blocked)
        {
            Section("CLAIM COURSE INTERRUPTED", 1015, 749, Ink.Amber, Mark.Warning);
            draw.Head(Catalog.Sector(blocked.Destination).Name, 1015, 771, 28, Ink.Text);
            var reason = campaign.At(blocked.Destination).Port is { } port
                ? $"{Catalog.Faction(port.Owner).ShortName.ToUpperInvariant()} PORT OCCUPIES THE ANCHOR"
                : "ANCHOR NO LONGER AVAILABLE";
            DrawTrimmed(reason, 1015, 800, 365, 13, Ink.Amber);
            Control(DockControl, "REVIEW CLAIM", () => UpdateClaimCourse(blocked.Destination),
                style: ControlStyle.Primary, glyph: Mark.Atlas, shortcut: "P", yHitOffset: FlightHudOffset);
            return;
        }
        var target = Catalog.Sector(selectedJump);
        var direction = gate - ship.Position;
        var remaining = Math.Max(0, MathF.Ceiling(direction.Length() - Campaign.JumpRadius));
        var bearing = ((int)MathF.Round(MathF.Atan2(direction.Y, direction.X) * 180 / MathF.PI) + 360) % 360;
        var ready = remaining == 0 && ship.JumpCooldown <= 0;
        var subject = claimCourse is { } course
            ? $"TO {Catalog.Sector(course.Destination).Name.ToUpperInvariant()} · {course.Hops} {(course.Hops == 1 ? "HOP" : "HOPS")}"
            : $"LOCKED GATE · {target.Mark}";
        Section(Trim(subject, 333, 14), 1015, 749, Cyan, Mark.Relay);
        draw.Head(target.Name, 1015, 771, 28, Ink.Text);
        draw.Right($"BRG {bearing:000} DEG", 1381, 776, 13, Ink.Dim);
        Segments(1015, 807, 365, 4, 1 - remaining / 2200f, Cyan, 20);
        var label = remaining > 0 ? $"{remaining:0} U TO JUMP ENVELOPE" :
            ship.JumpCooldown > 0 ? "DRIVE RECHARGING" : "JUMP READY [J]";
        var canDock = ship.Position.LengthSquared() <= Campaign.BerthRadius * Campaign.BerthRadius &&
            ship.Velocity.LengthSquared() <= Campaign.MaximumDockSpeed * Campaign.MaximumDockSpeed &&
            campaign.Accessible(ship.Banner, ship.Sector);
        var gateAction = DockControl;
        if (canDock)
        {
            gateAction.Width = 186;
            Control(new(DockControl.Right - 144, DockControl.Y, 144, DockControl.Height), "LOCAL DOCK", ToggleHelmBerth,
                shortcut: "E", yHitOffset: FlightHudOffset);
        }
        Control(gateAction, label, () => JumpFromHelm(), ready, style: ControlStyle.Primary, glyph: Mark.Transit, tint: Cyan,
            visible: canDock && remaining > 0 ? $"{remaining:0} U TO JUMP" : null,
            yHitOffset: FlightHudOffset);
    }

    private void DrawDockAction(Ship ship, Sector sector)
    {
        var port = sector.Port;
        var tint = port is null ? Ink.Amber : Procedural.Banners[(int)port.Owner];
        if (port is not null) Glyph(port.Owner, new(1024, 759), 8, tint);
        draw.Text(ship.Docked ? "BERTH SECURE" : "BERTH CONTROL", 1041, 751, 13, tint);
        draw.Head(PortName(sector.Id), 1015, 771, 28, Ink.Text);
        if (port is not null)
        {
            draw.Right($"INTEGRITY {port.Integrity:0}", 1381, 751, 12, Ink.Dim);
            if (ship.Docked) Segments(1287, 776, 94, 5, port.Integrity / (float)port.MaximumIntegrity, tint, 9);
        }
        if (!ship.Docked)
        {
            var distance = ship.Position.Length();
            var speed = ship.Velocity.Length();
            var inRange = distance <= Campaign.BerthRadius;
            if (!inRange)
            {
                var bearing = ((int)MathF.Round(MathHelper.ToDegrees(MathF.Atan2(-ship.Position.Y, -ship.Position.X))) + 360) % 360;
                draw.Right($"BRG {bearing:000} DEG", 1380, 774, 14, tint);
            }
            draw.Text(inRange ? "IN BERTH RING" : $"{GapToBerthRing(distance)} U TO BERTH RING",
                1015, 795, 13, inRange ? Ink.Mint : Ink.Amber);
            draw.Right($"DRIFT {MathF.Ceiling(speed):0}/{Campaign.MaximumDockSpeed} U/S MAX", 1380, 795, 13,
                speed > Campaign.MaximumDockSpeed ? Ink.Amber : Ink.Mint);
        }
        if (ship.Docked)
            Control(DockControl, "OPEN STATION SERVICES [F4]", () => Navigate(Deck.Station),
                style: ControlStyle.Primary, glyph: Mark.Station, tint: tint, yHitOffset: FlightHudOffset);
        else
        {
            var inRing = ship.Position.LengthSquared() <= Campaign.BerthRadius * Campaign.BerthRadius;
            var slowEnough = ship.Velocity.LengthSquared() <= Campaign.MaximumDockSpeed * Campaign.MaximumDockSpeed;
            var accessible = campaign.Accessible(ship.Banner, sector.Id);
            var canDock = inRing && slowEnough && accessible;
            var label = !accessible ? "BERTH CLOSED" : !inRing && !slowEnough ? "CLOSE AND BRAKE" :
                !inRing ? "APPROACH BERTH RING" : !slowEnough ? "SLOW FOR CLEARANCE" : "REQUEST DOCK";
            var box = accessible && !canDock ? new Rectangle(1015, 816, 365, 27) : DockControl;
            Control(box, label, ToggleHelmBerth, canDock, style: ControlStyle.Primary, glyph: Mark.Station,
                tint: tint, shortcut: canDock ? "E" : null, yHitOffset: FlightHudOffset);
            if (accessible && !canDock)
            {
                draw.Text("A / D  TURN", 1015, 847, 13, Ink.Text);
                draw.Text("W  THRUST", 1127, 847, 13, Ink.Text);
                draw.Right("SPACE  BRAKE", 1380, 847, 13, Ink.Text);
            }
        }
    }

    private bool outlinerOpen = true;

    private void DrawOutliner()
    {
        var snap = campaign.GetOutlinerSnapshot();
        if (snap.Squadrons.Count == 0 && snap.Ships.Count == 0 && snap.Relays.Count <= 1) return;
        var x = 1144;
        var y = CommandAlertBottom;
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

    private void DrawRadioAlert(Sector sector)
    {
        if (campaign.HasCriticalRelayReserve(sector.Id) && sector.Port is { } port)
        {
            var status = port.SupplySeconds > 0 ? $"relay has {port.SupplySeconds}s of reserve" : "relay is offline";
            DrawRadioLine("RELAY", $"{Catalog.Sector(sector.Id).Name} {status}. Deliver flux cells to its depot.");
        }
    }

    private void DrawRadioLine(string label, string message)
    {
        var tint = label == "RELAY" ? Ink.Amber : Ink.Red;
        CutFill(new(32, 874, 1376, 25), 6, Instrument);
        draw.Rect(33, 875, 3, 16, tint);
        DrawMark(Mark.Radio, new(49, 885), 6, tint);
        draw.Text(label, 64, 877, 13, tint);
        DrawTrimmed(message, 125, 876, 1253, 15, Ink.Text);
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
        if (compressedContacts) return ("TACTICAL VIEW", "Fleet contacts", "Wheel up for local detail · TAB atlas");
        return SortieTaskFor(ship, sector) switch
        {
            SortieTask.Survey => ("FIRST SORTIE", "Scan nearby rocks", "Q · survey pulse"),
            SortieTask.Cut => ("FIRST SORTIE", "Cut a surveyed seam",
                mouseSteering ? "Hold R or click and hold on the seam" : "Aim the bow, then hold R"),
            SortieTask.Collect => ("FIRST SORTIE", "Collect loose ore", "Thrust toward the sample · W"),
            SortieTask.Berth => ("FIRST SALE", "Return to the exchange", "SPACE brakes · E requests dock"),
            SortieTask.Sell when ship.Packed.Total > 0 => ("FIRST SALE", "Unpack and sell", "F4 · Exchange · Unpack"),
            SortieTask.Sell => ("FIRST SALE", "Sell your cargo", "Open Exchange · Sell Hold"),
            SortieTask.Depart => ("FIRST SORTIE", "Leave the berth", "E · release clamps"),
            SortieTask.FindExchange => ("FIRST SALE", "Find an open exchange",
                ship.Docked ? "E to depart · TAB to check markets" : "TAB · check markets"),
            SortieTask.Complete when sector.Port is null => ("UNCHARTED SECTOR", "Plan an orbital", "F4 · construction requirements"),
            _ => ship.Docked
                ? ("BERTH SECURE", "Station services", "F4 for market, fitting, and yard")
                : ("FLIGHT CONTROLS", Catalog.Sector(ship.Sector).Name, "TAB atlas  ·  C lock gate  ·  J jump")
        };
    }

    private void DrawRadar(Vector2 center, Sector sector, Ship ship)
    {
        const float reachRadius = 50f;
        const float worldUnitsPerPixel = 52f;
        Vector2 Offset(Numerics position) => X(position - ship.Position) / worldUnitsPerPixel;
        draw.Glow(center, 121, Ink.Alpha(Cyan, 82));
        draw.Circle(center, reachRadius + 4, Ink.Alpha(Cyan, 96), 1.5f);
        draw.Circle(center, 37, Ink.Alpha(Cyan, 58), 1.1f, 24);
        draw.Circle(center, 19, Ink.Alpha(Cyan, 70), 1.1f, 18);
        draw.Line(center - new Vector2(46, 0), center + new Vector2(46, 0), Ink.Alpha(Cyan, 28));
        draw.Line(center - new Vector2(0, 46), center + new Vector2(0, 46), Ink.Alpha(Cyan, 28));
        for (var i = 0; i < 24; i++)
        {
            var angle = i * MathF.Tau / 24;
            var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            draw.Line(center + axis * (i % 6 == 0 ? 46 : 50), center + axis * 54, Ink.Alpha(Cyan, 130));
        }
        if (!reducedMotion)
        {
            var angle = worldTime * 1.2f;
            draw.Line(center, center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reachRadius, Ink.Alpha(Cyan, 76));
        }
        foreach (var rock in sector.Rocks)
        {
            var offset = Offset(rock.Position);
            if (offset.LengthSquared() > reachRadius * reachRadius) continue;
            var point = center + offset;
            draw.Rect(point.X, point.Y, 1.6f, 1.6f, rock.Scanned ? Procedural.Materials[(int)rock.Material] : Ink.Faint);
        }
        if (campaign.Current is { } stream)
            for (var x = -Slipstream.End; x <= Slipstream.End; x += 150)
            {
                var point = Offset(new(x, stream.Center(x)));
                if (point.LengthSquared() < reachRadius * reachRadius)
                    draw.Rect(center.X + point.X, center.Y + point.Y, 2, 2, stream.Turbulence(x) > 0 ? Ink.Red : Cyan);
            }
        var berth = Offset(Numerics.Zero);
        Span<Vector2> pips = stackalloc Vector2[20];
        var occupied = 0;
        foreach (var (contact, _, _, _) in contacts)
        {
            var offset = Offset(contact.Position);
            var reach = offset.LengthSquared();
            if (reach > reachRadius * reachRadius) offset *= reachRadius / MathF.Sqrt(reach);
            var pip = center + offset;
            if (offset.LengthSquared() < 9 * 9 ||
                sector.Port is not null && Vector2.DistanceSquared(offset, berth) < 8 * 8) continue;

            var separated = true;
            foreach (var previous in pips[..occupied])
                if (Vector2.DistanceSquared(pip, previous) < 6 * 6) { separated = false; break; }
            if (!separated) continue;

            Glyph(contact.Banner, pip, 3f, Procedural.Banners[(int)contact.Banner]);
            pips[occupied++] = pip;
            if (occupied == pips.Length) break;
        }
        if (sector.Port is { } port && berth.LengthSquared() is >= 81 and <= reachRadius * reachRadius)
            Glyph(port.Owner, center + berth, 5, Procedural.Banners[(int)port.Owner]);
        var heading = X(Campaign.Unit(ship.Heading));
        var left = new Vector2(-heading.Y, heading.X);
        draw.Polyline([center - heading * 3 + left * 4, center + heading * 9, center - heading * 3 - left * 4],
            Ink.Text, 1.6f, closed: true);
        if (LockedGate(ship) is { } gate)
        {
            var delta = X(gate - ship.Position);
            if (delta.LengthSquared() > 1)
                DrawMark(Mark.Transit, center + Vector2.Normalize(delta) * reachRadius, 4, Ink.Amber);
        }
    }

    private void Gauge(string label, string readout, float x, float y, float amount, Color color)
    {
        if (probeDirectory is not null && draw.Mono.Measure(label, 14) + draw.Mono.Measure(readout, 15) > 203)
            throw new InvalidOperationException($"The cockpit gauge {label} could not fit its reading {readout}.");
        draw.Text(label, x, y, 14, color == Ink.Red ? Ink.Red : Ink.Text);
        draw.Right(readout, x + 209, y, 15, color == Ink.Red ? Ink.Red : Ink.Text);
        Segments(x, y + 20, 209, 11, amount, color);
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
