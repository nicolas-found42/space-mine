using System.Text.Json.Serialization;

namespace FarClaim.Core;

public sealed partial class CampaignConfig
{
    // Gives freight contracts half again as long to pick up and deliver. Chosen at launch.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RelaxedDeadlines { get; set; }
}

public sealed partial class Campaign
{
    public const int RelaxedDeadlinePercent = 150;

    public bool RelaxedDeadlines => State.Config?.RelaxedDeadlines == true;

    // Integer scaling keeps quotes identical between the offer and the signature check.
    private int FreightAllowance(int seconds) => RelaxedDeadlines ? seconds * RelaxedDeadlinePercent / 100 : seconds;

    public int FreightDeliverySeconds(int hops) => FreightAllowance(26 + hops * 17);

    public int FreightPickupSeconds(int hops) => FreightAllowance(hops * 17);
}
