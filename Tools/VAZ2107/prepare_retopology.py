"""Extract the existing project's VAZ-2107 panels into a standalone practice scene.

Run with Blender --background --factory-startup --python this_file.py.
The original FBX and all existing Blender files are read-only inputs.
"""
import bpy
import bmesh
import json
from pathlib import Path
from mathutils import Vector

PROJECT = Path(__file__).resolve().parents[2]
SOURCE = PROJECT / 'Assets/Driving/Models/VAZ2107/VAZ2107.fbx'
OUT = PROJECT / 'Artifacts/VAZ2107_Retopology'
OUT.mkdir(parents=True, exist_ok=True)
FILE = OUT / 'VAZ2107_Retopology.blend'

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(SOURCE), use_anim=False)
scene = bpy.context.scene
scene.name = 'ВАЗ-2107 • Ручная ретопология'
scene.unit_settings.system = 'METRIC'
scene.unit_settings.length_unit = 'METERS'
scene.unit_settings.scale_length = 1.0

reference = bpy.data.collections.new('01 • Исходная форма — ВАЗ-2107')
scene.collection.children.link(reference)
retopo = bpy.data.collections.new('02 • Твоя ретопология')
scene.collection.children.link(retopo)


def material(name, color, metallic=0.0, roughness=0.55):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1.0)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = (*color, 1.0)
    shader.inputs['Metallic'].default_value = metallic
    shader.inputs['Roughness'].default_value = roughness
    return mat


paint = material('Кузов • нейтральная глина', (0.47, 0.55, 0.60), 0.12)
glass = material('Стёкла • контрастная поверхность', (0.065, 0.13, 0.18), 0.25, 0.24)


def clean_panel(source_name, target_name, is_glass=False):
    original = bpy.data.objects[source_name]
    mesh = original.data.copy()
    mesh.name = target_name + ' • исходная сетка'
    mesh.transform(original.matrix_world)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    if not is_glass:
        remove = [f for f in bm.faces
                  if original.data.materials[f.material_index].name != 'Paint']
        bmesh.ops.delete(bm, geom=remove, context='FACES')
        # The Body object also contains painted engine parts and small fittings.
        # Keep the connected shell, rear body panel, and front lower valance.
        if source_name == 'Body':
            pending = set(bm.faces)
            components = []
            while pending:
                first = pending.pop()
                component = {first}
                queue = [first]
                while queue:
                    face = queue.pop()
                    for vertex in face.verts:
                        for adjacent in vertex.link_faces:
                            if adjacent in pending:
                                pending.remove(adjacent)
                                component.add(adjacent)
                                queue.append(adjacent)
                components.append(component)
            keep = set()
            for component in components:
                coords = [v.co for f in component for v in f.verts]
                width = max(v.x for v in coords) - min(v.x for v in coords)
                if len(component) > 1000 or (width > 1.3 and len(component) in (144, 51)):
                    keep.update(component)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f not in keep], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    for face in bm.faces:
        face.material_index = 0
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.clear()
    mesh.materials.append(glass if is_glass else paint)
    mesh.update()
    obj = bpy.data.objects.new(target_name, mesh)
    reference.objects.link(obj)
    obj['Источник'] = 'VAZ2107.fbx / ' + source_name
    obj['Назначение'] = 'Исходная поверхность для ручной ретопологии'
    obj.color = (0.065, 0.13, 0.18, 1.0) if is_glass else (0.47, 0.55, 0.60, 1.0)
    return obj


imported = list(scene.objects)
body_parts = [clean_panel(n, label) for n, label in
              [('Body', 'Кузов'), ('Fender_FL', 'Крыло левое'), ('Fender_FR', 'Крыло правое')]]
bpy.ops.object.select_all(action='DESELECT')
for obj in body_parts:
    obj.select_set(True)
bpy.context.view_layer.objects.active = body_parts[0]
bpy.ops.object.join()
body_parts[0].name = 'Кузов'
body_parts[0]['Источник'] = 'VAZ2107.fbx / Body + Fender_FL + Fender_FR; только кузовной металл'

for source_name, label in [
    ('Door_FL', 'Дверь • передняя левая'),
    ('Door_FR', 'Дверь • передняя правая'),
    ('Door_RL', 'Дверь • задняя левая'),
    ('Door_RR', 'Дверь • задняя правая'),
    ('Hood', 'Капот'),
    ('Trunk', 'Крышка багажника'),
]:
    clean_panel(source_name, label)
for source_name, label in [
    ('Glass_Windshield', 'Стекло • лобовое'),
    ('Glass_Rear', 'Стекло • заднее'),
    ('Glass_FL_Main', 'Стекло • переднее левое'),
    ('Glass_FR_Main', 'Стекло • переднее правое'),
    ('Glass_RL_Main', 'Стекло • заднее левое'),
    ('Glass_RR_Main', 'Стекло • заднее правое'),
]:
    clean_panel(source_name, label, is_glass=True)

for obj in imported:
    bpy.data.objects.remove(obj, do_unlink=True)
for collection in list(bpy.data.collections):
    if collection not in (reference, retopo):
        bpy.data.collections.remove(collection)
for action in list(bpy.data.actions):
    if not action.users:
        bpy.data.actions.remove(action)

# Put every pivot on the centre plane, so a fresh Mirror modifier uses X.
for obj in reference.objects:
    obj.location = (0, 0, 0)
    obj.rotation_euler = (0, 0, 0)
    obj.scale = (1, 1, 1)
    obj.select_set(False)
reference.hide_select = True
scene.tool_settings.snap_elements = {'FACE_PROJECT'}
scene.tool_settings.use_snap = True
scene.tool_settings.use_snap_self = False
scene.tool_settings.use_snap_nonedit = True
scene.tool_settings.use_snap_selectable = False
scene.tool_settings.use_snap_align_rotation = False
scene.tool_settings.use_snap_backface_culling = True
scene.tool_settings.use_snap_to_same_target = False
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[retopo.name]
scene.cursor.location = (0, 0, 0)
scene.frame_set(1)
scene['Исходник'] = str(SOURCE.relative_to(PROJECT))
scene['Состав'] = 'Кузов, четыре двери, капот, крышка багажника, шесть стёкол'
scene['Оси'] = 'X — поперёк кузова; +Y — перед; Z — вверх. Масштаб в метрах.'

notes = bpy.data.texts.new('Начни здесь')
notes.write('''ВАЗ-2107 — сцена для ручной ретопологии

В сцене только кузов, четыре двери, капот, крышка багажника и стёкла.
Взята существующая модель из проекта, новая сетка за тебя не построена.
Исходник содержит треугольники: это поверхность, поверх которой ты строишь
свою новую сетку из четырёхугольников. Subdivision к исходнику не добавлен.

1. Коллекция «01 • Исходная форма» защищена от случайного выделения.
   Для редактирования исходника включи выделение коллекции в Outliner.
2. Активна пустая коллекция «02 • Твоя ретопология».
   Добавь Plane, удали лишние вершины и начинай новую сетку с одной половины.
3. Включена привязка Face / Project Individual Elements.
   При необходимости добавь своей сетке Shrinkwrap с целью «Кузов»
   (для дверей, капота и багажника выбирай соответствующий объект).
   Небольшой Offset 0.001–0.003 м помогает видеть новую сетку.
4. Для симметрии используй Mirror по X и Clipping. Центр машины — X=0.
5. Стёкла сделаны тёмными и непрозрачными в рабочем виде, чтобы хорошо
   видеть их границы и привязывать к ним вершины.

Размеры и форма сохранены из существующего FBX. Это учебная заготовка,
а не новый обмерный CAD-кузов. Оригинальная модель не изменена.
''')

view_direction = Vector((-5.8, 7.7, 4.6))
rotation = view_direction.to_track_quat('Z', 'Y')
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == 'VIEW_3D':
            space = area.spaces.active
            space.clip_start = 0.005
            space.clip_end = 1000
            space.lens = 55
            space.shading.type = 'SOLID'
            space.shading.light = 'STUDIO'
            space.shading.studiolight_rotate_z = 0.5
            space.shading.color_type = 'MATERIAL'
            space.shading.show_cavity = True
            space.shading.cavity_type = 'BOTH'
            space.shading.curvature_ridge_factor = 1.3
            space.shading.curvature_valley_factor = 1.1
            space.shading.show_shadows = True
            space.shading.background_type = 'VIEWPORT'
            space.shading.background_color = (0.035, 0.045, 0.06)
            space.overlay.show_floor = False
            space.overlay.show_axis_x = False
            space.overlay.show_axis_y = False
            space.region_3d.view_rotation = rotation
            space.region_3d.view_location = (0, 0, 0.8)
            space.region_3d.view_distance = 6.8
        elif area.type == 'OUTLINER':
            area.spaces.active.show_restrict_column_select = True

# Render inspection views with a temporary camera; the saved scene has only meshes.
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light = 'STUDIO'
scene.display.shading.color_type = 'MATERIAL'
scene.display.shading.show_shadows = True
scene.display.shading.show_cavity = True
scene.display.shading.cavity_type = 'BOTH'
scene.display.shading.curvature_ridge_factor = 1.3
scene.display.shading.curvature_valley_factor = 1.1
scene.display.shading.background_type = 'WORLD'
scene.world = bpy.data.worlds.new('Фон')
scene.world.color = (0.045, 0.055, 0.07)
scene.render.resolution_x = 1400
scene.render.resolution_y = 1000
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
camera_data = bpy.data.cameras.new('Temporary inspection camera')
camera = bpy.data.objects.new('Temporary inspection camera', camera_data)
scene.collection.objects.link(camera)
scene.camera = camera
camera_data.type = 'ORTHO'
camera_data.ortho_scale = 5.5
for filename, position in [('preview_front.png', (-5.8, 7.7, 4.6)),
                           ('preview_rear.png', (5.8, -7.7, 4.0))]:
    camera.location = position
    camera.rotation_euler = (Vector((0, 0, 0.8)) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = str(OUT / filename)
    bpy.ops.render.render(write_still=True)
scene.camera = None
bpy.data.objects.remove(camera, do_unlink=True)
bpy.data.cameras.remove(camera_data)
bpy.ops.outliner.orphans_purge(do_recursive=True)

assert len(scene.objects) == 13
assert all(obj.type == 'MESH' for obj in scene.objects)
assert len(reference.objects) == 13 and not retopo.objects
assert sum('Стекло' in obj.name for obj in scene.objects) == 6
assert sum('Дверь' in obj.name for obj in scene.objects) == 4
bpy.ops.wm.save_as_mainfile(filepath=str(FILE), check_existing=False)
print('RETOPOLOGY_SCENE_SAVED', FILE, flush=True)
