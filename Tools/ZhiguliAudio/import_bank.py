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

# File prefix, cylinder count, firing-frequency boost.
PROFILES = {
    "Zhiguli": ("VAZ", 4, 1.5), "W140": ("M120", 12, 1.5),
    "GAZ3102": ("ZMZ402", 4, .55), "VAZ2109": ("VAZ21083", 4, .75),
    "Ikarus": ("D2156", 6, .35), "BMW_E34": ("M50B25", 6, .48),
    "UAZ31512": ("UMZ4178", 4, .33), "LC80": ("1HDFT", 6, .72),
    "ZAZ968M": ("MeMZ968", 4, .22),
    "Audi80": ("PM", 4, .68), "ZJ": ("Magnum52", 8, .45),
    "Zil130": ("ZIL130", 8, .68), "Kamaz4310": ("KamAZ740", 8, .35),
}
# Cranking duration, starter shaft speed and ignition clip length in seconds.
STARTS = {"M50B25": (.58, 310, 1.5), "UMZ4178": (.74, 280, 1.8),
          "1HDFT": (.82, 280, 2.), "MeMZ968": (.69, 330, 1.72),
          "PM": (.60, 320, 1.55), "Magnum52": (.71, 270, 1.75),
          "ZIL130": (.88, 245, 2.1), "KamAZ740": (1.14, 215, 2.55)}


def meta(path, template):
    dest = Path(str(path) + ".meta")
    if not dest.exists():
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "mafia-r/" + path.relative_to(ROOT).as_posix()).hex
        dest.write_text(re.sub(r"(?m)^guid: .*", "guid: " + guid, template))
    return re.search(r"(?m)^guid: (\w+)", dest.read_text())[1]


def exhaust_pulses(signal, rpm, impulse, cylinders, fundamental_boost=1.5):
    """Reduce the fixed exhaust resonance that masks the firing order during a sweep."""
    spectrum = np.fft.rfft(signal)
    response = np.fft.rfft(impulse, len(signal))
    response /= np.abs(response).max()
    # Undo the colouring of the capture IR. Limit the inverse gain at its notches.
    inverse = response.conj() / (np.abs(response) ** 2 + .02 ** 2)
    firing_hz = rpm * cylinders / 120  # Each cylinder fires once per two revolutions.
    order = np.fft.rfftfreq(len(signal), 1 / 48000) / firing_hz
    body = 1 + fundamental_boost * np.exp(-((order - 1) / .48) ** 2)
    spectrum[0] = 0
    pulses = np.fft.irfft(spectrum * inverse * body, n=len(signal))
    # Keep the relative power of the original throttle positions.
    return pulses * (np.linalg.norm(signal.astype(float)) / np.linalg.norm(pulses))


def colour_loop(signal, prefix, cycles, rpm, load):
    """Keep auxiliary sounds periodic and phase locked across the four load columns."""
    if prefix not in STARTS:
        return signal
    phase = np.arange(len(signal)) * cycles / len(signal)
    rng = np.random.default_rng(rpm)
    hz = np.fft.rfftfreq(len(signal), 1 / 48000)
    def band(centre, width):
        response = np.exp(-.5*((hz-centre)/width)**2)
        noise = np.fft.irfft(np.fft.rfft(rng.normal(size=len(signal)))*response, n=len(signal))
        return noise / noise.std()
    level = signal.std()
    if prefix == "1HDFT":
        # Injector clatter at low speed, air rush and turbine whine under load.
        knock = np.exp(-13*((phase*6) % 1)) * band(1350, 620)
        spool = load*np.clip((rpm-1050)/1400, 0, 1)
        whistle = np.sin(2*np.pi*phase*48)
        layer = .86*knock*min(1, 980/rpm) + spool*(.10*band(2200, 850)+.12*whistle)
    elif prefix == "KamAZ740":
        # Naturally aspirated 740. A short pressure rise on each injection,
        # with a periodic noise bed shared by all loads at this speed.
        stroke = (phase * 8) % 1
        burst = (1 - np.exp(-130*stroke)) * np.exp(-12*stroke)
        layer = (1.25 + .48*load)*burst*band(1540, 670)*min(1, 1250/rpm)
        layer += .16*band(540, 230) + .11*(rpm/2600)*band(2550, 850)
    elif prefix == "ZIL130":
        # Carburettor induction and low valve-train chatter.
        layer = .18*load*band(310+rpm*.085, 180)
        stroke = (phase * 8) % 1
        layer += .23*(1-np.exp(-100*stroke))*np.exp(-10*stroke)*band(770, 350)
        # Reinforce the captured firing harmonics near closed-throttle idle.
        # Preserve their phases and the common output gain for the whole bank.
        idle = np.clip((675-rpm)/175, 0, 1)*np.clip(1-load/.28, 0, 1)
        if idle:
            spectrum = np.fft.rfft(signal)
            spectrum[[8*cycles, 16*cycles]] *= 1 + .85*idle
            signal = np.fft.irfft(spectrum, n=len(signal))
    elif prefix == "MeMZ968":
        fan = .14*band(880, 480) + .11*np.sin(2*np.pi*phase*22)
        layer = fan + .55*np.exp(-11*((phase*4) % 1))*band(1200, 540)
    elif prefix == "UMZ4178":
        layer = .11*np.sin(2*np.pi*phase*2) + .39*np.exp(-10*((phase*4) % 1))*band(690, 390)
    elif prefix == "PM":
        layer = .10*load*(rpm/6000)*band(1050, 480)
    elif prefix == "Magnum52":
        layer = .12*load*band(350+rpm*.08, 230)
    else:
        # Intake grows brighter on the upper part of the M50 sweep.
        layer = .13*load*(rpm/6000)*band(480+rpm*.15, 390)
    return signal + level*layer


def import_start(source, dest, audio_meta, prefix):
    # Keep the crank and catch. VehicleAudio blends into the bank at 53–87%.
    with wave.open(str(source / "start.wav"), "rb") as wav:
        if (wav.getframerate(), wav.getnchannels(), wav.getsampwidth()) != (48000, 1, 2):
            raise ValueError("Expected a 48 kHz mono PCM16 start")
        duration = STARTS[prefix][2] if prefix in STARTS else 1.5
        signal = np.frombuffer(wav.readframes(round(48000*duration)), dtype="<i2").astype(float)
    if prefix in STARTS:
        crank, speed, _ = STARTS[prefix]
        t = np.arange(len(signal)) / 48000
        signal -= signal.mean()
        signal /= max(signal.std(), 1)
        # Compression strokes slow the pinion and modulate the brush noise.
        strokes = {"M50B25": 11, "UMZ4178": 6.4, "1HDFT": 8.6, "MeMZ968": 7.6,
                   "PM": 7.2, "Magnum52": 12,
                   "ZIL130": 11.2, "KamAZ740": 9.6}[prefix]
        spin = 1-np.exp(-np.maximum(t-.024,0)/.048)
        pulse = 2*np.pi*strokes*np.cumsum(spin)/48000
        angle = 2*np.pi*speed*np.cumsum(spin*(1-.12*np.sin(pulse)))/48000
        click = np.random.default_rng(speed).normal(size=len(t))
        brush = np.convolve(click, np.ones(10)/np.sqrt(10), mode="same")
        drive = (.22*np.sin(angle)+.19*np.sin(3*angle)+.13*np.sin(5*angle)
                 + .34*brush + .4*np.sin(angle/3))
        gate = np.clip((crank+.09-t)/.11,0,1)
        signal *= 1-.87*gate
        signal += drive*gate*spin*(1+.68*np.sin(pulse))
        signal += 1.1*click*(np.exp(-abs(t-.025)*140)+.52*np.exp(-abs(t-crank)*115))
        signal *= min(4400/signal.std(), 23500/max(abs(signal)))
    else:
        signal *= .34
    signal[:480] *= np.linspace(0, 1, 480)
    signal[-9600:] *= np.linspace(1, 0, 9600)
    path = dest / f"{prefix}Start.wav"
    with wave.open(str(path), "wb") as wav:
        wav.setparams((1, 2, 48000, len(signal), "NONE", "not compressed"))
        wav.writeframes(np.rint(signal).astype("<i2").tobytes())
    meta(path, audio_meta)


def import_bank(source, impulse_path, vehicle):
    prefix, cylinders, boost = PROFILES[vehicle]
    dest = ROOT / "Assets/Driving/Audio" / vehicle
    manifest = json.loads((source / "EngineAudioBank.json").read_text())
    states = {(s["rpm"], s["load"]): s for s in manifest["states"]}
    rpms = sorted({rpm for rpm, _ in states})
    loads = sorted({load for _, load in states})
    if (len(rpms) != 12 or loads != [0, .28, .62, 1] or len(states) != 48
            or len(manifest["states"]) != 48 or len({s["clip"] for s in states.values()}) != 48):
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
            signal = exhaust_pulses(signal, rpm, impulse, cylinders, boost)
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
            signal = colour_loop(signal, prefix, cycles, rpm, load)
            path = dest / f"{prefix}_{rpm:04d}_{round(100 * load):03d}.wav"
            recordings.append((path, signal))
    gain = .92 * 32767 / max(np.abs(signal).max() for _, signal in recordings)
    for path, signal in recordings:
        with wave.open(str(path), "wb") as wav:
            wav.setparams((1, 2, 48000, len(signal), "NONE", "not compressed"))
            wav.writeframes(np.rint(signal * gain).astype("<i2").tobytes())
        clips.append(meta(path, audio_meta))
    if vehicle in ("GAZ3102", "VAZ2109") or prefix in STARTS:
        import_start(source, dest, audio_meta, prefix)
    if vehicle == "Ikarus":
        import runpy
        finish = runpy.run_path(str(ROOT / "Tools/IkarusAudio/finish.py"))["finish"]
        finish(source, dest)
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
    parser.add_argument("--vehicle", choices=PROFILES, default="Zhiguli")
    parser.add_argument("--impulse", type=Path, default=ROOT / "Artifacts/EngineSimulator/engine-sim-unity-audio-main"
                        / "ThirdParty/engine-sim-runtime/es/sound-library/new/mild_exhaust.wav")
    args = parser.parse_args()
    import_bank(args.bank, args.impulse, args.vehicle)
