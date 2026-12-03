"""Import an EngineAudioGenerator bank as phase-aligned mono PCM loops for Unity.

Run with Python and NumPy: python Tools/ZhiguliAudio/import_bank.py <bank folder>
"""
import json
import re
import argparse
import uuid
import wave
from pathlib import Path

import numpy as np


ROOT = Path(__file__).resolve().parents[2]


def meta(path, template):
    dest = Path(str(path) + ".meta")
    if not dest.exists():
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "mafia-r/" + path.relative_to(ROOT).as_posix()).hex
        dest.write_text(re.sub(r"(?m)^guid: .*", "guid: " + guid, template))
    return re.search(r"(?m)^guid: (\w+)", dest.read_text())[1]


def exhaust_pulses(signal, rpm, impulse, cylinders):
    """Reduce the fixed exhaust resonance that masks the firing order during a sweep."""
    spectrum = np.fft.rfft(signal)
    response = np.fft.rfft(impulse, len(signal))
    response /= np.abs(response).max()
    # Undo the colouring of the capture IR. Limit the inverse gain at its notches.
    inverse = response.conj() / (np.abs(response) ** 2 + .02 ** 2)
    firing_hz = rpm * cylinders / 120  # Each cylinder fires once per two revolutions.
    order = np.fft.rfftfreq(len(signal), 1 / 48000) / firing_hz
    body = 1 + 1.5 * np.exp(-((order - 1) / .48) ** 2)
    spectrum[0] = 0
    pulses = np.fft.irfft(spectrum * inverse * body, n=len(signal))
    # Keep the relative power of the original throttle positions.
    return pulses * (np.linalg.norm(signal.astype(float)) / np.linalg.norm(pulses))


def import_bank(source, impulse_path, vehicle):
    prefix, cylinders = {"Zhiguli": ("VAZ", 4), "W140": ("M120", 12)}[vehicle]
    dest = ROOT / "Assets/Driving/Audio" / vehicle
    manifest = json.loads((source / "EngineAudioBank.json").read_text())
    states = {(s["rpm"], s["load"]): s for s in manifest["states"]}
    rpms = sorted({rpm for rpm, _ in states})
    loads = sorted({load for _, load in states})
    if len(states) != len(rpms) * len(loads) or len(states) != len(manifest["states"]):
        raise ValueError("Incomplete or duplicated capture grid")
    dest.mkdir(parents=True, exist_ok=True)
    meta(dest, (ROOT / "Assets/Driving/Audio.meta").read_text())
    audio_meta = (dest.parent / "EnginePull.wav.meta").read_text().replace(
        "compressionFormat: 1", "compressionFormat: 0").replace("preloadAudioData: 0", "preloadAudioData: 1")
    profiles = {}
    clips = []
    recordings = []
    with wave.open(str(impulse_path), "rb") as wav:
        if wav.getnchannels() != 1 or wav.getsampwidth() != 2:
            raise ValueError("Expected the simulator's mono PCM16 exhaust impulse")
        # EngineAudioGenerator applies the IR sample-for-sample at its output rate.
        impulse = np.frombuffer(wav.readframes(wav.getnframes()), dtype="<i2")
        impulse = impulse[:np.flatnonzero(np.abs(impulse.astype(float)) > 100)[-1] + 1]
    for row, rpm in enumerate(rpms):
        for col, load in enumerate(loads):
            state = states[rpm, load]
            with wave.open(str(source / state["clip"]), "rb") as wav:
                assert (wav.getframerate(), wav.getnchannels(), wav.getsampwidth()) == (48000, 1, 2)
                signal = np.frombuffer(wav.readframes(wav.getnframes()), dtype="<i2")
            signal = exhaust_pulses(signal, rpm, impulse, cylinders)
            cycles = round(len(signal) * rpm / (48000 * 120))
            # Compare the average exhaust pulse train across complete engine cycles.
            count = 256
            phase = np.arange(cycles * count) * len(signal) / (cycles * count)
            profile = np.interp(phase, np.arange(len(signal)), signal).reshape(cycles, count).mean(axis=0)
            profile -= profile.mean()
            profile /= max(np.linalg.norm(profile), 1e-8)
            reference = profiles.get((row - 1, col), 0) + profiles.get((row, col - 1), 0)
            shift = 0
            if row or col:
                shift = int(np.argmax([np.dot(np.roll(profile, -k), reference) for k in range(count)]))
            profiles[row, col] = np.roll(profile, -shift)
            signal = np.roll(signal, -round(shift * len(signal) / (cycles * count)))
            path = dest / f"{prefix}_{rpm:04d}_{round(100 * load):03d}.wav"
            recordings.append((path, signal))
    gain = .92 * 32767 / max(np.abs(signal).max() for _, signal in recordings)
    for path, signal in recordings:
        with wave.open(str(path), "wb") as wav:
            wav.setparams((1, 2, 48000, len(signal), "NONE", "not compressed"))
            wav.writeframes(np.rint(signal * gain).astype("<i2").tobytes())
        clips.append(meta(path, audio_meta))
    script = (ROOT / "Assets/Driving/Scripts/EngineSoundBank.cs.meta").read_text()
    script_guid = re.search(r"(?m)^guid: (\w+)", script)[1]
    asset = dest / f"{vehicle} Engine.asset"
    fields = "".join(f"  {field}:\n" + "".join(f"  - {v}\n" for v in grid)
                     for field, grid in (("rpms", rpms), ("loads", loads)))
    asset.write_text("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &11400000\n"
                     "MonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n"
                     "  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_GameObject: {fileID: 0}\n"
                     "  m_Enabled: 1\n  m_EditorHideFlags: 0\n"
                     f"  m_Script: {{fileID: 11500000, guid: {script_guid}, type: 3}}\n"
                     f"  m_Name: {vehicle} Engine\n  m_EditorClassIdentifier: \n" + fields + "  loops:\n" +
                     "".join(f"  - {{fileID: 8300000, guid: {guid}, type: 3}}\n" for guid in clips))
    guid = meta(asset, "fileFormatVersion: 2\nguid: new\nNativeFormatImporter:\n  externalObjects: {}\n"
                       "  mainObjectFileID: 11400000\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")
    print(f"{len(clips)} clips; bank GUID {guid}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bank", type=Path)
    parser.add_argument("--vehicle", choices=["Zhiguli", "W140"], default="Zhiguli")
    parser.add_argument("--impulse", type=Path, default=ROOT / "Artifacts/EngineSimulator/engine-sim-unity-audio-main"
                        / "ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav")
    args = parser.parse_args()
    import_bank(args.bank, args.impulse, args.vehicle)
