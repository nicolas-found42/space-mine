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
        Button(new(62, 360, 213, 38), $"SEAM  {conditions.Distance} U", () =>
            conditions = conditions with { Distance = conditions.Distance switch { 100 => 180, 180 => 350, _ => 100 } });
        Button(new(291, 360, 213, 38), conditions.Trace ? "TRACE CUT" : "ORE CUT", () =>
            conditions = conditions with { Trace = !conditions.Trace });
        Button(new(520, 360, 213, 38), conditions.Burst ? "BEAM OVERHEAT" : "NORMAL BEAM", () =>
            conditions = conditions with { Burst = !conditions.Burst }, true, conditions.Burst);
        Button(new(749, 360, 216, 38), conditions.Loaded ? "FULL FLIGHT" : "EMPTY FLIGHT", () =>
            conditions = conditions with { Loaded = !conditions.Loaded });

        if (Campaign.DesignBlocker(mockup.Hull, Draft) is { } reason)
        {
            Label(reason, 62, 440, Ink.Red);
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
        var y = 420;
        void Reading(string subject, string left, string right)
        {
            Label(subject, 62, y);
            draw.Right(left, 728, y, 15, Ink.Text);
            draw.Right(right, 962, y, 15, left == right ? Ink.Text : Ink.Amber);
            y += 30;
        }
        var a = referenceRun;
        var b = draftRun;
        Reading("ISOLATED TRIAL   /   SCANNED GRADE 2 ORE", comparing ? "PINNED" : "REFERENCE", "DRAFT");
        Reading("6 s cutting · tonnes released / aboard", $"{a.Mined} / {a.Collected}", $"{b.Mined} / {b.Collected}");
        Reading("Trace recovered from seam", $"{a.Trace} t", $"{b.Trace} t");
        Reading("Peak heat / cutter wear", $"{a.PeakHeat:0}% / {a.Wear:0}%", $"{b.PeakHeat:0}% / {b.Wear:0}%");
        Reading("2 s cold thrust · exit speed", $"{a.Speed:0.0} u/s", $"{b.Speed:0.0} u/s");
        Reading("Braking distance to 10% speed", $"{a.StopDistance:0.0} u", $"{b.StopDistance:0.0} u");
        Reading("2 s shield recovery from empty", $"{a.Shield:0.0}", $"{b.Shield:0.0}");
        Button(new(62, 653, 178, 39), "PIN DRAFT", () => pinned = new(mockup.Hull, Draft));
        Button(new(252, 653, 176, 39), "CLEAR PIN", () => pinned = null, pinned != null);
        Label("Empty intake · fresh parts · no live wear", 451, 650);
        Label(pinned is { } pin ? $"Pinned for {Catalog.Ship(pin.Hull).Name} until close" : "Pin a draft to compare your next edit.", 451, 680, Ink.Amber);
    }
}
