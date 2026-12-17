"""Render the Wake plate from seeded turbulence. Requires only Python and NumPy (included in Blender)."""
import argparse
import struct
import sys
import zlib
from pathlib import Path

import numpy as np


def lattice(x, y, seed):
    """Interpolate unit-gradient lattice samples on a periodic 256-cell square."""
    angles = np.random.default_rng(seed).uniform(0, np.pi * 2, (256, 256)).astype("f")
    gx, gy = np.cos(angles), np.sin(angles)
    ix, iy = np.floor(x).astype("i"), np.floor(y).astype("i")
    u, v = x - ix.astype("f"), y - iy.astype("f")

    def sample(i, j):
        index = ((iy + j) & 255, (ix + i) & 255)
        return gx[index] * (u-i) + gy[index] * (v-j)

    def mix(a, b, t):
        return a + (b-a) * t*t*t * (10 + t * (6*t - 15))
    return mix(mix(sample(0, 0), sample(1, 0), u), mix(sample(0, 1), sample(1, 1), u), v)


def cloud(x, y, seed, count=7):
    density = 0
    for i in range(count):
        density += lattice(x, y, seed + i) * .54**i
        x, y = 1.63*x - 1.22*y + 7, 1.22*x + 1.63*y + 11
    return density


def curtain(x, y):
    dx = cloud(2*x, 2*y, 7)
    dy = cloud(2*x+dx, 2*y, 48)
    w = x + .25*dx
    h = y + .27*dy
    filament = cloud(5*w, 5*h, 23, 8)
    grit = cloud(16*w, 16*h, 99)
    dust = .28*dx + .34*dy + .18*filament + .045*grit
    wall = abs(.67*y + .36*x + dust) - .69
    gas = .25 + .38*dy + .6*filament + .16*grit
    density = np.exp(1.52 * gas)
    edge = np.exp(-abs(wall)*12) + .65*np.exp(-abs(wall)*3)
    rim = np.exp(-abs(wall)*83) * np.maximum(.8 + 1.3*dx, .1)
    light = (edge + .94*rim) * density
    blue = np.clip(.42 + .41*dx - .78*x - wall*2.2, 0, 1)
    haze = .42 * np.exp(-abs(wall+.18)*5) * np.exp(gas)
    return np.stack([
        2 + haze*17 + light*(59 - 45*blue),
        5 + haze*41 + light*(25 + 8*blue),
        11 + haze*72 + light*(12 + 33*blue)], axis=-1)


def chunk(key, data):
    return struct.pack(">I", len(data)) + key + data + struct.pack(">I", zlib.crc32(key + data))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--preview", action="store_true")
    parser.add_argument("--output", type=Path, help="Directory for the resulting PNG.")
    passed = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    # Blender also supports the original invocation with no script arguments.
    args = parser.parse_args([] if "-P" in passed or "--python" in passed else passed)
    preview = args.preview
    width = 960 if preview else 2304
    height = width // 2
    y, x = np.mgrid[0:height, 0:width].astype("f") / height * 2
    rgb = curtain(x - 2, y - 1)
    rng = np.random.default_rng(981)
    for _ in range(width * 4):
        x, y = rng.integers(12, width-12), rng.integers(12, height-12)
        power = rng.random()**5
        tone = np.array([1, .83, .65] if rng.random() < .4 else [.71, .85, 1])
        rgb[y, x] += tone * (64 + 190 * power)
        if power > .74:
            axis = np.arange(-10, 11, dtype="f")
            d2 = axis[:, None]**2 + axis[None, :]**2
            rgb[y-10:y+11, x-10:x+11] += tone * (power**8 * 125 / (1+d2))[:, :, None]
    pixels = np.clip(255 * np.tanh(rgb/255), 0, 255).astype("uint8")
    header = struct.pack(">2I5B", width, height, 8, 2, 0, 0, 0)
    data = zlib.compress(b"".join(b"\0" + row.tobytes() for row in pixels))
    folder = args.output or Path(__file__).resolve().parents[1] / (".afk/ui" if preview else "src/FarClaim.Desktop/Assets")
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "Wake.png").write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) +
                                     chunk(b"IDAT", data) + chunk(b"IEND", b""))
