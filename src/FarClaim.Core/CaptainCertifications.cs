using System.Text.Json.Serialization;

namespace FarClaim.Core;

public enum CaptainCertificate { Mining, Freight, Salvage, Military, Engineering, Survey }
public sealed record SetCertifiedDuty(ShipId Ship, bool Required) : Command;
public sealed record CaptainDeliveryEvidence(CaptainCertificate Certificate, ShipId Ship, SectorId Destination, int Units, long Tick);

public readonly record struct CaptainDeliveryRecord(int Mining, int Freight, int Salvage,
    int Military = 0, int Engineering = 0, int Survey = 0)
{
    public int For(CaptainCertificate certificate) => certificate switch
    {
        CaptainCertificate.Mining => Mining,
        CaptainCertificate.Freight => Freight,
        CaptainCertificate.Salvage => Salvage,
        CaptainCertificate.Military => Military,
        CaptainCertificate.Engineering => Engineering,
        CaptainCertificate.Survey => Survey,
        _ => 0
    };
}

public sealed partial class Ship
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequiresCaptainCertificate { get; set; }
}

public sealed partial class Campaign
{
    public const int CaptainCertificationDeliveries = 3;
    public const int CaptainCertificationMinimumTons = 3;

    public static CaptainCertificate? CertificateFor(Duty duty) => duty switch
    {
        Duty.Mine => CaptainCertificate.Mining,
        Duty.Haul => CaptainCertificate.Freight,
        Duty.Salvage => CaptainCertificate.Salvage,
        _ => null
    };

    public static bool CertifiedFor(Officer? captain, CaptainCertificate certificate) =>
        captain is { Role: OfficerRole.Captain } &&
        captain.QualifyingDeliveries.For(certificate) >= CaptainCertificationDeliveries;

    public static bool EligibleForRequirement(Officer? captain, CaptainCertificate? requirement) =>
        requirement is not { } needed || CertifiedFor(captain, needed);

    public static string CertificateLabel(CaptainCertificate certificate) => certificate.ToString();

    private void RecordCaptainQualification(Officer captain, CaptainCertificate certificate, ShipId ship,
        SectorId destination, int units, string sourceId)
    {
        var key = $"cert:{certificate}:{sourceId}";
        var keys = captain.CreditKeys ??= [];
        if (keys.Contains(key, StringComparer.Ordinal)) return;
        keys.Add(key);
        while (keys.Count > OfficerCreditKeysKept) keys.RemoveAt(0);
        var record = captain.QualifyingDeliveries;
        if (record.For(certificate) == int.MaxValue) return;
        var count = record.For(certificate) + 1;
        captain.QualifyingDeliveries = certificate switch
        {
            CaptainCertificate.Mining => record with { Mining = count },
            CaptainCertificate.Freight => record with { Freight = count },
            CaptainCertificate.Salvage => record with { Salvage = count },
            CaptainCertificate.Military => record with { Military = count },
            CaptainCertificate.Engineering => record with { Engineering = count },
            CaptainCertificate.Survey => record with { Survey = count },
            _ => record
        };
        var evidence = captain.DeliveryHistory ??= [];
        if (evidence.Count >= 12) evidence.RemoveAt(0);
        evidence.Add(new(certificate, ship, destination, Math.Max(1, units), State.Tick));
        if (count == CaptainCertificationDeliveries)
            Report($"{captain.Name} earned {CertificateLabel(certificate)} certification.", NoticeKind.Info);
    }

    private void CreditCaptainDelivery(Ship ship, Duty duty, SectorId destination, int units)
    {
        if (ship.Banner != Banner.Freehold || units < CaptainCertificationMinimumTons ||
            CertificateFor(duty) is not { } certificate || CaptainOf(ship) is not { } captain)
            return;

        var record = captain.QualifyingDeliveries;
        var previous = record.For(certificate);
        if (previous == int.MaxValue) return;
        var count = previous + 1;
        captain.QualifyingDeliveries = certificate switch
        {
            CaptainCertificate.Mining => record with { Mining = count },
            CaptainCertificate.Freight => record with { Freight = count },
            _ => record with { Salvage = count }
        };
        var evidence = captain.DeliveryHistory ??= [];
        if (evidence.Count >= 12) evidence.RemoveAt(0);
        evidence.Add(new(certificate, ship.Id, destination, units, State.Tick));
        if (count == CaptainCertificationDeliveries)
            Report($"{captain.Name} earned {certificate} certification.", NoticeKind.Info);
    }

    public CaptainCertificate? SuspendedCaptainDuty(Ship ship) =>
        ship.RequiresCaptainCertificate && CertificateFor(ship.Order.Duty) is { } need &&
        !CertifiedFor(CaptainOf(ship), need) ? need : null;

    public string PreviewCaptainTransfer(Officer captain, Ship? destination)
    {
        if (captain.Role != OfficerRole.Captain) return "";
        if (destination?.Id == captain.AssignedShip) return $"Keep {captain.Name} at the current posting.";
        var source = captain.AssignedShip is { } previous ? Find(previous) : null;
        var departure = source is { RequiresCaptainCertificate: true } && CertificateFor(source.Order.Duty) is { } oldNeed &&
            CertifiedFor(captain, oldNeed) ? $"{source.Name} suspends {source.Order.Duty}" +
                (source.Shipment is not null || source.Freight is not null ? " after its delivery" : "") : "No departure suspension";
        var arrival = destination is { RequiresCaptainCertificate: true } && CertificateFor(destination.Order.Duty) is { } newNeed
            ? CertifiedFor(captain, newNeed) ? $"{destination.Name} can run {destination.Order.Duty}"
                : $"{destination.Name} waits for {newNeed} certification"
            : "Destination order can run without certification";
        return $"{departure}. {arrival}.";
    }

    private ActionResult RequireCertifiedDuty(SetCertifiedDuty cmd)
    {
        if (Find(cmd.Ship) is not { Alive: true, Banner: Banner.Freehold } ship || ship.Id == State.Flagship)
            return ActionResult.Reject("Select a Freehold crew ship.");
        if (cmd.Required && CertificateFor(ship.Order.Duty) is null)
            return ActionResult.Reject("Assign an eligible Mine, Haul or Salvage order first.");
        ship.RequiresCaptainCertificate = cmd.Required;
        return ActionResult.Accept(cmd.Required
            ? $"The standing order requires a {CertificateFor(ship.Order.Duty)}-certified captain."
            : "The standing order can operate without captain certification.");
    }
}
