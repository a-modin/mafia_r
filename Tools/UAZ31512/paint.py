# Packed projection on the rest pose so doors carry their own markings.
def enamel(name,file=None):
    m=bpy.data.materials.new(name)
    m.diffuse_color=(.75,.79,.78,1) if file else (.009,.066,.288,1)
    m.roughness=.29;m.metallic=.16
    m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=m.diffuse_color
    bs.inputs['Metallic'].default_value=.15;bs.inputs['Roughness'].default_value=.29
    if file:
        im=bpy.data.images.load(str(out/'Textures'/(file+'.png')))
        im.pack()
        t=m.node_tree.nodes.new('ShaderNodeTexImage');t.location=(-400,280)
        t.image=im
        m.node_tree.links.new(t.outputs[0],bs.inputs['Base Color'])
        m.node_tree.nodes.active=t
    return m
white=enamel('ППС • Белый','PatrolWhite')
brown=enamel('ППС • Коричневый','PatrolBrown')
brown.use_fake_user=True
blue=enamel('ППС • Капот')
body=next(o for o in sc.objects if o.name=='УАЗ-31512-УМ • Кузов')
bpy.context.view_layer.objects.active=body
bpy.ops.object.modifier_apply(modifier=body.modifiers[0].name)
for o in sc.objects:
    if o.data.materials[0].name!='Грунт':continue
    if o.get('Panel')=='Hood' or o.name.startswith('Навес капота'):
        o.data.materials[0]=blue
        continue
    o.data.materials[0]=white
    uv=o.data.uv_layers.active or o.data.uv_layers.new(name='Patrol')
    for f in o.data.polygons:
        if f.material_index:continue
        x,y,z=o.matrix_world@f.center
        back=y>1.685 and abs(x)<.79
        sign=1 if x>0 else -1
        for i in f.loop_indices:
            p=o.matrix_world@o.data.vertices[o.data.loops[i].vertex_index].co
            u=-p.x if back else p.y*sign
            k=2 if back else (0 if sign==1 else 1)
            t=max(.01,min(.99,1.51-p.z))
            if y<-1.65 or (abs(x)<.693 and y<0):t=.97
            uv.data[i].uv=(.5+u*.25,1-(k+t)*.25)
sc['Окраска']='Белый и коричневый материалы ППС. Замена связанного материала меняет кузов и двери.'
