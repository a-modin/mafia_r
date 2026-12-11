"""Install or restore the temporary Car Smash demo audition bank (FFmpeg required)."""

import argparse
from array import array
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import wave

ROOT = Path(__file__).resolve().parents[2]
AUDITION = ROOT / "AudioSources/CarSmash_Demo"
BANK = ROOT / "Assets/Driving/Audio/Resources/VAZ2107Impacts"
BACKUP = AUDITION / "OriginalImpactBank"
# Seconds in the official demo. Keep the impact onset and a short decay.
TAKES = {
    "Light": [(13.695, .48), (20.235, .48), (22.115, .55)],
    "Heavy": [(1.695, .96), (6.875, .96), (8.550, .90)],
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--restore", action="store_true")
    args = parser.parse_args()
    manifest = []
    # Render everything before changing the active bank.
    with tempfile.TemporaryDirectory() as temporary:
        pending = []
        for band, takes in TAKES.items():
            for index, (start, duration) in enumerate(takes, 1):
                relative = Path(band) / f"Impact{band}{index:02}.wav"
                destination = BANK / relative
                backup = BACKUP / relative
                if args.restore:
                    if not backup.is_file():
                        raise FileNotFoundError(backup)
                    pending.append((backup, destination))
                    continue
                output = Path(temporary) / relative.name
                subprocess.run([
                    "ffmpeg", "-nostdin", "-v", "error", "-y",
                    "-i", str(AUDITION / "CarSmash_Official_Demo.mp3"),
                    "-ac", "1", "-ar", "48000",
                    "-af", f"atrim=start={start}:duration={duration},asetpts=PTS-STARTPTS,"
                    "highpass=f=45,afade=t=in:d=0.002,"
                    f"afade=t=out:st={duration - .065:.6f}:d=0.065",
                    "-c:a", "pcm_s16le", str(output),
                ], check=True)
                with wave.open(str(output), "rb") as stream:
                    samples = array("h", stream.readframes(stream.getnframes()))
                peak = max(abs(sample) for sample in samples)
                if peak == 0:
                    raise ValueError(f"Silent demo excerpt: {relative}")
                target = 10 ** ((-5 if band == "Light" else -2) / 20) * 32767
                samples = array("h", (round(sample * target / peak) for sample in samples))
                with wave.open(str(output), "wb") as stream:
                    stream.setparams((1, 2, 48000, 0, "NONE", "not compressed"))
                    stream.writeframes(samples.tobytes())
                if not backup.exists():
                    backup.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(destination, backup)
                pending.append((output, destination))
                manifest.append(dict(file=str(relative), start_seconds=start, duration_seconds=duration,
                                     sha256=hashlib.sha256(output.read_bytes()).hexdigest()))
        for source, destination in pending:
            shutil.copyfile(source, destination)
            print(destination.relative_to(ROOT))
    (AUDITION / "active-bank.json").write_text(json.dumps({
        "mode": "original-restored" if args.restore else "temporary-demo-evaluation",
        "source": "https://soundcloud.com/cinetools/st017-car-smash-sfx-library-by-sfxtools",
        "note": "Demo excerpts, not CC0. Local audition only; no production license acquired.",
        "takes": manifest,
    }, indent=2) + "\n")


if __name__ == "__main__":
    main()
