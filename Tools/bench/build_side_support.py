"""Run in Blender background mode to make a lighter, clean Tripo side support."""

import argparse
import math
import random
from pathlib import Path

import bpy


def main():
    args = argparse.ArgumentParser()
    args.add_argument("source", type=Path)
    args.add_argument("output", type=Path)
    options = args.parse_args(__import__("sys").argv[__import__("sys").argv.index("--") + 1 :])
    options.output.mkdir(parents=True, exist_ok=True)

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    bpy.ops.import_scene.fbx(filepath=str(options.source))
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    if len(meshes) != 1:
        raise RuntimeError(f"Expected one Tripo mesh, found {len(meshes)}")
    support = meshes[0]
    support.name = "Bench_Side_Support_Low"
    support.data.name = support.name
    before = sum(len(face.vertices) - 2 for face in support.data.polygons)

    modifier = support.modifiers.new("Preserve silhouette, reduce triangles", "DECIMATE")
    modifier.ratio = min(1.0, 2800 / before)
    modifier.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = support
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    support.data.validate(clean_customdata=False)
    # FBX already supplies the conversion to Blender's upright world frame.
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    after = sum(len(face.vertices) - 2 for face in support.data.polygons)

    # The Tripo atlas bakes large, repeated graffiti into the base paint.
    # A mild, seamless grain leaves local damage to the Unity material.
    rng = random.Random(1994)
    size = 256
    image = bpy.data.images.new("Bench_Painted_Iron_Base", size, size, alpha=False)
    pixels = []
    for y in range(size):
        for x in range(size):
            wave = math.sin(x * 2 * math.pi / size * 8) * math.sin(y * 2 * math.pi / size * 7)
            grain = (rng.random() - 0.5) * 0.025 + wave * 0.007
            value = max(0.0, min(1.0, 0.18 + grain))
            pixels.extend((value * 0.96, value, value * 0.96, 1.0))
    image.pixels[:] = pixels
    image.filepath_raw = str(options.output / "bench_painted_iron_base.png")
    image.file_format = "PNG"
    image.save()
    image.pack()

    support.data.materials.clear()
    material = bpy.data.materials.new("Bench_Painted_Iron_Base")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    principled = nodes.get("Principled BSDF")
    principled.inputs["Roughness"].default_value = 0.82
    texture = nodes.new("ShaderNodeTexImage")
    texture.image = image
    material.node_tree.links.new(texture.outputs["Color"], principled.inputs["Base Color"])
    support.data.materials.append(material)

    bpy.ops.object.select_all(action="DESELECT")
    support.select_set(True)
    bpy.context.view_layer.objects.active = support
    bpy.ops.export_scene.fbx(
        filepath=str(options.output / "bench_side_support_low.fbx"),
        use_selection=True,
        add_leaf_bones=False,
        path_mode="STRIP",
        axis_forward="-Z",
        axis_up="Y",
    )
    bpy.ops.wm.save_as_mainfile(filepath=str(options.output / "bench_side_support_low.blend"))
    print(f"BENCH_RESULT triangles_before={before} triangles_after={after} uv_layers={len(support.data.uv_layers)}")


if __name__ == "__main__":
    main()
