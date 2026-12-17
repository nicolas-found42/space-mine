using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

// Research notes 38 and 21: the Fleet tactics panel can send the selected
// crew ship, or its whole squadron, after one named raider flotilla.
internal sealed partial class FarClaimGame
{
    private int huntFleetOffset;

    private void DrawRaiderHunt(Ship ship, int y)
    {
        if (ship.Hunt is { } hunt)
            DrawTrimmed($"HUNTING {campaign.RaiderHuntLabel(hunt.Fleet).ToUpperInvariant()} · {Catalog.Sector(hunt.Sector).Mark}",
                489, y - 20, 880, 13, Ink.Red);
        var fleets = campaign.RaiderFleets;
        if (fleets.Count == 0)
        {
            DrawTrimmed("No raider flotilla on the chart to hunt.", 489, y + 9, 880, 13, Ink.Dim);
            return;
        }
        var index = Math.Clamp(huntFleetOffset, 0, fleets.Count - 1);
        var target = fleets[index];
        var blocker = Campaign.CanHunt(ship) ? null : "NEEDS A CREWED ARMED HULL";
        var label = Campaign.RaiderFleetLabel(target).ToUpperInvariant();
        Control(new(489, y, 440, 32), $"HUNT · {label}", () => Apply(new HuntRaiderFleet(target.Id, Ship: ship.Id)),
            blocker is null, ship.Hunt?.Fleet == target.Id, glyph: Mark.Battery, tint: Ink.Red, disabledReason: blocker);
        var squad = campaign.State.Squadrons?.Find(squadron => squadron.Members.Contains(ship.Id));
        Control(new(937, y, 330, 32), squad is null ? "SQUADRON HUNT" : $"SQUADRON HUNT · {squad.Name}", () =>
            Apply(new HuntRaiderFleet(target.Id, Squadron: squad!.Id)), squad is not null, glyph: Mark.Fleet,
            disabledReason: "SHIP IS NOT IN A SQUADRON");
        Control(new(1275, y, 94, 32), "NEXT", () => huntFleetOffset = (index + 1) % fleets.Count,
            fleets.Count > 1, disabledReason: "ONLY ONE FLOTILLA");
    }
}
