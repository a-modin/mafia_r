import bpy,numpy as np,json
from pathlib import Path
root=Path(__file__).resolve().parents[2]
bpy.ops.wm.open_mainfile(filepath=str(root/'Artifacts/Substation/Substation.blend'))
o=bpy.data.objects['Substation']
print('UV',[(u.name,u.active_render) for u in o.data.uv_layers], 'range', min(v.uv.x for v in o.data.uv_layers.active.data),max(v.uv.x for v in o.data.uv_layers.active.data))
for name in ['BaseColor','Normal','MetallicSmoothness']:
 im=bpy.data.images.load(str(root/('Assets/Driving/Models/Substation/Textures/TP_'+name+'.png')),check_existing=False)
 a=np.array(im.pixels[:]).reshape(-1,4)
 print(name,'min',a.min(axis=0),'max',a.max(axis=0),'mean',a.mean(axis=0),'nonzero',(a[:,0]>.01).sum())
 im.scale(700,700);im.filepath_raw=str(root/('Artifacts/Substation/inspect-'+name+'.png'));im.save()
for mat in bpy.data.materials:
 if mat.name=='Weathered silicate brick':
  print('BRICK',[(n.type,n.name) for n in mat.node_tree.nodes]);print('LINKS',[(l.from_node.name,l.from_socket.name,l.to_node.name,l.to_socket.name) for l in mat.node_tree.links])
