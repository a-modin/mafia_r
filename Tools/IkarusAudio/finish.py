"""Finish the D2156 idle and starter after importing a fresh Engine Simulator bank."""
from pathlib import Path
import re
import uuid
import wave
import numpy as np

RATE = 48000


def read(path):
    with wave.open(str(path)) as w:
        if (w.getframerate(), w.getsampwidth(), w.getnchannels()) != (RATE, 2, 1):
            raise ValueError(path)
        return np.frombuffer(w.readframes(w.getnframes()), '<i2') / 32768.


def write(path, samples):
    if not np.isfinite(samples).all() or np.max(np.abs(samples)) >= 1:
        raise ValueError(f"Bad level: {path}")
    with wave.open(str(path), 'wb') as w:
        w.setparams((1, 2, RATE, len(samples), 'NONE', 'not compressed'))
        w.writeframes((samples * 32767).round().astype('<i2').tobytes())


def band(rng, n, centre, width):
    hz = np.fft.rfftfreq(n, 1 / RATE)
    shape = np.exp(-.5 * ((hz - centre) / width)**2)
    a = np.fft.irfft(np.fft.rfft(rng.normal(size=n)) * shape, n=n)
    return a / a.std()


def mechanical(x, rpm, load):
    # The stock simulator records the exhaust. Add block and injector transients
    # at six distinct positions in each 720 degree cycle, wrapping at both ends.
    n = len(x)
    cycles = round(n * rpm / (120 * RATE))
    step = n / (6 * cycles)
    rng = np.random.default_rng(280 + rpm)
    u = np.arange(3300) / RATE
    hits = np.zeros(n)
    for k in range(cycles * 6):
        i = round(step * k + rng.normal(0, 12))
        weight = (1.3, .68, .94, 1.14, .57, .79)[k % 6] * rng.uniform(.92, 1.08)
        body = np.sin(2*np.pi*(122*u + .51*(1-np.exp(-300*u)))) * np.exp(-86*u)
        clack = .46*band(rng, len(u), 880, 410)*np.exp(-380*u)
        clack += .26*band(rng, len(u), 2130, 665)*np.exp(-640*u)
        clack += .18*band(rng, len(u), 650, 275)*np.exp(-400*abs(u-.009))
        hits[(i + np.arange(len(u))) % n] += weight * (1-np.exp(-4400*u)) * (body+clack)
    amount = np.clip((1125-rpm)/425, 0, 1) * (1-.7*load)
    result = x + amount*.69*x.std()*hits/hits.std()
    result -= result.mean()
    level = x.std() + amount * (.206-x.std())
    return result * min(.92/max(abs(result)), level/result.std())


def ignition(raw):
    # The generator records compression and catch but no electric drive or solenoid.
    t = np.arange(round(1.68*RATE))/RATE
    rng = np.random.default_rng(2156)
    x = raw[:len(t)].copy()
    f = np.fft.rfftfreq(len(x), 1/RATE)
    x = np.fft.irfft(np.fft.rfft(x)*(1-np.exp(-(f/44)**4)), n=len(t))
    x *= .44 / np.max(abs(x))
    phase = 12*(t - .12*(1-np.exp(-t/.12)))
    pulse = np.cos(2*np.pi*phase)
    hz = 395*(1-np.exp(-t/.08))*(1+.068*pulse)
    angle = 2*np.pi*np.cumsum(hz)/RATE
    drive = .11*np.sin(angle)+.044*np.sin(2*angle)+.029*band(rng,len(t),1150,480)
    x += drive*(1-.42*pulse)*np.clip((1.21-t)/.16,0,1)
    for at in (.02, 1.16):
        u = np.maximum(0,t-at)
        x += .23*band(rng,len(t),1350,780)*(1-np.exp(-5000*u))*np.exp(-93*u)
    x *= np.minimum(1,t/.012)*np.cos(np.clip((t-1.36)/.32,0,1)*np.pi/2)
    return x * (.79 / max(abs(x)))


def finish(source, dest):
    for p in sorted(dest.glob('D2156_*.wav')):
        _, rpm, load = p.stem.split('_')
        if int(rpm) < 1125:
            write(p, mechanical(read(p), int(rpm), int(load)/100))
    clip = dest/'D2156Start.wav'
    write(clip, ignition(read(source/'start.wav')))
    meta = clip.with_suffix('.wav.meta')
    if not meta.exists():
        template = (dest/'D2156_0700_000.wav.meta').read_text()
        guid = uuid.uuid5(uuid.NAMESPACE_URL, 'mafia-r/Assets/Driving/Audio/Ikarus/D2156Start.wav').hex
        meta.write_text(re.sub('guid: [0-9a-f]+', 'guid: '+guid, template))



