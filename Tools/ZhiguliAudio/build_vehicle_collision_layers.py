"""Render metal and glass layers for VAZ-2107 car-to-car collisions."""

import argparse
from array import array
from pathlib import Path
import wave

from build_impacts import CRUNCH, RATE, render_layer


# Glass recipes start with an overlapping break, then space the smaller pieces
# farther apart as they fall. Each entry gives the take, delay, duration, pitch and peak.
TAKES = {
    "Light": [
        ((.160, .150, .93, .013), ((1, .029, .186, 1.05, .54), (3, .067, .146, 1.18, .29),
                                  (2, .126, .106, 1.27, .20), (1, .198, .106, 1.34, .12))),
        ((.169, .151, .98, .015), ((2, .025, .186, .94, .55), (1, .059, .138, 1.20, .30),
                                  (3, .111, .137, 1.30, .19), (2, .207, .110, 1.28, .10))),
        ((.153, .170, .88, .010), ((3, .027, .190, 1.02, .52), (2, .063, .144, 1.16, .32),
                                  (1, .119, .114, 1.26, .22), (3, .187, .103, 1.34, .13))),
    ],
    "Heavy": [
        ((.157, .265, .76, .011), ((2, .016, .217, .83, .72), (3, .039, .197, 1.09, .53),
                                  (1, .086, .172, 1.14, .42), (2, .150, .155, 1.27, .30),
                                  (3, .224, .139, 1.32, .22), (1, .328, .137, 1.45, .13))),
        ((.167, .284, .80, .014), ((3, .018, .222, .86, .72), (1, .041, .186, 1.04, .56),
                                  (2, .092, .168, 1.20, .38), (3, .158, .156, 1.21, .31),
                                  (1, .237, .142, 1.34, .20), (2, .316, .119, 1.37, .14))),
        ((.153, .244, .71, .010), ((1, .017, .225, .79, .71), (2, .036, .190, 1.10, .57),
                                  (3, .081, .183, 1.17, .43), (1, .159, .152, 1.23, .31),
                                  (2, .229, .148, 1.30, .23), (3, .318, .138, 1.42, .15))),
    ],
}


def normalized(samples):
    peak = max(map(abs, samples))
    return (x / peak for x in samples)


def render_bank(sources, headlights, destination):
    for band, takes in TAKES.items():
        folder = destination / band
        folder.mkdir(parents=True, exist_ok=True)
        for index, (metal, shards) in enumerate(takes, start=1):
            start, duration, pitch, delay = metal
            layers = [render_layer(sources, CRUNCH, start, duration, pitch, .60, delay, .057,
                                   4100 if band == "Heavy" else 3700)]
            for shard, (take, delay, duration, pitch, gain) in enumerate(shards):
                layers.append(render_layer(headlights, f"HeadlightBreak{take:02}.wav", .006,
                                           duration, pitch, gain, delay, .049, 9700,
                                           highpass=820 if shard < 2 else 1480))
            mix = [0.] * max(offset + len(samples) for samples, _, offset in layers)
            for samples, gain, offset in layers:
                for i, sample in enumerate(normalized(samples), offset):
                    mix[i] += sample * gain
            scale = min(1., .82 / max(map(abs, mix)))
            pcm = array("h", (round(sample * scale * 32767) for sample in mix))
            with wave.open(str(folder / f"CarBody{band}{index:02}.wav"), "wb") as clip:
                clip.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
                clip.writeframes(pcm.tobytes())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sources", type=Path)
    parser.add_argument("headlights", type=Path)
    parser.add_argument("output_dir", type=Path)
    args = parser.parse_args()
    render_bank(args.sources, args.headlights, args.output_dir)
