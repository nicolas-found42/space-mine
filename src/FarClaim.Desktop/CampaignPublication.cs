using System.Diagnostics;
using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private sealed record SaveRequest(CampaignSnapshot Snapshot, long Revision, bool Announce);
    private sealed record SaveResult(SaveRequest Request, Exception? Error, double Milliseconds);
    private Task<SaveResult>? publishingSave;
    private SaveRequest? waitingSave;
    private long saveRevision;
    private bool restoreQueued;

    private void Save(bool announce)
    {
        if (practice != null || drillMenu) return;
        if (saveProtection is SaveProtection.NewerVersion or SaveProtection.ModMismatch)
        {
            if (announce) Toast(saveProtection == SaveProtection.ModMismatch ? "Restore the original data mod before saving." : "This slot holds a newer campaign save.", false);
            return;
        }
        try
        {
            var queued = new SaveRequest(campaign.CaptureSave(), saveRevision, announce || waitingSave?.Announce == true);
            if (publishingSave is null) StartSavePublisher(queued);
            else waitingSave = queued;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        { Toast("Save failed · " + error.Message, false, 10); }
    }

    private void StartSavePublisher(SaveRequest request)
    {
        publishingSave = Task.Run(() =>
        {
            var began = Stopwatch.GetTimestamp();
            try
            {
                Campaign.PublishSave(saveFile, request.Snapshot);
                return new SaveResult(request, null, Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return new SaveResult(request, error, Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }
        });
    }

    private void PumpSavePublisher()
    {
        if (publishingSave is not { IsCompleted: true } complete) return;
        var result = complete.GetAwaiter().GetResult();
        publishingSave = null;
        if (benchmarkProbe) benchmarkPublishMs = result.Milliseconds;
        if (result.Error is NewerCampaignSaveException or DataPackMismatchException)
        {
            saveProtection = result.Error is DataPackMismatchException ? SaveProtection.ModMismatch : SaveProtection.NewerVersion;
            waitingSave = null;
            Toast(result.Error.Message, false, 12);
        }
        else if (result.Error is { } failure)
            Toast("Save failed · " + failure.Message, false, 10);
        else
        {
            lastSavedTick = result.Request.Snapshot.Tick;
            if (result.Request.Revision == saveRevision) campaignDirty = false;
            saveProtection = SaveProtection.None;
            if (result.Request.Announce) Toast($"Campaign saved at tick {lastSavedTick:N0}.", true);
        }
        if (waitingSave is { } queued)
        {
            waitingSave = null;
            StartSavePublisher(queued);
        }
        else if (restoreQueued)
        {
            restoreQueued = false;
            Restore();
        }
    }

    private void DrainSavePublisher()
    {
        restoreQueued = false;
        while (publishingSave is { } active)
        {
            active.GetAwaiter().GetResult();
            PumpSavePublisher();
        }
    }
}
