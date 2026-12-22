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
    private const int LessonsPerChapter = 6;
    private static readonly string[] Chapters = ["Flight school", "First company", "Beyond Wake", "Final charter", "Open sector", "Command"];
    private static readonly string[] Lessons =
    [
        "Steer and survey", "Cut a seam", "Collect the fragments", "Fill a sale lot", "Return and dock", "Sell your hold",
        "Claim a reward", "Choose a fitting", "Order a second ship", "Hire its crew", "Dispatch a miner", "Refine the cargo",
        "Read the Atlas", "Build a relay", "Keep a supply line", "Trade and freight", "Advanced extraction", "Fuel and field work",
        "Fight or negotiate", "Protect a claim", "Grow the fleet", "Prove the route", "Hold the corridor", "Ratify the charter",
        "Freight and insurance", "Discover a site", "Train a worker", "Delegate purchases", "Post an officer", "Choose an ambition",
        "Research a prototype", "Fund repeat supply", "Rebuild a settlement", "Finish an ambition", "Build a megastructure", "Post a watch"
    ];

    private bool LessonMet(int index)
    {
        var p = campaign.State.Progress;
        return index switch
        {
            0 => p.Surveyed > 0,
            1 => p.HandMined > 0,
            2 => p.Collected > 0,
            3 => FirstSaleComplete || TonsToLoad == 0,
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
            14 => ribbonClaims >= 2 && campaign.State.Sectors.Any(s => s.Id != Catalog.Home &&
                s.Port is { Owner: Banner.Freehold, Stock.Cells: > 0 } port && port.Has(Facility.Relay) && campaign.Supplied(s.Id)),
            15 => p.HaulDeliveries > 0,
            16 => p.Assayed > 0 || p.CoresSplit > 0,
            17 => p.Condensed > 0,
            18 => campaign.QuoteRatification(campaign.State.RatificationPath).Qualified,
            19 => p.RaidsWon > 0 || p.Captures > 0 || campaign.State.Ships.Any(s => s.Alive &&
                s.Banner == Banner.Freehold && s.Crew >= s.RequiredCrew && s.Order.Duty is Duty.Patrol or Duty.Escort),
            20 => campaign.State.Ships.Count(s => s.Alive && s.Banner == Banner.Freehold && s.Crew >= s.RequiredCrew) >= 5,
            21 => p.Delivered >= 100,
            22 => ribbonClaims >= 7,
            23 => campaign.State.RatificationRecord != null,
            24 => HasMarketReport && HasFreightPolicy && campaign.CompletedCareerFreight > 0,
            25 => campaign.DiscoverySites.Any(s => s.Status is DiscoveryStatus.Verified or DiscoveryStatus.Reserved
                or DiscoveryStatus.Transferred or DiscoveryStatus.Exhausted) || campaign.State.TechnologyProjects is { Count: > 0 },
            26 => campaign.State.Settlements?.Any(s => s.Sector == Catalog.Home && s.WorkerTrainingFunded) == true,
            27 => campaign.State.Delegations?.Any(d => d.Scope == DelegationScope.Purchases) == true,
            28 => campaign.State.Governance?.Officers.Any(o => o.AssignedShip != null || o.AssignedSector != null) == true,
            29 => campaign.State.PhaseFive?.VictoryProjects is { Count: > 0 } || campaign.State.Ambitions is { Count: > 0 },
            30 => campaign.State.TechnologyProjects?.Any(t => t.Complete) == true,
            31 => campaign.State.Agreements?.Any(a => a.PeriodsBooked > 0) == true,
            32 => campaign.State.PhaseFive?.Reconstructions?.Any(r => r.Complete) == true,
            33 => campaign.State.PhaseFive?.VictoryProjects?.Any(v => v.Complete) == true ||
                campaign.State.Ambitions?.Any(a => a.Complete) == true,
            34 => campaign.State.Endgame?.Megastructures.Any(m => m.Complete) == true,
            35 => p.WatchPosted || campaign.State.Ships.Any(s => s.Alive && s.Banner == Banner.Freehold && s.Id != campaign.Flagship.Id &&
                s.Crew >= s.RequiredCrew && s.Order.Duty is Duty.Patrol or Duty.Escort),
            _ => false
        };
    }

    private int CurrentLesson()
    {
        // Ratification is permanent. Keep teaching the remaining skills in this save
        // even if a relay goes dark or a ship is lost during open play.
        if (campaign.State.RatificationRecord != null)
        {
            if (IsSpecialization(settings.TrackedLesson) && !LessonMet(settings.TrackedLesson)) return settings.TrackedLesson;
            // Learn prices first. Come back for a funded contract after the
            // company work so a quiet market cannot block the other lessons.
            if (!HasMarketReport) return 24;
            for (var skill = 25; skill < 30; skill++)
                if (!LessonMet(skill)) return skill;
            for (var skill = 0; skill < 23; skill++)
                if (IsSpecialization(skill) && !LessonMet(skill)) return skill;
            if (!LessonMet(24)) return 24;
            for (var skill = 30; skill < Lessons.Length; skill++)
                if (!LessonMet(skill)) return skill;
            return 23;
        }
        if (!FirstSaleComplete && TonsToLoad == 0) return campaign.Flagship.Docked ? 5 : 4;
        var pinned = settings.TrackedLesson;
        if (IsSpecialization(pinned) && !LessonMet(pinned)) return pinned;
        // Pay the first crew before spending on fittings. Teach freight while
        // supplying the first outpost. Keep scarce rocks and raids off the critical path.
        ReadOnlySpan<int> route = [0, 1, 2, 3, 4, 5, 6, 8, 9, 10, 11, 7, 12, 13, 14, 15, 20, 21, 18, 22];
        foreach (var i in route)
        {
            if (FirstSaleComplete && i < 6) continue;
            if (i == 14 && !LessonMet(20) && UncrewedShip() != null) return 20;
            if (i == 22 && campaign.State.Progress is { RequiresCorridorProof: true, CorridorProof: null } &&
                campaign.QuoteCorridorProof(CorridorEvidence.ReserveEndurance) != null) return 23;
            // A first miner earns wages while a second crew learns freight.
            if (i == 15 && !LessonMet(15) && campaign.AssessCorridor().Crewed < 3) return 20;
            if (!LessonMet(i)) return i;
        }
        return 23;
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
                "At the station, open Fittings. Compare hold and thrust before buying. Keep money for wages. A Pannier frame adds room for relay supplies.", "Install a fitting", 18),
            8 => ("A second hull can earn money while you explore. A queued ship needs time and materials.",
                "Open Station, then Shipyard. Order a Wren rig. Check the slipway for shortages. Wait for launch before hiring.", "Commission a second hull", 19),
            9 => ("A launched hull needs a crew and a paid shift. An empty ship cannot run an order.",
                "Open Fleet from the top bar. Select the new ship, then Hire Crew. Check wages against your remaining credits.", "Hire a crew", 19),
            10 => ("A draft changes nothing until you transmit it.",
                "Select Mine in Fleet. Pick a belt and a receiving station. Choose Sell at Exchange, then Transmit Order. Watch for a delivery.", "Receive a crew delivery", 19),
            11 => ("A refinery consumes depot stock. Ore sold on the exchange is no longer yours.",
                "At the station build a refinery under Facilities. Store raw cargo in its depot. Route a miner there without selling. Check the output.", "Process a batch", 0),
            12 => ("A relay claims a sector. Victory needs seven connected, powered relays. Open Field Notes for the packing list.",
                $"Open Atlas with {atlas}. Select a neighbouring sector and plot a course. Return to flight, follow the gate marker and press {jump} in range.", "Visit another sector", 0),
            13 => ("A relay extends your corridor. Its bill includes materials and credits.",
                "Pick an empty site next to your territory. Plot Claim Course. After jumping, open Station and Locate Anchor. Brake inside the marker and build Claim Relay.", "Establish a second claim", 0),
            14 when campaign.Flagship.Sector != Catalog.Home && campaign.Local.Port is { Owner: Banner.Freehold, Stock.Cells: > 0 }
                && campaign.Local.Controller != Banner.Freehold => ("Your cells are stored. A relay needs time to charge and establish control.",
                $"Let {Campaign.ClaimThresholdSeconds} seconds pass after charging. Watch the claim timer in Atlas. Use Company Plan to review the next delivery.", "Hold the powered relay", 0),
            14 or 15 when campaign.Flagship.Cargo.Cells == 0 && NeedsRelayIce && IceWorker() is { } miner =>
                ($"{miner.Name} · {miner.Status}. Its ice order is active. The Wake refinery needs two tonnes of ice for each cell.",
                $"Let the depot build up to {DepotHaulReserve + 1} cells. Hold {WaitKey} to wait in Station while docked. Open Company Plan and draft a haul to the low depot. Hire a spare Wren if both miners are busy.", "Keep the relay supplied", 0),
            14 or 15 when campaign.Flagship.Cargo.Cells == 0 && !NeedsRelayIce =>
                ("Cells are available above the ten-tonne reserve. Haulers need an empty hold to load. An ice miner can keep feeding the refinery while a hauler supplies the relay.",
                "Open Company Plan. If no ship is free, order and crew another Wren. Select Draft Cell Haul for the low depot. Check ship and route, then transmit and wait for unloading.", "Deliver cells to the low depot", 0),
            14 when campaign.Flagship.Cargo.Cells == 0 && NeedsRelayIce =>
                ("Your refinery needs ice to power both relays. Two tonnes of ice make one cell. Haulers leave ten cells at the source.",
                "Check the ice draft and transmit in Fleet. Let the refinery build up more than ten cells. Use Company Plan to send a cell haul to the dark relay.", "Restore the supply line", 0),
            14 => ("A relay with no flux cells goes dark. A disconnected link can cut off every port beyond it.",
                "Dock at the new port. At Exchange choose Flux cells, then Store. Leave spare cells in its depot for each recharge. Check Atlas → Routes for dark links.", "Stock a second linked relay", 0),
            15 when NeedsRelayIce => ("The depot needs more than ten cells to supply another relay. The refinery turns ice into cells.",
                "Open Field Notes. Use the ice draft, check the miner and transmit. After delivery, return to Field Notes for a haul. Keep selling some ore to cover wages.", "Complete a haul or freight contract", 0),
            15 => ("Freight contracts and depot transfers settle differently. A funding hold ties up credits.",
                "Open Field Notes for a haul draft, or use Fleet to move cells from Wake to the new depot. Transmit and check its receipt. A mining sale does not count.", "Complete a haul or freight contract", 0),
            16 => ("Precision tools recover valuable seams. Excess heat cuts output.",
                $"Survey a rock. Cycle to Pulse with {nextMode}. Aim the nose at the rock and hold {BrakeKey} + {CutKey} through both stages. Or use Trace on a rich vein.", "Assay a vein or split a core", 7),
            17 => ("A vapor cloud moves around scanned ice. Skim collects ice without breaking rock.",
                $"Survey ice. Cycle to Skim with {nextMode}. Enter the ring below {Campaign.SkimSpeed} u/s and {Campaign.SkimHeat}% heat. Hold {BrakeKey} + {CutKey} for one second. Leave cargo space.", "Condense vapor", 0),
            18 when campaign.State.RatificationPath != RatificationPath.SevenClaim => (terms.Name, terms.Requirement, "Qualify for your selected path", 0),
            18 when TradePartner() is { } partner => ("Sign two new trade agreements or defeat a hostile. Starting treaties do not count. A faction can negotiate without owning a port.",
                $"Open the {Catalog.Faction(partner).ShortName} trade review below. Check the {campaign.QuotePosture(partner, Relation.Trade).Fee} cr fee and route changes. Authorize to sign or cancel to keep your credits.", "One defeat, one capture or two treaties", 0),
            18 => ("A gun can track only inside its arc. Releasing manual aim restores automatic lead.",
                $"{(controllerActive && !settings.ShipRelativeMovement ? $"Steer with {MoveStick}. Fine-tune guns with {AimStick}. " : "Turn the nose toward the target. ")}Fire with {fire} in bursts. For a peaceful route, sign two trade treaties.", "One defeat, one capture or two treaties", 9),
            19 => ("An enemy near your relay can interrupt the supply chain even with a full depot.",
                "In Fleet select a crewed ship, choose Patrol, set the watch sectors and transmit. This replaces its previous job. Or escort a hauler, repel raiders or capture a ship.", "Post a patrol, escort, repel or capture", 9),
            20 => ("Miners gather stock, haulers distribute it and escorts protect the route.",
                $"Use the Wake yard. Hire after launch. Company Plan lets you draft jobs for cash and supplies. While docked in Station, hold {WaitKey} to run the whole campaign at up to 4× speed. Release to stop speeding up.", "Operate five crewed ships", 19),
            21 => ("Receipts prove your routes work. Unloading by hand does not test the crew order.",
                "Review Fleet delivery totals. Check stalled orders for missing cargo, blocked access or a full destination. Redirect one and watch the next receipt.", "Deliver 100 t by fleet order", 0),
            22 or 23 when RelayCrisis =>
                ("A rival is jamming a relay. The hold consumes cells 50% faster during this crisis.",
                "Open Fleet. Tactical Steel uses local defenses. Industrial Leverage uses the treaty, goods or credits shown. Or weather the crisis. Refill depots and check Security afterward.",
                "Protect the seven links", 0),
            22 when WakeNeedsMaintenance => (FieldNote(index).Concept, FieldNote(index).Try, "Restore refinery output", 0),
            22 when campaign.State.Progress.CorridorProof is { Offer.Mode: CorridorEvidence.ReserveEndurance } reserve =>
                ("Losing links can reset the hold and pledged recharges. Company Plan shows the live counts.",
                $"Keep {campaign.Spec(reserve.Offer.First).Name} and {campaign.Spec(reserve.Offer.Second).Name} connected. Open Company Plan. Haul cells from depots with more than ten. Aim for 15 at each port.",
                $"Link seven claims · Hold {campaign.State.Progress.CampaignHolds}/{terms.HoldSeconds}s", 0),
            22 => ("Seven claims must be linked, supplied and uncontested. Owning every claim in a smaller group is not enough.",
                "Open Company Plan. Acquire peaceful ports at 100 influence or build at empty anchors. Draft a haul to each dark relay. Expand Wake for faster refining. Check Routes for contested links.", "Link seven supplied claims", 0),
            23 when campaign.State.Progress is { RequiresCorridorProof: true, CorridorProof: null } =>
                ("You can pledge before all seven ports have power. You still need seven linked claims for victory.",
                "Open Security and pledge Reserve Endurance. Note the two ports. Stock both with cells so each recharges after the pledge. Then connect the remaining relays.",
                "Pledge proof for the charter", 0),
            23 when campaign.State.RatificationRecord != null && CurrentLesson() == 23 =>
                ("Your charter is permanent. You completed the guided campaign with this company.",
                "Return to keep playing. Open Field Notes to revisit a system or stop guidance to clear the reminders. Your crews and supply lines keep running.",
                "Campaign complete", 0),
            24 when HasMarketReport && !LessonMet(24) => (FieldNote(index).Concept, FieldNote(index).Try,
                HasFreightPolicy ? "Deliver a freight contract" : "Insure a signed freight contract", 0),
            >= 24 => (FieldNote(index).Concept, FieldNote(index).Try, Lessons[index], 0),
            _ => ($"{terms.Name} · {terms.Requirement}",
                $"Open Charters and select Security. Pledge and fulfill a delivery or reserve proof. Maintain seven links, five crewed ships, 100 t delivered and path eligibility for {terms.HoldSeconds} seconds.", "Record ratification", 0)
        };
    }

    private void OpenTraining(bool beforeLaunch = false)
    {
        trainingBeforeLaunch = beforeLaunch;
        trainingReturn = beforeLaunch ? Deck.Setup : deck == Deck.Settings ? settingsReturnDeck : deck;
        trainingOpen = true;
        fieldNotes = companyPlan = false;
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
    }

    private void DrawTraining()
    {
        if (trainingBeforeLaunch) { DrawFirstMission(); return; }
        if (companyPlan) { DrawCompanyPlan(); return; }
        if (fieldNotes) { DrawFieldNotes(); return; }
        var chapter = lessonIndex / LessonsPerChapter;
        var first = chapter * LessonsPerChapter;
        var lesson = Briefing(lessonIndex);
        Surface(new(104, 72, 1232, 750));
        Label("TRAINING CAMPAIGN", 152, 117);
        draw.Head(Chapters[chapter], 149, 152, 46, Ink.Text);
        var finished = lessonIndex == 23 && campaign.State.RatificationRecord != null && CurrentLesson() == 23;
        draw.Right(finished ? "COMPLETE" : $"{lessonIndex + 1} / {Lessons.Length}", 1284, 170, 20, finished ? Ink.Mint : Ink.Dim);
        if (CanReviewCompany)
            Control(new(570, 145, 254, 54), "COMPANY PLAN", ToggleCompanyPlan,
                shortcut: controllerActive ? PadLabel(Buttons.X) : null);
        Control(new(840, 145, 284, 54), "FIELD NOTES", () => { fieldNotes = true; focus = -1; }, shortcut: controllerActive ? PadLabel(Buttons.Y) : null);
        for (var i = 0; i < Chapters.Length; i++)
        {
            var tab = i;
            Control(new(151 + 190 * i, 246, 180, 44), $"CHAPTER {i + 1}", () => lessonIndex = tab * LessonsPerChapter,
                selected: i == chapter, style: ControlStyle.Tab, visible: Chapters[i]);
        }
        for (var i = first; i < first + LessonsPerChapter; i++)
        {
            var page = i;
            var done = LessonMet(i);
            Control(new(151, 322 + (i - first) * 55, 386, 47), $"LESSON {i + 1}", () => lessonIndex = page,
                selected: i == lessonIndex, style: ControlStyle.Item, visible: "", accessibleText: $"{i + 1}. {Lessons[i]}{(done ? ", done" : "")}");
            var row = new Rectangle(151, 322 + (i - first) * 55, 386, 47);
            if (i == lessonIndex)
            {
                Fill(row, Ink.Select);
                Frame(row, Ink.Amber);
            }
            else draw.Rect(row.X, row.Bottom + 3, row.Width, 1, Ink.Line);
            draw.Text($"{i + 1}", row.X + 14, row.Y + 14, 16, i == lessonIndex ? Ink.Text : Ink.Dim);
            DrawTrimmed(Lessons[i], row.X + 50, row.Y + 14, 276, 16, Ink.Text);
            if (done) DrawMark(Mark.Check, new(row.Right - 20, row.Center.Y), 8, Ink.Mint);
        }
        var goal = LessonMet(lessonIndex) ? "DONE" : "GOAL";
        draw.Text(goal, 578, 327, 16, goal == "DONE" ? Ink.Mint : Ink.Dim);
        DrawTrimmed(lesson.Goal, 640, 325, 634, 18, Ink.Text);
        var y = 367 + DrawGuideParagraph(lesson.Why, 578, 367, 696, 16, Ink.Dim);
        DrawGuideParagraph(lesson.How, 578, y + 12, 696, 16, Ink.Text);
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
            }, visible: $"PRACTISE · {DrillCatalog.Single(d => d.Id == lesson.Drill).Name}");
        var tracking = IsSpecialization(settings.TrackedLesson) && !LessonMet(settings.TrackedLesson);
        if (tracking || IsSpecialization(lessonIndex) && !LessonMet(lessonIndex) && FirstSaleComplete)
        {
            Control(new(1004, 605, 275, 43), "TRACK SPECIALTY", () =>
            {
                settings.TrackedLesson = tracking ? -1 : lessonIndex;
                LeaveTraining(false);
            }, visible: tracking ? "FOLLOW MAIN GOAL" : "TRACK SIDE GOAL");
        }
        var tip = IsSpecialization(lessonIndex) ? "Continue Playing after victory to finish remaining skills."
            : "Field notes explain each move. Practice is separate.";
        DrawTrimmed(controllerActive ? $"Left stick points · {PadLabel(Buttons.A)} selects · {PadLabel(Buttons.Y)} notes · {PadLabel(Buttons.RightShoulder)} focus destination · {PadLabel(Buttons.B)} back" : tip,
            153, 671, 1120, 15, Ink.Dim);
        Control(new(151, 730, 224, 53), "SKIP TUTORIAL", () => LeaveTraining(true), visible: "STOP GUIDANCE");
        Control(new(390, 730, 216, 53), "CURRENT LESSON", () => lessonIndex = CurrentLesson(),
            visible: "CURRENT LESSON");
        DrawLessonLink(new(621, 730, 354, 53));
        Control(new(990, 730, 291, 53), "START TRAINING", () => LeaveTraining(false),
            primaryFocus: true, style: ControlStyle.Primary,
            visible: settings.GuidedCampaign ? "RETURN" : "RESUME GUIDE");
    }
}
