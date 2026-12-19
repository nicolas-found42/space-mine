using System.Diagnostics;
using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private MacVoiceOver? voiceOverSink;
    private AccessibleAnnouncements? voiceOverAnnouncements;
    private bool voiceOverUnavailable;
    private bool CanAnnounce => probeDirectory is null && settings.VoiceOverAnnouncements && IsActive && MacVoiceOver.Supported;

    private void ToggleVoiceOver()
    {
        if (!MacVoiceOver.Supported) return;
        settings.VoiceOverAnnouncements = !settings.VoiceOverAnnouncements;
        SaveSettingsQuietly();
        if (settings.VoiceOverAnnouncements) QueueVoiceOverStatus("VoiceOver announcements enabled.");
        else voiceOverAnnouncements?.Reset();
    }

    private AccessibleAnnouncements? VoiceOver()
    {
        if (!CanAnnounce || voiceOverUnavailable) return null;
        if (voiceOverAnnouncements is not null) return voiceOverAnnouncements;
        voiceOverSink = MacVoiceOver.TryCreate();
        if (voiceOverSink is null)
        {
            voiceOverUnavailable = true;
            return null;
        }
        voiceOverAnnouncements = new(voiceOverSink.Announce);
        return voiceOverAnnouncements;
    }

    private void QueueVoiceOverStatus(string message, bool urgent = false) => VoiceOver()?.QueueStatus(message, urgent);

    private void QueueVoiceOverSignal(Signal signal, bool playerHit)
    {
        var message = signal.Kind switch
        {
            NoticeKind.Hit when playerHit && signal.Impact is ImpactOutcome.Hull or ImpactOutcome.ShieldBreak
                => ImpactCaption(signal.Impact),
            NoticeKind.Dock => "Berth clamps locked.",
            NoticeKind.Undock => "Berth clamps released.",
            NoticeKind.Collect when signal.Banner == campaign.Flagship.Banner && deck == Deck.Cockpit &&
                System.Numerics.Vector2.DistanceSquared(signal.To, campaign.Flagship.Position) < 40 * 40 => "Cargo collected.",
            NoticeKind.Alert when deck == Deck.Cockpit && signal.Banner != campaign.Flagship.Banner
                => $"Hostile contact, {Catalog.Faction(signal.Banner).ShortName}.",
            NoticeKind.Alert when deck == Deck.Cockpit
                => campaign.State.Log.FirstOrDefault(item =>
                    item.Kind == NoticeKind.Alert && campaign.State.Tick - item.Tick <= 4).Text ?? "Flight alert.",
            _ => null
        };
        if (message is not null) QueueVoiceOverStatus(message, urgent: signal.Kind is NoticeKind.Hit or NoticeKind.Alert);
    }

    private string DescribeFlightStatus()
    {
        var ship = campaign.Flagship;
        var course = laneLocked ? $"Gate locked for {Catalog.Sector(selectedJump).Name}." : "No gate locked.";
        return $"{ship.Name}, {Catalog.Sector(ship.Sector).Name}. " +
            (ship.Docked ? "Berthed. " : $"Speed {ship.Velocity.Length():0}. ") +
            $"Hull {ship.HitPoints:0} of {ship.MaximumHull}. Shields {ship.Shield:0} of {ship.MaximumShield}. " +
            $"Heat {ship.Heat:0} percent. Hold {ship.Cargo.Total} of {ship.Capacity} tonnes. " +
            $"{campaign.Credits} credits. {course}";
    }

    private string DeckTitle => deck switch
    {
        Deck.Cockpit => "Pilot cockpit",
        Deck.Atlas => "Sector atlas",
        Deck.Fleet => "Fleet deck",
        Deck.Station => "Station services",
        Deck.Charter => "Charters",
        Deck.Command => "Operations",
        Deck.Help => "Pilot handbook",
        Deck.Settings => "Settings",
        Deck.Recovery => "Vessel recovery",
        Deck.Setup => "New campaign",
        Deck.FirstRun => "Choose your control scheme",
        Deck.Ending => campaign.State.Revocation is null ? "Charter ratified" : "Charter revoked",
        _ => "Far Claim"
    };

    private void AnnounceVoiceOverContext()
    {
        if (!CanAnnounce)
        {
            voiceOverAnnouncements?.Reset();
            return;
        }
        if (VoiceOver() is not { } voiceOver) return;
        var title = DeckTitle;
        if (naming is not null)
        {
            var next = ControllerAlphabet[nameCharacter];
            var choice = controllerActive ? $" Add {(next == ' ' ? "space" : next.ToString())} with X." : "";
            voiceOver.Update("Editing " + naming, (lettering.Length == 0 ? "Empty" : lettering) + choice, null,
                Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
            return;
        }
        var control = deck != Deck.Cockpit && focus >= 0 && focus < hotspots.Count ? hotspots[focus] : null;
        var label = rebindingAction is not null && deck == Deck.Settings
            ? bindingNotice
            : deck == Deck.Cockpit && CombatInterrupt(campaign.Flagship) ? "Gun offline. Evade until the mount recovers."
            : deck == Deck.Cockpit && CutterBlocked ? $"{CutterLabel}. {CutterAdvice}"
            : control?.AccessibleText ?? control?.Label;
        voiceOver.Update(title, label, control is { Enabled: false } ? control.DisabledReason : null,
            Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    }
}
