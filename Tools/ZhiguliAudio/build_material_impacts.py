"""Bake mono impact and damage cues from local CC0 recordings with FFmpeg."""
from array import array
from pathlib import Path
import wave

from build_impacts import CRUNCH, RATE, render_layer

ROOT = Path(__file__).resolve().parents[2]
BANK = ROOT / "Assets/Driving/Audio/Resources/VAZ2107Impacts"
SRC = ROOT / "AudioSources"
AUDITIONS = SRC / "CollisionAuditions_2026-12-11"
CABIN = SRC / "RealCarCrash_PauliusI/02_CarCrash_Interior_Mono.mp3"
OUTSIDE = SRC / "RealCarCrash_PauliusI/01_CarCrash_Exterior_Mono.mp3"
GLASS = next(AUDITIONS.glob("01_*/*592388.mp3"))
BRICK = next(AUDITIONS.glob("03_*/*232396.mp3"))
FOLD = SRC / CRUNCH


def layer(path, start, length, pitch, gain, delay, low, high):
    return render_layer(path.parent, path.name, start, length, pitch, gain, delay,
                        min(.085, length / pitch * .35), high, highpass=low)


def bake(name, take, peak, *layers):
    mix = [0.] * max(offset + len(samples) for samples, _, offset in layers)
    for samples, gain, offset in layers:
        scale = gain / max(map(abs, samples))
        for i, value in enumerate(samples, offset):
            mix[i] += value * scale
    scale = 32767 * peak / max(map(abs, mix))
    path = BANK / name / f"{name.replace('/', '')}{take:02}.wav"
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as clip:
        clip.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        clip.writeframes(array("h", (round(x * scale) for x in mix)).tobytes())


def build():
    for i, pitch in enumerate((1., .91, 1.09), 1):
        # A single short fracture, without another copy of the headlight shards.
        bake("Windshield", i, .78,
             layer(GLASS, .006, .275, .9*pitch, 1, .087, 850, 7400),
             layer(GLASS, .35*i, .18, .98/pitch, .19, .202, 1650, 6500))
        bake("Hood", i, .72,
             layer(FOLD, .15, .28, 1.07*pitch, 1, .093, 320, 5100),
             layer(FOLD, .176, .22, .82/pitch, .48, .168, 410, 3800))
        for band in ("Light", "Heavy"):
            heavy = band == "Heavy"
            p = pitch * (1 if heavy else 1.28)
            peak = .76 if heavy else .52
            thud = layer(CABIN, 3.625, .32 if heavy else .19, p, 1, 0, 52, 390)
            panel = layer(FOLD, .151, .35 if heavy else .18, 1.07/pitch,
                          .45 if heavy else .28, .021, 460, 5100)
            bake("Car"+band, i, peak, thud, panel,
                 layer(OUTSIDE, 3.64, .44 if heavy else .19, p, .62, 0, 230, 4200))
            bake("Wall"+band, i, peak, thud, panel,
                 layer(BRICK, .047, .42 if heavy else .2, .9*p, .84, .004, 155, 5800))
            bake("Tree"+band, i, peak, thud,
                 layer(CABIN, 3.628, .21, .78/pitch, .55, .012, 260, 1650),
                 layer(FOLD, .154, .22 if heavy else .13, .87*p, .39, .026, 680, 3600))


if __name__ == "__main__":
    build()
