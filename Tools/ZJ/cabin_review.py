def save():
    stats={o.name:len(o.data.loop_triangles) for o in sc.objects}
    print(stats,sum(stats.values()))
    (out/'cabin.json').write_text(json.dumps(stats,indent=2))
    from sections import fit
    fit([sc.objects["EngineBay"]])
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'cabin.blend'))

def review():
    sc.render.engine='CYCLES'
    sc.cycles.samples=6
    sc.render.resolution_percentage=100
    sc.render.resolution_x=1152;sc.render.resolution_y=720
    sc.render.image_settings.file_format='PNG'
    sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.56,.60,.69)
    sc.view_settings.view_transform='AgX'
    sc.view_settings.look='AgX - Medium High Contrast'
    def photo(name,where,target,lens):
        bpy.ops.object.camera_add(location=where)
        cam=sc.camera=bpy.context.object
        cam.rotation_euler=(V(target)-V(where)).to_track_quat('-Z','Y').to_euler()
        cam.data.clip_start=.01;cam.data.lens=lens
        sc.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)
    for pos,w in [((1.5,.4,1.8),80),((-1.5,-.4,1.9),70),((0,-2,3.8),110),((0,2,3.8),110)]:
        bpy.ops.object.light_add(type='AREA',location=pos)
        light=bpy.context.object
        light.rotation_euler=(V((0,0,.7))-V(pos)).to_track_quat('-Z','Y').to_euler()
        light.data.energy=w;light.data.shape='DISK';light.data.size=2
    sc.objects['EngineBay'].hide_render=True
    sc.objects['DoorCard_FR'].hide_render=True
    photo('cabinDash',(-.811,.101,1.288),(.148,-.40,.923),28)
    photo('cabinControls',(.403,.067,1.345),(.276,-.489,1.003),22)
    photo('cabinSeats',(-1.99,-.828,1.472),(.12,.236,.923),39)
    photo('cabinCargo',(-.21,3.465,1.362),(0,1.658,.992),30)
    sc.objects['EngineBay'].hide_render=False
    photo('cabinMotor',(.14,-2.533,2.119),(0,-1.355,.804),32)
furniture()
doorcards()
lining()
cargo()
controls()
engine()
if '--stills-only' not in sys.argv:save()
if '--review' in sys.argv:review()
