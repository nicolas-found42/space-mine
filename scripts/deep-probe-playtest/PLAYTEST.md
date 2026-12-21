# Far Claim playtest

## Play

1. Connect your controller.
2. Double-click **Play Far Claim.command**. A Terminal window opens and then the game starts. If macOS asks for permission to open the file, choose Open.
3. Play as long as you like. The game starts from your company's first day, with a working ship and its first job.

## Quit

Press **⌘Q**, or close the game window. The game saves and then finishes the recording. When it is done, the Terminal window says "Session saved". You can then close the Terminal window.

Leave the Terminal window open while you play. Closing it stops the game without saving; the game also autosaves every 90 seconds of flight.

## Play again

Double-click **Play Far Claim.command** again to continue the same campaign. Each launch is recorded as a separate session.

## What is recorded

Each launch writes one folder: `probe-logs/<date and time>-<number>/`. It holds your controller input, the screen 5 times a second, and the game's state and events, all on one clock. Nothing leaves this computer. `PROBE_SCHEMA.md` describes every file.

## What is in this folder

| Item | What it is |
| --- | --- |
| `Play Far Claim.command` | The launcher. |
| `Game/` | The game. `Game/Playtest Progress/` holds your save and settings. |
| `baseline/` | A read-only copy of the starting save, its summary (`start-state.json`) and its hashes (`SHA256SUMS`). |
| `probe-logs/` | One folder for each session. |
| `build.json` | The build's git revision, seed and file hashes. |
| `PROBE_SCHEMA.md` | The data dictionary for the recordings. |
