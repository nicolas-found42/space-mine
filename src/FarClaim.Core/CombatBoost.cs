using System.Numerics;

namespace FarClaim.Core;

// AI pursuit and escape boost (research note 39: "give hostiles a boost/dash ... so the player's flight-assist
// skills meet an opponent bound by the same physics"). AI ships pay the player's burst price: 18 shield/s, a 1 s
// shield-regen hold and 34 heat/s, for a 1.5x speed cap and 3x drive authority. They only burn while the nose
// already points along the wanted course, because boost is a forward burn, and they stop before their own heat
// ceiling so a chase cannot cook the drive.
public sealed partial class Campaign
{
    public const float BoostShieldPerSecond = 18f;
    public const float BoostHeatPerSecond = 34f;
    public const float BoostSpeedScale = 1.5f;
    public const float BoostAuthorityScale = 3f;
    // Pursuers close at boost only while the target is this far beyond their own gun reach.
    private const float AiBoostPursuitReach = 1.35f;
    // AI stops boosting while this hot, well under the player's 92% high-power cut-off.
    private const float AiBoostHeatCeiling = 68f;
    private const float AiBoostAlignment = 0.35f;
    private const float AiPursuitShieldReserve = 0.5f;

    private bool AiBoost(Ship ship, Vector2 desiredVelocity, bool pursuing, bool fleeing)
    {
        if (!pursuing && !fleeing || ship.Heat >= AiBoostHeatCeiling) return false;
        // A pursuer keeps half its shield for the fight it is closing on; a fleeing hull may spend it all.
        if (pursuing && ship.Shield < ship.MaximumShield * AiPursuitShieldReserve) return false;
        if (Suspended(ship) == HeatGuard.Drive || IsModuleBurnedOut(ship, Slot.Drive) || SubsystemOffline(ship, Subsystem.Drive))
            return false;
        var burstCost = BoostShieldPerSecond * StepTime;
        if (ship.Shield < burstCost) return false;
        if (desiredVelocity.LengthSquared() < 1f) return false;
        if (MathF.Abs(Wrap(Angle(desiredVelocity) - ship.Heading)) > AiBoostAlignment) return false;
        ship.Shield -= burstCost;
        ship.ShieldDelay = Math.Max(ship.ShieldDelay, TicksPerSecond);
        ship.Heat = MathF.Min(100f, ship.Heat + BoostHeatPerSecond * StepTime);
        return true;
    }
}
