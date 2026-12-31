"""Make the brown patrol .blend from the current white assembly, then render.
Use -- --model-only to skip previews, or -- --quick for thumbnails.
"""
from pathlib import Path
import hashlib
import json
import struct
import sys
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[2] / "Artifacts/UAZ31512"
out = root / "Brown"
out.mkdir(exist_ok=True)
source = root / "Assembly/UAZ-31512-UM_1996.blend"
target = out / "UAZ-31512-UM_1996_Brown.blend"
WHITE, BROWN, BLUE = "ППС • Белый", "ППС • Коричневый", "ППС • Капот"


def geometry(scene):
    """Compare topology, UVs and the assembled pose with all six panels moving."""
    objects = sorted(scene.objects, key=lambda ob: ob.name)
    digest = hashlib.sha256()
    for ob in objects:
        digest.update(ob.name.encode())
        for v in ob.data.vertices:
            digest.update(struct.pack("3f", *v.co))
        for face in ob.data.polygons:
            digest.update(struct.pack("5i", face.material_index, *face.vertices))
        for layer in ob.data.uv_layers:
            for loop in layer.data:
                digest.update(struct.pack("2f", *loop.uv))
    for frame in (1, 41, 81):
        scene.frame_set(frame)
        for ob in objects:
            for row in ob.matrix_world:
                digest.update(struct.pack("4f", *row))
    scene.frame_set(1)
    return digest.hexdigest()


bpy.ops.wm.open_mainfile(filepath=str(source))
scene = bpy.context.scene
checksum = geometry(scene)
white = bpy.data.materials[WHITE]
brown = bpy.data.materials[BROWN]
white.use_fake_user = True
brown.diffuse_color = (.2195, .0802, .0395, 1)
changed = []
for ob in scene.objects:
    for slot in ob.material_slots:
        if slot.material == white:
            slot.material = brown
            ob.color = brown.diffuse_color
            changed.append(ob.name)
scene.name = "УАЗ-31512-УМ • ППС 1996 • Коричневый"
scene["Окраска"] = "Коричневая эмаль ППС, синий капот, полоса и бортовой номер 074."
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=str(target), compress=True)

# Reload the delivered file independently of the temporary stage below.
bpy.ops.wm.open_mainfile(filepath=str(target))
scene = bpy.context.scene
assert geometry(scene) == checksum, "Mesh or animation changed during paint assignment"
assert bpy.data.materials[WHITE].use_fake_user
for name in changed:
    assert BROWN in scene.objects[name].data.materials
assert {ob.get("Panel") for ob in scene.objects if "Panel" in ob} == {"FL", "FR", "RL", "RR", "Tail", "Hood"}
for ob in scene.objects:
    if ob.get("Panel"):
        assert (BLUE if ob["Panel"] == "Hood" else BROWN) in ob.data.materials
assert BROWN in scene.objects["УАЗ-31512-УМ • Кузов"].data.materials
for mat, atlas in ((BROWN, "PatrolBrown"), (WHITE, "PatrolWhite")):
    image = next(n.image for n in bpy.data.materials[mat].node_tree.nodes if n.type == 'TEX_IMAGE')
    assert image.packed_file and image.name.startswith(atlas)
report = dict(source=source.name, variant=target.name, objects=len(scene.objects),
              quads=sum(len(ob.data.polygons) for ob in scene.objects),
              brown_objects=sorted(changed), geometry_uv_pose_sha256=checksum, checked_frames=[1, 41, 81])
(out / "audit.json").write_text(json.dumps(report, ensure_ascii=False, indent=2))
print("Verified", target.name, len(changed), "painted objects")

if "--model-only" not in sys.argv:
    preview = "--quick" in sys.argv
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 5 if preview else 20
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 4
    scene.render.resolution_percentage = 55 if preview else 100
    scene.render.resolution_x = 1560
    scene.render.resolution_y = 1000
    scene.render.image_settings.file_format = 'PNG'
    scene.world = bpy.data.worlds.new("Review")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (.58, .67, .78, 1)
    background.inputs[1].default_value = .61
    bpy.ops.mesh.primitive_plane_add(size=2000, location=(0, 0, -.004))
    floor = bpy.data.materials.new("Slate")
    floor.diffuse_color = (.15, .175, .197, 1)
    bpy.context.object.data.materials.append(floor)

    def softbox(position, power, size, colour):
        lamp = bpy.data.lights.new("Softbox", 'AREA')
        obj = bpy.data.objects.new(lamp.name, lamp)
        scene.collection.objects.link(obj)
        obj.location = position
        obj.rotation_euler = (Vector((0, 0, 1.1)) - obj.location).to_track_quat('-Z', 'Y').to_euler()
        lamp.energy = power
        lamp.shape = 'RECTANGLE'
        lamp.size, lamp.size_y, lamp.color = size, size * .5, colour

    softbox((3.1, -3.2, 6), 715, 5, (1, .95, .88))
    softbox((-4.2, -.8, 4), 660, 4, (.76, .86, 1))
    softbox((.4, 4.8, 5.2), 890, 4.6, (1, .87, .78))
    cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    scene.collection.objects.link(cam)
    scene.camera = cam

    def shot(name, location, look=(0, 0, 1.04), lens=57):
        cam.location = location
        cam.rotation_euler = (Vector(look) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = lens
        scene.render.filepath = str(out / (name + ".png"))
        bpy.ops.render.render(write_still=True)

    shot("Brown", (6.32, -5.24, 2.85))
    shot("Rear", (-6.22, 5.64, 2.96))
