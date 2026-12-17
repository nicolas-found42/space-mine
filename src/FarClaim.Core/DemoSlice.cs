namespace FarClaim.Core;

// Research note 37 (demo → Next Fest): a save-preserving demo covers the opening only. The slice ends when the
// five Passage charters are earned (first scan, first cut, first sale, first refit, a second crewed hull) or
// after 90 minutes of campaign time, whichever comes first. The rule lives in Core so scenarios can check it;
// whether a build enforces it is the client's decision (FarClaimDemo / --demo).
public sealed partial class Campaign
{
    public const int DemoMinutes = 90;
    public const long DemoTickLimit = DemoMinutes * 60L * TicksPerSecond;

    // Charters 0-4 make up the Passage branch, the first branch every other branch builds on.
    // Computed on read: static initializers in separate partial files run in no defined order.
    public static ulong DemoCharterMask
    {
        get
        {
            var mask = 0UL;
            for (var i = 0; i < Math.Min(Charters.Count, 64); i++)
                if (Charters[i].Branch == Branch.Passage) mask |= 1UL << i;
            return mask;
        }
    }

    public bool DemoComplete => DemoPassageDone || State.Tick >= DemoTickLimit;

    public bool DemoPassageDone => (State.Progress.Earned & DemoCharterMask) == DemoCharterMask;

    public int DemoChartersEarned => System.Numerics.BitOperations.PopCount(State.Progress.Earned & DemoCharterMask);

    public static int DemoCharterCount => System.Numerics.BitOperations.PopCount(DemoCharterMask);
}
