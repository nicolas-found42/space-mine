namespace FarClaim.Desktop;

internal static class AccessibleAnnouncementsProbe
{
    public static void Run()
    {
        var messages = new List<(string Text, bool Urgent)>();
        var narrator = new AccessibleAnnouncements((text, urgent) => messages.Add((text, urgent)));
        narrator.Update("Settings", "Restore campaign", "Disabled in Ironman.", 1);
        narrator.Update("Settings", "Restore campaign", "Disabled in Ironman.", 1.1);
        narrator.Update("Settings", "Master volume, 75 percent", null, 1.2);
        narrator.QueueStatus("Hull impact", urgent: true);
        narrator.QueueStatus("Cargo collected");
        narrator.Update("Pilot cockpit", null, null, 1.3);
        narrator.QueueStatus("Hull impact", urgent: true);
        narrator.Update("Pilot cockpit", null, null, 1.4);
        narrator.QueueStatus("Cargo collected");
        narrator.Update("Pilot cockpit", null, null, 1.5);
        narrator.Update("Pilot cockpit", null, null, 2);
        narrator.QueueStatus("Stale background notification");
        narrator.Reset();
        narrator.Update("Pilot cockpit", null, null, 3);

        (string Text, bool Urgent)[] expected =
        [
            ("Settings. Restore campaign. Unavailable. Disabled in Ironman.", false),
            ("Master volume, 75 percent", false),
            ("Pilot cockpit. Hull impact", true),
            ("Cargo collected", false),
            ("Pilot cockpit", false)
        ];
        if (!messages.SequenceEqual(expected))
            throw new InvalidOperationException("Accessibility narration lost context, announced a repeat, or emitted a stale notice.");
    }
}
