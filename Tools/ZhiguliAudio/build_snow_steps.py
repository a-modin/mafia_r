"""Extract short CC0 snow steps for the hero. Requires FFmpeg; run from any directory."""
from array import array
import hashlib
import json
import math
from pathlib import Path
import subprocess
import wave

ROOT = Path(__file__).resolve().parents[2]
SOURCES = ROOT / "AudioSources/SnowFootsteps_Auditions"
BANK = ROOT / "Assets/Driving/Audio/Resources/SnowFootsteps"
TAKES = {
    "Loose": ("04_*.mp3", [5.74, 11.65, 22.70, 26.79, 29.02, 29.90], .45),
    "Packed": ("03_*.mp3", [12.69, 14.77, 15.98, 16.84, 17.52, 18.24], .38),
}

if __name__ == "__main__":
    originals = json.loads((SOURCES / "Sources_and_Licenses/manifest.json").read_text())
    manifest = []
    for band, (pattern, peaks, duration) in TAKES.items():
        source = next(SOURCES.glob(pattern))
        details = next(row for row in originals if row["file"] == source.name)
        destination = BANK / band
        destination.mkdir(parents=True, exist_ok=True)
        for index, peak in enumerate(peaks, 1):
            start = peak - .12
            output = destination / f"Snow{band}{index:02}.wav"
            subprocess.run([
                "ffmpeg", "-nostdin", "-v", "error", "-y", "-i", str(source),
                "-ac", "1", "-ar", "48000", "-af",
                f"atrim=start={start:.3f}:duration={duration},asetpts=PTS-STARTPTS,"
                "highpass=f=75,afade=t=in:d=0.005,"
                f"afade=t=out:st={duration-.06:.3f}:d=0.06",
                "-c:a", "pcm_s16le", str(output),
            ], check=True)
            with wave.open(str(output)) as audio:
                data = array("h", audio.readframes(audio.getnframes()))
            envelope = [math.sqrt(sum(value * value for value in data[i:i+480]) / len(data[i:i+480]))
                        for i in range(0, len(data), 480)]
            onset = next(i for i, energy in enumerate(envelope) if energy >= max(envelope) * .2)
            trim = max(0, onset - 1) * 480
            data = data[trim:]
            # Remove leading room tone so the foot plant sounds immediately.
            for i in range(min(240, len(data))):
                data[i] = round(data[i] * i / 240)
            maximum = max(abs(sample) for sample in data)
            if not maximum:
                raise ValueError(f"Silent step: {output}")
            data = array("h", (round(sample * 16422 / maximum) for sample in data))
            with wave.open(str(output), "wb") as audio:
                audio.setparams((1, 2, 48000, 0, "NONE", "not compressed"))
                audio.writeframes(data.tobytes())
            manifest.append(dict(file=str(output.relative_to(ROOT)), source=details["source"],
                                 license=details["license"], start_seconds=round(start + trim / 48000, 3),
                                 duration_seconds=len(data) / 48000,
                                 sha256=hashlib.sha256(output.read_bytes()).hexdigest()))
            print(output.relative_to(ROOT))
    (SOURCES / "game-bank.json").write_text(json.dumps(manifest, indent=2) + "\n")
