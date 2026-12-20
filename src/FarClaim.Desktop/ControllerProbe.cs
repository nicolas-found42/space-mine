using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void ControllerProbe(int frame)
    {
        void Input(Buttons button = 0, Vector2 stick = default) =>
            ReadInput(Campaign.StepTime, default, default, true, new GamePadState(stick, default, 0, 0, button));
        void Tap(Buttons button)
        {
            Input(button);
            Input();
        }
        void PointTo(string label, int index = 0)
        {
            var center = hotspots.Where(h => h.Label == label).ElementAt(index).Rect.Center.ToVector2();
            var target = FocusPosition(center);
            if (!AdaptiveConsole && !stackedAtlas &&
                !MapPointBetween(center, new(0, 0, Width, canvasHeight), viewport, out target))
                throw new InvalidOperationException($"Off canvas: {label}");
            for (var step = 0; step < 240; step++)
            {
                var delta = target - (menuPointer ?? viewport.Center.ToVector2());
                if (menuPointer != null && delta.Length() < 5 && hotspots.Any(h => h.Label == label && h.Rect.Contains(cursor.ToPoint()))) return;
                var move = delta == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(new(delta.X, -delta.Y));
                Input(stick: delta.Length() > 32 ? move : move * .43f);
            }
            throw new InvalidOperationException($"Cursor missed {label} at {target} from {menuPointer}.");
        }
        switch (frame - 1)
        {
            case 1:
                draw.DrawnStrings = [];
                setup.Seed = 41702;
                settings = new GameSettings { GlyphFamily = "xbox" };
                bindings = InputBindings.CreateDefault();
                Navigate(Deck.FirstRun);
                Input();
                break;
            case 2:
                PointTo("FIRST RUN CONTROLLER");
                captureNext = "picker";
                break;
            case 3:
                Tap(Buttons.A);
                break;
            case 4:
                PointTo("START TRAINING");
                Tap(Buttons.A);
                captureNext = "flight";
                break;
            case 5:
                Expect("Press X", "Missing survey input.");
                Expect("Scan for seams", "Missing survey purpose.");
                navCooldown = 0;
                Tap(Buttons.X);
                captureNext = "survey";
                break;
            case 6:
                Expect("gold arrow", "Missing approach direction.");
                Expect("Hold LT", "Missing cutter input.");
                for (var i = 0; i < 19; i++) Input(Buttons.Back);
                Input();
                if (!destinationsOpen) throw new InvalidOperationException("Command closed on release.");
                captureNext = "command";
                break;
            case 7:
                PointTo("GO TO FLEET");
                Tap(Buttons.A);
                if (!destinationsOpen || deck != Deck.Cockpit) throw new InvalidOperationException("Entered a locked deck.");
                captureNext = "locked";
                break;
            case 8:
                Tap(Buttons.B);
                if (destinationsOpen || deck != Deck.Cockpit) throw new InvalidOperationException("Back did not return to flight.");
                Tap(Buttons.Back);
                break;
            case 9:
                PointTo("STATION F4");
                captureNext = "tab";
                break;
            case 10:
                if (!draw.DrawnStrings!.Contains("STATION")) throw new InvalidOperationException("Station tab lost its name.");
                Tap(Buttons.A);
                if (deck != Deck.Station) throw new InvalidOperationException("Station did not open.");
                campaign.Flagship.Docked = true;
                campaign.Of(Banner.Freehold).Credits = 50000;
                selectedShip = campaign.Flagship.Id;
                service = ServicePage.Fittings;
                slot = Slot.Drive;
                captureNext = "fits";
                break;
            case 11:
                PointTo("MANAGE SHIP");
                Tap(Buttons.A);
                break;
            case 12:
                Tap(Buttons.B);
                if (deck != Deck.Station || shipToolsOpen) throw new InvalidOperationException("Lost fittings on Back.");
                settings.GlyphFamily = "playstation";
                break;
            case 13:
                PointTo("INSTALL", 1);
                captureNext = "preview";
                break;
            case 14:
                if (fittingPreview != Catalog.ModulesForSlot(slot)[2]) throw new InvalidOperationException("Stale pointer preview.");
                Tap(Buttons.A);
                captureNext = "review";
                break;
            case 15:
                Expect("AFTER INSTALL", "No comparison.");
                if (fitReview == null || campaign.Credits != 50000) throw new InvalidOperationException("Spent on review.");
                Tap(Buttons.B);
                if (fitReview != null || deck != Deck.Station || campaign.Credits != 50000)
                    throw new InvalidOperationException("Cancel changed the purchase.");
                break;
            case 16:
                PointTo("INSTALL");
                Tap(Buttons.A);
                break;
            case 17:
                var selected = fitReview ?? throw new InvalidOperationException("No review.");
                var balance = campaign.Credits - campaign.QuoteRefit(selected.Ship, selected.Part).NetCost;
                PointTo("INSTALL PART");
                Input(Buttons.A);
                Input(Buttons.A);
                Input();
                if (selected.Ship.Fit.At(slot) != selected.Part || campaign.Credits != balance || fitReview != null)
                    throw new InvalidOperationException("Held Cross did not install exactly once.");
                captureNext = "installed";
                Console.WriteLine($"Survey, command hold/release, locked Fleet, back, named Station tab, tool return, second-row preview, cancel and held Cross passed. Quoted and paid balance {balance} cr.");
                break;
            case 18:
                if (fittingPreview != null || !Shown("Hull and fittings")) throw new InvalidOperationException("Automatic preview obscured installed fit.");
                Tap(Buttons.RightStick);
                break;
            case 19:
                PointTo("GO TO PILOT");
                Tap(Buttons.A);
                for (var i = 0; i < 19; i++) Input(Buttons.Back);
                Input();
                break;
            case 20:
                PointTo("GO TO COCKPIT CURSOR");
                Tap(Buttons.A);
                if (!cockpitPointerActive || deck != Deck.Cockpit) throw new InvalidOperationException("Cockpit cursor not available.");
                captureNext = "pointer";
                break;
            case 21:
                Tap(Buttons.B);
                if (cockpitPointerActive || deck != Deck.Cockpit) throw new InvalidOperationException("Cursor exit leaked into flight.");
                for (var i = 0; i < 19; i++) Input(Buttons.Back);
                Input();
                break;
            case 22:
                Tap(Buttons.DPadUp);
                Tap(Buttons.A);
                if (destinationsOpen || deck != Deck.Atlas) throw new InvalidOperationException("D-pad did not select Atlas.");
                Console.WriteLine("Installed fit, R3, Pilot, cockpit cursor, B return and D-pad Atlas passed.");
                break;
            case 23:
                Tap(Buttons.RightStick);
                break;
            case 24:
                PointTo("GO TO PILOT");
                Tap(Buttons.DPadRight);
                Tap(Buttons.A);
                if (destinationsOpen || deck != Deck.Atlas) throw new InvalidOperationException("Focus did not follow pointer.");
                Tap(Buttons.RightStick);
                break;
            case 25:
                ReadInput(0, new KeyboardState(Keys.Escape), default, true);
                if (destinationsOpen || deck != Deck.Atlas || menuPointer != null) throw new InvalidOperationException("Keyboard handoff failed.");
                Console.WriteLine("Atlas grid handoff and Escape after disconnect passed.");
                Navigate(Deck.Station);
                Input(stick: Vector2.UnitX);
                service = ServicePage.Exchange;
                break;
            case 26:
                PointTo("FREIGHT CONTRACTS");
                Tap(Buttons.A);
                if (!freightBoard) throw new InvalidOperationException("Freight did not open.");
                break;
            case 27:
                Tap(Buttons.B);
                if (deck != Deck.Station || freightBoard) throw new InvalidOperationException("Lost the Exchange on Back.");
                break;
            case 28:
                PointTo("ORDER TOOLS");
                Tap(Buttons.A);
                break;
            case 29:
                PointTo("LIMIT ORDERS");
                Tap(Buttons.A);
                if (!limitOrdersOpen) throw new InvalidOperationException("Orders did not open.");
                break;
            case 30:
                Tap(Buttons.B);
                if (limitOrdersOpen || !orderToolsOpen) throw new InvalidOperationException("Back skipped order tools.");
                break;
            case 31:
                Tap(Buttons.B);
                if (deck != Deck.Station || orderToolsOpen) throw new InvalidOperationException("Lost Exchange on Back.");
                Console.WriteLine("Freight, limit orders and nested Back passed.");
                service = ServicePage.Fittings;
                fullTradeIn = true;
                break;
            case 32:
                PointTo("FULL-CREDIT FIT");
                Tap(Buttons.A);
                break;
            case 33:
                if (fitReview is not { TradeIn: true } || PointerTarget()?.Label != "KEEP CURRENT")
                    throw new InvalidOperationException("Trade-in did not start on Keep current.");
                var originalCredits = campaign.Credits;
                var originalFit = campaign.Flagship.Fit;
                Tap(Buttons.A);
                if (fitReview != null || campaign.Credits != originalCredits || campaign.Flagship.Fit != originalFit)
                    throw new InvalidOperationException("Immediate second press spent credits.");
                Console.WriteLine("Full trade-in defaulted to Keep current and a second press spent nothing.");
                Exit();
                break;
        }
        draw.DrawnStrings?.Clear();
    }
}
