using FarClaim.Core;

namespace FarClaim.Desktop;

// Research note 06: the Fleet order draft for a crewed miner chooses between
// cutting the highest-grade rock and bulk cuts that leave it intact.
internal sealed partial class FarClaimGame
{
    private MiningPick miningPick;

    private void DrawMiningPick() =>
        Control(new(1201, 729, 132, 28), miningPick == MiningPick.Bulk ? "CUT / BULK" : "CUT / HIGH GRADE",
            () => miningPick = miningPick == MiningPick.Bulk ? MiningPick.Grade : MiningPick.Bulk, true,
            miningPick == MiningPick.Bulk, visible: miningPick == MiningPick.Bulk ? "BULK CUT" : "HIGH GRADE",
            accessibleText: miningPick == MiningPick.Bulk
                ? "Bulk cut: the crew cuts low-grade rock first and leaves high-grade rock intact"
                : "High grade: the crew cuts the highest-grade rock of the ordered material");
}
