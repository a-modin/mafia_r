"""Crossfade the project's ignition and engine mixer samples as in VehicleAudio.Update."""
import array, math, sys, wave
from pathlib import Path
src=Path(sys.argv[1])
samples=array.array('f',src.read_bytes())
length=len(samples)-850*480
assert length>0
offset=round(.53*length)
result=array.array('f',samples[:offset]+samples[length:])
for i in range(length):
    t=min(1,max(0,(i/length-.53)/.34))
    a=t*t*(3-2*t)*math.pi*.5
    result[i]=1.15*samples[i]*math.cos(a)+result[i]*math.sin(a)
peak=max(map(abs,result))
print(len(result)/48000,'seconds, pre-master peak',peak)
dest=Path(__file__).resolve().parents[2]/'Artifacts/UAZ31512/Unity/UMZ4178.wav'
with wave.open(str(dest),'wb') as f:
    f.setparams((1,2,48000,0,'NONE',''))
    f.writeframes(array.array('h',(round(v*29490/peak) for v in result)).tobytes())
