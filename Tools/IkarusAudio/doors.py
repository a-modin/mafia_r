"""Extract and synchronise both pneumatic door strokes. Pass the CC0 MP3 as argv[1]."""
import subprocess,sys,math,array,pathlib,uuid,wave
out=pathlib.Path(__file__).resolve().parents[2]/"Assets/Driving/Audio/Ikarus"
for name,start,length,tempo in [("DoorOpen",183.485,2.38,1.58),("DoorClose",190.185,1.95,1.10)]:
    path=out/(name+".wav")
    cmd=["ffmpeg","-v","error","-ss",str(start),"-t",str(length),"-i",sys.argv[1],
         "-af",f"highpass=f=135,afftdn=nr=9:nf=-45,atempo={tempo}","-ar","48000","-ac","1","-f","f32le","-"]
    samples=array.array("f",subprocess.check_output(cmd))
    gain=.86/max(map(abs,samples))
    pcm=array.array("h",(round(a*gain*32767*min(1,i/600,(len(samples)-1-i)/5800)) for i,a in enumerate(samples)))
    with wave.open(str(path),"wb") as w:
        w.setparams((1,2,48000,0,"NONE","")); w.writeframes(pcm.tobytes())
    meta=path.with_suffix(".wav.meta")
    if not meta.exists():
        lines=(out/"Puff.wav.meta").read_text().splitlines()
        lines[1]="guid: "+uuid.uuid4().hex
        meta.write_text("\n".join(line.rstrip() for line in lines)+"\n")
    print(name,len(samples)/48000,20*math.log10(math.sqrt(sum(v*v for v in pcm)/len(pcm))/32768))
