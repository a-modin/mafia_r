"""Render original mono PCM effects for Unity with the Python standard library."""
from array import array
from math import exp, sin, tau, tanh, cos
from pathlib import Path
from random import Random
import wave

out = Path(__file__).resolve().parents[1] / 'Assets/Driving/Audio/Resources'
rate = 48000
rng = Random(401)

def save(name, data, peak):
    scale = peak * 32767 / max(map(abs, data))
    with wave.open(str(out / (name + '.wav')), 'wb') as w:
        w.setparams((1, 2, rate, 0, 'NONE', ''))
        w.writeframes(array('h', (round(x * scale) for x in data)).tobytes())

def noise(seconds):
    rumble = body = air = dc = 0
    for i in range(rate * seconds):
        n = rng.uniform(-1, 1)
        dc += .004 * (n - dc)
        rumble += .018 * (n - rumble)
        body += .085 * (n - body)
        air += .42 * (n - air)
        yield i / rate, rumble - dc, body - rumble, air - body

blast = []
for t, low, mid, high in noise(3):
    # Pressure front, short body resonance and a slower reflected rumble.
    wavefront = sin(tau * (46*t + 4*(1-exp(-34*t)))) * exp(-10*t)
    x = 1.3*wavefront + 11*low*exp(-2.9*t) + 4*mid*exp(-6*t) + 2*high*exp(-23*t)
    for delay in (.064, .153, .31):
        if t > delay:
            x += (2*low + mid) * exp(-6*(t-delay))
    blast.append(tanh(x) * min(1, t*900, (3-t)*20))

# Short, inharmonic ticks of falling fragments.
for _ in range(42):
    start = int((.14 + rng.random()**2 * 1.6)*rate)
    f = rng.uniform(340, 1900)
    amp = rng.uniform(.015, .09)
    for j in range(6000):
        t = j/rate
        blast[start+j] += amp * exp(-58*t) * (sin(tau*f*t) + .5*sin(tau*f*2.37*t))
save('VehicleBlast', blast, .88)

fire = []
for t, low, mid, high in noise(13):
    gust = .72 + .17*sin(4*t) + .11*sin(9.3*t) + .08*sin(17*t)
    fire.append((2.6*low + .56*mid + .17*high) * gust)
for _ in range(520):
    start = rng.randrange(len(fire) - 4800)
    amp = .09 + 1.6*rng.random()**5
    decay = rng.uniform(65, 420)
    f = rng.uniform(450, 3900)
    for j in range(int(6*rate/decay)):
        t = j/rate
        fire[start+j] += amp*exp(-decay*t)*(.45*sin(tau*f*t) + rng.uniform(-1,1))
# Equal-power crossfade into the first second, leaving a continuous 12 s loop.
for i in range(rate):
    angle = i/rate*tau/4
    fire[i] = fire[i]*sin(angle) + fire[12*rate+i]*cos(angle)
save('VehicleFireLoop', [tanh(x) for x in fire[:12*rate]], .77)
