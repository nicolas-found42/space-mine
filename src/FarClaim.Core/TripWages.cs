using System.Text.Json.Serialization;

namespace FarClaim.Core;

// Mining and haul crews are paid per trip. A depot with only a little free room
// takes a hold in several partial lots; the first lot pays the trip and the rest
// of the same hold unloads without a second charge. A miner that tops up the
// remainder before unloading again is still on that trip; a new trip starts when
// a miner sets out with an empty hold or a hauler loads new cargo.
public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TripWagesPaid { get; set; }
}
