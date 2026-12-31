bpy.context.view_layer.update()
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        v=area.spaces.active
        v.shading.color_type='TEXTURE'
        v.region_3d.view_distance=6.55
        v.region_3d.view_rotation=V((5,-7,3)).to_track_quat('Z','Y')
        v.region_3d.view_location=(0,0,1.15)
        for o in sc.objects:o.show_wire=False
bpy.context.preferences.filepaths.save_version=0
print('EXTERIOR',len(col.all_objects),sum(len(o.data.polygons) for o in col.all_objects))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Exterior.blend'),compress=True)
