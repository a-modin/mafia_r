"""Prepare both Ikarus pneumatic sounds from rabbydaw's Freesound 504865 (CC0)."""
import argparse
from pathlib import Path
import wave

import numpy as np

RATE = 48000


def clean(samples):
    # Fixed EQ keeps the decaying air jet intact without a moving spectral gate.
    n = round(1.52 * RATE)
    pad = RATE // 4
    x = np.pad(samples[:n + pad], (pad, 0))
    hz = np.fft.rfftfreq(len(x), 1 / RATE)
    gain = 1 / np.sqrt(1 + (265 / np.maximum(hz, 1))**8)
    # Narrow engine tones measured in the background after the air release.
    for centre, width in [(300, 11), (390, 14), (724, 19), (1203, 24), (4312, 45)]:
        gain *= 1 - .90 * np.exp(-.5 * ((hz - centre) / width)**2)
    # Round off the bright 8–11 kHz hiss and keep the body of the valve opening.
    gain *= 1 + .38 * np.exp(-.5 * ((hz - 670) / 370)**2)
    gain *= .20 + .80 / (1 + (hz / 3200)**3)
    y = np.fft.irfft(np.fft.rfft(x) * gain, n=len(x))[pad:pad + n]
    y[:240] *= np.linspace(0, 1, 240)
    tail = round(.82 * RATE)
    y[-tail:] *= np.cos(np.linspace(0, np.pi / 2, tail))**2
    return y * (.52 / np.max(np.abs(y)))


def short_release(long):
    y = long[:round(.47 * RATE)].copy()
    tail = round(.30 * RATE)
    y[-tail:] *= np.cos(np.linspace(0, np.pi / 2, tail))**2
    return y * 10**(-5 / 20)


def write(path, samples):
    with wave.open(str(path), 'wb') as w:
        w.setparams((1, 2, RATE, len(samples), 'NONE', 'not compressed'))
        w.writeframes(np.rint(samples * 32767).astype('<i2').tobytes())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('wav', type=Path)
    args = parser.parse_args()
    with wave.open(str(args.wav)) as w:
        if (w.getframerate(), w.getnchannels(), w.getsampwidth()) != (RATE, 1, 2) or w.getnframes() < RATE * 2:
            raise ValueError("Expected the complete preview decoded as 48 kHz mono PCM16")
        long = clean(np.frombuffer(w.readframes(w.getnframes()), '<i2') / 32768.)
    dest = Path(__file__).resolve().parents[2] / 'Assets/Driving/Audio/Ikarus'
    write(dest / 'Release.wav', long)
    write(dest / 'Puff.wav', short_release(long))


if __name__ == '__main__':
    main()
