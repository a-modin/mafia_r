from pathlib import Path
import math, random, wave, struct
rate=48000
length=rate*2
rng=random.Random(14)
noise=[rng.uniform(-1,1) for _ in range(length)]

def save(name,samples,peak):
    norm=peak/max(abs(x) for x in samples)
    edge=240
    data=bytearray()
    for i,x in enumerate(samples):
        fade=min(1,i/edge,(length-1-i)/edge)
        data.extend(struct.pack('<h',round(max(-1,min(1,x*norm*fade))*32767)))
    with wave.open(str(Path('Assets/Driving/Audio')/name),'wb') as w:
        w.setnchannels(1);w.setsampwidth(2);w.setframerate(rate);w.writeframes(data)

for name,base,roughness in [('EngineIdle.wav',28,0.12),('EnginePull.wav',70,0.2)]:
    samples=[]; low=0; fast=0
    for i,n in enumerate(noise):
        t=i/rate
        low+=0.025*(n-low);fast+=0.24*(n-fast)
        # Periodic combustion harmonics, exhaust rasp and a little intake noise.
        phase=2*math.pi*(base*t+0.008*math.sin(2*math.pi*3*t))
        firing=sum(math.sin(k*phase+0.35*k)/(k**1.15) for k in range(1,15))
        bass=0.35*math.sin(phase*0.5)+0.16*math.sin(phase*1.5)
        flutter=0.91+0.09*math.sin(2*math.pi*7*t)
        samples.append((firing*0.68+bass)*flutter+roughness*(fast-low))
    save(name,samples,0.8)

squeal=[];braking=[];slow=0;fast=0
for i,n in enumerate(noise):
    t=i/rate;slow+=0.06*(n-slow);fast+=0.5*(n-fast)
    grit=fast-slow
    tone=math.sin(2*math.pi*1050*t+1.5*math.sin(2*math.pi*5*t))
    tone+=0.35*math.sin(2*math.pi*1850*t+0.5*math.sin(2*math.pi*3*t))
    squeal.append(tone*0.35+grit*0.75)
    braking.append(grit*0.8+slow*0.25+0.06*math.sin(2*math.pi*630*t))
save('TireSlip.wav',squeal,0.7)
save('BrakeFriction.wav',braking,0.65)
print('Generated four seamless-style 48 kHz mono loops')

# A separate, smoother bass-rich V8-like exhaust voice for the luxury sedan.
for name,base in [('LuxuryIdle.wav',24),('LuxuryPull.wav',56)]:
    samples=[]; filtered=0
    for i,n in enumerate(noise):
        t=i/rate; filtered+=0.035*(n-filtered)
        phase=2*math.pi*(base*t+0.004*math.sin(2*math.pi*2*t))
        pulse=sum(math.sin(k*phase+0.15*k)/(k**1.75) for k in range(1,9))
        samples.append(0.7*pulse+0.65*math.sin(phase*0.5)+0.22*math.sin(phase*1.5)+0.06*filtered)
    save(name,samples,0.8)
print('Generated distinct luxury engine idle and pull loops')
