using FarClaim.Core;
using Microsoft.Xna.Framework.Input;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private OverviewContact probeOverviewFirst;
    private OverviewContact probeOverviewSecond;

    private void TacticalOverviewProbe(int frame)
    {
        void ClickAt(int x, int y, KeyboardState keyboard = default)
        {
            ReadInput(0, keyboard, ProbePointer(x, y, 0), true);
            ReadInput(0, keyboard, ProbePointer(x, y, 0, ButtonState.Pressed), true);
        }

        switch (frame)
        {
            case 54:
                campaign = Campaign.Legacy();
                SelectShip(campaign.Flagship);
                var rocks = campaign.Local.Rocks.Take(2).ToArray();
                campaign.Local.Rocks.Clear();
                campaign.Local.Rocks.AddRange(rocks);
                campaign.Flagship.Position = default;
                camera = default;
                zoom = desiredZoom = 1;
                rocks[0].Position = new(200, 0);
                rocks[1].Position = new(-310, 130);
                probeOverviewFirst = new(OverviewContactKind.Rock, rocks[0].Id.Value);
                probeOverviewSecond = new(OverviewContactKind.Rock, rocks[1].Id.Value);
                var original = campaign.GetSectorOverview(OverviewTab.Mining);
                var order = new OverviewOrdering();
                order.Arrange(original, frozen: true);
                var moved = original[0] with { Distance = 610, Detail = "Updated quantity" };
                var reordered = new[] { original[1], moved };
                var retained = order.Arrange(reordered, frozen: true);
                if (retained[0]?.Contact != original[0].Contact || retained[0]?.Distance != 610 ||
                    retained[0]?.Detail != "Updated quantity" || retained[1]?.Contact != original[1].Contact)
                    throw new InvalidOperationException("Freezing tactical order also froze values or displaced a retained contact.");
                if (order.Arrange(reordered, frozen: false)[0]?.Contact != original[1].Contact)
                    throw new InvalidOperationException("Releasing the tactical order lock did not resume live sorting.");
                Navigate(Deck.Command);
                overview = OverviewTab.Mining;
                commandTab = CommandTab.Telemetry;
                overviewTools = false;
                break;
            case 55:
                var row = hotspots.Single(item => item.Label == $"OVERVIEW CONTACT Rock {probeOverviewFirst.Id}").Rect.Center;
                ClickAt(row.X, row.Y);
                if (selectedOverviewContact != probeOverviewFirst || !ObserveOverviewContact())
                    throw new InvalidOperationException("The overview row could not select its plotted contact.");
                break;
            case 56:
                var rows = campaign.GetSectorOverview(OverviewTab.Mining);
                var second = rows.Single(item => item.Contact == probeOverviewSecond);
                var extent = Math.Max(800, rows.Max(item => item.Distance) * 1.06f);
                var marker = OverviewMapPoint(campaign.Flagship.Position, second.Position, extent);
                ClickAt((int)marker.X, (int)marker.Y);
                if (selectedOverviewContact != probeOverviewSecond || !ObserveOverviewContact())
                    throw new InvalidOperationException("The tactical marker could not select the matching list contact.");
                captureNext = "148-shared-tactical-selection";
                break;
            case 57:
                Navigate(Deck.Cockpit);
                break;
            case 58:
                if (selectedOverviewContact != probeOverviewSecond || !ObserveOverviewContact())
                    throw new InvalidOperationException("Leaving the tactical map lost the tracked flight contact.");
                var rock = campaign.Local.Rocks.Single(item => item.Id.Value == probeOverviewFirst.Id);
                var world = Project(rock.Position);
                var fracture = rock.Fracture;
                ClickAt((int)world.X, (int)world.Y, new KeyboardState(Keys.LeftControl));
                if (selectedOverviewContact != probeOverviewFirst || rock.Fracture != fracture)
                    throw new InvalidOperationException("World selection did not replace the map contact or began mining.");
                captureNext = "149-world-tactical-selection";
                break;
            case 59:
                if (selectedOverviewContact != probeOverviewFirst || !overviewWorldCuePresented ||
                    !ObserveOverviewContact() || overviewObservation is not { Position: { X: 200 } })
                    throw new InvalidOperationException("The world-selected contact has no live observation.");
                campaign.Local.Rocks.RemoveAll(item => item.Id.Value == probeOverviewFirst.Id);
                if (ObserveOverviewContact() || overviewObservation is not { Position: { X: 200 } })
                    throw new InvalidOperationException("Removing a tactical contact discarded its last known position.");
                Console.WriteLine("Tactical list and map selected the same contacts across flight; sort lock refreshed live values within fixed rows; lost-contact position retained.");
                break;
        }
    }
}
