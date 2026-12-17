namespace FarClaim.Core;

// Ship-systems commands (power priorities, research note 19) share one dispatch arm and one save check so they
// stay out of the large shared command switches.
public sealed partial class Ship
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int AuxiliaryCooldown { get; set; }
}

public abstract record ShipSystemsCommand : Command;

public sealed partial class Campaign
{
    private ActionResult ExecuteShipSystems(ShipSystemsCommand command) =>
        command.ValidateShape() is { Ok: false } shape ? shape : command switch
    {
        SetPowerPriority power => RankPower(power),
        _ => ActionResult.Reject("Unknown ship-systems order.")
    };

    private void StepShipSystems()
    {
        StepFleetPower();
    }

    private static void ValidateShipSystems(CampaignState state)
    {
        foreach (var ship in state.Ships)
            if (!ValidPower(ship) || ship.AuxiliaryCooldown is < 0 or > 120)
                throw new InvalidDataException("Save has an invalid power priority or capacitor state.");
    }
}
