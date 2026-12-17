#!/bin/sh
# Run the campaign matrix and hidden DesktopGL probes in an isolated directory.
# Requires the .NET 10 SDK, Python 3 and a working DesktopGL session.
set -eu
cd "$(dirname "$0")/.."
out=$(mktemp -d "${TMPDIR:-/tmp}/far-claim-check.XXXXXXXX")
echo "Evidence directory: $out"
export ALSOFT_DRIVERS=null
core=tests/FarClaim.Scenarios/bin/Release/net10.0/FarClaim.Scenarios.dll
desktop=src/FarClaim.Desktop/bin/Release/net10.0/FarClaim.Desktop.dll
run() {
    report=$out/$1.log
    shift
    if "$@" >"$report" 2>&1; then
        tail -n 2 "$report"
    else
        cat "$report" >&2
        exit 1
    fi
}
run build dotnet build -c Release -m:1
run scenarios dotnet "$core"
run assets python3 scripts/art_workbench.py --verify --output src/FarClaim.Desktop/Assets
run matrix dotnet "$core" --matrix "$out/routes"
check_routes() {
    for seed in 41702 41703 41704; do
        # Each replay writes only to its own route directory and report.
        run "replay-$seed-production" dotnet "$desktop" --playtest "$out/routes/$seed-production" &
        production=$!
        run "replay-$seed-trade" dotnet "$desktop" --playtest "$out/routes/$seed-trade" &
        trade=$!
        failed=0
        wait "$production" || failed=1
        wait "$trade" || failed=1
        test "$failed" = 0 || exit 1
    done
}
check_interface() {
    for path in opening opening-award; do
        run "$path" dotnet "$core" --record "$out/$path" "--$path"
        run "$path-ui" dotnet "$desktop" --opening-ui "$out/$path"
    done
    run expedition env FAR_CLAIM_EXPEDITION_CAPTURE=1 dotnet "$desktop" --capture "$out/expedition"
    run audio dotnet "$desktop" --audio-probe
    for path in shader post; do
        run "bloom-$path" env FAR_CLAIM_BLOOM="$path" FAR_CLAIM_BLOOM_PROBE=1 dotnet "$desktop" --capture "$out/bloom-$path"
    done
    run desktop dotnet "$desktop" --capture "$out/desktop" &
    wide=$!
    run compact env FAR_CLAIM_COMPACT_CAPTURE=1 FAR_CLAIM_REDUCED_CAPTURE=1 dotnet "$desktop" --capture "$out/compact" &
    compact=$!
    failed=0
    wait "$wide" || failed=1
    wait "$compact" || failed=1
    test "$failed" = 0 || exit 1
}

check_routes &
routes=$!
check_interface &
interface=$!
result=0
wait "$routes" || result=1
wait "$interface" || result=1
test "$result" = 0 || exit 1
echo "Passed. Logs, replays, route measurements and captures are in $out"
