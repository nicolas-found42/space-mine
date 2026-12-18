using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // The lesson book reads the live career. Browsing and practice never advance it.
    private bool trainingOpen, trainingBeforeLaunch, trainingDrill;
    private Deck trainingReturn;
    private int lessonIndex, previousCutMode;
    private int announcedLesson = -1;
    private const int LessonsPerChapter = 6;
    private static readonly string[] Chapters = ["Flight school", "Your first company", "Beyond the home belt", "The final charter"];
    private static readonly string[] Lessons =
    [
        "Steer and survey", "Cut a seam", "Collect the fragments", "Fill a sale lot", "Return and dock", "Sell your hold",
        "Claim a reward", "Choose a fitting", "Order a second ship", "Hire its crew", "Dispatch a miner", "Refine the cargo",
        "Read the Atlas", "Build a relay", "Keep a supply line", "Trade and freight", "Advanced extraction", "Fuel and field work",
        "Fight or negotiate", "Protect a claim", "Grow the fleet", "Prove the route", "Hold the corridor", "Ratify the charter"
    ];

    private bool LessonMet(int index)
    {
        var p = campaign.State.Progress;
        return index switch
        {
            0 => p.Surveyed > 0,
            1 => p.HandMined > 0,
            2 => p.Collected > 0,
            3 => TonsToLoad == 0,
            4 => campaign.Flagship.Docked || FirstSaleComplete,
            5 => FirstSaleComplete,
            6 => p.Settled != 0,
            7 => p.Refit > 0,
            8 => SecondHullReady,
            9 => p.CrewHired > 0,
            10 => p.Delivered > 0,
            11 => p.Smelted > 0,
            12 => (p.VisitedMask & ~1) != 0,
            13 => p.FieldPorts > 0 || ribbonClaims >= 2,
            14 => ribbonClaims >= 2,
            15 => p.TradeProfit > 0 || p.HaulDeliveries > 0,
            16 => p.Assayed > 0 || p.CoresSplit > 0,
            17 => p.Condensed > 0,
            18 => campaign.QuoteRatification(campaign.State.RatificationPath).Qualified,
            19 => p.RaidsWon > 0 || p.Captures > 0,
            20 => campaign.State.Ships.Count(s => s.Alive && s.Banner == Banner.Freehold && s.Crew >= s.RequiredCrew) >= 5,
            21 => p.Delivered >= 100,
            22 => ribbonClaims >= 7,
            23 => campaign.State.RatificationRecord != null,
            _ => false
        };
    }

    private int CurrentLesson()
    {
        if (campaign.State.RatificationRecord != null) return Lessons.Length - 1;
        if (!FirstSaleComplete && TonsToLoad == 0) return campaign.Flagship.Docked ? 5 : 4;
        var pinned = settings.TrackedLesson;
        if (IsSpecialization(pinned) && !LessonMet(pinned)) return pinned;
        for (var i = 0; i < Lessons.Length - 1; i++)
        {
            if (IsSpecialization(i) || FirstSaleComplete && i < 6) continue;
            if (!LessonMet(i)) return i;
        }
        return Lessons.Length - 1;
    }

    private static bool IsSpecialization(int index) => index is 7 or 15 or 16 or 17 or 19;

    private (string Why, string How, string Goal, int Drill) Briefing(int index)
    {
        var atlas = controllerActive ? PadLabel(Buttons.Back) : Shortcut(Bind.Atlas);
        var fire = controllerActive ? FlightKey(Buttons.RightTrigger) : Shortcut(Bind.Fire);
        var jump = controllerActive ? FlightKey(Buttons.B) : Shortcut(Bind.Jump);
        var steer = controllerActive
            ? settings.ShipRelativeMovement ? $"Turn with {AimStick}. Push {MoveStick} up to thrust along the nose."
                : $"Tilt {MoveStick} slightly to turn. Push farther to fly. Release to coast."
            : MouseFlightHints || bindings.SchemeId == ControlScheme.KeyboardMouse.Id
                ? $"Move the mouse to turn. Use {ThrustKey} for thrust."
                : $"{TurnHint}. Use {ThrustKey} for thrust.";
        var nextMode = controllerActive ? FlightKey(Buttons.DPadRight) : "the tool strip";
        var terms = campaign.QuoteRatification(campaign.State.RatificationPath);
        return index switch
        {
            0 => ("Your ship carries momentum. Its nose points the cutter. A survey reveals nearby seams.",
                $"{steer} Brake with {BrakeKey}. Press {ScanKey} near the marked rock.", "Survey a rock", 1),
            1 => ("The orange brackets grow thicker when the cutter can reach solid rock.",
                $"Point the nose at the seam. Approach slowly, then brake. Hold {CutKey} in Bulk. Release if heat climbs.", "Cut ore by hand", 5),
            2 => ("A broken seam leaves loose ore. Cutting alone does not fill the hold.",
                $"Fly through the pieces. The tractor pulls nearby cargo aboard. Brake with {BrakeKey} if you overshoot.", "Collect a fragment", 5),
            3 => ("Wake Exchange buys the ore you bring home. You need 12 tonnes for the first sale.",
                $"Read the hold at the bottom left. Survey another rock with {ScanKey} if the first is empty.", "Carry 12 t of cargo", 6),
            4 => ("The docking ring is a speed limit as well as a destination.",
                $"Follow the home marker. Brake with {BrakeKey} before entering the ring. Press {DockKey} when Dock Ready appears.", "Berth at Wake Exchange", 4),
            5 => ("Sell prices are what the station pays you. A big delivery can lower the next price.",
                "Open Exchange. Compare the sell quote to your cargo, then select Sell Hold. Check the increase in credits.", "Sell at least 12 t", 17),
            6 => ("Charters pay for milestones. A reward choice can close off the other offers.",
                $"Open Charters{(controllerActive && campaign.Flagship.Docked ? $" with {BrakeKey} in the docked cockpit" : " from the top bar")}. Choose Passage and review Cash at the Wake. Take cash or a blueprint.", "Settle a charter reward", 0),
            7 => ("Extra capacity adds mass. A stronger drive can offset the slower acceleration.",
                "At the station, open Fittings. Compare hold and thrust before buying. Keep money for wages. This lesson is optional.", "Install a fitting", 18),
            8 => ("A second hull can earn money while you explore. A queued ship needs time and materials.",
                "Open Station, then Shipyard. Order a Wren rig. Check the slipway for shortages. Wait for launch before hiring.", "Commission a second hull", 19),
            9 => ("A launched hull needs a crew and a paid shift. An empty ship cannot run an order.",
                "Open Fleet from the top bar. Select the new ship, then Hire Crew. Check wages against your remaining credits.", "Hire a crew", 19),
            10 => ("A draft changes nothing until you transmit it.",
                "Select Mine in Fleet. Pick a belt and a receiving station. Choose Sell at Exchange, then Transmit Order. Watch for a delivery.", "Receive a crew delivery", 19),
            11 => ("A refinery consumes depot stock. Ore sold on the exchange is no longer yours.",
                "At the station build a refinery under Facilities. Store raw cargo in its depot. Route a miner there without selling. Check the output.", "Process a batch", 0),
            12 => ("The Atlas shows connected lanes. A plotted destination still needs a jump.",
                $"Open Atlas with {atlas}. Select a neighbouring sector and plot a course. Return to flight, follow the gate marker and press {jump} in range.", "Visit another sector", 0),
            13 => ("A relay extends your corridor. Its bill includes materials and credits.",
                "Inspect a neutral destination in Atlas. Bring the listed alloy and cells. Fly to the anchor and establish a relay. Check its owner.", "Establish a second claim", 0),
            14 => ("A relay with no flux cells goes dark. A disconnected link can cut off every port beyond it.",
                "Check Routes in Atlas. Store cells at a short depot, then send a hauler from a stocked port. Inspect inbound tonnes and the supply timer.", "Keep two claims connected", 0),
            15 => ("Freight contracts and depot transfers settle differently. A funding hold ties up credits.",
                "Compare buy and sell prices across ports. Load a freight lot at its source. Deliver at its named Exchange before the timer, or run a haul order.", "Earn a trading profit or finish a haul", 0),
            16 => ("Precision tools recover valuable seams. Excess heat cuts output.",
                $"Use {nextMode} to select Trace. Aim at a high-grade vein and hold {CutKey}. For a core, select Pulse and steady the ship with {BrakeKey}.", "Assay a vein or split a core", 7),
            17 => ("Fuel ice can save a return trip. Keep the beam clear of solid rock.",
                $"Survey a vapor cloud. Fly inside slowly and hold {CutKey} in Bulk. Open Mining with {OperationsKey} to convert ice or keep it for the depot.", "Condense vapor", 0),
            18 when campaign.State.RatificationPath != RatificationPath.SevenClaim => (terms.Name, terms.Requirement, "Qualify for your selected path", 0),
            18 => ("A gun can track only inside its arc. Releasing manual aim restores automatic lead.",
                $"{(controllerActive && !settings.ShipRelativeMovement ? $"Steer with {MoveStick}. Fine-tune guns with {AimStick}. " : "Turn the nose toward the target. ")}Fire with {fire} in bursts. For a peaceful route, sign two trade treaties.", "One defeat, one capture or two treaties", 9),
            19 => ("An enemy near your relay can interrupt the supply chain even with a full depot.",
                "Use Atlas to find the contested port. Send an escort or intercept the raiders. Approach a disabled hull with spare crew to board it.", "Repel a raid or capture a ship", 9),
            20 => ("Miners gather stock, haulers distribute it and escorts protect the route.",
                "Commission and crew more hulls. Assign different jobs and keep enough credits for payroll. Check Fleet for idle ships.", "Operate five crewed ships", 19),
            21 => ("Receipts prove your routes work. Unloading by hand does not test the crew order.",
                "Review Fleet delivery totals. Check stalled orders for missing cargo, blocked access or a full destination. Redirect one and watch the next receipt.", "Deliver 100 t by fleet order", 0),
            22 => ("Seven claims must be linked, supplied and uncontested. Owning every claim in a smaller group is not enough.",
                "Extend one lane at a time. Check Routes after each jump. Resolve shortages and hostile contacts before expanding again.", "Link seven supplied claims", 0),
            _ => ($"{terms.Name} · {terms.Requirement}",
                $"Open Charters and select Security. Pledge and fulfill a delivery or reserve proof. Maintain seven links, five crewed ships, 100 t delivered and path eligibility for {terms.HoldSeconds} seconds.", "Record ratification", 0)
        };
    }

    private void OpenTraining(bool beforeLaunch = false)
    {
        trainingBeforeLaunch = beforeLaunch;
        trainingReturn = beforeLaunch ? Deck.Setup : deck == Deck.Settings ? settingsReturnDeck : deck;
        trainingOpen = true;
        lessonIndex = beforeLaunch ? 0 : CurrentLesson();
        Navigate(Deck.Setup);
        focus = -1;
    }

    private void LeaveTraining(bool skip)
    {
        trainingOpen = false;
        if (trainingBeforeLaunch || skip) settings.TrackedLesson = -1;
        settings.GuidedCampaign = !skip;
        settings.OfferTraining = false;
        settings.OnboardingEnabled = !skip;
        SaveSettingsQuietly();
        focus = -1;
        if (trainingBeforeLaunch)
        {
            if (!skip) BeginExpedition();
        }
        else Navigate(trainingReturn);
        announcedLesson = -1;
    }

    private void DrawTraining()
    {
        if (trainingBeforeLaunch) { DrawFirstMission(); return; }
        var chapter = lessonIndex / LessonsPerChapter;
        var first = chapter * LessonsPerChapter;
        var lesson = Briefing(lessonIndex);
        Surface(new(104, 72, 1232, 750), Cyan);
        Section("FAR CLAIM    /    TRAINING CAMPAIGN", 152, 113, Ink.Amber, Mark.Pilot);
        draw.Head(Chapters[chapter], 149, 152, 46, Ink.Text);
        draw.Right($"{lessonIndex + 1:00}  /  {Lessons.Length}", 1284, 170, 20, Cyan);
        for (var i = 0; i < Chapters.Length; i++)
        {
            var tab = i;
            Control(new(151 + 286 * i, 246, 276, 44), $"CHAPTER {i + 1}", () => lessonIndex = tab * LessonsPerChapter,
                selected: i == chapter, style: ControlStyle.Tab, visible: Chapters[i]);
        }
        for (var i = first; i < first + LessonsPerChapter; i++)
        {
            var page = i;
            var done = LessonMet(i);
            Control(new(151, 322 + (i - first) * 55, 386, 47), $"LESSON {i + 1}", () => lessonIndex = page,
                selected: i == lessonIndex, glyph: done ? Mark.Check : Mark.None,
                visible: $"{i + 1:00}   {Lessons[i]}");
        }
        var goal = LessonMet(lessonIndex) ? "DONE" : "GOAL";
        Section(goal, 578, 327, Ink.Mint, Mark.Charter);
        DrawTrimmed(lesson.Goal, 674, 326, 600, 18, Ink.Text);
        var y = 378 + DrawGuideParagraph(lesson.Why, 578, 378, 696, 17, Ink.Text);
        DrawGuideParagraph(lesson.How, 578, y + 20, 696, 16, Cyan);
        if (lesson.Drill > 0)
            Control(new(578, 605, 410, 43), "PRACTISE LESSON", () =>
            {
                DrainSavePublisher();
                drillProgress = probeDirectory is null ? DrillProgressFile.Load() : new DrillProgressFile();
                trainingDrill = true;
                trainingOpen = false;
                previousCutMode = cutMode;
                cutMode = lesson.Drill == 7 ? 1 : 0;
                BeginDrill(DrillCatalog.Single(d => d.Id == lesson.Drill));
            }, glyph: Mark.Pilot, visible: $"PRACTISE · {DrillCatalog.Single(d => d.Id == lesson.Drill).Name}");
        var tracking = IsSpecialization(settings.TrackedLesson) && !LessonMet(settings.TrackedLesson);
        if (tracking || IsSpecialization(lessonIndex) && !LessonMet(lessonIndex) && FirstSaleComplete)
        {
            Control(new(1004, 605, 275, 43), "TRACK SPECIALTY", () =>
            {
                settings.TrackedLesson = tracking ? -1 : lessonIndex;
                LeaveTraining(false);
            }, visible: tracking ? "FOLLOW MAIN GOAL" : "TRACK SIDE GOAL");
        }
        var tip = IsSpecialization(lessonIndex) ? "Optional skill. After your first sale you can track this goal in your campaign."
            : "Check marks follow your save. Practice is separate. Return to the campaign to make progress.";
        DrawTrimmed(tip, 153, 671, 1120, 15, Ink.Dim);
        Control(new(151, 730, 322, 53), "SKIP TUTORIAL", () => LeaveTraining(true), visible: "STOP GUIDANCE");
        Control(new(493, 730, 290, 53), "CURRENT LESSON", () => lessonIndex = CurrentLesson(),
            visible: "CURRENT LESSON");
        Control(new(805, 730, 476, 53), "START TRAINING", () => LeaveTraining(false),
            primaryFocus: true, glyph: Mark.Pilot, style: ControlStyle.Primary,
            visible: settings.GuidedCampaign ? "RETURN TO CAMPAIGN" : "RESUME GUIDANCE");
    }
}
