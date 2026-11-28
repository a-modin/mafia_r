"""Run with Blender --background --python ... -- SIDE_FBX OUTPUT_FOLDER."""

import argparse
import math
import numpy as np
import sys
from pathlib import Path

import bpy
from bisect import bisect_right
from mathutils import Vector


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("support", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    args.output.mkdir(parents=True, exist_ok=True)

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    bpy.ops.import_scene.fbx(filepath=str(args.support))
    original = next(obj for obj in bpy.data.objects if obj.type == "MESH")
    bpy.context.view_layer.objects.active = original
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    original.name = "Iron_Left"
    original.location.x = -0.82
    second = original.copy()
    second.data = original.data.copy()
    bpy.context.collection.objects.link(second)
    second.name = "Iron_Right"
    second.location.x = 0.82

    seat_count, back_count, crown_count = 10, 12, 2
    gap = .018
    count = seat_count + back_count + crown_count
    width, height = 2048, 2048
    image = bpy.data.images.new("Bench_Dark_Green_Wood", width, height, alpha=False)
    rng = np.random.default_rng(1993)
    y, x = np.ogrid[:height, :width]

    def noise(dx, dy):
        # Interpolate independent wood features at their physical aspect ratios.
        grid = rng.random((height // dy + 2, width // dx + 2))
        u, v = (x % dx) / dx, (y % dy) / dy
        ix, iy = x // dx, y // dy
        return ((1-v) * ((1-u)*grid[iy, ix] + u*grid[iy, ix+1])
                + v * ((1-u)*grid[iy+1, ix] + u*grid[iy+1, ix+1]))

    broad = noise(43, 37)
    grain = noise(32, 3)
    flecks = noise(9, 8)
    ends = np.exp(-np.minimum(x, width-1-x)/73)
    row_center_distance = abs((y * count / height) % 1 - .5)
    rim = np.clip((row_center_distance - .20)*4, 0, 1)
    damage = .46*broad + .08*grain + .36*flecks + .10*noise(3, 3) + .16*rim + .12*ends
    peel = np.clip((damage-.555)*36, 0, 1)
    rot = np.clip((.60-broad)*3 + ends*.8, 0, 1)
    bare = np.array([.56, .43, .30]) * (1-.64*rot[:,:,None])
    paint = np.array([.16, .246, .164]) * (.68+.54*broad[:,:,None])
    rgb = (paint*(1-peel[:,:,None]) + bare*peel[:,:,None]) * (.66+.58*grain[:,:,None])
    pixels = np.ones((height, width, 4), dtype=np.float32)
    pixels[:,:,:3] = rgb
    image.pixels.foreach_set(pixels.ravel())
    image.filepath_raw = str(args.output / "bench_dark_green_wood.png")
    image.file_format = "PNG"
    image.save()
    image.pack()

    wood = bpy.data.materials.new("Bench_Dark_Green_Wood")
    wood.use_nodes = True
    nodes = wood.node_tree.nodes
    principled = nodes.get("Principled BSDF")
    principled.inputs["Roughness"].default_value = 0.92
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    wood.node_tree.links.new(tex.outputs["Color"], principled.inputs["Base Color"])

    def board(name, center, size, angle, row):
        bpy.ops.mesh.primitive_cube_add(size=1, location=center)
        obj = bpy.context.object
        obj.name = name
        obj.dimensions = size
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        obj.rotation_euler.x = math.radians(angle)
        bevel = obj.modifiers.new("Worn square edges", "BEVEL")
        bevel.width = 0.004
        bevel.segments = 1
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=bevel.name)
        uv = obj.data.uv_layers.active.data
        for face in obj.data.polygons:
            # Orthogonal projection in metres keeps chips the same scale on
            # broad faces, bevels and end grain.
            normal = face.normal
            axis = Vector((1, 0, 0)) if abs(normal.x) < .999 else Vector((0, 1, 0))
            along = (axis - normal * axis.dot(normal)).normalized()
            transverse = normal.cross(along)
            density = (width - 8) / size[0]
            for index in face.loop_indices:
                co = obj.data.vertices[obj.data.loops[index].vertex_index].co
                uv[index].uv = (.5 + (co-face.center).dot(along)*density/width,
                                (row+.5)/count + (co-face.center).dot(transverse)*density/height)
        obj.data.materials.append(wood)

    # Trace the exposed contour in the casting's Y/Z section, from the
    # rolled nose to the top of the back. Distances along it set the gaps.
    contour = []
    def trace(origin, direction):
        hit, point, _, _ = original.ray_cast(origin, direction)
        if not hit:
            raise ValueError(f"No casting at {origin}")
        contour.append(Vector((point.y, point.z)))

    for mm in range(338, 441, 3):
        trace((0, -1, mm / 1000), (0, 1, 0))
    for mm in range(-360, 101, 3):
        trace((0, mm / 1000, 1.2), (0, 0, -1))
    old_top = len(contour) + len(range(567, 957, 3)) - 1
    for mm in range(567, 986, 3):
        trace((0, -1, mm / 1000), (0, 1, 0))
    # Continue over the crown of the casting. Here the face turns nearly
    # horizontal, so trace from above rather than sampling by elevation.
    back_top = len(contour) - 1
    for mm in range(285, 370, 3):
        trace((0, mm / 1000, 1.2), (0, 0, -1))
    # Space the visible wood faces on their own inset curve: offsetting
    # already spaced planks would open a wedge at the seat/back transition.
    inset = []
    for i, point in enumerate(contour):
        tangent = contour[min(i + 3, len(contour)-1)] - contour[max(0, i-3)]
        inset.append(point - Vector((-tangent.y, tangent.x)).normalized() * .009)
    contour = inset
    distances = [0.]
    for a, b in zip(contour, contour[1:]):
        distances.append(distances[-1] + (b - a).length)

    def at(distance):
        i = min(bisect_right(distances, distance) - 1, len(contour) - 2)
        return contour[i].lerp(contour[i+1], (distance - distances[i]) /
                               (distances[i+1] - distances[i]))

    seat_end = distances[old_top] * .5
    sections = (
        ("Seat", 1, seat_count, 0., seat_end),
        ("Back", 1, back_count, seat_end, distances[back_top]),
        ("Back", back_count + 1, crown_count, distances[back_top], distances[-1]),
    )
    row = 0
    for prefix, first, quantity, start, end in sections:
        step = (end - start) / quantity
        for i in range(quantity):
            a = at(start + i * step + gap * .5)
            b = at(start + (i + 1) * step - gap * .5)
            chord = b - a
            normal = Vector((-chord.y, chord.x)).normalized()
            center = (a+b)*.5 - normal*.016
            board(f"{prefix}_Board_{first+i:02d}", (0, center.x, center.y),
                  (1.64, chord.length, .032), math.degrees(math.atan2(chord.y, chord.x)), row)
            row += 1
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=str(args.output / "bench_complete.fbx"),
                             use_selection=True, add_leaf_bones=False,
                             path_mode="STRIP", axis_forward="-Z", axis_up="Y")
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output / "bench_complete.blend"))
    print(f"BENCH_COMPLETE supports=2 seat_boards={seat_count} back_boards={back_count+crown_count}")


if __name__ == "__main__":
    main()
