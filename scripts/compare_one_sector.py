"""Compare full ticks against a single-sector build of the pre-expansion simulation."""
import re
import shutil
import statistics
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = Path("tests/FarClaim.Performance")
BASE = "878fa75"


def isolate(base):
    # Only change the catalog and initial state. Leave Step and all its systems intact.
    core = base / "src/FarClaim.Core"
    path = core / "Catalog.cs"
    source = path.read_text()
    source = source[:source.index('        new("Glass Orchard"')] + source[source.index('    ];', source.index('        new("Glass Orchard"')):]
    start = source.index("    [", source.index("[] Lanes ="))
    source = source[:start] + "    [];" + source[source.index("    ];", start) + 6:]
    path.write_text(source.replace("SectorCount = 12;", "SectorCount = 1;"))
    # The original setup rejects every count at compile time with a one-sector catalog.
    path = core / "Expedition.cs"
    path.write_text(path.read_text().replace("systems is < 9 or > Catalog.SectorCount", "systems != 1"))
    path = core / "Campaign.cs"
    source = path.read_text()
    source = source[:source.index("        game.Establish(new(8)")] + source[source.index("        var flagship = game.NewShip"):]
    source = source[:source.index("        game.SeedFleet(")] + source[source.index("        game.InitializeTelemetry();"):]
    path.write_text(source)
    path = core / "SimulationLoad.cs"
    source = path.read_text()
    path.write_text(source[:source.index("        for (var i = 1; i < Catalog.SectorCount")] + source[source.index("        return game;"):])


def measure(tree, sectors, ships):
    dll = tree / PROJECT / "bin/Release/net10.0/FarClaim.Performance.dll"
    args = ["dotnet", dll, "--combined"]
    if ships == 250:
        args.append("--local-only")
    output = subprocess.check_output(args, text=True)
    if f"World {sectors} sectors, {ships} ships" not in output:
        raise RuntimeError(output)
    times = [float(x) for x in re.findall(r"Run \d+ ([\d.]+) ms", output)]
    early = [float(x) for x in re.findall(r"Early \d+ ([\d.]+) ms", output)]
    if len(times) != 9 or len(early) != 9:
        raise RuntimeError(output)
    print(next(line for line in output.splitlines() if line.startswith("All (")),
          "median allocated", statistics.median(int(x) for x in re.findall(r"(\d+) B", output)), "B")
    return early, times, re.search(r"Digest (\w+)", output)[1]


def main():
    with tempfile.TemporaryDirectory() as directory:
        base = Path(directory)
        archive = subprocess.check_output(["git", "archive", BASE, "Directory.Build.props", "src/FarClaim.Core"], cwd=ROOT)
        subprocess.run(["tar", "-xf", "-", "-C", base], input=archive, check=True)
        (base / PROJECT).mkdir(parents=True)
        for path in (ROOT / PROJECT).glob("*.cs*"):
            shutil.copy(path, base / PROJECT)
        isolate(base)
        for tree in (base, ROOT):
            subprocess.run(["dotnet", "build", tree / PROJECT, "-c", "Release"], check=True)
        builds = [(base, 1, 250), (ROOT, 100, 320), (ROOT, 100, 250)]
        samples = {(n, ships): [] for _, n, ships in builds}
        initial = {k: [] for k in samples}
        digests = {}
        for pair in range(6):
            ordered = builds[pair % 3:] + builds[:pair % 3]
            for tree, count, ships in ordered[::1 if pair < 3 else -1]:
                early, times, digest = measure(tree, count, ships)
                key = count, ships
                if digests.setdefault(key, digest) != digest:
                    raise RuntimeError(f"Unstable digest for {key}")
                initial[key].extend(early)
                samples[key].append(times)
                print(f"Pair {pair+1}, {count} sectors, {ships} ships, ms {times}", flush=True)
        for key, values in initial.items():
            print(f"After 10 warmups {key}: {statistics.median(values):.3f} ms, digest {digests[key]}")
        medians = {k: statistics.median(t for batch in batches for t in batch) for k, batches in samples.items()}
        old = medians[1, 250]
        passed = True
        for ships in [250, 320]:
            new = medians[100, ships]
            ratios = [statistics.median(a) / statistics.median(b)
                      for a, b in zip(samples[1, 250], samples[100, ships])]
            passed &= old >= 4 * new and statistics.median(ratios) >= 4
            print(f"1320 ticks, {ships} candidate ships, pooled medians {old:.3f} ms vs {new:.3f} ms, {old/new:.3f}x, pairs {[round(r, 3) for r in ratios]}")
        if not passed:
            raise SystemExit("Below 4x")


if __name__ == "__main__":
    main()
