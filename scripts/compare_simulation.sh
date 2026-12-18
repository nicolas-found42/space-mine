#!/bin/sh
# Use the same harness for both builds, including revisions that predate it.
set -eu
cd "$(dirname "$0")/.."
base=$(git rev-parse --verify --end-of-options "${1:-origin/main}^{commit}")
scratch=$(mktemp -d "${TMPDIR:-/tmp}/far-claim-simulation.XXXXXXXX")
trap 'rm -rf "$scratch"' EXIT
project=tests/FarClaim.Performance
git archive "$base" Directory.Build.props src/FarClaim.Core > "$scratch/base.tar"
tar -xf "$scratch/base.tar" -C "$scratch"
mkdir -p "$scratch/$project"
cp "$project"/*.cs "$project"/*.csproj "$scratch/$project/"

for tree in "$scratch" .; do
    dotnet build "$tree/$project" -c Release
done
run_benchmark() {
    echo "$1"
    dotnet "$2/$project/bin/Release/net10.0/FarClaim.Performance.dll" > "$3"
    cat "$3"
    grep '^Digest ' "$3" > "$3.digests"
}
run_benchmark "$base" "$scratch" "$scratch/base"
run_benchmark "Working tree" . "$scratch/current"
if ! diff -u "$scratch/base.digests" "$scratch/current.digests"; then
    echo "Simulation digests differ from $base" >&2
    exit 1
fi
echo "Simulation digests match $base"
