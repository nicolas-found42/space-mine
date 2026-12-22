using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private TrialConditions conditions = new(100, false, false, false);
    private readonly record struct TrialKey(Hull Hull, Fitting Reference, Fitting Draft, TrialConditions Conditions);
    private TrialKey? lastTrial;
    private Sketch? pinned;
    private TrialResult referenceRun, draftRun;

    private void DrawTrial(Fitting reference)
    {
        Cycler(new(62, 360, 213, 38), $"SEAM · {conditions.Distance} U", () =>
            conditions = conditions with { Distance = conditions.Distance switch { 100 => 180, 180 => 350, _ => 100 } });
        Cycler(new(291, 360, 213, 38), conditions.Cut == TrialCut.Pulse ? "STEADY PULSE" : $"{conditions.Cut.ToString().ToUpperInvariant()} CUT", () =>
            conditions = conditions with { Cut = NextEnum(conditions.Cut) });
        Cycler(new(520, 360, 213, 38), conditions.Burst ? "BEAM OVERHEAT" : "NORMAL BEAM", () =>
            conditions = conditions with { Burst = !conditions.Burst });
        Cycler(new(749, 360, 216, 38), conditions.Loaded ? "FULL FLIGHT" : "EMPTY FLIGHT", () =>
            conditions = conditions with { Loaded = !conditions.Loaded });

        Cycler(new(62, 405, 213, 36), conditions.Feed.ToString().ToUpperInvariant(), () =>
            conditions = conditions with { Feed = conditions.Feed == Material.Ice ? Material.Ore : NextEnum(conditions.Feed) });
        Cycler(new(291, 405, 213, 36), $"GRADE {conditions.Grade}", () =>
            conditions = conditions with { Grade = conditions.Grade % 4 + 1 });
        Cycler(new(520, 405, 213, 36), conditions.Launch ? "TRY LAUNCH AT 2 S" : "NO LAUNCH", () =>
            conditions = conditions with { Launch = !conditions.Launch });
        Button(new(749, 405, 216, 36), "RESET TEST", () => conditions = new(100, false, false, false));
        if (Campaign.DesignBlocker(mockup.Hull, Draft) is { } reason)
        {
            Label(reason, 62, 466, Ink.Red);
            return;
        }
        var comparing = pinned is { } saved && saved.Hull == mockup.Hull;
        if (comparing) reference = pinned!.Value.Fit;
        var key = new TrialKey(mockup.Hull, reference, Draft, conditions);
        if (key != lastTrial)
        {
            referenceRun = Campaign.Trial(key.Hull, reference, conditions);
            draftRun = Campaign.Trial(key.Hull, Draft, conditions);
            lastTrial = key;
        }
        var y = 452;
        void Reading(string subject, string left, string right)
        {
            var header = y == 452;
            Label(subject, 62, y);
            draw.Right(left, 728, y, 15, Ink.Dim);
            draw.Right(right, 962, y, 15, header ? Ink.Dim : left == right ? Ink.Text : Ink.Amber);
            y += header ? 23 : 19;
        }
        var a = referenceRun;
        var b = draftRun;
        Reading("ISOLATED TRIAL", comparing ? "PINNED" : "REFERENCE", "DRAFT");
        Reading("6 s cutting · tonnes released / aboard", $"{a.Mined} / {a.Collected}", $"{b.Mined} / {b.Collected}");
        Reading("Trace / loose / lost to residue", $"{a.Trace} / {a.Loose} / {a.Residue}", $"{b.Trace} / {b.Loose} / {b.Residue}");
        Reading("Depot delivery / fuel spent", $"{a.Delivered} t / {a.FuelUsed}", $"{b.Delivered} t / {b.FuelUsed}");
        Reading("Peak heat / cutter wear", $"{a.PeakHeat:0}% / {a.Wear:0}%", $"{b.PeakHeat:0}% / {b.Wear:0}%");
        Reading("2 s cold thrust · exit speed", $"{a.Speed:0.0} u/s", $"{b.Speed:0.0} u/s");
        Reading("Braking distance to 10% speed", $"{a.StopDistance:0.0} u", $"{b.StopDistance:0.0} u");
        Reading("2 s shield recovery from empty", $"{a.Shield:0.0}", $"{b.Shield:0.0}");
        Reading("Hull footprint · entrance clearance / reach", $"{a.Clearance:0} / {a.Reach:0} u", $"{b.Clearance:0} / {b.Reach:0} u");
        Reading("Weapons volley · rounds / heat", $"{a.TestRounds} / {a.VolleyHeat:0.0}%", $"{b.TestRounds} / {b.VolleyHeat:0.0}%");
        Button(new(62, 671, 178, 35), "PIN DRAFT", () => pinned = new(mockup.Hull, Draft));
        Button(new(252, 671, 176, 35), "CLEAR PIN", () => pinned = null, pinned != null, disabledReason: "NO DRAFT IS PINNED");
        Label(pinned is { } pin ? $"Pinned for {Catalog.Ship(pin.Hull).Name} until close." : "Pin a draft to compare your next edit. Trials use fresh parts.", 451, 680);
    }
}
