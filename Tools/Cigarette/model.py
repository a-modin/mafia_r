"""Run from the project root with blender -b -t 4 -P Tools/Cigarette/model.py.
Dimensions are in mm. Both FBXs pivot at the mouth end, along the same axis.
"""
import math
import sys
import struct
import zlib
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

root = Path(sys.argv[sys.argv.index('--') + 1]) if '--' in sys.argv else Path.cwd()
folder = root / 'Assets/Driving/Models/Cigarette'
folder.mkdir(exist_ok=True, parents=True)
rng = np.random.default_rng(977)
tau = math.tau
width, height = 1024, 512
y, x = np.indices((height, width))
lit = y < 256


def save(name, rgb):
    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))
    pixels = np.clip(rgb, 0, 255).astype('uint8')
    data = b''.join(b'\x00' + row.tobytes() for row in pixels[::-1])
    path = folder / (name + '.png')
    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 2, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(data, 9)) + chunk(b'IEND', b''))
    return bpy.data.images.load(str(path.resolve()))


def noise(dx, dy):
    # Bilinearly interpolated noise. The first and last texels of a wrap meet.
    grid = rng.normal(size=(256 // dy, width // dx + 2))
    i, j = x // dx, y // dy
    fx, fy = (x % dx) / dx, (y % dy) / dy
    def row(k):
        return grid[k, i] * (1-fx) + grid[k, i+1] * fx
    return row(j % len(grid)) * (1-fy) + row((j+1) % len(grid)) * fy


def mix(a, b, weight):
    f = np.clip(weight, 0, 1)[..., None]
    return a * (1-f) + b * f


# Two unwrapped strips, plus local circular UV islands for the four end faces.
fiber, grit, flakes, cloud = noise(1, 1), noise(2, 2), noise(5, 4), noise(16, 16)
mm = (x - 12) / 10
paper = np.array([233., 230., 218.]) + (4*fiber + 3*grit + 3*cloud + 2*np.sin(1.38*x))[..., None]
paper -= (8*np.exp(-((y % 256 - 170)/2)**2))[..., None]
cork = np.array([197., 123., 56.]) + (10*cloud + 9*flakes + 7*fiber)[..., None]
cork = mix(cork, [255, 227, 157], (noise(3, 2) + .25*grit - .63)*1.8)
cork = mix(cork, [115, 59, 27], (-noise(3, 2) - 1.18)*1.5)
for at, span, color in [(18.55, .28, [116, 49, 29]), (19.15, .16, [250, 204, 102]),
                        (19.85, .45, [151, 59, 32]), (20.55, .15, [253, 218, 147])]:
    cork[np.abs(mm-at) <= span] = color
cork[(abs(mm-12.5) <= .09) & (y % 8 <= 1)] *= .48
rgb = np.where((mm < 21.3)[..., None], cork, paper)
rgb *= (1 - (abs(mm - 21.4) < .1) * .22)[..., None]
rgb = mix(rgb, [113, 62, 33], (~lit) * (.17 + .07*cloud + .05*flakes + .29*np.exp(-mm**2/22)))
# A thin char line, irregular burning paper and a broken light-grey crust.
dist = mm - np.where(lit, 73.2, 24.7) + .38*cloud + .13*flakes + .05*grit
rgb = mix(rgb, [157, 88, 35], (dist + 2.45) * .48)
rgb = mix(rgb, [40, 28, 23], (dist + 1.05)*1.9)
fracture = np.clip((abs(flakes + .33*grit + .23*cloud) - .07)*3.2, 0, 1)
ash = np.array([151., 148., 142.]) + (28*cloud + 25*flakes + 21*grit + 18*fiber)[..., None]
ash *= (.34 + .66*fracture)[..., None]
ash *= np.where(lit, 1, .66)[..., None]
rgb = mix(rgb, ash, (dist - .42 + flakes * .48) * 1.6)
heat = np.exp(-((dist-.75)/1.52)**2) + .63*np.exp(-((dist-2.7)/2.3)**2)*(1-fracture)
heat *= np.clip(.85 + .34*flakes + .19*grit + .33*cloud, 0, 1.4) * lit
for cx, cy, burnt in [(914, 128, True), (417, 384, True), (650, 384, False), (890, 384, False)]:
    r = np.hypot(x-cx, y-cy)/85
    island = r < 1.19
    if burnt:
        face = ash * (.5 + .45*r[..., None])
        heat[island] = (.94*lit*(1-fracture)*np.clip(.77 + .46*cloud, 0, 1))[island]
    else:
        face = np.array([226., 211., 175.]) + (18*fiber + 10*grit - 33*r**4)[..., None]
        if cx == 890:
            face = mix(face, [94, 41, 12], .91 - .72*r + .08*flakes + .06*grit)
        face[r > .92] = [189, 120, 55]
    rgb[island] = face[island]
glow = np.stack((255*heat, 99*heat**2, 12*heat**3), axis=2)
diffuse = save('Paper', rgb)
emission = save('Ember', glow)

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'


def material(name, burning):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    surface = nodes.get('Principled BSDF')
    surface.inputs['Roughness'].default_value = .82
    def texture(image, target, pos):
        n = nodes.new('ShaderNodeTexImage')
        n.location = pos
        n.image = image
        mat.node_tree.links.new(n.outputs['Color'], target)
        return n
    col = texture(diffuse, surface.inputs['Base Color'], (-620, 280))
    bump = nodes.new('ShaderNodeBump')
    bump.location = (-290, -50)
    bump.inputs['Strength'].default_value = .32
    bump.inputs['Distance'].default_value = .00008
    mat.node_tree.links.new(col.outputs['Color'], bump.inputs['Height'])
    mat.node_tree.links.new(bump.outputs['Normal'], surface.inputs['Normal'])
    if burning:
        texture(emission, surface.inputs['Emission Color'], (-610, -180))
        surface.inputs['Emission Strength'].default_value = 3.2
    return mat


def cigarette(burning):
    name = 'CigaretteLit' if burning else 'CigaretteButt'
    verts, faces, uvs = [], [], []
    n = 24
    def vertex(x, y, z):
        verts.append((x*.001, y*.001, z*.001))
        return len(verts)-1
    def face(indices, coords):
        faces.append(indices)
        uvs.extend((a/width, b/height) for a,b in coords)

    profile = [(0, 3.83), (.15, 3.99), (6, 4), (13, 3.99), (21.22, 4), (21.38, 3.9)]
    if burning:
        profile += [(44, 3.91), (70, 3.9), (72.6, 3.93), (73.3, 3.67),
                    (74.2, 3.57), (75.5, 3.75), (77.4, 3.56), (78.6, 3.29)]
    else:
        profile += [(22.8, 3.9), (24, 3.78), (24.8, 3.76), (25.5, 3.07), (26.8, 2.96), (27.5, 2.36)]
    rings = []
    for length, radius in profile:
        ring = []
        char = max(0, min(1, (length - (71 if burning else 23))/1.6))
        for k in range(n):
            angle = tau*k/n
            a, b = math.cos(angle), math.sin(angle)
            ripple = .28*math.sin(3*angle) + .18*math.cos(7*angle)
            r = radius + char*(ripple*.4 + rng.normal(0,.15))
            xx = length + char*(ripple + rng.normal(0,.23))
            yy, zz = a*r, b*r
            if not burning:
                # The pinch closes up into a kink just behind the crushed end.
                fold = math.exp(-((length-21.4)/2.7)**2)
                bend = max(0, length-19)
                xx += .41*a*min(bend/3,1) + fold*.32*math.sin(4*angle)
                yy = yy*(1.07 + fold*.15) - .49*bend + .33*math.sin(length*.29)
                zz *= .88 - .28*fold - .14*char
                zz += .34*fold*math.sin(5*angle) + .08*bend
            ring.append(vertex(xx, yy, zz))
        if rings:
            prev = rings[-1]
            u0, u1 = 12 + profile[len(rings)-1][0]*10, 12 + length*10
            for k in range(n):
                j = (k+1)%n
                v = (0 if burning else 256) + 4 + k*248/n
                face((prev[k],prev[j],ring[j],ring[k]), [(u0,v),(u0,v+248/n),(u1,v+248/n),(u1,v)])
        rings.append(ring)

    # Recessed filter and crumbled tip, closed even from an end-on view.
    for tip in (True, False):
        rim = rings[-1 if tip else 0]
        cx, cy = ((914,128) if burning else (417,384)) if tip else ((650,384) if burning else (890,384))
        def uv(k, radius):
            return cx + radius*math.cos(tau*k/n), cy + radius*math.sin(tau*k/n)
        center = np.mean([verts[i] for i in rim], axis=0)*1000
        center[0] += (.65 if burning else -.97) if tip else .1
        mid = vertex(*center)
        inner = []
        for i in rim:
            p = np.array(verts[i])*1000
            p = center + (p-center)*(.58 if tip else .91)
            if tip:
                p[0] += rng.normal(0,.30)
            inner.append(vertex(*p))
        for k in range(n):
            i, j = (k, (k+1)%n) if tip else ((k+1)%n, k)
            r = 49 if tip else 77
            face((rim[i],rim[j],inner[j],inner[i]), [uv(i,85), uv(j,85), uv(j,r), uv(i,r)])
            face((inner[i],inner[j],mid), [uv(i,r),uv(j,r),(cx,cy)])

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    layer = mesh.uv_layers.new(name='Surface')
    for loop, uv in zip(layer.data, uvs):
        loop.uv = uv
    for polygon in mesh.polygons:
        polygon.use_smooth = polygon.index < (len(profile)-3)*n
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    mesh.materials.append(material(name, burning))
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str((folder / (name+'.fbx')).resolve()), use_selection=True,
                             bake_anim=False, apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
                             use_triangles=True, path_mode='STRIP')
    return obj


long = cigarette(True)
stub = cigarette(False)


def render_preview():
    # A separate studio arrangement. The original transforms are exported above.
    for obj, x, y, angle in [(long, -.040, .012, -.10), (stub, .009, -.010, -.49)]:
        obj.location = (x, y, -min(v.co.z for v in obj.data.vertices))
        obj.rotation_euler.z = angle
    bpy.ops.mesh.primitive_plane_add(size=1)
    mat = bpy.data.materials.new('Slate')
    bpy.context.object.data.materials.append(mat)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    surface = nodes.get('Principled BSDF')
    surface.inputs['Base Color'].default_value = (.023, .030, .041, 1)
    surface.inputs['Roughness'].default_value = .78
    grain = nodes.new('ShaderNodeTexNoise')
    grain.inputs['Scale'].default_value = 3800
    bump = nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = .23
    bump.inputs['Distance'].default_value = .00008
    mat.node_tree.links.new(grain.outputs['Fac'], bump.inputs['Height'])
    mat.node_tree.links.new(bump.outputs['Normal'], surface.inputs['Normal'])
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 12
    scene.render.resolution_x = 1500
    scene.render.resolution_y = 940
    scene.world = bpy.data.worlds.new('Studio')
    scene.world.color = (.18, .19, .23)
    def aim(obj):
        obj.rotation_euler = (Vector((.003, .0, .003))-obj.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.ops.object.camera_add(location=(.055, -.145, .148))
    scene.camera = bpy.context.object
    aim(scene.camera)
    scene.camera.data.type = 'ORTHO'
    scene.camera.data.ortho_scale = .103
    scene.camera.data.clip_start = .001
    for pos, size, energy, color in [((-.052,-.023,.074), .069, .13, (1,.87,.72)),
                                      ((.048,.060,.047), .045, .12, (.70,.84,1))]:
        bpy.ops.object.light_add(type='AREA', location=pos)
        light = bpy.context.object
        light.data.size, light.data.energy, light.data.color = size, energy, color
        aim(light)
    scene.render.filepath = str((root / 'Artifacts/Cigarette/Preview.png').resolve())
    bpy.ops.render.render(write_still=True)


if 'preview' in sys.argv:
    render_preview()
