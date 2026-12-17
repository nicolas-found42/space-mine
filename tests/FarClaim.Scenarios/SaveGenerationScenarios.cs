using System.Text;
using System.Text.Json.Nodes;
using FarClaim.Core;

namespace FarClaim.Scenarios;

// Research notes 02 (numbered save generations) and 16 (save publication): every save publishes an immutable
// numbered generation stamped with its tick and digest, the slot keeps the newest three, and loading takes the
// newest generation that still matches its stamp.
internal static class SaveGenerationScenarios
{
    public static void RotationAndRoundTrip()
    {
        WithSlot(path =>
        {
            var game = Campaign.New(5113);
            Check.Park(game, Catalog.Home);
            var digests = new Dictionary<long, string>();
            var ticks = new Dictionary<long, long>();
            for (var save = 1; save <= 5; save++)
            {
                Check.Tick(game, 41 * save);
                game.Save(path);
                digests[save] = game.Digest();
                ticks[save] = game.State.Tick;
            }

            var listed = Campaign.ListSaveGenerations(path);
            Check.That(listed.Select(entry => entry.Number).SequenceEqual([5L, 4L, 3L]),
                $"The slot kept generations {string.Join(", ", listed.Select(entry => entry.Number))}, expected 5, 4, 3.");
            Check.That(listed.All(entry => entry.Readable && entry.Tick == ticks[entry.Number] && entry.Digest == digests[entry.Number]),
                "A generation's stamp disagrees with the tick or digest it was saved at.");
            Check.That(!File.Exists(Campaign.SaveGenerationPath(path, 2)) && !File.Exists(Campaign.SaveGenerationPath(path, 1)),
                "Rotation left generations older than the newest three.");

            var newest = Campaign.Open(path);
            Check.That(!newest.Recovered && newest.Generation == 5 && newest.Campaign.Digest() == digests[5],
                "Open did not load the newest generation.");
            foreach (var entry in listed)
                Check.That(Campaign.OpenSaveGeneration(path, entry.Number).Campaign.Digest() == digests[entry.Number],
                    $"Generation {entry.Number} did not round-trip.");

            // Restore the oldest kept generation and play on. The next save takes a new number, so the newer
            // generations the player stepped back from stay on disk.
            var older = Campaign.OpenSaveGeneration(path, 3).Campaign;
            var resumed = Campaign.OpenSaveGeneration(path, 3).Campaign;
            Check.Tick(older, 90);
            Check.Tick(resumed, 90);
            Check.That(older.Digest() == resumed.Digest(), "Two loads of one generation diverged.");
            older.Save(path);
            var after = Campaign.ListSaveGenerations(path);
            Check.That(after.Select(entry => entry.Number).SequenceEqual([6L, 5L, 4L]) && after[0].Tick == ticks[3] + 90,
                "Saving after restoring generation 3 did not publish generation 6 beside 5 and 4.");
            Check.That(Campaign.Open(path) is { Generation: 6, Recovered: false } reopened && reopened.Campaign.Digest() == older.Digest(),
                "The restored campaign's new generation did not reopen as the newest.");
            Console.WriteLine($"  five saves kept generations 5, 4, 3 at ticks {ticks[5]:N0}/{ticks[4]:N0}/{ticks[3]:N0}; restoring 3 and saving published 6 without touching 5 or 4.");
        });
    }

    public static void CorruptNewestFallsBack()
    {
        WithSlot(path =>
        {
            var game = Campaign.New(5114);
            Check.Park(game, Catalog.Home);
            var digests = new List<string>();
            for (var save = 0; save < 3; save++)
            {
                Check.Tick(game, 120);
                game.Save(path);
                digests.Add(game.Digest());
            }

            // A changed number inside the state still parses and validates. Only the stamp catches it.
            Tamper(path);
            Tamper(Campaign.SaveGenerationPath(path, 3));
            var loaded = Campaign.Open(path);
            Check.That(loaded is { Recovered: true, Generation: 2, Skipped: "generation 3" } &&
                loaded.Campaign.Digest() == digests[1] && loaded.Path == Campaign.SaveGenerationPath(path, 2),
                $"A tampered newest generation did not fall back to generation 2 (loaded {loaded.Generation} from {Path.GetFileName(loaded.Path)}).");
            var listed = Campaign.ListSaveGenerations(path);
            Check.That(listed is [{ Number: 3, Readable: false, Problem: not null }, { Number: 2, Readable: true }, { Number: 1, Readable: true }],
                "The generation list did not flag the tampered generation as unreadable.");

            File.Copy(Campaign.SaveGenerationPath(path, 1), Campaign.SaveGenerationPath(path, 3), true);
            Check.That(Campaign.Open(path) is { Recovered: true, Generation: 2 },
                "A renamed generation outranked the actual newest readable save.");

            // Truncate generation 2 as well. The backup still holds generation 2, so loading lands there.
            var second = Campaign.SaveGenerationPath(path, 2);
            File.WriteAllBytes(second, File.ReadAllBytes(second)[..4000]);
            loaded = Campaign.Open(path);
            Check.That(loaded is { Recovered: true, Generation: 2 } && loaded.Path == path + ".bak" && loaded.Campaign.Digest() == digests[1],
                "A truncated generation 2 did not fall back to the backup copy of generation 2.");
            File.Delete(path + ".bak");
            loaded = Campaign.Open(path);
            Check.That(loaded is { Recovered: true, Generation: 1 } && loaded.Campaign.Digest() == digests[0],
                "With generations 3 and 2 damaged, loading did not reach generation 1.");
            try
            {
                Campaign.OpenSaveGeneration(path, 3);
                throw new InvalidOperationException("Opening a tampered generation by number succeeded.");
            }
            catch (InvalidDataException) { }

            // Saving from the recovered state publishes generation 4; damaged generations are never reused.
            loaded.Campaign.Save(path);
            Check.That(Campaign.Open(path) is { Generation: 4, Recovered: false } fresh && fresh.Campaign.Digest() == digests[0],
                "Saving after a fallback did not publish the next generation number.");

            var malformed = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
            malformed["Digest"] = "truncated";
            File.WriteAllText(path, malformed.ToJsonString());
            Check.That(Campaign.Open(path).Generation == 4, "A damaged stamp passed as a legacy save.");

            // An unstamped primary comes from an older build and is the newest thing in the slot.
            File.WriteAllBytes(path, game.Serialize());
            Check.That(Campaign.Open(path) is { Generation: 0, Recovered: false } legacy && legacy.Campaign.Digest() == digests[2],
                "An unstamped primary from an older build lost to an older stamped generation.");
            Console.WriteLine("  a tampered generation 3 fell back to 2, a truncated 2 to its backup copy, then to 1; the next save took number 4.");
        });
    }

    private static void Tamper(string file)
    {
        var node = JsonNode.Parse(File.ReadAllBytes(file))!.AsObject();
        var faction = node["State"]!["Factions"]![1]!;
        faction["Credits"] = faction["Credits"]!.GetValue<int>() + 1;
        File.WriteAllBytes(file, Encoding.UTF8.GetBytes(node.ToJsonString()));
    }

    private static void WithSlot(Action<string> run)
    {
        var folder = Directory.CreateTempSubdirectory("farclaim-generations-");
        try { run(Path.Combine(folder.FullName, "campaign.json")); }
        finally { folder.Delete(recursive: true); }
    }
}
