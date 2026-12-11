"""Render the VAZ-2107 impact bank from the three CC0 source files (requires FFmpeg)."""

import argparse
from array import array
from pathlib import Path
import subprocess
import wave

RATE = 48000
BODY = "Freesound_798843_CarBody.mp3"
RATTLE = "Freesound_741355_MetalRattle.mp3"
CRUNCH = "Freesound_816671_MetalCrunch.mp3"

# Each layer has a source offset, source duration, pitch ratio, relative gain,
# mix offset, fade-out duration, and low-pass frequency.
TAKES = {
    "Light": [
        [(BODY, 9.446, .31, .96, 1, 0, .09, 4500),
         (RATTLE, .632, .19, .91, .095, .053, .06, 4800)],
        [(BODY, 11.226, .30, 1.02, 1, 0, .095, 5500),
         (RATTLE, 1.10, .16, 1.03, .09, .066, .07, 5000)],
        [(BODY, 12.521, .30, .94, 1, 0, .09, 5000),
         (RATTLE, .578, .20, .94, .085, .058, .07, 4600)],
    ],
    "Heavy": [
        [(BODY, 15.430, .55, .89, 1, 0, .13, 7000),
         (CRUNCH, .157, .24, .79, .38, .018, .07, 5100),
         (RATTLE, .604, .33, .89, .14, .092, .11, 4900)],
        [(BODY, 17.635, .53, .94, 1, 0, .14, 7400),
         (CRUNCH, .157, .26, .85, .32, .032, .085, 6000),
         (RATTLE, 1.10, .26, .87, .12, .129, .10, 4750)],
        [(BODY, 20.185, .65, .92, 1, 0, .15, 8000),
         (CRUNCH, .159, .22, .74, .42, .016, .07, 5600),
         (RATTLE, .578, .30, .96, .12, .108, .11, 5200)],
    ],
}


def render_layer(source_dir, source, start, duration, pitch, gain, delay, fade, cutoff, *, highpass=62):
    pitch_rate = round(RATE * pitch)
    filters = (
        f"aresample={RATE},asetrate={pitch_rate},aresample={RATE},"
        f"highpass=f={highpass},lowpass=f={cutoff},"
        "afade=t=in:d=0.003,"
        f"afade=t=out:st={duration / pitch - fade:.6f}:d={fade}"
    )
    data = subprocess.check_output([
        "ffmpeg", "-nostdin", "-v", "error", "-i", str(source_dir / source),
        "-ss", f"{start:.3f}", "-t", f"{duration:.3f}",
        "-ac", "1", "-ar", str(RATE), "-f", "wav", "-",
    ])
    rendered = subprocess.check_output([
        "ffmpeg", "-v", "error", "-i", "pipe:0", "-af", filters,
        "-f", "f32le", "pipe:1",
    ], input=data)
    samples = array("f")
    samples.frombytes(rendered)
    if not samples or not max(map(abs, samples)):
        raise ValueError(f"Silent layer from {source} at {start:.3f}s")
    return samples, gain, round(delay * RATE)


def render_bank(source_dir, destination):
    for band, takes in TAKES.items():
        folder = destination / band
        folder.mkdir(parents=True, exist_ok=True)
        for index, recipe in enumerate(takes, start=1):
            layers = [render_layer(source_dir, *layer) for layer in recipe]
            mix = [0.] * max(offset + len(samples) for samples, _, offset in layers)
            for samples, gain, offset in layers:
                for i, sample in enumerate(samples, offset):
                    mix[i] += sample * gain
            peak = .47 if band == "Light" else .84
            scale = 32767 * peak / max(map(abs, mix))
            pcm = array("h", (round(sample * scale) for sample in mix))
            with wave.open(str(folder / f"Impact{band}{index:02}.wav"), "wb") as output:
                output.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
                output.writeframes(pcm.tobytes())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source_dir", type=Path)
    parser.add_argument("output_dir", type=Path)
    args = parser.parse_args()
    render_bank(args.source_dir, args.output_dir)
