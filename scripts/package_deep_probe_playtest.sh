#!/bin/bash
# Build a self-contained deep-probe playtest folder on an Apple Silicon Mac:
# the playtest build, a pre-seeded campaign, a read-only baseline of that campaign,
# the probe launcher and its docs. Build from a clean commit so the probe records the real revision.
#   scripts/package_deep_probe_playtest.sh /absolute/new/folder [seed]
set -euo pipefail
cd "$(dirname "$0")/.."
folder=${1:?Pass an absolute path for the new playtest folder}
seed=${2:-591}
[[ $folder = /* && ! -e $folder ]] || { echo "Choose a new absolute folder path." >&2; exit 1; }
[[ -z $(git status --porcelain) ]] || { echo "Commit or stash changes first: the build records the git revision." >&2; exit 1; }
template=scripts/deep-probe-playtest
runtime="$folder/Game"
progress="$runtime/Playtest Progress"

dotnet publish src/FarClaim.Desktop -c Release -r osx-arm64 --self-contained true \
    -p:FarClaimPlaytest=true -p:PublishReadyToRun=true -p:DebugType=None -o "$runtime"
# Both the window and accessibility bridges load SDL from this relative path.
mkdir -p "$runtime/runtimes/osx/native"
ln -s ../../../libSDL2-2.0.0.dylib "$runtime/runtimes/osx/native/libSDL2-2.0.0.dylib"

# Start the campaign through the game's own first-run path, then quit. No window takes focus.
SDL_MAC_BACKGROUND_APP=1 FAR_CLAIM_SEED_PLAYTEST="$seed" "$runtime/FarClaim.Desktop"
test -f "$progress/campaign.save.json"

mkdir -p "$folder/baseline" "$folder/probe-logs"
cp -p "$progress/"* "$folder/baseline/"
dotnet run --project tests/FarClaim.Scenarios -c Release -- --inspect-playtest-save "$folder/baseline/campaign.save.json" \
    > "$folder/baseline/start-state.json"
(cd "$folder/baseline" && shasum -a 256 -- * > SHA256SUMS)
chmod -R a-w "$folder/baseline"

cp "$template/Play Far Claim.command" "$template/PLAYTEST.md" "$template/PROBE_SCHEMA.md" "$folder/"
chmod +x "$folder/Play Far Claim.command"
revision=$(git rev-parse HEAD)
cat > "$folder/build.json" <<JSON
{
  "git_revision": "$revision",
  "seed": $seed,
  "packaged_utc": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "game_sha256": "$(shasum -a 256 "$runtime/FarClaim.Desktop" | cut -d' ' -f1)",
  "desktop_dll_sha256": "$(shasum -a 256 "$runtime/FarClaim.Desktop.dll" | cut -d' ' -f1)",
  "core_dll_sha256": "$(shasum -a 256 "$runtime/FarClaim.Core.dll" | cut -d' ' -f1)",
  "baseline_save_sha256": "$(shasum -a 256 "$folder/baseline/campaign.save.json" | cut -d' ' -f1)"
}
JSON

bash -n "$folder/Play Far Claim.command"
test -x "$runtime/FarClaim.Desktop"
test -f "$runtime/runtimes/osx/native/libSDL2-2.0.0.dylib"
cmp "$progress/campaign.save.json" "$folder/baseline/campaign.save.json"
test -z "$(ls -A "$folder/probe-logs")"
echo "$revision"
cat "$folder/baseline/start-state.json"
