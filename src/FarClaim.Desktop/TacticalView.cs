using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private static readonly Rectangle FlightSafe = new(42, 105, 1356, 598);
    private static readonly Rectangle ContactSummary = new(47, 111, 319, 82);
    private static readonly Rectangle CharterAction = new(1150, 110, 258, 38);
    private static readonly Rectangle DockAction = new(544, 647, 352, 55);
    private const int ContactColumns = 3;
    private const int ContactRows = 2;
    private readonly List<(Ship Ship, Vector2 Screen, Rectangle Hit, float Score)> contacts = new(Campaign.MaximumShips);
    private readonly List<(Ship Ship, Rectangle Hit)> detailContacts = new(24);
    private readonly HashSet<ShipId> detailedIds = new(24);
    private readonly List<Rectangle> protectedBounds = new(48);
    private readonly List<(Rectangle Box, int Bucket)> contactGroups = new(ContactColumns * ContactRows);
    private readonly int[,] groupCounts = new int[ContactColumns * ContactRows, 4];
    private readonly int[] sectorCounts = new int[4];
    private readonly Vector2[] groupCenters = new Vector2[ContactColumns * ContactRows];
    private readonly int[] groupSizes = new int[ContactColumns * ContactRows];
    private Rectangle pilotHit;
    private bool compressedContacts;
    private int sectorContactCount;
    private int coveredContacts;
    private int groupedContacts;
    private int highestContactCount;
    private int mostDetailContacts;
    private int mostGroups;
    private int flightLayoutChecks;

    private static Rectangle Around(Vector2 point, float radius) => new(
        (int)MathF.Floor(point.X - radius), (int)MathF.Floor(point.Y - radius),
        (int)MathF.Ceiling(radius * 2) + 2, (int)MathF.Ceiling(radius * 2) + 2);

    private Rectangle WorldBox(Numerics point, float worldRadius) => Around(Project(point), worldRadius * zoom);

    private bool ShowCharterAward => !campaign.State.Progress.Won &&
        (campaign.State.Progress.Earned & ~campaign.State.Progress.Settled) != 0;

    private bool ClearFlightBounds(Numerics point, float worldRadius)
    {
        var box = WorldBox(point, worldRadius);
        return FlightSafe.Contains(box) && (deck != Deck.Cockpit ||
            (!ShowCharterAward || !box.Intersects(CharterAction)) &&
            (sectorContactCount == detailContacts.Count || !box.Intersects(ContactSummary)) &&
            (!ShowDockAction(campaign.Flagship, campaign.Local) || !box.Intersects(DockAction)));
    }

    private bool ShowDockAction(Ship ship, Sector sector)
    {
        if (ship.Docked) return true;
        var distance = ship.Position.LengthSquared();
        if (sector.Port is null || distance >= 315 * 315) return false;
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
        sectorContactCount = 0;
        coveredContacts = 0;
        groupedContacts = 0;
        var ownCenter = Project(flagship.Position);
        pilotHit = Around(ownCenter, Campaign.ShipRadius(flagship) * 2.45f * zoom + 16);
        Protect(pilotHit, 18);
        if (ShowDockAction(flagship, sector)) Protect(DockAction, 6);
        if (ShowCharterAward) Protect(CharterAction, 6);
        Protect(ContactSummary, 10);
        if (sector.Port is { } port)
        {
            var orbital = WorldBox(Numerics.Zero, Math.Max((218 + port.Level * 25) * .72f, Campaign.BerthRadius + 32));
            if (FlightSafe.Contains(orbital)) Protect(orbital, 8);
        }
        foreach (var rock in sector.Rocks)
        {
            var obstacle = WorldBox(rock.Position, rock.Radius * 1.44f);
            if (FlightSafe.Contains(obstacle)) Protect(obstacle, 3);
        }
        foreach (var ship in campaign.State.Ships)
        {
            if (!ship.Alive || ship.Sector != sector.Id || ship.TransitSeconds != 0 || ship.Id == flagship.Id) continue;
            sectorContactCount++;
            sectorCounts[(int)ship.Banner]++;
            var point = Project(ship.Position);
            var hull = Around(point, Campaign.ShipRadius(ship) * 1.91f * zoom + 4);
            var priority = Vector2.DistanceSquared(point, ownCenter);
            if (cursor.X is > 0 and < Width && cursor.Y is > 0 and < Height && hull.Contains(cursor.ToPoint()))
                priority -= 100_000_000;
            contacts.Add((ship, point, hull, priority));
        }
        compressedContacts = contacts.Count >= 15 || zoom < .69f && contacts.Count >= 7;
        if (compressedContacts) contacts.Sort(static (a, b) =>
        {
            var score = a.Score.CompareTo(b.Score);
            return score != 0 ? score : a.Ship.Id.Value.CompareTo(b.Ship.Id.Value);
        });
        var detailedBudget = compressedContacts ? zoom < .69f ? 4 : 7 : 14;
        if (compressedContacts)
        {
            Span<bool> represented = stackalloc bool[4];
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
            if (!FlightSafe.Contains(contact.Screen.ToPoint()))
            {
                coveredContacts++;
                continue;
            }
            var column = Math.Clamp((int)((contact.Screen.X - FlightSafe.X) * ContactColumns / FlightSafe.Width), 0, ContactColumns - 1);
            var row = Math.Clamp((int)((contact.Screen.Y - FlightSafe.Y) * ContactRows / FlightSafe.Height), 0, ContactRows - 1);
            var bucket = row * ContactColumns + column;
            groupCounts[bucket, (int)contact.Ship.Banner]++;
            groupCenters[bucket] += contact.Screen;
            groupSizes[bucket]++;
        }
        for (var bucket = 0; bucket < groupSizes.Length; bucket++)
        {
            if (groupSizes[bucket] == 0) continue;
            var center = groupCenters[bucket] / groupSizes[bucket];
            var entries = 0;
            foreach (var banner in Catalog.Banners)
                if (groupCounts[bucket, (int)banner] > 0) entries++;
            var width = 24 + entries * 55;
            if (PlaceGroup(center, width, out var box))
            {
                contactGroups.Add((box, bucket));
                groupedContacts += groupSizes[bucket];
            }
            else coveredContacts += groupSizes[bucket];
        }
        if (probeDirectory is not null) VerifyTacticalLayout();
    }

    private bool PlaceGroup(Vector2 point, int width, out Rectangle box)
    {
        ReadOnlySpan<Vector2> offsets =
        [
            Vector2.Zero, new(0, -53), new(0, 53), new(-121, 0), new(121, 0),
            new(-117, -53), new(117, -53), new(-117, 53), new(117, 53),
            new(0, -108), new(0, 108), new(-225, 0), new(225, 0)
        ];
        foreach (var offset in offsets)
        {
            var anchor = point + offset;
            box = new(
                Math.Clamp((int)anchor.X - width / 2, FlightSafe.Left + 10, FlightSafe.Right - width - 10),
                Math.Clamp((int)anchor.Y - 18, FlightSafe.Top + 10, FlightSafe.Bottom - 46), width, 36);
            if (Reserve(box, 13)) return true;
        }
        box = default;
        return false;
    }

    private void Protect(Rectangle rect, int padding)
    {
        rect.Inflate(padding, padding);
        protectedBounds.Add(rect);
    }

    private bool Reserve(Rectangle rect, int padding)
    {
        if (!FlightSafe.Contains(rect)) return false;
        var enlarged = rect;
        enlarged.Inflate(padding, padding);
        foreach (var obstacle in protectedBounds)
            if (enlarged.Intersects(obstacle)) return false;
        protectedBounds.Add(enlarged);
        return true;
    }

    private void DrawContactMarkers()
    {
        if (sectorContactCount > detailContacts.Count)
        {
            RectPanel(ContactSummary);
            Label($"{sectorContactCount} CONTACTS  /  {groupedContacts} GROUPED", 60, 125, Ink.Text);
            var x = 68;
            foreach (var banner in Catalog.Banners)
            {
                var count = sectorCounts[(int)banner];
                if (count == 0) continue;
                var tint = Procedural.Banners[(int)banner];
                Glyph(banner, new(x, 158), 7, tint);
                draw.Text(count.ToString(), x + 16, 149, 17, tint);
                x += 70;
            }
            if (coveredContacts != 0)
                draw.Text($"{coveredContacts} outside detail view", 60, 174, 13, Ink.Dim);
        }
        foreach (var (box, bucket) in contactGroups)
        {
            draw.Box(box, Ink.Alpha(Ink.Background, 244));
            draw.Outline(box, Ink.Border);
            var x = box.Left + 17;
            foreach (var banner in Catalog.Banners)
            {
                var count = groupCounts[bucket, (int)banner];
                if (count == 0) continue;
                var tint = Procedural.Banners[(int)banner];
                Glyph(banner, new(x, box.Center.Y), 7, tint);
                draw.Text(count.ToString(), x + 13, box.Top + 9, 16, tint);
                x += 55;
            }
        }
        const float titleSize = 15;
        foreach (var (ship, hit) in detailContacts)
        {
            var tint = Procedural.Banners[(int)ship.Banner];
            var hover = hit.Contains(cursor.ToPoint());
            if (compressedContacts && !hover) continue;
            var textWidth = (int)MathF.Ceiling(draw.Mono.Measure(ship.Name, titleSize)) + 23;
            var label = new Rectangle(hit.Center.X - textWidth / 2, hit.Top - 39, textWidth, 24);
            if (!Reserve(label, 5)) continue;
            draw.Box(label, Ink.Alpha(Ink.Background, 230));
            draw.Center(ship.Name, new(label.Center.X, label.Top + 4), titleSize, tint);
        }
    }

    private void VerifyTacticalLayout()
    {
        if (!FlightSafe.Contains(pilotHit)) throw new InvalidOperationException("The flagship crossed the flight safe bounds.");
        for (var i = 0; i < detailContacts.Count; i++)
        {
            var box = detailContacts[i].Hit;
            if (!FlightSafe.Contains(box) || box.Intersects(pilotHit) ||
                ShowCharterAward && box.Intersects(CharterAction))
                throw new InvalidOperationException("Contact hull crossed an occupied flight region.");
            for (var j = 0; j < i; j++)
                if (box.Intersects(detailContacts[j].Hit)) throw new InvalidOperationException("Contact hulls overlap.");
        }
        for (var i = 0; i < contactGroups.Count; i++)
        {
            var box = contactGroups[i].Box;
            if (!FlightSafe.Contains(box) || box.Intersects(pilotHit) || ShowCharterAward && box.Intersects(CharterAction) ||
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
