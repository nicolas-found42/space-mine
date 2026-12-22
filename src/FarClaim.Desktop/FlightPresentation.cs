using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private const float SoundCaptionSeconds = 2f;
    private Campaign? presentationCampaign;
    private float combatAudioHold, deepCutAudioHold, captionLeft, impactLeft, threatSampleIn;
    private bool nearbyEnemy, fullHold, presentationInitialized;
    private int captionPriority;
    private string soundCaption = "";
    private ImpactOutcome currentImpact;

    private void ResetPresentationForCampaign()
    {
        if (presentationCampaign == campaign) return;
        presentationCampaign = campaign;
        combatAudioHold = deepCutAudioHold = captionLeft = impactLeft = threatSampleIn = 0f;
        nearbyEnemy = false;
        fullHold = campaign.Flagship.Cargo.Total >= campaign.Flagship.Capacity;
        currentImpact = ImpactOutcome.None;
    }

    private void ApplyCaptureScale()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("FAR_CLAIM_CAPTURE_SCALE"), out var scale) || scale is not (115 or 130)) return;
        settings.UiScalePercent = scale;
        ApplyUiScale(scale);
    }

    private void UpdateFlightPresentation(float dt)
    {
        ResetPresentationForCampaign();
        if (!presentationInitialized)
        {
            presentationInitialized = true;
            if (probeDirectory is not null)
            {
                if (int.TryParse(Environment.GetEnvironmentVariable("FAR_CLAIM_CAPTURE_COLORBLIND"), out var palette))
                    Ink.SetColorblindMode(palette);
                settings.LowFlash |= Environment.GetEnvironmentVariable("FAR_CLAIM_CAPTURE_LOW_FLASH") == "1";
                settings.AudioCaptions |= Environment.GetEnvironmentVariable("FAR_CLAIM_CAPTURE_CAPTIONS") == "1";
                ApplyCaptureScale();
            }
        }
        if (art.RefreshPalette(campaign)) ClearFragmentTextures();
        captionLeft = Math.Max(0, captionLeft - dt);
        impactLeft = Math.Max(0, impactLeft - dt);
        combatAudioHold = Math.Max(0, combatAudioHold - dt);
        deepCutAudioHold = Math.Max(0, deepCutAudioHold - dt);
        var ship = campaign.Flagship;
        var sector = campaign.Local;
        var holdNowFull = ship.Cargo.Total >= ship.Capacity;
        if (holdNowFull && !fullHold)
        {
            audio.PlayHoldFull(muted || !IsActive);
            CaptureSoundCaption("CARGO HOLD FULL", 5);
        }
        fullHold = holdNowFull;
        threatSampleIn -= dt;
        if (threatSampleIn <= 0f)
        {
            threatSampleIn = .25f;
            nearbyEnemy = false;
            foreach (var other in campaign.State.Ships)
            {
                if (other.Sector != ship.Sector || other.Docked || other.HitPoints <= 0 ||
                    System.Numerics.Vector2.DistanceSquared(other.Position, ship.Position) > 1250 * 1250 ||
                    !DomainGuard.IsHostile(campaign.Between(ship.Banner, other.Banner))) continue;
                nearbyEnemy = true;
                break;
            }
        }
        var inHelm = deck == Deck.Cockpit && !ship.Docked;
        var insidePort = ship.Docked || deck == Deck.Station;
        var portRange = sector.Port is not null
            ? 1f - Math.Clamp(ship.Position.Length() / 950f, 0f, 1f)
            : 0f;
        var danger = nearbyEnemy || combatAudioHold > 0f ? 1f : Math.Clamp(sector.HostileSeconds / 10f, 0f, 1f);
        var industry = insidePort ? 1f : portRange;
        var deepCut = inHelm && (ship.Heat >= 80 || campaign.State.PulseTarget != null || deepCutAudioHold > 0f);
        audio.SetEnvironment(danger, industry, deepCut, ship.Docked);
        audio.Update(dt, ship.DriveOutput, inHelm, muted || !IsActive);
    }

    private void ObservePresentationSignal(Signal signal, bool playerHit)
    {
        ResetPresentationForCampaign();
        // Signal edges reach audio before the next update, including the undock transition.
        audio.SetHullOcclusion(campaign.Flagship.Docked);
        var ship = campaign.Flagship;
        var playerSource = signal.Source == ship.Id;
        if (signal.Kind == NoticeKind.Beam && signal.Banner == ship.Banner &&
            System.Numerics.Vector2.DistanceSquared(signal.From, ship.Position) <= 160 * 160 && ship.Heat >= 66)
            deepCutAudioHold = 1.4f;
        if (signal.Kind == NoticeKind.Hit && playerHit && signal.Impact != ImpactOutcome.Scrape ||
            playerSource && signal.Kind == NoticeKind.Shot)
            combatAudioHold = 3.5f;
        if (signal.Kind == NoticeKind.Jump)
        {
            nearbyEnemy = false;
            threatSampleIn = combatAudioHold = deepCutAudioHold = impactLeft = 0f;
        }

        if (signal.Kind == NoticeKind.Hit && playerHit)
        {
            // Preserve the most serious result when several hits land in the same burst.
            if (impactLeft <= .22f || (int)signal.Impact >= (int)currentImpact)
            {
                currentImpact = signal.Impact;
                impactLeft = .72f;
            }
        }

        var (label, priority) = signal.Kind switch
        {
            NoticeKind.Hit when playerHit => (ImpactCaption(signal.Impact), (int)signal.Impact + 2),
            NoticeKind.Dock => ("BERTH CLAMPS LOCKED", 5),
            NoticeKind.Undock => ("BERTH CLAMPS RELEASED", 5),
            NoticeKind.Jump => ("GATE TRANSIT COMPLETE", 6),
            NoticeKind.Scan when deck == Deck.Cockpit => ("SURVEY PULSE", 1),
            NoticeKind.Beam when deck == Deck.Cockpit => ("CUTTER ACTIVE", 1),
            NoticeKind.Break when deck == Deck.Cockpit => ("BREAKUP", 2),
            NoticeKind.Collect => ("CARGO COLLECTED", 3),
            NoticeKind.Alert => ("FLIGHT ALERT", 4),
            NoticeKind.Claim => ("CLAIM CONFIRMED", 4),
            _ => ("", 0)
        };
        CaptureSoundCaption(label, priority);
    }

    private void CaptureSoundCaption(string label, int priority)
    {
        if (label.Length == 0 || captionLeft > .45f && priority < captionPriority) return;
        soundCaption = label;
        captionPriority = priority;
        captionLeft = SoundCaptionSeconds;
    }

    private static string ImpactCaption(ImpactOutcome outcome) => outcome switch
    {
        ImpactOutcome.Scrape => "SURFACE CONTACT",
        ImpactOutcome.Shield => "SHIELD ABSORBED HIT",
        ImpactOutcome.ShieldBreak => "SHIELD COLLAPSED",
        ImpactOutcome.Hull => "HULL IMPACT",
        _ => "CONTACT"
    };

    private Color ImpactGaugeTint(ImpactOutcome gauge, Color normal)
    {
        if (impactLeft <= 0) return normal;
        if (gauge == ImpactOutcome.Hull && currentImpact == ImpactOutcome.Hull) return Ink.Red;
        if (gauge == ImpactOutcome.Shield && currentImpact == ImpactOutcome.ShieldBreak) return Ink.Red;
        if (gauge == ImpactOutcome.Shield && currentImpact == ImpactOutcome.Shield) return Ink.Text;
        return normal;
    }

    private void DrawAudioCaption(int width, int height)
    {
        if (promoProbe || captureLayer != CaptureLayer.Scene || captionLeft <= 0) return;
        var impact = impactLeft > 0 && currentImpact != ImpactOutcome.None;
        if (!settings.AudioCaptions && !(deck == Deck.Cockpit && impact)) return;
        var message = settings.AudioCaptions ? soundCaption : ImpactCaption(currentImpact);
        var scale = OverlayScale;
        var captionWidth = (int)MathF.Ceiling(draw.Body.Measure(message, 14 * scale) + 24 * scale);
        var captionHeight = (int)(24 * scale);
        // Captions use the toast's row, which every screen keeps clear. They sit beside a toast, or above one that fills the row.
        const int gap = 8;
        var notice = PresentedToast(width, height);
        var box = new Rectangle((width - captionWidth) / 2, notice.Center.Y - captionHeight / 2, captionWidth, captionHeight);
        if (ToastVisible)
        {
            var before = notice.Left - gap - box.Width;
            var after = notice.Right + gap;
            // In flight the space to the right belongs to the action plate and its readouts.
            if (after + box.Width <= width - gap && (deck != Deck.Cockpit || before < gap)) box.X = after;
            else if (before >= gap) box.X = before;
            else box.Y = notice.Top - gap / 2 - box.Height;
        }
        var tint = impact ? Ink.Amber : Ink.Cyan;
        draw.Begin();
        Fill(box, Ink.Background);
        Frame(box, tint);
        draw.Text(message, box.X + 12 * scale, box.Y + 3 * scale, 14 * scale, Ink.Text);
        draw.End();
    }
}
