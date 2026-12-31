"""Generate tileable weather masks and a concrete normal map. Run from repo root with NumPy and Pillow."""
from pathlib import Path
import numpy as np
from PIL import Image

out = Path('Assets/Driving/Models/PO2')
n = 2048
rng = np.random.default_rng(1977)

def noise(w,h=None):
    """Periodic bicubic interpolation, including the two samples across each seam."""
    h = h or w
    a = rng.standard_normal((h,w), dtype='f')
    padded = Image.fromarray(np.pad(a,2,mode='wrap'))
    return np.asarray(padded.resize((n,n),Image.Resampling.BICUBIC,box=(2,2,w+2,h+2)))

grain = noise(n)
sand = noise(880)
coarse = noise(320)
cloud = noise(11)*.6 + noise(30)*.4 + noise(93)*.27 + coarse*.19
rain = noise(150,5)*.49 + noise(460,10)*.32 + noise(53,4)*.43
pits = np.clip((sand*.8 + grain*.4 + coarse*.38-1.65)*2.8,0,1)
grit = .5*grain+.4*sand+.3*coarse-3*pits
masks = np.stack((cloud,rain,grit),axis=-1)
Image.fromarray(np.clip(128+52*masks,0,255).astype('uint8')).save(out/'Mint.png')

height = .052*grain+.064*sand+.051*coarse+.09*noise(138)-.39*pits
gy,gx = np.gradient(height)
normals = np.stack([-gx,gy,np.ones_like(gx)],axis=-1)
normals /= np.linalg.norm(normals,axis=-1,keepdims=True)
Image.fromarray(((normals+1)*127.5).astype('uint8')).save(out/'ConcreteNormal.png')
