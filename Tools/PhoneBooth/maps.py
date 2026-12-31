"""Bake the material maps from CC0 scans. Usage in README."""
import json, struct, sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

src, phone = map(Path, sys.argv[1:3])
dest = Path("Assets/Driving/Models/PhoneBooth")
dest.mkdir(exist_ok=True, parents=True)
rng = np.random.default_rng(1969)

def read(name):
    return np.asarray(Image.open(src/name).convert("L").resize((1024,1024)), dtype=np.float32)

def save(name, values):
    Image.fromarray(np.uint8(np.clip(values,0,255))).save(dest/(name+".png"))

# Preserve the original UV atlas without recompression.
with phone.open("rb") as f:
    f.seek(12)
    length = struct.unpack("<I", f.read(4))[0]
    f.read(4)
    doc = json.loads(f.read(length))
    buf = doc["bufferViews"][doc["images"][0]["bufferView"]]
    f.seek(28 + length + buf.get("byteOffset",0))
    (dest/"Telephone.png").write_bytes(f.read(buf["byteLength"]))

# Brushed aluminium with oxide, long hairline scratches, pitting and dirt.
metal = read("Metal032_1K-JPG_Color.jpg")
rough = read("Metal032_1K-JPG_Roughness.jpg")
oxide = read("rusty_metal_02.jpg")
dust = read("dirty_concrete.jpg")
grain = rng.normal(0, 3, metal.shape)
stains = np.clip((142-dust)/85,0,1)
pits = np.clip((105-oxide)/65,0,1)
wear = Image.new("L", (1024,1024))
draw = ImageDraw.Draw(wear)
for i in range(330):
    x,y = rng.integers(10,1014,2)
    draw.line((x,y,x+rng.normal(0,31),y+rng.normal(0,7)),int(rng.uniform(6,70)))
scratches = np.asarray(wear,dtype=float)
base = 189+2.6*(metal-metal.mean())+grain+0.12*(oxide-170)-34*stains-55*pits-scratches
save("Aluminium",np.stack([base+6,base+2-6*stains,base-6-10*stains-12*pits],-1))
alloy = 179-87*stains-68*pits
save("AlloyMask",np.stack([alloy,alloy,alloy,233-rough-49*stains-65*pits+scratches],-1))
normal = np.array(Image.open(src/"Metal032_1K-JPG_NormalGL.jpg").convert("RGB"),float)
dy,dx = np.gradient(grain-17*pits-scratches)
normal[:,:,0] -= dx
normal[:,:,1] += dy
save("Brush",normal)

# Independent channels so clear and ribbed glazing can share one dirt texture.
finger = read("Fingerprints001_1K-JPG_Color.jpg")
smear = read("Smear002_1K-JPG_Roughness.jpg")
save("Grime", np.stack([smear,4*finger,stains*200+grain*3+26],-1))

# Backlit opal panel with individually spaced lettering and a darker perimeter.
w,h=1024,128
sign=Image.new("L",(w,h),0)
draw=ImageDraw.Draw(sign)
font=ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Black.ttf",101)
for j,c in enumerate("ТАКСОФОН"):
    draw.text((120+j*112,63),c,font=font,anchor="mm",fill=255)
y,x=np.mgrid[0:h,0:w]
glow=(1-.31*np.exp(-np.minimum(y,h-y)/13)-.25*np.exp(-np.minimum(x,w-x)/26))
ink=np.array(sign)[:,:,None]/255
save("Opal",np.array([247,236,205])*glow[:,:,None]*(1-ink)+ink*[26,29,32]+rng.normal(0,3,(h,w,1)))

# Close-up insert. Top half: emergency plate; lower left: rotary finger wheel.
stamp=Image.new("RGB",(1024,1024),(25,24,23))
draw=ImageDraw.Draw(stamp)
draw.rounded_rectangle((0,0,1023,511),28,fill=(207,205,196),outline=(139,138,132),width=7)
labels=["БЕСПЛАТНО ВЫЗЫВАЮТСЯ","ПОЖАРНАЯ ОХРАНА - 01","М И Л И Ц И Я - 02","СКОРАЯ ПОМОЩЬ - 03","С Л У Ж Б А  Г А З А - 04"]
font=ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Narrow Bold.ttf",71)
for i,text in enumerate(labels):
    draw.text((512,66+i*93),text,font=font,anchor='mm',fill=(35,32,28))
draw.line((123,109,900,109),fill=(34,33,30),width=5)
font=ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Bold.ttf",56)
for i,char in enumerate("1234567890"):
    a=np.deg2rad(30+i*30)
    u=256+190*np.cos(a)
    v=768-190*np.sin(a)
    draw.ellipse((u-42,v-42,u+42,v+42),fill=(12,11,10),outline=(59,56,52),width=3)
    draw.text((u,v+1),char,font=font,anchor='mm',fill=(232,222,193))
save("Markings",np.asarray(stamp)+rng.normal(0,6,(1024,1024,1)))
