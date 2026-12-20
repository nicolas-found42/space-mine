#!/bin/bash
# Build on an Apple Silicon Mac. Give the participant only the zip.
set -euo pipefail
cd "$(dirname "$0")/.."
archive=${1:?Pass an absolute output zip path}
[[ $archive = /*.zip && ! -e $archive ]] || { echo "Choose a new absolute .zip path." >&2; exit 1; }
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
folder="$stage/Far Claim"
runtime="$folder/Game"
dotnet publish src/FarClaim.Desktop -c Release -r osx-arm64 --self-contained true \
    -p:FarClaimPlaytest=true -p:PublishReadyToRun=true -p:DebugType=None -o "$runtime"
# Both the window and accessibility bridges load SDL from this relative path.
mkdir -p "$runtime/runtimes/osx/native"
ln -s ../../../libSDL2-2.0.0.dylib "$runtime/runtimes/osx/native/libSDL2-2.0.0.dylib"
cat > "$folder/Play Far Claim.command" <<'LAUNCH'
#!/bin/bash
set -e
cd "$(dirname "$0")/Game"
mkdir -p "Playtest Progress"
exec ./FarClaim.Desktop
LAUNCH
chmod +x "$folder/Play Far Claim.command"
cat > "$folder/Start Here.txt" <<'START'
Far Claim for Apple Silicon Mac

Extract the whole folder to a place where you can save files.
Connect your controller before opening Play Far Claim.command.
Start a new campaign and play as you normally would.
To resume, open the same launcher in the same folder.
START
ditto -c -k --keepParent "$folder" "$stage/build.zip"
ditto -x -k "$stage/build.zip" "$stage/check"
copy="$stage/check/Far Claim"
bash -n "$copy/Play Far Claim.command"
test -x "$copy/Play Far Claim.command"
test -x "$copy/Game/FarClaim.Desktop"
test -f "$copy/Game/runtimes/osx/native/libSDL2-2.0.0.dylib"
test ! -e "$copy/Game/Playtest Progress"
cmp "$runtime/FarClaim.Desktop.dll" "$copy/Game/FarClaim.Desktop.dll"
mv -n "$stage/build.zip" "$archive"
git rev-parse HEAD
shasum -a 256 "$archive" "$copy/Game/"FarClaim.{Desktop,Desktop.dll,Core.dll}
