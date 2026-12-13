using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void MiningProbe(int frame)
    {
        void Hold(int ticks, params Keys[] keys)
        {
            navCooldown = 0;
            for (var i = 0; i < ticks; i++)
                ReadInput(1d / Campaign.TicksPerSecond, new KeyboardState(keys), default, true);
        }

        switch (frame)
        {
            case 1:
                campaign = Campaign.New();
                toastSeconds = 0;
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                flightClock.Reset();
                laneLocked = false;
                constructionAnchor = null;
                var ship = campaign.Flagship;
                ship.Position = new(600, 0);
                ship.Heading = 0;
                camera = X(ship.Position);
                zoom = desiredZoom = 1;
                var rock = campaign.Local.Rocks[0];
                rock.Position = new(750, 0);
                rock.TraceRemaining = 2;
                campaign.Local.Rocks.RemoveRange(1, campaign.Local.Rocks.Count - 1);
                Hold(1, Keys.Q);
                Hold(120, Keys.X, Keys.Space);
                break;
            case 5:
                if (campaign.AimedRock() is not { NotchTicks: > 0 })
                    throw new InvalidOperationException("Steady pulse failed to seat on a scanned face.");
                captureNext = "111-core";
                break;
            case 7:
                Hold(160, Keys.X, Keys.Space);
                if (campaign.State.Progress.CoresSplit != 1 || campaign.State.Progress.HandMined != 12)
                    throw new InvalidOperationException("The helm missed the core split.");
                Hold(50, Keys.T);
                if (campaign.State.Progress.Residue != 1)
                    throw new InvalidOperationException("Strip key failed to clear the remnant.");
                break;
            case 10:
                Console.WriteLine("Survey, steady pulse and strip keys recovered a trace core and vented one ton.");
                Exit();
                break;
        }
    }
}
