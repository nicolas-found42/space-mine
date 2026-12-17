using System.Text;
using System.Text.Json.Nodes;
using FarClaim.Core;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private long probeGenerationTick;

    // Helm probe frames after the fleet order probes: Save History, then the demo end screen. The last frame exits.
    private void PersistenceProbe(int frame, Action<string> click)
    {
        switch (frame)
        {
            case 0:
                campaign = Campaign.New();
                SelectShip(campaign.Flagship);
                Navigate(Deck.Cockpit);
                for (var save = 0; save < 3; save++)
                {
                    for (var tick = 0; tick < 30; tick++) RunTicks(Campaign.StepTime, default);
                    Save(announce: false);
                    DrainSavePublisher();
                }
                var saved = Campaign.ListSaveGenerations(saveFile);
                if (saved.Count != Campaign.SaveGenerationsKept || saved.Any(entry => !entry.Readable) ||
                    saved[0].Tick != campaign.State.Tick)
                    throw new InvalidOperationException("Three saves did not leave three readable generations ending at the current tick.");
                probeGenerationTick = saved[2].Tick;
                TamperGeneration(saved[0].Path);
                OpenSettings();
                toastSeconds = 0;
                break;
            case 1:
                click("SAVE HISTORY");
                if (saveHistory is not [{ Readable: false }, { Readable: true }, { Readable: true }])
                    throw new InvalidOperationException("Save History did not list the tampered newest generation as unreadable above two readable ones.");
                captureNext = "178-save-history";
                break;
            case 2:
            {
                var history = saveHistory!;
                ReadInput(0, default, default, true);
                ReadInput(0, new KeyboardState(Keys.Escape), default, true);
                ReadInput(0, default, default, true);
                if (saveHistory is not null || deck != Deck.Settings)
                    throw new InvalidOperationException("Escape did not close Save History before leaving Settings.");
                OpenSaveHistory();
                if (hotspots.Find(item => item.Label == $"RESTORE GENERATION {history[0].Number}") is not { Enabled: false } ||
                    hotspots.Find(item => item.Label == $"RESTORE GENERATION {history[2].Number}") is not { Enabled: true })
                    throw new InvalidOperationException("Save History offered the unreadable generation or withheld a readable one.");
                var restoring = history[2].Number;
                click($"RESTORE GENERATION {restoring}");
                if (campaign.State.Tick != probeGenerationTick || saveHistory is not null || lastSavedTick != probeGenerationTick)
                    throw new InvalidOperationException($"Restoring generation {restoring} did not load its tick {probeGenerationTick:N0}.");
                for (var tick = 0; tick < 12; tick++) RunTicks(Campaign.StepTime, default);
                Save(announce: false);
                DrainSavePublisher();
                var after = Campaign.ListSaveGenerations(saveFile);
                if (after[0].Number != history[0].Number + 1 || after[0].Tick != campaign.State.Tick ||
                    after.All(entry => entry.Number != history[1].Number))
                    throw new InvalidOperationException("Saving after restoring an older generation did not publish a new number beside the newer ones.");
                Console.WriteLine($"Save History flagged the tampered generation {history[0].Number}, restored generation {restoring} at tick {probeGenerationTick:N0}, and saved on as generation {after[0].Number}.");
                CloseSettings();
                break;
            }
            case 3:
                Exit();
                break;
        }
    }

    // A changed number inside the state still parses and validates; only the generation's digest catches it.
    private static void TamperGeneration(string file)
    {
        var node = JsonNode.Parse(File.ReadAllBytes(file))!.AsObject();
        var faction = node["State"]!["Factions"]![1]!;
        faction["Credits"] = faction["Credits"]!.GetValue<int>() + 1;
        File.WriteAllBytes(file, Encoding.UTF8.GetBytes(node.ToJsonString()));
    }
}
