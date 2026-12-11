"""Render the three short headlight breaks from public HQ Freesound MP3 files."""
import argparse
from array import array
from pathlib import Path
import subprocess
import wave

# Freesound ID, start, duration, high-pass frequency.
TAKES = (
    (753899, 0, .280, 700),
    (757363, 0, .245, 760),
    (320167, .342, .290, 950),
)


def render_bank(sources, destination):
    destination.mkdir(parents=True, exist_ok=True)
    for index, (sound, start, duration, cutoff) in enumerate(TAKES, 1):
        filters = (f"atrim=start={start}:duration={duration},asetpts=PTS-STARTPTS,"
                   f"highpass=f={cutoff},lowpass=f=9500,"
                   "afade=t=in:d=0.001,"
                   f"afade=t=out:st={duration-.065:.3f}:d=0.065")
        raw = subprocess.check_output([
            "ffmpeg", "-nostdin", "-v", "error", "-i", str(sources / f"{sound}.mp3"),
            "-af", filters, "-ac", "1", "-ar", "48000", "-f", "f32le", "-",
        ])
        samples = array("f")
        samples.frombytes(raw)
        scale = .65 * 32767 / max(map(abs, samples))
        pcm = array("h", (round(sample * scale) for sample in samples))
        with wave.open(str(destination / f"HeadlightBreak{index:02}.wav"), "wb") as clip:
            clip.setparams((1, 2, 48000, 0, "NONE", "not compressed"))
            clip.writeframes(pcm.tobytes())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source_dir", type=Path)
    parser.add_argument("output_dir", type=Path)
    args = parser.parse_args()
    render_bank(args.source_dir, args.output_dir)
