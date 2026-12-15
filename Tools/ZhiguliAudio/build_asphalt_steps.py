"""Extract CC0 footsteps from Ryding, Fotsteg på asfalt.wav (FFmpeg, NumPy, SciPy).
https://freesound.org/people/Ryding/sounds/94343/
https://cdn.freesound.org/previews/94/94343_981397-hq.mp3
https://creativecommons.org/publicdomain/zero/1.0/
"""
from pathlib import Path
import subprocess
import numpy as np
from scipy.io.wavfile import write
from scipy.signal import butter, sosfilt

ROOT = Path(__file__).resolve().parents[2]
BANK = ROOT / "Assets/Driving/Audio/Resources/AsphaltSteps"
SOURCE = ROOT / "AudioSources/Ryding_94343.mp3"
RATE = 48000
# Low-mid impact peaks in centiseconds, excluding the noisy middle and end.
PEAKS = (87, 372, 428, 539, 594, 650, 706, 1538, 1593, 1648, 1758, 1814)


def extract(audio, peak):
    # Find the leading edge after approximating the in-game low-pass filter.
    window = audio[(peak - 12) * 480:(peak + 3) * 480]
    low = sosfilt(butter(2, 850, fs=RATE, output="sos"), window)
    energy = np.mean(low.reshape(-1, 240) ** 2, axis=1)
    onset = np.argmax(energy >= energy.max() * .16)
    start = (peak - 12) * 480 + (onset - 2) * 240
    clip = audio[start:(peak + 26) * 480].copy()
    clip[:240] *= np.linspace(0, 1, 240)
    clip[-3360:] *= np.linspace(1, 0, 3360) ** 2
    clip *= min(.68 / np.max(abs(clip)), .066 / clip.std())
    return np.round(clip * 32767).astype('<i2')


if __name__ == "__main__":
    raw = subprocess.check_output(["ffmpeg", "-v", "error", "-i", str(SOURCE),
                                   "-ar", str(RATE), "-ac", "1", "-f", "f32le", "-"])
    audio = sosfilt(butter(2, [70, 1750], fs=RATE, btype="bandpass", output="sos"),
                    np.frombuffer(raw, "<f4"))
    BANK.mkdir(parents=True, exist_ok=True)
    preview = []
    for i, peak in enumerate(PEAKS, 1):
        step = extract(audio, peak)
        write(BANK / f"Asphalt{i:02}.wav", RATE, step)
        preview.append(np.pad(step, (0, RATE // 2 - len(step))))
    write(ROOT / "AudioSources/AsphaltPreview.wav", RATE, np.concatenate(preview))
