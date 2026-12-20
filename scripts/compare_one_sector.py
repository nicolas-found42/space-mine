"""Compare full ticks against a single-sector build of the pre-expansion simulation."""
import argparse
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


def measure(tree, sectors, ships, cold_only):
    dll = tree / PROJECT / "bin/Release/net10.0/FarClaim.Performance.dll"
    args = ["dotnet", dll, "--cold" if cold_only else "--combined"]
    if ships == 250:
        args.append("--local-only")
    output = subprocess.check_output(args, text=True)
    if f"World {sectors} sectors, {ships} ships" not in output:
        raise RuntimeError(output)
    first = [float(x) for x in re.findall(r"First ([\d.]+) ms", output)]
    times = [float(x) for x in re.findall(r"Run \d+ ([\d.]+) ms", output)]
    early = [float(x) for x in re.findall(r"Early \d+ ([\d.]+) ms", output)]
    if len(first) != 1 or (len(early), len(times)) != ((0, 1) if cold_only else (9, 9)):
        raise RuntimeError(output)
    print(next(line for line in output.splitlines() if line.startswith("All (")),
          "median allocated", statistics.median(int(x) for x in re.findall(r"(\d+) B", output)), "B")
    windows = {"First": first}
    if not cold_only:
        windows.update(Early=early, Warm=times)
    return windows, re.search(r"Digest (\w+)", output)[1]


def passes(window, samples):
    control = samples[1, 250]
    old = statistics.median(t for batch in control for t in batch)
    passed = True
    for ships in (250, 320):
        candidate = samples[100, ships]
        new = statistics.median(t for batch in candidate for t in batch)
        ratios = [statistics.median(a) / statistics.median(b) for a, b in zip(control, candidate)]
        print(f"{window}, {ships} ships, pooled medians {old:.3f} ms vs {new:.3f} ms, "
              f"{old/new:.3f}x, paired median {statistics.median(ratios):.3f}x, "
              f"pairs {[round(r, 3) for r in ratios]}")
        passed &= old >= 4 * new and statistics.median(ratios) >= 4
    return passed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cold", action="store_true", help="Run only the first 1,320 ticks of each fresh process")
    options = parser.parse_args()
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
        samples = {}
        digests = {}
        for pair in range(6):
            ordered = builds[pair % 3:] + builds[:pair % 3]
            for tree, count, ships in ordered[::1 if pair < 3 else -1]:
                windows, digest = measure(tree, count, ships, options.cold)
                key = count, ships
                if digests.setdefault(key, digest) != digest:
                    raise RuntimeError(f"Unstable digest for {key}")
                for name, times in windows.items():
                    samples.setdefault(name, {}).setdefault(key, []).append(times)
                print(f"Pair {pair+1}, {count} sectors, {ships} ships, ms {windows}", flush=True)
        for key, digest in digests.items():
            print(f"{key} digest {digest}")
        failed = [name for name, values in samples.items() if not passes(name, values)]
        if failed:
            raise SystemExit("Below 4x: " + ", ".join(failed))


if __name__ == "__main__":
    main()
