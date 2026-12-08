#!/usr/bin/env python3
"""Headless cinematic promo video composer for Far Claim.

Synthesizes a 48 kHz stereo sci-fi trailer soundtrack synced to the 5 live-captured
MonoGame DesktopGL gameplay scenes and encodes a 1440x900 30 fps H.264/AAC MP4.
"""

from __future__ import annotations

import argparse
import array
import math
import os
import subprocess
import sys
import wave
from pathlib import Path

SAMPLE_RATE = 48000
FPS = 30
TOTAL_FRAMES = 660
DURATION = TOTAL_FRAMES / FPS  # 22.0 s

# Scene cut timestamps in seconds (matching PromoCapture.cs frame boundaries)
SCENE_CUTS = [0.0, 3.5, 6.5, 12.5, 16.5, 20.0]


def synthesize_soundtrack(wav_path: Path) -> None:
    """Generate a cinematic D-minor sci-fi trailer soundtrack synced to scene cuts."""
    n_samples = int(SAMPLE_RATE * DURATION)
    left = array.array("h", [0] * n_samples)
    right = array.array("h", [0] * n_samples)

    # D-minor frequencies (Hz): D1, A1, D2, F2, A2, C3, D3, E3, F3, A3
    d1, a1, d2 = 36.71, 55.00, 73.42
    arp_notes = [146.83, 220.00, 261.63, 293.66, 349.23, 293.66, 220.00, 174.61]
    pad_chord = [146.83, 220.00, 261.63, 329.63, 349.23]  # Dm9

    two_pi = 2.0 * math.pi
    step_dur = 0.125  # 16th-note pulse at 120 BPM

    for i in range(n_samples):
        t = i / SAMPLE_RATE

        # Master envelope: crisp 0.25s attack, smooth 1.4s tail fade-out
        env = 1.0
        if t < 0.25:
            env = t / 0.25
        elif t > DURATION - 1.4:
            env = max(0.0, (DURATION - t) / 1.4) ** 1.6

        # 1. Deep sub-bass cinematic drone (detuned L/R)
        lfo = 0.5 + 0.5 * math.sin(two_pi * 0.22 * t)
        drone_l = 0.24 * math.sin(two_pi * d1 * t) + 0.12 * math.sin(two_pi * (d2 * 1.002) * t) * (0.6 + 0.4 * lfo)
        drone_r = 0.24 * math.sin(two_pi * (d1 * 0.999) * t) + 0.12 * math.sin(two_pi * (d2 * 0.998) * t) * (0.6 + 0.4 * lfo)

        # 2. Driving synth pulse (starts at Scene 2, intensifies during Scene 3 Battle)
        pulse_l = 0.0
        pulse_r = 0.0
        if 3.5 <= t < 16.5:
            intensity = 1.0 if 6.5 <= t < 12.5 else 0.55
            step_idx = int(t / step_dur)
            local = (t % step_dur) / step_dur
            pluck = math.exp(-local * 7.5)
            freq = arp_notes[step_idx % len(arp_notes)]
            bass_freq = d2 if (step_idx % 4 != 3) else a1 * 2.0
            osc_b = math.sin(two_pi * bass_freq * t) + 0.35 * math.sin(two_pi * bass_freq * 2.0 * t)
            osc_a = math.sin(two_pi * freq * t) + 0.25 * math.sin(two_pi * freq * 2.0 * t)
            pan = 0.5 + 0.35 * math.sin(step_idx * 0.9)
            sig = intensity * pluck * (0.20 * osc_b + 0.12 * osc_a)
            pulse_l = sig * (1.0 - pan * 0.5)
            pulse_r = sig * (0.5 + pan * 0.5)

        # 3. Trailer sub-drop BRAAAM hits at every scene cut
        hit = 0.0
        for cut in SCENE_CUTS:
            dt = t - cut
            if 0.0 <= dt < 1.1:
                decay = math.exp(-dt * 4.2)
                sweep = 115.0 * math.exp(-dt * 3.5) + 36.71
                braaam = math.sin(two_pi * sweep * dt) + 0.4 * math.sin(two_pi * (sweep * 1.5) * dt)
                hit += 0.34 * decay * braaam

        # 4. Ethereal Dm9 resolution pad in Scene 5 + Finale (16.5s - 22.0s)
        pad_l = 0.0
        pad_r = 0.0
        if t >= 16.2:
            swell = min(1.0, (t - 16.2) / 1.5)
            for idx, f in enumerate(pad_chord):
                det = 1.0 + (idx - 2) * 0.0018
                pad_l += 0.055 * swell * math.sin(two_pi * f * det * t)
                pad_r += 0.055 * swell * math.sin(two_pi * f / det * t)

        # Soft tanh saturation to keep peaks musical and clip-free
        sl = math.tanh((drone_l + pulse_l + hit + pad_l) * env * 1.15)
        sr = math.tanh((drone_r + pulse_r + hit + pad_r) * env * 1.15)
        left[i] = int(max(-32767, min(32767, sl * 28000)))
        right[i] = int(max(-32767, min(32767, sr * 28000)))

    with wave.open(str(wav_path), "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        interleaved = array.array("h", [0] * (n_samples * 2))
        interleaved[0::2] = left
        interleaved[1::2] = right
        wf.writeframes(interleaved.tobytes())


def build_filtergraph() -> str:
    filters = [
        "eq=contrast=1.05:saturation=1.12",
        "unsharp=3:3:0.35:3:3:0.0",
        "fade=t=in:st=0:d=0.35",
        f"fade=t=out:st={DURATION - 0.55:.2f}:d=0.55",
        "format=yuv420p",
    ]
    return ",".join(filters)


def main() -> int:
    parser = argparse.ArgumentParser(description="Compose Far Claim headless promo MP4.")
    parser.add_argument("--frames", required=True, help="Directory containing frame_0000.png .. frame_0659.png")
    parser.add_argument("--output", required=True, help="Output MP4 path")
    args = parser.parse_args()

    frames_dir = Path(args.frames).resolve()
    out_path = Path(args.output).resolve()
    out_path.parent.mkdir(parents=True, exist_ok=True)

    missing = [i for i in range(TOTAL_FRAMES) if not (frames_dir / f"frame_{i:04d}.png").exists()]
    if missing:
        print(
            f"ERROR: Missing {len(missing)}/{TOTAL_FRAMES} frames (first missing: frame_{missing[0]:04d}.png)",
            file=sys.stderr,
        )
        return 2

    wav_path = frames_dir / "promo_soundtrack.wav"
    synthesize_soundtrack(wav_path)

    vf = build_filtergraph()

    cmd = [
        "ffmpeg", "-y", "-hide_banner", "-loglevel", "error",
        "-framerate", str(FPS),
        "-i", str(frames_dir / "frame_%04d.png"),
        "-i", str(wav_path),
        "-vf", vf,
        "-af", "loudnorm=I=-14:TP=-1.5:LRA=11",
        "-c:v", "libx264", "-preset", "medium", "-crf", "17", "-pix_fmt", "yuv420p",
        "-c:a", "aac", "-b:a", "192k", "-ar", str(SAMPLE_RATE),
        "-movflags", "+faststart",
        "-shortest",
        str(out_path),
    ]
    res = subprocess.run(cmd, capture_output=True, text=True)
    if res.returncode != 0:
        print(res.stderr, file=sys.stderr)
        return res.returncode

    # Post-encode stream and audio-headroom verification.
    probe = subprocess.run(
        [
            "ffprobe", "-v", "error",
            "-show_entries", "format=duration,size:stream=codec_name,width,height,r_frame_rate,sample_rate,channels",
            "-of", "default=noprint_wrappers=1",
            str(out_path),
        ],
        capture_output=True, text=True,
    )
    if probe.returncode != 0:
        print(f"ERROR: ffprobe failed: {probe.stderr}", file=sys.stderr)
        return 3
    probe_text = probe.stdout
    for expected in ("codec_name=h264", "width=1440", "height=900", "r_frame_rate=30/1", "codec_name=aac", "sample_rate=48000", "channels=2"):
        if expected not in probe_text:
            print(f"ERROR: Encoded MP4 missing expected stream spec '{expected}':\n{probe_text}", file=sys.stderr)
            return 4

    vol = subprocess.run(
        ["ffmpeg", "-hide_banner", "-i", str(out_path), "-af", "volumedetect", "-f", "null", "-"],
        capture_output=True, text=True,
    )
    max_db = None
    for line in vol.stderr.splitlines():
        if "max_volume:" in line:
            try:
                max_db = float(line.split("max_volume:")[1].strip().split()[0])
            except (IndexError, ValueError):
                pass
    if max_db is None or max_db > -1.0:
        print(f"ERROR: Audio headroom check failed (max_volume={max_db} dB, expected <= -1.0 dB)", file=sys.stderr)
        return 5

    print(f"Promo MP4 verified: {out_path} ({out_path.stat().st_size:,} bytes, 660 frames, max_volume={max_db:.1f} dB)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
