#!/bin/bash
# Far Claim playtest launcher with the passive deep probe. Double-click to play.
# Every launch records one session into probe-logs/<session-id>/ next to this file.
cd "$(dirname "$0")" || exit 1
root=$(pwd -P)
game="$root/Game/FarClaim.Desktop"
mkdir -p "$root/probe-logs"

# A session whose game was force-quit or lost power is still marked "running". Seal it now, unless
# the game that recorded it (the process id in its manifest) is still open, or the launcher that
# started it (the number after the last "-" in the session name) is still running and will seal it.
for manifest in "$root"/probe-logs/*/manifest.json; do
    [[ -f $manifest ]] && grep -q '"status": "running"' "$manifest" || continue
    stale=$(dirname "$manifest")
    pid=$(sed -n 's/^ *"pid": \([0-9][0-9]*\).*/\1/p' "$manifest" | head -n 1)
    [[ -n $pid && $(ps -p "$pid" -o comm= 2> /dev/null) == */Game/FarClaim.Desktop ]] && continue
    [[ $(ps -p "${stale##*-}" -o args= 2> /dev/null) == *"Play Far Claim.command"* ]] && continue
    "$game" --seal-probe "$stale" -1 >> "$stale/launcher.log" 2>&1
done

session="$(date -u +%Y-%m-%dT%H-%M-%SZ)-$$"
dir="$root/probe-logs/$session"
mkdir -p "$dir"
export FAR_CLAIM_DEEP_PROBE="$dir"
export FAR_CLAIM_PLAYTEST_BASELINE="$root/baseline/campaign.save.json"
export FAR_CLAIM_PLAYTEST_LAUNCHER="Play Far Claim.command"
echo "launcher: session $session started $(date -u +%Y-%m-%dT%H:%M:%SZ)" > "$dir/launcher.log"
echo "Far Claim is starting. This session is recorded in probe-logs/$session"
cd "$root/Game" || exit 1
"$game" >> "$dir/launcher.log" 2>&1
status=$?
echo "launcher: game exited with status $status at $(date -u +%Y-%m-%dT%H:%M:%SZ)" >> "$dir/launcher.log"
"$game" --seal-probe "$dir" "$status" >> "$dir/launcher.log" 2>&1
echo "Session saved in probe-logs/$session (game exit status $status). You can close this window."
