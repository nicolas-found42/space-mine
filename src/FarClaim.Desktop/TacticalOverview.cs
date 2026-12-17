using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed class OverviewOrdering
{
    private readonly List<OverviewContact> slots = [];

    public void Clear() => slots.Clear();

    public IReadOnlyList<OverviewRow?> Arrange(IReadOnlyList<OverviewRow> live, bool frozen)
    {
        if (!frozen)
        {
            Clear();
            return live.Select(row => (OverviewRow?)row).ToArray();
        }

        var current = live.ToDictionary(row => row.Contact);
        var existing = slots.ToHashSet();
        var arrivals = new Queue<OverviewContact>(live.Select(row => row.Contact).Where(contact => !existing.Contains(contact)));
        // A surviving contact keeps its exact row. New contacts can use a vacated row.
        for (var i = 0; i < slots.Count && arrivals.Count > 0; i++)
            if (!current.ContainsKey(slots[i])) slots[i] = arrivals.Dequeue();
        slots.AddRange(arrivals);
        while (slots.Count > 0 && !current.ContainsKey(slots[^1])) slots.RemoveAt(slots.Count - 1);
        return slots.Select(contact => current.TryGetValue(contact, out var row) ? (OverviewRow?)row : null).ToArray();
    }
}

internal sealed partial class FarClaimGame
{
    private const int OverviewPageSize = 9;
    private static readonly Rectangle OverviewMapPlot = new(867, 316, 508, 366);
    private Campaign? overviewCampaign;
    private SectorId overviewSector;
    private OverviewContact? selectedOverviewContact;
    private (Numerics Position, string Label, long Tick)? overviewObservation;
    private bool revealOverviewSelection;
    private bool overviewWorldCuePresented;
    private bool overviewTools;

    private void SynchronizeOverviewScope()
    {
        if (ReferenceEquals(overviewCampaign, campaign) && overviewSector == campaign.Flagship.Sector) return;
        overviewCampaign = campaign;
        overviewSector = campaign.Flagship.Sector;
        overviewPage = 0;
        revealOverviewSelection = false;
        selectedOverviewContact = null;
        overviewObservation = null;
        overviewOrdering.Clear();
    }

    private void SelectOverviewContact(OverviewContact contact, bool revealRow)
    {
        if (selectedOverviewContact != contact) overviewObservation = null;
        selectedOverviewContact = contact;
        revealOverviewSelection = revealRow;
        ObserveOverviewContact();
    }

    private bool ObserveOverviewContact()
    {
        if (selectedOverviewContact is not { } contact || !campaign.TryGetOverviewPosition(contact, out var at, out var label))
            return false;
        overviewObservation = (at, label, campaign.State.Tick);
        return true;
    }

    private static Vector2 OverviewMapPoint(Numerics origin, Numerics at, float extent) =>
        OverviewMapPlot.Center.ToVector2() + X(at - origin) * ((OverviewMapPlot.Height / 2f - 22) / extent);

    private void DrawOverviewMap(IReadOnlyList<OverviewRow> live)
    {
        Section("LOCAL TACTICAL MAP", 867, 280, Cyan, Mark.Atlas);
        var pilot = campaign.Flagship;
        var selectedLive = ObserveOverviewContact();
        var extent = Math.Max(800, 1.06f * live.Select(row => row.Distance).DefaultIfEmpty().Max());
        if (overviewObservation is { } observation)
            extent = Math.Max(extent, 1.06f * Numerics.Distance(observation.Position, pilot.Position));
        var center = OverviewMapPlot.Center.ToVector2();
        draw.Box(OverviewMapPlot, Ink.Background);
        draw.Outline(OverviewMapPlot, Ink.BorderBright);
        for (var ring = 1; ring <= 3; ring++)
            draw.Circle(center, ring * 50, Ink.Line, 1, 48);
        draw.Dash(new(OverviewMapPlot.Left + 10, center.Y), new(OverviewMapPlot.Right - 10, center.Y), Ink.Line, 11, 1);
        draw.Dash(new(center.X, OverviewMapPlot.Top + 10), new(center.X, OverviewMapPlot.Bottom - 10), Ink.Line, 11, 1);
        DrawMark(Mark.Pilot, center, 8, Ink.Text);

        var marks = new List<(OverviewContact Id, Vector2 At)>(live.Count);
        foreach (var row in live)
        {
            var at = OverviewMapPoint(pilot.Position, row.Position, extent);
            marks.Add((row.Contact, at));
            var paint = row.Affiliation is { } banner ? Procedural.Banners[(int)banner] : Cyan;
            if (row.Contact.Kind == OverviewContactKind.Vessel && row.Affiliation is { } contactBanner)
            {
                var hostile = campaign.Between(pilot.Banner, contactBanner) == Relation.War;
                DrawMark(hostile ? Mark.Warning : Mark.Fleet, at, 6, hostile ? Ink.Red : paint);
            }
            else
            {
                var icon = row.Contact.Kind switch
                {
                    OverviewContactKind.Port => Mark.Station,
                    OverviewContactKind.Bookmark => Mark.Transit,
                    _ => Mark.Scanner
                };
                DrawMark(icon, at, 6, paint);
            }
        }
        if (overviewObservation is { } fix)
        {
            var at = OverviewMapPoint(pilot.Position, fix.Position, extent);
            draw.Dash(center, at, Ink.Amber, 8, 1.55f);
            draw.CornerBrackets(Around(at, 12), Ink.Amber, 6);
            if (!selectedLive) draw.Circle(at, 6, Ink.Amber, 1.5f, 18);
            var offset = fix.Position - pilot.Position;
            var bearing = ((int)MathF.Round(MathF.Atan2(offset.Y, offset.X) * 180 / MathF.PI) + 360) % 360;
            var caption = selectedLive ? $"{offset.Length():0} U   BRG {bearing:000} DEG" :
                $"LAST KNOWN · {(campaign.State.Tick - fix.Tick) / (float)Campaign.TicksPerSecond:0.0} S AGO";
            DrawTrimmed(fix.Label.ToUpperInvariant(), 867, 698, 503, 19, Ink.Amber);
            draw.Text(caption, 867, 724, 14, Ink.Text);
        }
        else DrawTrimmed("Select a contact on the map or in the list.", 867, 707, 503, 16, Ink.Dim);

        if (marks.Count > 0)
        {
            if (HasKeyboardFocus(OverviewMapPlot, "TACTICAL MAP"))
                draw.CornerBrackets(OverviewMapPlot, Ink.Text, 9);
            nextHotspots.Add(new(OverviewMapPlot, "TACTICAL MAP", () =>
            {
                if (!pointerActivation)
                {
                    if (!live.Any(row => row.Contact == selectedOverviewContact)) SelectOverviewContact(live[0].Contact, revealRow: true);
                    return;
                }
                var nearest = marks.Select(mark => (mark.Id, Distance: Vector2.DistanceSquared(mark.At, cursor)))
                    .Where(mark => mark.Distance <= 14 * 14).OrderBy(mark => mark.Distance)
                    .ThenBy(mark => mark.Id.Kind).ThenBy(mark => mark.Id.Id).Select(mark => (OverviewContact?)mark.Id)
                    .FirstOrDefault();
                if (nearest is { } contact) SelectOverviewContact(contact, revealRow: true);
            }, true, AccessibleText: "Tactical map. Use the contact list to select a plotted object."));
        }
        Control(new(867, 772, 245, 33), "RETURN TO FLIGHT", () => Navigate(Deck.Cockpit),
            glyph: Mark.Pilot, shortcut: controllerActive ? null : Shortcut(Bind.Pilot));
        Control(new(1128, 772, 247, 33), "CLEAR CONTACT", () =>
        {
            selectedOverviewContact = null;
            overviewObservation = null;
        }, selectedOverviewContact is not null, disabledReason: "No contact is selected.");
    }

    private void PickWorldOverviewContact(Vector2 point)
    {
        SynchronizeOverviewScope();
        OverviewRow? nearest = null;
        var bestDistance = 25f * 25f;
        var bestPage = overview;
        foreach (var page in Enum.GetValues<OverviewTab>())
        foreach (var row in campaign.GetSectorOverview(page))
        {
            var projected = Project(row.Position);
            if (!FlightSafe.Contains(projected)) continue;
            var distance = Vector2.DistanceSquared(projected, point);
            if (distance >= bestDistance) continue;
            nearest = row;
            bestPage = page;
            bestDistance = distance;
        }
        if (nearest is not { } selected) return;
        if (overview != bestPage)
        {
            overview = bestPage;
            overviewOrdering.Clear();
        }
        SelectOverviewContact(selected.Contact, revealRow: true);
        Toast($"Tracking {selected.Label} · Operations overview", true);
    }

    private void DrawWorldOverviewContact(Ship pilot)
    {
        overviewWorldCuePresented = false;
        SynchronizeOverviewScope();
        if (!ObserveOverviewContact() || overviewObservation is not { } fix) return;
        var point = Project(fix.Position);
        var min = new Vector2(FlightSafe.Left + 18, FlightSafe.Top + 18);
        var max = new Vector2(FlightSafe.Right - 18, FlightSafe.Bottom - 18);
        var pin = Vector2.Clamp(point, min, max);
        var bracket = Around(pin, 13);
        // Contact bodies and the berth ring reserve label space. Keep the tracking
        // bracket on the actual selected position, while its text can move away.
        if (pilotHit.Intersects(bracket)) return;
        draw.CornerBrackets(bracket, Ink.Background, 7, 3);
        draw.CornerBrackets(bracket, Ink.Amber, 7);
        overviewWorldCuePresented = true;

        var offset = fix.Position - pilot.Position;
        const int width = 258;
        const int height = 27;
        ReadOnlySpan<Vector2> choices = [new(23, -42), new(23, 22), new(-width - 23, -42), new(-width - 23, 22),
            new(70, -70), new(70, 64)];
        foreach (var shift in choices)
        {
            var at = pin + shift;
            var box = new Rectangle(Math.Clamp((int)at.X, FlightSafe.Left, FlightSafe.Right - width),
                Math.Clamp((int)at.Y, FlightSafe.Top, FlightSafe.Bottom - height), width, height);
            if (box.Intersects(bracket) || !Reserve(box, 5)) continue;
            CutFill(box, 4, Instrument);
            CutOutline(box, 4, Ink.Amber);
            DrawTrimmed($"{fix.Label} · {offset.Length():0} U", box.X + 8, box.Y + 5, box.Width - 16, 14, Ink.Text);
            break;
        }
    }
}
