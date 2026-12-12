"""Build a separate manual-modeling workspace using the project's W140 as reference."""
from pathlib import Path
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import json

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'Artifacts/MercedesW140_Retopology'
OUT.mkdir(parents=True, exist_ok=True)
SOURCE = ROOT / 'Artifacts/MercedesW140/MercedesW140.blend'
FILE = OUT / 'MercedesW140_Retopology.blend'
bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
scene = bpy.context.scene
scene.name = 'Mercedes W140 — моделирование по объёмной форме'
scene.frame_set(1)
# Bake the reference at its current closed/rest pose into independent mesh data.
keep = []
original_objects = list(bpy.data.objects)
depsgraph = bpy.context.evaluated_depsgraph_get()
for old in list(scene.objects):
    if old.type == 'MESH':
        mesh = bpy.data.meshes.new_from_object(old.evaluated_get(depsgraph), depsgraph=depsgraph)
        mesh.transform(old.matrix_world)
        obj = bpy.data.objects.new('REF · ' + old.name, mesh)
        keep.append((obj, old.name))
for obj in original_objects:
    bpy.data.objects.remove(obj, do_unlink=True)
for collection in list(bpy.data.collections):
    bpy.data.collections.remove(collection)
for text in list(bpy.data.texts):
    bpy.data.texts.remove(text)
refs = bpy.data.collections.new('01 · Референс — кузов и стёкла')
details = bpy.data.collections.new('02 · Референс — колёса и детали')
work = bpy.data.collections.new('03 · Твоя новая сетка')
for c in (refs, details, work): scene.collection.children.link(c)

def material(name, color):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*color,1)
    return m
paint = material('REF · серая глина', (.36,.43,.48))
glass = material('REF · границы стёкол', (.065,.12,.16))
trim = material('REF · детали', (.15,.18,.20))
newmat = material('MODEL · новая поверхность', (.8,.36,.08))
shell_names = {'Body','FenderFront_L','FenderFront_R','Hood','Trunk', 'Door_Front_L','Door_Front_R','Door_Rear_L','Door_Rear_R'}
shells = []
for obj, name in keep:
    is_glass = name.startswith('Glass_')
    is_shell = name in shell_names or is_glass
    (refs if is_shell else details).objects.link(obj)
    obj.data.materials.clear()
    obj.data.materials.append(glass if is_glass else paint if is_shell else trim)
    for p in obj.data.polygons:
        p.material_index=0
        p.use_smooth = True
    obj['Исходник'] = str(SOURCE.relative_to(ROOT)) + ' / ' + name
    obj.hide_set(False)
    obj.hide_viewport = False
    obj.hide_render = False
    obj.select_set(False)
    if is_shell: shells.append(obj)
# One visible reference target gives continuous snapping across separate panels.
for obj in shells: obj.select_set(True)
bpy.context.view_layer.objects.active = shells[0]
bpy.ops.object.join()
target = bpy.context.object
target.name = 'W140 · Поверхность для Shrinkwrap'
target['Назначение'] = 'Кузов, двери, капот, багажник и стёкла; поверхность для ручного моделирования'
# Origin remains on X=0, width X, forward -Y, up Z.
refs.hide_select = True
details.hide_select = True
for o in scene.objects: o.select_set(False)

# A single quad on the bonnet: a starting point, not an automatic body rebuild.
bvh = BVHTree.FromPolygons([v.co for v in target.data.vertices], [tuple(p.vertices) for p in target.data.polygons])
verts=[]
for x,y in [(0,-1.85),(.24,-1.85),(.24,-1.60),(0,-1.60)]:
    hit=bvh.ray_cast(Vector((x,y,3)),Vector((0,0,-1)))
    assert hit[0] is not None
    verts.append((x,y,hit[0].z+.002))
mesh=bpy.data.meshes.new('Новая сетка · один стартовый квад')
mesh.from_pydata(verts,[],[(0,1,2,3)]);mesh.update()
model=bpy.data.objects.new('Кузов · моделируй здесь',mesh);work.objects.link(model)
mesh.materials.append(newmat)
mirror=model.modifiers.new('01 · Симметрия X — Clipping','MIRROR')
mirror.use_axis=(True,False,False);mirror.use_clip=True;mirror.use_mirror_merge=True;mirror.merge_threshold=.001
wrap=model.modifiers.new('02 · Прилегание к W140 — 2 мм','SHRINKWRAP')
wrap.target=target;wrap.wrap_method='NEAREST_SURFACEPOINT';wrap.wrap_mode='ON_SURFACE';wrap.offset=.002
wrap.show_in_editmode=True;wrap.show_on_cage=True
model.show_wire=True;model.show_all_edges=True;model.show_in_front=True
model['Как продолжать']='Tab → выдели край квада → E. Mirror отражает по X; Shrinkwrap укладывает вершины на референс.'
scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1.;scene.unit_settings.length_unit='METERS'
scene.cursor.location=(0,0,0)
tool=scene.tool_settings
tool.use_snap=True;tool.snap_elements={'FACE_PROJECT'};tool.use_snap_self=False;tool.use_snap_nonedit=True;tool.use_snap_selectable=False;tool.use_snap_backface_culling=True;tool.use_snap_align_rotation=False
tool.mesh_select_mode=(True,False,False)
bpy.context.view_layer.active_layer_collection=bpy.context.view_layer.layer_collection.children[work.name]
model.select_set(True);bpy.context.view_layer.objects.active=model
scene['Оси']='X — ширина, -Y — перед, Z — вверх. Центр симметрии X=0. Размеры сохранены из исходника.'
scene['Источник']=str(SOURCE.relative_to(ROOT))
notes='''MERCEDES W140 — МОДЕЛИРОВАНИЕ ПО 3D-РЕФЕРЕНСУ

Объёмная модель из проекта заменяет чертежи. Это отдельная рабочая копия.
Исходник: Artifacts/MercedesW140/MercedesW140.blend.
Происхождение исходной модели от ИИ здесь дополнительно не проверялось.

СТАРТ
Выбран «Кузов · моделируй здесь»: один квад на половине капота.
Tab — редактирование, 2 — рёбра, выдели внешний край, E — продолжить сетку.
Mirror по X с Clipping отражает вторую половину. Shrinkwrap с отступом
2 мм укладывает вершины на кузов. Оба модификатора оставлены неприменёнными.
Привязка Face / Project включена; Shift+Tab — включить/выключить её.
Опорная модель закрыта от случайного выделения. Её поверхность остаётся
доступной для привязки, даже когда выделение запрещено.

ВИДЫ
Numpad 1 — спереди, 3 — сбоку, 7 — сверху, 5 — орто/перспектива.
Без цифрового блока: View > Viewpoint > Front / Right / Top.
Вращение — средняя кнопка мыши; Home — показать всё.
X — ширина, -Y — перед, Z — вверх; метрический масштаб исходника.

РАБОТА
Коллекция 01 — кузов и стёкла: общая цель Shrinkwrap.
Коллекция 02 — колёса и детали: можно скрыть глазом в Outliner.
Коллекция 03 — твоя сетка. Стартовый квад можно удалить и начать с другого места.
Для дверей, крыльев, капота и багажника создавай отдельные объекты при
необходимости: Shift+D или Shift+D → P > Selection, затем проверь модификаторы.
Для новой пустой сетки добавь Mirror по X и Shrinkwrap на
«W140 · Поверхность для Shrinkwrap», Offset 0.002 м.
Поверхность-референс включает окна: оконные проёмы формируй своей сеткой.
Границы деталей и отверстия проверяй со всех сторон — Shrinkwrap выбирает
ближайшую поверхность и у узких зазоров может требовать ручной правки.
In Front включён у рабочей сетки, чтобы рёбра оставались видны.
Subdivision не добавлен: плотность и направление квадов определяешь ты.

Это моделирование по существующей форме, а не точный заводской обмер.
Габариты и возможные неточности исходника сохранены без растягивания.
Оригинальные blend, чертежи и игровые файлы не менялись.
'''
bpy.data.texts.new('НАЧНИ ЗДЕСЬ').write(notes)
(OUT/'README.txt').write_text(notes)
rotation=Vector((6,-8,4.7)).to_track_quat('Z','Y')
for screen in bpy.data.screens:
 for area in screen.areas:
  if area.type=='VIEW_3D':
   sp=area.spaces.active;sp.clip_start=.005;sp.clip_end=100;sp.lens=55
   sp.shading.type='SOLID';sp.shading.light='STUDIO';sp.shading.color_type='MATERIAL'
   sp.shading.show_cavity=True;sp.shading.cavity_type='BOTH'
   sp.overlay.show_floor=False;sp.overlay.show_axis_x=False;sp.overlay.show_axis_y=False
   sp.region_3d.view_rotation=rotation;sp.region_3d.view_location=(0,0,.75);sp.region_3d.view_distance=7.5;sp.region_3d.view_perspective='ORTHO'
  elif area.type=='OUTLINER':
   area.spaces.active.show_restrict_column_select=True
# Inspection image; remove temporary camera before saving the modeling workspace.
scene.render.engine='BLENDER_WORKBENCH';scene.render.resolution_x=1400;scene.render.resolution_y=1000;scene.render.resolution_percentage=100
scene.display.shading.color_type='MATERIAL';scene.display.shading.light='STUDIO';scene.display.shading.show_cavity=True
cam=bpy.data.objects.new('Temporary preview',bpy.data.cameras.new('Temporary preview'));scene.collection.objects.link(cam);scene.camera=cam
cam.data.type='ORTHO';cam.data.ortho_scale=6.3
for name,pos in [('preview-front.png',(6,-8,4.7)),('preview-rear.png',(-6,8,4.2))]:
 cam.location=pos;cam.rotation_euler=(Vector((0,0,.75))-cam.location).to_track_quat('-Z','Y').to_euler()
 scene.render.filepath=str(OUT/name);bpy.ops.render.render(write_still=True)
scene.camera=None;data=cam.data;bpy.data.objects.remove(cam,do_unlink=True);bpy.data.cameras.remove(data)
bpy.ops.wm.save_as_mainfile(filepath=str(FILE),check_existing=False)
# Reload the actual deliverable and check the saved configuration.
bpy.ops.wm.open_mainfile(filepath=str(FILE))
s=bpy.context.scene;m=bpy.data.objects['Кузов · моделируй здесь'];t=bpy.data.objects['W140 · Поверхность для Shrinkwrap']
assert len(m.data.polygons)==1 and len(m.data.vertices)==4
assert m.modifiers[0].type=='MIRROR' and m.modifiers[0].use_clip
assert m.modifiers[1].target==t and abs(m.modifiers[1].offset-.002)<1e-6
assert bpy.data.collections['01 · Референс — кузов и стёкла'].hide_select
assert s.tool_settings.use_snap and not s.tool_settings.use_snap_selectable
assert bpy.context.view_layer.objects.active==m
assert all(o.type=='MESH' for o in s.objects)
assert not any(o.type=='EMPTY' for o in s.objects)
report={'file':str(FILE),'source':str(SOURCE),'reference_vertices':len(t.data.vertices),'reference_faces':len(t.data.polygons),'starter_quads':len(m.data.polygons),'mirror_clipping':True,'shrinkwrap_offset_m':.002,'reference_locked':True,'saved_reload_verified':True}
(OUT/'verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2))
print(json.dumps(report,ensure_ascii=False))
