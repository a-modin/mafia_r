# Bake a single UV material in linear colour from the four plumage swatches.
import numpy as np
src=b.data.images.load(os.path.abspath('Tools/Pigeon/Plumage.png'))
pixels=np.array(src.pixels[:],dtype='f').reshape(src.size[1],src.size[0],4)[:,:,:3]
def patch(i,u,v):
    def index(t,q,n):
        return ((q+.025+.95*(1-abs(t%2-1)))*n*.5).astype(int)
    return pixels[index(v,i//2,len(pixels)),index(u,i%2,pixels.shape[1])]
def smooth(t):
    t=np.clip(t,0,1)
    return (t*t*(3-2*t))[...,None]
def blend(a,c,w):
    return a+(c-a)*smooth(w)
rng=np.random.default_rng(16)
atlas=np.ones((2048,2048,4),'f')
v,u=np.mgrid[:1152,:2048].astype('f')
u=(u-14)/2020;v=(v-14)/1124
z=np.interp(v,np.linspace(0,1,len(rows)),[r[0][2] for r in rows])
down=patch(0,4*u+.31+.09*np.sin(v*17),v*2.7+.065*np.sin(u*19))
throat=patch(3,4*u+.23,(z-11.8)/4.3)
crown=patch(2,2*u,v*2.8)
# Drop the iridescent bib lower at the breast and feather both boundaries.
h=z+1.56*np.cos(2*pi*u)+.35*np.sin(47*u)+1.85*(down[:,:,1]-.4)
base=blend(down*.84,throat*1.12,(h-10.9)/2.6)
atlas[896:,:,:3]=blend(base,crown*.73,(z+1.6*throat[:,:,1]-14.6)/1.9)
v,u=np.mgrid[:768,:256].astype('f')
t=(752-v)/736;x=(u-128)/112
# Flight feathers share UV strips, with bilateral barbs, shaft and pale worn edges.
for i,level in enumerate([.21,.25,.44,.28,.09,.75,.9,1]):
    a=abs(x)
    f=t+a*(.09 if i<4 else .18)+.004*np.sin(21*t+3*x+i)
    noise=rng.normal(0,.026,t.shape)
    value=level*(.92+.19*a+.076*np.sin(f*(825 if i<4 else 355)) + noise+.07*np.cos(27*f+i))
    if i==3:value*=1-.76*smooth((t-.72)*45)[:,:,0]*smooth((.963-t)*52)[:,:,0]
    value+=.17*np.exp(-a*45)+.11*np.exp(-abs(a-.985)*45)
    value*=.73+.27*smooth(t*2)[:,:,0]
    rgb=value[...,None]*np.array([.78,.86,1])*.74
    if i==7:rgb=patch(1,u/110,1-t)*1.18
    atlas[128:896,256*i:256*(i+1),:3]=rgb
for i,m in enumerate(mats.values()):
    atlas[:128,i*128:i*128+128,:3]=np.array(m.diffuse_color[:3])*rng.uniform(.8,1.18,(128,128,1))
# Radial amber iris, dark limbal rim
v,u=np.mgrid[:128,:128]
radius=np.hypot(u-64,v-64)/46
iris=(.7+.23*np.cos(radius*11)+rng.normal(0,.14,radius.shape))*np.clip((1.04-radius)*8,.23,1)
atlas[:128,1408:1536,:3]=iris[...,None]*np.array([.98,.32,.034])
img=b.data.images.new('Pigeon_Albedo',2048,2048,alpha=False)
img.pixels.foreach_set(atlas.ravel())
img.filepath_raw=os.path.abspath('Assets/Driving/Models/Pigeon/Pigeon_Albedo.png')
img.file_format='PNG';img.save()
mat=b.data.materials.new('Pigeon Plumage')
mat.use_nodes=True
tree=mat.node_tree
tex=tree.nodes.new('ShaderNodeTexImage');tex.image=img;tex.location=(-620,240)
bs=tree.nodes.get('Principled BSDF')
tree.links.new(tex.outputs['Color'],bs.inputs['Base Color'])
bs.inputs['Roughness'].default_value=.59
def unwrap(mesh,name,n,r,k):
    uv=mesh.uv_layers.new()
    mesh.materials.append(mat)
    for face in mesh.polygons:
        face.use_smooth=True
        for li in face.loop_indices:
            i,j=divmod(mesh.loops[li].vertex_index,n)
            a=i/(r-1);c=j/n
            if name=='Breast':
                q=(c-.25)%1
                if q==0 and face.index%n==n//4-1:q=1
                x,y=14+2020*q,910+1124*a
            elif name.startswith('Wing'):
                x,y=1808+224*a,144+736*(1-cos(2*pi*c))/2
            elif name.startswith(('Rectrix','Primary','Secondary','Covert')):
                idx={'flight':0,'slate':1,'dove':2,'ink':4,'ash':5,'silver':6}[k]
                if name=='Rectrix':idx=3
                x=idx*256+128+112*cos(2*pi*c)
                y=880-736*[0,.22,.49,.71,.87,.95,.985,1][i]
            elif name=='Eye' and k=='amber':
                lat=(i-5)*1.55/5
                x,y=1472+46*sin(2*pi*c)*cos(lat),64+46*sin(lat)
            elif name=='Haunch':
                x,y=18+c*600,930+310*a
            else:
                x,y=list(mats).index(k)*128+16+c*96,16+96*a
            uv.data[li].uv=(x/2048,y/2048)
