using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // Exercise actual deck changes and inspect what was drawn on the preceding frame.
    private void OpeningControlsProbe(int frame)
    {
        void Pad(Buttons button)
        {
            navCooldown = 0;
            ReadInput(Campaign.StepTime, default, default, true, new GamePadState(default, default, 0, 0, button));
            ReadInput(0, default, default, true, new GamePadState(default, default, 0, 0, (Buttons)0));
        }

        void RequireFocus(string label)
        {
            if (focus < 0 || hotspots[focus].Label != label)
                throw new InvalidOperationException($"Expected focus on {label} in {deck}, got {focus} ({(focus >= 0 ? hotspots[focus].Label : "none")}), controller={controllerActive}.");
        }

        switch (frame)
        {
            case 0:
                modMenu = drillMenu = demoEnded = false;
                setup.Seed = 41702;
                generatedLanes = false;
                systemCount = Catalog.SectorCount;
                driftCount = 0;
                bindings = InputBindings.CreateDefault();
                settings = new GameSettings();
                draw.DrawnStrings = [];
                Navigate(Deck.FirstRun);
                Pad(Buttons.RightShoulder);
                break;
            case 2:
                RequireFocus("FIRST RUN CONTROLLER");
                Pad(Buttons.A);
                break;
            case 4:
                RequireFocus("LAUNCH EXPEDITION");
                Pad(Buttons.DPadUp);
                if (hotspots[focus].Label == "LAUNCH EXPEDITION") throw new InvalidOperationException("Cannot edit chart.");
                Pad(Buttons.RightShoulder);
                RequireFocus("LAUNCH EXPEDITION");
                Pad(Buttons.A);
                break;
            case 6:
                Expect("Press X", "The opening lost the controller survey.");
                Expect("LS up thrust", "The opening lost forward thrust.");
                Expect("LB brake", "The opening lost braking.");
                if (Shown("Q SCAN") || Shown("Q ·")) throw new InvalidOperationException("Keyboard hint leaked onto pad.");
                captureNext = "23-pad-survey";
                break;
            case 7:
                Pad(Buttons.B);
                if (laneLocked) throw new InvalidOperationException("Unrequested gate replaced the opening seam.");
                toastSeconds = 0;
                Pad(Buttons.X);
                break;
            case 8:
                Expect("Hold LT", "The cutter hint did not follow the pad.");
                Expect("closer", "Out-of-range cut gave no approach instruction.");
                if (campaign.State.Progress.Surveyed == 0) throw new InvalidOperationException("Survey did not reach the belt.");
                captureNext = "24-pad-approach";
                break;
            case 9:
                settings.GlyphFamily = "playstation";
                bindings.SwapFlightSticks = true;
                AssignFlightButton(Buttons.LeftTrigger, Buttons.X);
                campaign.Flagship.Cargo = new(Ore: 8);
                break;
            case 11:
                Expect("Hold SQUARE", "Rebound cutter lost the PlayStation glyph.");
                Expect("LS aim", "Swapped aiming stick was mislabeled.");
                Expect("RS up thrust", "Swapped movement stick was mislabeled.");
                Expect("LOAD 4 T MORE", "Partial cargo was diverted into an optional split lesson.");
                captureNext = "25-rebound-pad";
                break;
            case 12:
                ApplyKeyboardScheme(ControlScheme.KeyboardMouse);
                bindings.Set(Bind.Cut, Keys.F);
                bindings.Set(Bind.Fire, Keys.R);
                ReadInput(0, new KeyboardState(Keys.Space), default, true);
                break;
            case 14:
                Expect("Hold F", "The active cut binding was ignored.");
                Expect("LEFT/RIGHT turn", "Strafe keys were advertised as turn.");
                campaign.Flagship.Cargo = new(Ore: Campaign.FirstSaleTons);
                campaign.Flagship.Position = new(100, 0);
                campaign.Flagship.Velocity = default;
                Pad(Buttons.RightShoulder);
                break;
            case 16:
                Expect("CROSS", "Berth should show the flight binding.");
                if (Shown("AIM AT ROCK")) throw new InvalidOperationException("Cutter still requesting aim at berth.");
                Pad(Buttons.A);
                break;
            case 18:
                RequireFocus("SELL HOLD");
                if (campaign.State.Progress.Sold != 0) throw new InvalidOperationException("Docking sold cargo.");
                Pad(Buttons.A);
                break;
            case 20:
                if (!FirstSaleComplete) throw new InvalidOperationException("The confirmed sale was not made.");
                RequireFocus("CHARTERS F3");
                captureNext = "26-sale-next-action";
                break;
            case 21:
                Pad(Buttons.A);
                if (deck != Deck.Charter) throw new InvalidOperationException("Confirm did not open Charters.");
                Pad(Buttons.B);
                break;
            case 23:
                Expect("R1", "Docked station shortcut missing.");
                Expect("L1", "Award shortcut missing.");
                Pad(Buttons.RightShoulder);
                if (deck != Deck.Station) throw new InvalidOperationException("Cannot re-open Station while docked.");
                Pad(Buttons.B);
                Pad(Buttons.LeftShoulder);
                if (deck != Deck.Charter) throw new InvalidOperationException("Cannot reopen reward while docked.");
                campaign.State.Progress.Earned = (1UL << Campaign.WakeAward) | 1;
                campaign.State.Progress.Settled = 0;
                break;
            case 25:
                Pad(Buttons.RightShoulder);
                Pad(Buttons.A);
                break;
            case 27:
                if (focus >= 0 || campaign.State.Progress.Settled != 1)
                    throw new InvalidOperationException("New award inherited the previous grant focus.");
                Pad(Buttons.DPadRight);
                RequireFocus("TAKE CASH");
                Pad(Buttons.RightShoulder);
                Pad(Buttons.A);
                break;
            case 29:
                RequireFocus("TAKE CASH");
                if (campaign.State.Progress.Settled != 1) throw new InvalidOperationException("Review spent the award.");
                Pad(Buttons.DPadRight);
                RequireFocus("TAKE HUB LICENSE");
                captureNext = "27-wake-review";
                Console.WriteLine("First award passed: right enters choices, review focuses cash without spending, right selects license.");
                Console.WriteLine("Opening controls passed: RB launch focus, X survey, LT approach, failed jump, remapped SQUARE, swapped sticks, F cut hint, CROSS dock and sell, Charters focus, R1 station and L1 reward.");
                Exit();
                break;
        }
        draw.DrawnStrings?.Clear();
    }
}
