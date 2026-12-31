// TacticalView.cs: declutters flight contacts into detailed hulls, grouped markers and a summary.
// Was shallow: priority was raw screen distance, so a distant hostile closing fast lost its slot to a parked freighter;
// membership and the compressed mode flipped on hard thresholds (flicker at 14/15 contacts or zoom .69); contacts
// outside the view were only a number; labels gave a name and nothing to act on.
// Now: priority is projected range r' = max(r - c * LookAhead, r * NearestProjection), where c is closing speed
// (-d.v/|d|, u/s), scaled by HostileWeight for banners at war with the Freehold and by HeldWeight for contacts that
// were detailed last frame (commitment: a rival must be 15% nearer to take the slot). Compressed mode keeps its entry
// thresholds (15 contacts, or zoom < .69 with 7) but leaves only at 12, or zoom .74 / 5 contacts.
// Contacts outside the flight view are binned into 16 bearings from the flagship and drawn as chevrons on the view
// edge (count when > 1, red backing chevron when any is hostile). Group markers outline red when they hold a hostile;
// the summary reports hostiles in the sector; labels add range and closing/opening speed in u and u/s.
// Constants: LookAhead 2 s (about one burst of manoeuvre); NearestProjection .25 (a contact never projects closer
// than a quarter of its range); HostileWeight .5 (a hostile ranks as if at half range); HeldWeight .85.
// Behaviour changes: which contacts get detail differs (threat and motion aware, sorted in every mode, not only when
// compressed); compressed mode ends later than it starts; new edge chevrons and a second label line are drawn; label
// boxes are taller when the range line fits. Accounting (grouped + covered + detailed = sector contacts) is independent of label placement.
// Left out (needs other files): weapon range and firing arcs (Core exposes no gun stats here), and drawing radar pips
// for these contacts (the radar lives in FlightView).
using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private Rectangle FlightSafe => new(42, CommandAlertBottom, 1356, 692 - CommandAlertBottom + FlightHudOffset);
    private static readonly Rectangle ContactSummary = new(47, 111, 319, 82);
    private static readonly Rectangle CharterAction = new(1150, CommandAlertBottom + 6, 258, 38);
    private const int ContactColumns = 3;
    private const int ContactRows = 2;
    private readonly List<(Ship Ship, Vector2 Screen, Rectangle Hit, float Score)> contacts = new(Campaign.MaximumShips);
    private readonly List<(Ship Ship, Rectangle Hit)> detailContacts = new(24);
    private readonly HashSet<ShipId> detailedIds = new(24);
    private int sceneryStart, sceneryEnd;
    private readonly List<Rectangle> protectedBounds = new(48);
    private readonly List<(Rectangle Box, int Bucket)> contactGroups = new(ContactColumns * ContactRows);
    private readonly int[,] groupCounts = new int[ContactColumns * ContactRows, 4];
    private readonly int[] sectorCounts = new int[4];
    private readonly Vector2[] groupCenters = new Vector2[ContactColumns * ContactRows];
    private readonly int[] groupSizes = new int[ContactColumns * ContactRows];
    private readonly TacticalView tacticalView = new();
    private Rectangle pilotHit;
    private Rectangle priorityReadout;
    private ShipId? priorityTarget;
    private (ShipId Id, float RangeSquared, Vector2 Bearing)? nearestHostile;
    private Vector2? nearestHostileTip;
    private bool compressedContacts;
    private int sectorContactCount;
    private int coveredContacts;
    private int groupedContacts;
    private int highestContactCount;
    private int mostDetailContacts;
    private int mostGroups;
    private int flightLayoutChecks;
    private bool highlightedHostile;

    // Threat model and off-view bearings for the contact layout. Transient: rebuilt from campaign state every frame,
    // except Held, which only biases which contacts keep their detail slot.
    private sealed class TacticalView
    {
        public const float LookAheadSeconds = 2f;      // s of relative motion projected into the priority
        public const float NearestProjection = 0.25f;  // floor on projected range, as a share of current range
        public const float HostileWeight = 0.5f;       // a banner at war ranks as if at half its range
        public const float HeldWeight = 0.85f;         // last frame's detailed contacts keep a 15% edge
        public const float PriorityCeiling = 5e7f;     // u^2, keeps every score below the hover bonus
        public const int CrowdEnter = 15, CrowdExit = 12;         // contacts
        public const float WideEnter = 0.69f, WideExit = 0.74f;   // zoom
        public const int WideCountEnter = 7, WideCountExit = 5;   // contacts
        public const float ClosingFloor = 5f;          // u/s below which a contact is reported as holding range
        public const int Bearings = 16;                // 22.5 degree sectors around the flagship
        public const int BearingInset = 14;            // px from the flight view edge to a chevron tip

        public readonly HashSet<ShipId> Held = new(24);
        public readonly bool[] HostileBanner = new bool[4];
        public readonly int[] GroupHostile = new int[ContactColumns * ContactRows];
        public readonly int[] BearingCount = new int[Bearings];
        public readonly bool[] BearingHostile = new bool[Bearings];
        public readonly float[] BearingNearest = new float[Bearings];
        public readonly Banner[] BearingBanner = new Banner[Bearings];
        public readonly Vector2[] BearingAway = new Vector2[Bearings];
        public Vector2 Origin;
        public int Hostiles;

        public void Reset()
        {
            Array.Clear(HostileBanner);
            Array.Clear(GroupHostile);
            Array.Clear(BearingCount);
            Array.Clear(BearingHostile);
            Array.Fill(BearingNearest, float.MaxValue);
            Hostiles = 0;
        }

        public bool Hostile(Banner banner)
        {
            var slot = (int)banner;
            return (uint)slot < (uint)HostileBanner.Length && HostileBanner[slot];
        }

        public static void Motion(Ship ship, Ship own, out float range, out float closing)
        {
            var offset = ship.Position - own.Position;
            range = offset.Length();
            closing = range > 1e-3f ? -Numerics.Dot(offset, ship.Velocity - own.Velocity) / range : 0f;
            if (!float.IsFinite(range)) range = 0f;
            if (!float.IsFinite(closing)) closing = 0f;
        }

        // Squared projected range in world units: smaller is more urgent.
        public float Priority(Ship ship, Ship own, bool hostile)
        {
            Motion(ship, own, out var range, out var closing);
            var projected = Math.Max(range - closing * LookAheadSeconds, range * NearestProjection);
            if (hostile) projected *= HostileWeight;
            if (Held.Contains(ship.Id)) projected *= HeldWeight;
            return Math.Min(projected * projected, PriorityCeiling);
        }

        public void Bearing(Vector2 screen, Banner banner, bool hostile)
        {
            var away = screen - Origin;
            var span = away.LengthSquared();
            if (!(span > 1f) || float.IsInfinity(span)) return;
            var bin = Math.Clamp((int)((MathF.Atan2(away.Y, away.X) + MathF.PI) * (Bearings / MathF.Tau)), 0, Bearings - 1);
            BearingCount[bin]++;
            // A hostile represents its bearing ahead of any neutral; otherwise the nearest contact does.
            var better = hostile && !BearingHostile[bin] || hostile == BearingHostile[bin] && span < BearingNearest[bin];
            if (hostile) BearingHostile[bin] = true;
            if (!better) return;
            BearingNearest[bin] = span;
            BearingBanner[bin] = banner;
            BearingAway[bin] = away / MathF.Sqrt(span);
        }

        public void DrawBearings(FarClaimGame game)
        {
            var draw = game.draw;
            var safe = game.FlightSafe;
            float left = safe.Left + BearingInset, right = safe.Right - BearingInset;
            float top = safe.Top + BearingInset, bottom = safe.Bottom - BearingInset;
            Span<char> digits = stackalloc char[12];
            for (var bin = 0; bin < Bearings; bin++)
            {
                var total = BearingCount[bin];
                if (total == 0) continue;
                var away = BearingAway[bin];
                var reach = float.MaxValue;
                if (away.X > 1e-4f) reach = Math.Min(reach, (right - Origin.X) / away.X);
                else if (away.X < -1e-4f) reach = Math.Min(reach, (left - Origin.X) / away.X);
                if (away.Y > 1e-4f) reach = Math.Min(reach, (bottom - Origin.Y) / away.Y);
                else if (away.Y < -1e-4f) reach = Math.Min(reach, (top - Origin.Y) / away.Y);
                if (!(reach > 0f) || reach == float.MaxValue) continue;
                var tip = Origin + away * reach;
                var slot = (int)BearingBanner[bin];
                var tint = (uint)slot < (uint)Procedural.Banners.Length ? Procedural.Banners[slot] : Ink.Faint;
                var side = new Vector2(-away.Y, away.X);
                var hostile = BearingHostile[bin];
                var size = hostile ? 11f : 8f;
                var tail = tip - away * (size + (hostile ? 6 : 0));
                var spread = side * (size * .6f);
                var min = Vector2.Min(tip, Vector2.Min(tail + spread, tail - spread));
                var max = Vector2.Max(tip, Vector2.Max(tail + spread, tail - spread));
                var label = tip - away * (size + 16) - new Vector2(0, 6);
                var written = 0;
                if (total > 1 && total.TryFormat(digits, out written))
                {
                    var width = draw.Body.Measure(digits[..written], 12);
                    min = Vector2.Min(min, label - new Vector2(width / 2, 0));
                    max = Vector2.Max(max, label + new Vector2(width / 2, 14));
                }
                var box = new Rectangle((int)MathF.Floor(min.X) - 2, (int)MathF.Floor(min.Y) - 2,
                    (int)MathF.Ceiling(max.X - min.X) + 5, (int)MathF.Ceiling(max.Y - min.Y) + 5);
                if (!game.Reserve(box, 3)) continue;

                draw.Box(box, Ink.Alpha(Ink.Background, 198));
                if (hostile)
                {
                    var back = tip - away * 6;
                    draw.Line(back - away * size + side * size * .6f, back, Ink.Red, 2);
                    draw.Line(back - away * size - side * size * .6f, back, Ink.Red, 2);
                }
                draw.Line(tip - away * size + side * size * .6f, tip, tint, 2);
                draw.Line(tip - away * size - side * size * .6f, tip, tint, 2);
                if (written > 0) draw.Center(digits[..written], label, 13, tint);
            }
        }
    }

    private static Rectangle Around(Vector2 point, float radius) => new(
        (int)MathF.Floor(point.X - radius), (int)MathF.Floor(point.Y - radius),
        (int)MathF.Ceiling(radius * 2) + 2, (int)MathF.Ceiling(radius * 2) + 2);

    private Rectangle WorldBox(Numerics point, float worldRadius) => Around(Project(point), worldRadius * FlightZoom);

    private bool ShowCharterAward => campaign.BoardingTarget() != null || campaign.RevocationSecondsLeft is not null || CharterLockReason is null && !campaign.State.Progress.Won &&
        (campaign.State.Progress.Earned & ~campaign.State.Progress.Settled) != 0;

    private bool ClearFlightBounds(Numerics point, float worldRadius)
    {
        var box = WorldBox(point, worldRadius);
        return FlightSafe.Contains(box) && (deck != Deck.Cockpit ||
            (!ShowCharterAward || !box.Intersects(CharterAction)) &&
            (sectorContactCount == detailContacts.Count || !box.Intersects(ContactSummary)));
    }

    private bool ShowDockAction(Ship ship, Sector sector)
    {
        if (ship.Docked) return true;
        var distance = ship.Position.LengthSquared();
        if (sector.Port is null || distance >= BerthApproachRange * BerthApproachRange) return false;
        return distance <= Campaign.BerthRadius * Campaign.BerthRadius ||
            campaign.State.Progress.Sold + ship.Cargo.Total >= Campaign.FirstSaleTons ||
            ship.Cargo.Total >= ship.Capacity;
    }

    private void PrepareFlightLayout(Sector sector, Ship flagship)
    {
        contacts.Clear();
        detailContacts.Clear();
        detailedIds.Clear();
        contactGroups.Clear();
        protectedBounds.Clear();
        Array.Clear(sectorCounts);
        Array.Clear(groupCounts);
        Array.Clear(groupCenters);
        Array.Clear(groupSizes);
        priorityReadout = default;
        priorityTarget = null;
        nearestHostile = null;
        nearestHostileTip = null;
        sectorContactCount = 0;
        coveredContacts = 0;
        groupedContacts = 0;
        var view = tacticalView;
        view.Reset();
        foreach (var banner in Catalog.Banners)
        {
            var slot = (int)banner;
            if (banner != Banner.Freehold && (uint)slot < (uint)view.HostileBanner.Length)
                view.HostileBanner[slot] = campaign.Between(Banner.Freehold, banner) == Relation.War;
        }
        var ownCenter = Project(flagship.Position);
        view.Origin = ownCenter;
        pilotHit = Around(ownCenter, Campaign.ShipRadius(flagship) * 2.45f * FlightZoom + 16);
        Protect(pilotHit, 18);
        if (showHelm)
        {
            Protect(HelmBounds, 6);
            if (campaign.WingReadiness().Total > 0) Protect(WingStrip, 4);
        }
        else if (WingOrderBadgeShown) Protect(WingStrip, 4);
        if (ShowCharterAward) Protect(CharterAction, 6);
        if (flightTacticsExpanded) Protect(FlightTacticsPanel, 6);
        Protect(ContactSummary, 10);
        sceneryStart = protectedBounds.Count;
        if (sector.Port is { } port)
        {
            var radius = VisibleStationRadius(port, sector, flagship);
            if (radius > 0) Protect(WorldBox(Numerics.Zero, radius), 8);
        }
        foreach (var rock in sector.Rocks)
        {
            var obstacle = WorldBox(rock.Position, rock.Radius * 1.44f);
            if (FlightSafe.Contains(obstacle)) Protect(obstacle, 3);
        }
        sceneryEnd = protectedBounds.Count;
        var pointerLive = cursor.X is > 0 and < Width && cursor.Y > 0 && cursor.Y < FlightHeight;
        var pointer = cursor.ToPoint();
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || ship.Sector != sector.Id || ship.TransitSeconds != 0 || ship.Id == flagship.Id) continue;
            sectorContactCount++;
            sectorCounts[(int)ship.Banner]++;
            var hostile = view.Hostile(ship.Banner);
            if (hostile)
            {
                view.Hostiles++;
                var relative = ship.Position - flagship.Position;
                var range = relative.LengthSquared();
                if (nearestHostile is null || range < nearestHostile.Value.RangeSquared)
                    nearestHostile = (ship.Id, range, range > .01f ? X(relative) / MathF.Sqrt(range) : Vector2.Zero);
            }
            var point = Project(ship.Position);
            var hull = Around(point, Campaign.ShipRadius(ship) * 1.91f * FlightZoom + 4);
            var priority = view.Priority(ship, flagship, hostile);
            if (pointerLive && hull.Contains(pointer)) priority -= 100_000_000;
            contacts.Add((ship, point, hull, priority));
        }
        // Hysteresis: the mode is entered at the authored thresholds and left only once clearly below them.
        var crowded = contacts.Count >= (compressedContacts ? TacticalView.CrowdExit : TacticalView.CrowdEnter);
        var wide = FlightZoom < (compressedContacts ? TacticalView.WideExit : TacticalView.WideEnter) &&
            contacts.Count >= (compressedContacts ? TacticalView.WideCountExit : TacticalView.WideCountEnter);
        compressedContacts = crowded || wide;
        if (mining != null) Protect(new(997, 696 + FlightHudOffset, 411, 34), 5);
        contacts.Sort(static (a, b) =>
        {
            var score = a.Score.CompareTo(b.Score);
            return score != 0 ? score : a.Ship.Id.Value.CompareTo(b.Ship.Id.Value);
        });
        var detailedBudget = compressedContacts ? FlightZoom < .69f ? 4 : 7 : 14;
        // A hull is world geometry. Its label can yield to a rock, a station or
        // another ship, but the hull must stay visible all the way through contact.
        // In fleet view spend detail slots on close traffic before distant groups.
        foreach (var contact in contacts)
        {
            if (contact.Ship.Docked || !SceneryBounds.Intersects(contact.Hit)) continue;
            if (compressedContacts && (!contact.Hit.Intersects(pilotHit) || detailContacts.Count >= detailedBudget)) continue;
            Protect(contact.Hit, 13);
            detailContacts.Add((contact.Ship, contact.Hit));
            detailedIds.Add(contact.Ship.Id);
        }
        if (compressedContacts)
        {
            Span<bool> represented = stackalloc bool[4];
            represented.Clear();
            foreach (var (nearby, _) in detailContacts) represented[(int)nearby.Banner] = true;
            foreach (var contact in contacts)
            {
                var index = (int)contact.Ship.Banner;
                if (represented[index] || detailContacts.Count >= detailedBudget || !Reserve(contact.Hit, 13)) continue;
                detailContacts.Add((contact.Ship, contact.Hit));
                detailedIds.Add(contact.Ship.Id);
                represented[index] = true;
            }
        }
        foreach (var contact in contacts)
        {
            if (detailedIds.Contains(contact.Ship.Id)) continue;
            if (detailContacts.Count < detailedBudget && Reserve(contact.Hit, 13))
            {
                detailContacts.Add((contact.Ship, contact.Hit));
                continue;
            }
            var hostile = view.Hostile(contact.Ship.Banner);
            if (!FlightSafe.Contains(contact.Screen.ToPoint()))
            {
                coveredContacts++;
                view.Bearing(contact.Screen, contact.Ship.Banner, hostile);
                continue;
            }
            var column = Math.Clamp((int)((contact.Screen.X - FlightSafe.X) * ContactColumns / FlightSafe.Width), 0, ContactColumns - 1);
            var row = Math.Clamp((int)((contact.Screen.Y - FlightSafe.Y) * ContactRows / FlightSafe.Height), 0, ContactRows - 1);
            var bucket = row * ContactColumns + column;
            groupCounts[bucket, (int)contact.Ship.Banner]++;
            groupCenters[bucket] += contact.Screen;
            groupSizes[bucket]++;
            if (hostile) view.GroupHostile[bucket]++;
        }
        foreach (var (ship, hit) in detailContacts)
        {
            if (!view.Hostile(ship.Banner)) continue;
            priorityTarget ??= ship.Id;
            var namedWidth = Math.Clamp((int)MathF.Ceiling(draw.Body.Measure(ship.Name, 16)) + 48, 194, 256);
            if (PlacePriorityReadout(hit, namedWidth, 52) || namedWidth > 160 && PlacePriorityReadout(hit, 160, 42) ||
                PlacePriorityReadout(hit, 123, 26))
            {
                priorityTarget = ship.Id;
                break;
            }
        }
        if (nearestHostile is { } nearest && nearest.Id != priorityTarget && nearest.Bearing != Vector2.Zero)
        {
            var reach = Math.Max(pilotHit.Width, pilotHit.Height) * .5f + 41;
            for (var offset = 0; offset <= 54; offset += 18)
            {
                var tip = ownCenter + nearest.Bearing * (reach + offset);
                if (!Reserve(Around(tip, 13), 4)) continue;
                nearestHostileTip = tip;
                break;
            }
            // The inner rim is already reserved for own-ship instruments.
            nearestHostileTip ??= ownCenter + nearest.Bearing * (Math.Min(pilotHit.Width, pilotHit.Height) * .45f);
        }
        for (var bucket = 0; bucket < groupSizes.Length; bucket++)
        {
            if (groupSizes[bucket] == 0) continue;
            var center = groupCenters[bucket] / groupSizes[bucket];
            var width = 8;
            foreach (var banner in Catalog.Banners)
                if (groupCounts[bucket, (int)banner] is > 0 and var count) width += GroupEntryWidth(count);
            if (PlaceGroup(center, width, out var box))
            {
                contactGroups.Add((box, bucket));
                groupedContacts += groupSizes[bucket];
            }
            else coveredContacts += groupSizes[bucket];
        }
        view.Held.Clear();
        foreach (var (ship, _) in detailContacts) view.Held.Add(ship.Id);
        if (probeDirectory is not null) VerifyTacticalLayout();
    }

    private bool PlaceGroup(Vector2 point, int width, out Rectangle box)
    {
        ReadOnlySpan<Vector2> offsets =
        [
            new(0, -27), new(0, -53), new(0, 53), new(-121, 0), new(121, 0),
            new(-117, -53), new(117, -53), new(-117, 53), new(117, 53),
            new(0, -108), new(0, 108), new(-225, 0), new(225, 0)
        ];
        foreach (var offset in offsets)
        {
            var anchor = point + offset;
            box = new(
                Math.Clamp((int)anchor.X - width / 2, FlightSafe.Left + 10, FlightSafe.Right - width - 10),
                Math.Clamp((int)anchor.Y - 13, FlightSafe.Top + 10, FlightSafe.Bottom - 36), width, 26);
            if (Reserve(box, 10)) return true;
        }
        box = default;
        return false;
    }

    private bool PlacePriorityReadout(Rectangle hit, int width, int height)
    {
        ReadOnlySpan<Point> directions =
        [
            new(0, -1), new(0, 1), new(1, 0), new(-1, 0),
            new(1, -1), new(-1, 1), new(-1, -1), new(1, 1)
        ];
        for (var reach = 22; reach <= 102; reach += 40)
        {
            foreach (var direction in directions)
            {
                var x = hit.Center.X + direction.X * ((hit.Width + width) / 2 + reach) - width / 2;
                var y = hit.Center.Y + direction.Y * ((hit.Height + height) / 2 + reach) - height / 2;
                var box = new Rectangle(x, y, width, height);
                if (!Reserve(box, 6)) continue;
                priorityReadout = box;
                return true;
            }
        }
        return false;
    }

    private void Protect(Rectangle rect, int padding)
    {
        rect.Inflate(padding, padding);
        protectedBounds.Add(rect);
    }

    private bool Reserve(Rectangle rect, int padding, bool overScenery = false)
    {
        if (!FlightSafe.Contains(rect)) return false;
        var enlarged = rect;
        enlarged.Inflate(padding, padding);
        for (var i = 0; i < protectedBounds.Count; i++)
        {
            if (overScenery && i >= sceneryStart && i < sceneryEnd) continue;
            if (enlarged.Intersects(protectedBounds[i])) return false;
        }
        protectedBounds.Add(enlarged);
        return true;
    }

    private void DrawContactMarkers()
    {
        var view = tacticalView;
        var summaryShown = sectorContactCount > detailContacts.Count;
        if (compressedContacts)
        {
            var center = view.Origin;
            // Behind the ship, where neither the course line nor the aim marks run.
            var astern = -(leadDirection ?? X(Campaign.Unit(campaign.Flagship.Heading)));
            foreach (var range in new[] { 100, 220, 400 })
            {
                var radius = range * FlightZoom;
                if (!FlightSafe.Contains(Around(center, radius + 12))) continue;
                draw.Circle(center, radius, Ink.Alpha(Cyan, 65), 1.1f, 40);
                // A backplate keeps the ring label legible over bright nebula (it measured 1.5:1 without one).
                var ringLabel = $"{range} u";
                var width = (int)MathF.Ceiling(draw.Body.Measure(ringLabel, 13)) + 8;
                var at = center + astern * radius;
                var plate = new Rectangle((int)at.X - width / 2, (int)at.Y - 9, width, 18);
                draw.Box(plate, Ink.Alpha(Ink.Background, 205));
                draw.Center(ringLabel, new(plate.Center.X, plate.Y + 1), 13, Ink.Dim);
            }
        }
        Span<char> line = stackalloc char[64];
        if (summaryShown)
        {
            Surface(ContactSummary);
            if (line.TryWrite($"{sectorContactCount} {(sectorContactCount == 1 ? "CONTACT" : "CONTACTS")} · {groupedContacts} GROUPED", out var used))
                draw.Text(line[..used], 60, 124, 15, Ink.Text);
            var x = 67f;
            foreach (var banner in Catalog.Banners)
            {
                var count = sectorCounts[(int)banner];
                if (count == 0) continue;
                var tint = Procedural.Banners[(int)banner];
                Glyph(banner, new(x, 158), 7, tint);
                if (line.TryWrite($"{Catalog.Faction(banner).ShortName} {count}", out used))
                {
                    draw.Text(line[..used], x + 12, 149, 14, Ink.Text);
                    x += draw.Body.Measure(line[..used], 14) + 28;
                }
            }
            if (view.Hostiles == 0)
                DrawTrimmed($"NO HOSTILES · {coveredContacts} OUTSIDE DETAIL", 60, 172, 289, 13, Ink.Dim);
            if (nearestHostile is { } nearest)
            {
                var bearing = CompassDegrees((int)MathF.Round(MathHelper.ToDegrees(MathF.Atan2(nearest.Bearing.Y, nearest.Bearing.X))));
                if (line.TryWrite($"{view.Hostiles} HOSTILE · NEAREST {MathF.Sqrt(nearest.RangeSquared):0} U AT {bearing:000}°", out used))
                    draw.Text(line[..used], 60, 172, 14, Ink.Red);
            }
        }
        if (nearestHostileTip is { } tip && nearestHostile is { } local)
        {
            var side = new Vector2(-local.Bearing.Y, local.Bearing.X);
            var back = tip - local.Bearing * 10;
            draw.Polyline([back + side * 7, tip, back - side * 7], Ink.Background, 5);
            draw.Polyline([back + side * 7, tip, back - side * 7], Ink.Red, 2.4f);
            draw.Circle(back - local.Bearing * 5, 2.5f, Ink.Red, 1.3f);
        }
        foreach (var (box, bucket) in contactGroups)
        {
            var centroid = groupCenters[bucket] / groupSizes[bucket];
            var groupInk = view.GroupHostile[bucket] > 0 ? Ink.Alpha(Ink.Red, 155) : Ink.Alpha(Cyan, 123);
            DrawContactLeader(centroid, box, groupInk);
            if (!box.Contains(centroid.ToPoint()))
                draw.Circle(centroid, 3, groupInk, 1.2f, 10);
            draw.Circle(centroid, 10, groupInk, 1.6f, 6);
            Fill(box, Ink.Alpha(Ink.Background, 239));
            Frame(box, groupInk, 1.4f);
            var x = box.Left + 14;
            foreach (var banner in Catalog.Banners)
            {
                var count = groupCounts[bucket, (int)banner];
                if (count == 0) continue;
                var tint = Procedural.Banners[(int)banner];
                Glyph(banner, new(x, box.Center.Y), 6, tint);
                if (count.TryFormat(line, out var used)) draw.Text(line[..used], x + 10, box.Top + 6, 14, tint);
                x += GroupEntryWidth(count);
            }
        }
        const float titleSize = 15;
        const float rangeSize = 13;
        var own = campaign.Flagship;
        var pointer = cursor.ToPoint();
        highlightedHostile = false;
        foreach (var (ship, hit) in detailContacts)
        {
            var tint = Procedural.Banners[(int)ship.Banner];
            var hover = hit.Contains(pointer);
            var threat = ship.Id == priorityTarget;
            if (threat)
            {
                var at = hit.Center.ToVector2();
                var radius = Math.Max(hit.Width, hit.Height) * .5f;
                draw.Circle(at, radius, Ink.Alpha(Ink.Background, 161), 4);
                DrawLockBrackets(at, radius, Ink.Red);
                for (var i = 0; i < 4; i++)
                {
                    var direction = X(Campaign.Unit(i * MathF.PI * .5f));
                    draw.Line(at + direction * (radius - 6), at + direction * (radius + 7), Ink.Red, 3);
                }
                highlightedHostile = true;
                if (!priorityReadout.IsEmpty)
                {
                    DrawPriorityReadout(ship, own, hit);
                    continue;
                }
            }
            if (compressedContacts && !hover && !threat) continue;
            TacticalView.Motion(ship, own, out var range, out var closing);
            var written = 0;
            // Own escorts and their wards report shield-link status instead of closing speed.
            var wardTag = WardTag(ship);
            var built = wardTag is not null ? line.TryWrite($"{range:0} u  {wardTag}", out written) :
                closing >= TacticalView.ClosingFloor ? line.TryWrite($"{range:0} u  CLOSING {closing:0} u/s", out written) :
                closing <= -TacticalView.ClosingFloor ? line.TryWrite($"{range:0} u  OPENING {-closing:0} u/s", out written) :
                line.TryWrite($"{range:0} u", out written);
            var detail = built ? line[..written] : default;
            var nameWidth = (int)MathF.Ceiling(draw.Body.Measure(ship.Name, titleSize)) + 23;
            var fullWidth = Math.Max(nameWidth, (int)MathF.Ceiling(draw.Body.Measure(detail, rangeSize)) + 23);
            // The two-line label is preferred; when it cannot be placed the name alone keeps its old footprint.
            // Labels sit clear of the contact's own reservation (hit + 13) plus their 5 px padding; flush
            // against the hull they always collided with it and no friendly label was ever drawn.
            const int clearance = 13 + 5;
            var label = new Rectangle(hit.Center.X - fullWidth / 2, hit.Top - clearance - 39, fullWidth, 39);
            var twoLines = built && Reserve(label, 5);
            if (!twoLines)
            {
                label = new Rectangle(hit.Center.X - nameWidth / 2, hit.Top - clearance - 24, nameWidth, 24);
                if (!Reserve(label, 5)) continue;
            }
            draw.Box(label, Ink.Alpha(Ink.Background, 230));
            if (view.Hostile(ship.Banner)) draw.Outline(label, Ink.Alpha(Ink.Red, 170));
            draw.Center(ship.Name, new(label.Center.X, label.Top + 4), titleSize, tint);
            if (twoLines)
                draw.Center(detail, new(label.Center.X, label.Top + 22), rangeSize, view.Hostile(ship.Banner) ? Ink.Red :
                    wardTag is null ? Ink.Dim : wardTag.EndsWith("READY", StringComparison.Ordinal) ? Ink.Mint : Ink.Amber);
        }
        view.DrawBearings(this);
    }

    // One banner's glyph and count inside a contact group tag, with the gap before the next.
    private int GroupEntryWidth(int count)
    {
        Span<char> digits = stackalloc char[8];
        count.TryFormat(digits, out var used);
        return (int)MathF.Ceiling(draw.Body.Measure(digits[..used], 14)) + 28;
    }

    private void DrawContactLeader(Vector2 anchor, Rectangle box, Color tint)
    {
        var edge = Vector2.Clamp(anchor, new(box.Left, box.Top), new(box.Right, box.Bottom));
        if (Vector2.DistanceSquared(edge, anchor) >= 16)
            draw.Line(anchor, edge, tint, 1.25f);
    }

    private void DrawPriorityReadout(Ship ship, Ship own, Rectangle hit)
    {
        var box = priorityReadout;
        TacticalView.Motion(ship, own, out var range, out var closing);
        var anchor = Vector2.Clamp(box.Center.ToVector2(), new(hit.Left, hit.Top), new(hit.Right, hit.Bottom));
        DrawContactLeader(anchor, box, Ink.Red);
        Fill(box, Ink.Mix(Instrument, Ink.Red, .13f));
        Frame(box, Ink.Red, 1.45f);
        if (box.Height < 42)
        {
            DrawMark(Mark.Assault, new(box.Left + 14, box.Center.Y), 6, Ink.Red);
            DrawTrimmed($"#{ship.Id.Value} · {range:0} U", box.Left + 25, box.Top + 5, box.Width - 33, 13, Ink.Text);
            return;
        }
        if (box.Height >= 52)
        {
            DrawMark(Mark.Assault, new(box.Left + 17, box.Top + 15), 9, Ink.Red);
            DrawTrimmed(ship.Name, box.Left + 35, box.Top + 6, box.Width - 44, 17, Ink.Text);
            draw.Text($"{range:0} U", box.Left + 10, box.Top + 29, 15, Ink.Text);
            var approach = Math.Abs(closing) < TacticalView.ClosingFloor ? "HOSTILE" :
                closing > 0 ? $"IN {closing:0} U/S" : $"OUT {-closing:0} U/S";
            draw.Right(approach, box.Right - 10, box.Top + 29, 14, Ink.Red);
            return;
        }
        DrawMark(Mark.Assault, new(box.Left + 13, box.Top + 11), 6, Ink.Red);
        var name = draw.Body.Measure(ship.Name, 14) <= box.Width - 33 ? ship.Name : $"CONTACT #{ship.Id.Value}";
        draw.Text(name, box.Left + 25, box.Top + 4, 14, Ink.Text);
        draw.Text($"{range:0} U", box.Left + 10, box.Top + 23, 15, Ink.Text);
        var motion = Math.Abs(closing) < TacticalView.ClosingFloor ? "HOLDING" :
            closing > 0 ? $"CLOSING {closing:0}" : $"OPENING {-closing:0}";
        draw.Right(motion, box.Right - 8, box.Top + 25, 13, Ink.Red);
    }

    private void VerifyTacticalLayout()
    {
        if (!FlightSafe.Contains(pilotHit)) throw new InvalidOperationException("The flagship crossed the flight safe bounds.");
        for (var i = 0; i < detailContacts.Count; i++)
        {
            var (ship, box) = detailContacts[i];
            if (!SceneryBounds.Intersects(box)) throw new InvalidOperationException("Detailed hull outside the scene.");
            for (var j = 0; j < i; j++)
                if (ship.Id == detailContacts[j].Ship.Id) throw new InvalidOperationException("Contact drawn twice.");
        }
        for (var i = 0; i < contactGroups.Count; i++)
        {
            var box = contactGroups[i].Box;
            if (!FlightSafe.Contains(box) || box.Intersects(pilotHit) ||
                ShowCharterAward && box.Intersects(CharterAction) ||
                detailContacts.Any(contact => box.Intersects(contact.Hit)))
                throw new InvalidOperationException("Tactical group crossed an occupied flight region.");
            for (var j = 0; j < i; j++)
                if (box.Intersects(contactGroups[j].Box)) throw new InvalidOperationException("Contact group markers overlap.");
        }
        if (groupedContacts + coveredContacts + detailContacts.Count != sectorContactCount)
            throw new InvalidOperationException("Tactical layout lost contact accounting.");
        highestContactCount = Math.Max(highestContactCount, sectorContactCount);
        if (compressedContacts)
        {
            mostDetailContacts = Math.Max(mostDetailContacts, detailContacts.Count);
            mostGroups = Math.Max(mostGroups, contactGroups.Count);
        }
        flightLayoutChecks++;
    }
}
