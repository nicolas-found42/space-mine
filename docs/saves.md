# Keep a second campaign

Use a separate [save slot](learn.md#save-slots) to try another chart while keeping your first campaign.

1. Choose a new folder and filename. Pass the filename to [`--save-file`](reference.md#--save-file). This example uses a POSIX shell.

    ```sh
    dotnet run --project src/FarClaim.Desktop -c Release -- --save-file "$HOME/FarClaim/trial/campaign.save.json"
    ```

2. Choose **Launch Expedition** and press **F5** to save. Wait for the tick confirmation before quitting.
3. Repeat the same command to resume the trial. [Launch without arguments](index.md#launch-the-game) to return to the default slot.

New campaigns save the sector names, locations, resources and lanes you launched with. Opening an older save keeps its existing sectors. A full twelve-system save gains the frontier. A deliberately smaller chart keeps its original size.

## Recover a previous save

With the game closed, copy the entire slot folder before upgrading or restoring. Keep the original data pack with a modded save. Even a whitespace change can prevent that pack from loading.

Open **Settings → Save History** and select a generation by tick. Restoring an older generation continues under a new number. Ironman disables in-flight restore.

The standard slot lives under **FarClaim** in your system’s Local Application Data folder. Keep the primary file, its backup and the three recent numbered generations together. See [save verification](implementation/verification.md) for recovery checks.
