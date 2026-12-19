using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum CouncilLicense { SurveyAuthority, BondedFreight }
public sealed record ChooseCouncilLicense(CouncilLicense License) : Command;
public readonly record struct CouncilOffer(CouncilLicense License, string Name, string Benefit, bool Issued, string? Blocker);

public sealed class FlagshipCouncilState
{
    public CouncilLicense FirstLicense { get; set; }
    public bool SurveyAuthority { get; set; }
    public bool BondedFreight { get; set; }
    public SectorMask OriginalSurveyMask { get; set; }
    public int OriginalFreightCount { get; set; }
}

public sealed partial class CampaignState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FlagshipCouncilState? Council { get; set; }
}

public sealed partial class Campaign
{
    public bool CouncilUnlocked => State.Progress.PortUpgrades > 0 || State.Progress.FieldPorts > 0 ||
        (State.Progress.FacilityMask & (1 << (int)Facility.Refinery)) != 0 || State.Council is not null;

    public CouncilOffer QuoteCouncilLicense(CouncilLicense license)
    {
        var issued = license == CouncilLicense.SurveyAuthority
            ? State.Council?.SurveyAuthority == true : State.Council?.BondedFreight == true;
        var blocker = !CouncilUnlocked ? "Build a refinery or field port, or upgrade a station." : null;
        if (!issued && State.Council is { } council)
        {
            blocker = council.FirstLicense switch
            {
                CouncilLicense.SurveyAuthority when (State.Progress.SurveyMask & ~council.OriginalSurveyMask).IsZero =>
                    "Survey a new sector under your Survey Authority.",
                CouncilLicense.BondedFreight when CompletedCareerFreight <= council.OriginalFreightCount =>
                    "Deliver one signed freight contract under your Bonded Freight license.",
                _ => null
            };
        }
        return license switch
        {
            CouncilLicense.SurveyAuthority => new(license, "Survey Authority", "Sweep up to three charted sectors for anomalies.", issued, blocker),
            CouncilLicense.BondedFreight => new(license, "Bonded Freight", "Halve refundable collateral on neutral-port contracts.", issued, blocker),
            _ => new(license, "", "", false, "Choose a valid council license.")
        };
    }

    private ActionResult GrantCouncilLicense(ChooseCouncilLicense command)
    {
        var offer = QuoteCouncilLicense(command.License);
        if (offer.Issued) return ActionResult.Reject("The council already issued this license.");
        if (offer.Blocker is { } blocker) return ActionResult.Reject(blocker);
        var council = State.Council ??= new()
        {
            FirstLicense = command.License,
            OriginalSurveyMask = State.Progress.SurveyMask,
            OriginalFreightCount = CompletedCareerFreight
        };

        if (command.License == CouncilLicense.SurveyAuthority)
        {
            council.SurveyAuthority = true;
            return ActionResult.Accept($"{offer.Name} licensed. {ApplyCharterProbePack()}");
        }
        council.BondedFreight = true;
        return ActionResult.Accept($"{offer.Name} licensed. {offer.Benefit}");
    }
}
