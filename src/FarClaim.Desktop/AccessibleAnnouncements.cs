namespace FarClaim.Desktop;

// Keeps focus narration and gameplay feedback independent of the OS speech transport.
internal sealed class AccessibleAnnouncements(Action<string, bool> deliver)
{
    private string previousDeck = "";
    private string previousControl = "";
    private string previousStatus = "";
    private string pendingStatus = "";
    private bool urgentStatus;
    private double lastStatusAt = double.NegativeInfinity;

    public void QueueStatus(string text, bool urgent = false)
    {
        if (string.IsNullOrWhiteSpace(text) || urgentStatus && !urgent) return;
        pendingStatus = text;
        urgentStatus = urgent;
    }

    public void Update(string deck, string? control, string? unavailableReason, double now)
    {
        var focus = string.IsNullOrWhiteSpace(control) ? "" : control;
        if (focus.Length > 0 && !string.IsNullOrWhiteSpace(unavailableReason))
            focus = $"{focus}. Unavailable. {unavailableReason}";
        var context = deck != previousDeck
            ? (focus.Length == 0 ? deck : $"{deck}. {focus}")
            : focus != previousControl ? focus : "";
        previousDeck = deck;
        previousControl = focus;

        var elapsed = now - lastStatusAt;
        if (pendingStatus.Length > 0 && pendingStatus == previousStatus && elapsed < 3)
        {
            pendingStatus = "";
            urgentStatus = false;
        }
        if (pendingStatus.Length > 0 && (urgentStatus || context.Length == 0 && elapsed >= .65))
        {
            if (context == pendingStatus) context = "";
            var message = context.Length == 0 ? pendingStatus : $"{context}. {pendingStatus}";
            deliver(message, urgentStatus);
            previousStatus = pendingStatus;
            lastStatusAt = now;
            pendingStatus = "";
            urgentStatus = false;
        }
        else if (context.Length > 0) deliver(context, false);
    }

    public void Reset()
    {
        previousDeck = previousControl = previousStatus = pendingStatus = "";
        lastStatusAt = double.NegativeInfinity;
        urgentStatus = false;
    }
}
