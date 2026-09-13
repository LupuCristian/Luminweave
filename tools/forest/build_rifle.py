"""Fit Lamoot's CC0 static OBJ to the existing Forest Expedition viewmodel contract.

Run with Blender 4.5 --background --disable-autoexec --python this_file -- --preview.
Only the pinned static OBJ is downloaded; no external scripts or Blender files run.
"""
from __future__ import annotations

import hashlib
import json
import math
from pathlib import Path
import sys
import urllib.request

import bmesh
import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / 'src/ForestExpedition/Assets/Art'
CACHE = ROOT / 'tools/forest/.cache/rifle'
OUTPUT = ART / 'Models/trail_rifle.fbx'
SOURCE_URL = 'https://opengameart.org/sites/default/files/highpoly_ak47.obj'
SOURCE_HASH = 'f6ec87cbdf8394a1c09ff42a3377b26da6149ea07024690a91307352506ef376'
SOCKETS = {
    'RifleGrip': (0, -.106, -.139), 'RifleSupport': (0, -.035, .205),
    'RifleMuzzle': (0, .017, .559), 'Grip_R': (0, -.106, -.139), 'Grip_L': (0, -.035, .205),
    'RifleBoltGrip': (.048, .032, .088), 'RifleEjection': (.029, .035, .060),
}
PIVOTS = {'RifleMagazine': (0, -.035, .020), 'RifleBolt': (0, .020, .035), 'RifleTrigger': (0, -.031, -.071)}


def point(value):
    x, y, z = value
    # FBX's right-handed axes are reflected on X by the Unity model importer.
    return Vector((-x, -z, y))


def unity(value):
    return [-value.x, value.z, -value.y]


def clear():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.scene.unit_settings.scale_length = 1


def source():
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / 'highpoly_ak47.obj'
    if not path.exists():
        request = urllib.request.Request(SOURCE_URL, headers={'User-Agent': 'ForestExpeditionAssetFetcher/1.0'})
        with urllib.request.urlopen(request, timeout=45) as response:
            data = response.read(1024 * 1024 + 1)
        if len(data) > 1024 * 1024 or hashlib.sha256(data).hexdigest() != SOURCE_HASH:
            raise ValueError('Rifle OBJ did not match the reviewed source hash/size limit.')
        path.write_bytes(data)
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != SOURCE_HASH:
        raise ValueError('Cached rifle source hash changed.')
    # The OBJ references an absent preview MTL. Strip just that reference from an
    # explicitly derived import copy; preserve and verify the original download.
    prepared = CACHE / 'rifle_geometry.obj'
    prepared.write_bytes(b'\n'.join(line for line in data.splitlines() if not line.startswith(b'mtllib ')) + b'\n')
    return prepared


def bounds(objects):
    vertices = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
    return (Vector(tuple(min(v[i] for v in vertices) for i in range(3))),
            Vector(tuple(max(v[i] for v in vertices) for i in range(3))))


def triangles(obj):
    return sum(len(polygon.vertices) - 2 for polygon in obj.data.polygons)


def material(name, prefix, metallic):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = nodes.get('Principled BSDF')
    shader.inputs['Metallic'].default_value = metallic
    for suffix, target in [('albedo', 'Base Color'), ('normal', 'Normal'), ('roughness', 'Roughness')]:
        texture = nodes.new('ShaderNodeTexImage')
        texture.image = bpy.data.images.load(str(ART / 'Textures' / f'{prefix}_{suffix}.png'), check_existing=True)
        texture.image.colorspace_settings.name = 'sRGB' if suffix == 'albedo' else 'Non-Color'
        output = texture.outputs['Color']
        if suffix == 'normal':
            normal = nodes.new('ShaderNodeNormalMap')
            links.new(output, normal.inputs['Color'])
            output = normal.outputs['Normal']
        elif suffix == 'roughness':
            # Matches Unity's 0.08..0.67 smoothness remap: r = 0.33 + 0.59 * r_source.
            remap = nodes.new('ShaderNodeMath')
            remap.operation = 'MULTIPLY_ADD'
            remap.inputs[1].default_value = .59
            remap.inputs[2].default_value = .33
            links.new(output, remap.inputs[0])
            output = remap.outputs[0]
        links.new(output, shader.inputs[target])
    return mat


def prepare_surface(obj, wood):
    mesh = obj.data
    topology = bmesh.new()
    topology.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(topology, faces=topology.faces)
    if all(edge.is_manifold for edge in topology.edges) and topology.calc_volume(signed=True) < 0:
        bmesh.ops.reverse_faces(topology, faces=topology.faces)
    for face in topology.faces:
        face.smooth = True
    for edge in topology.edges:
        edge.smooth = edge.is_manifold and edge.calc_face_angle() < math.radians(42)
    topology.to_mesh(mesh)
    topology.free()
    mesh.update()
    uv = mesh.uv_layers.new(name='SurfaceUV')
    for face in mesh.polygons:
        axis = max(range(3), key=lambda i: abs(face.normal[i]))
        for index in face.loop_indices:
            p = mesh.vertices[mesh.loops[index].vertex_index].co
            # Tileable material projection in metres. Wood grain follows the
            # stock/handguard length, with transverse coordinates on side faces.
            if wood:
                uv.data[index].uv = ((p.z if axis == 0 else p.x) / .6, -p.y / .6)
            else:
                uv.data[index].uv = ((-p.y, p.z) if axis == 0 else (p.x, -p.y) if axis == 2 else (p.x, p.z))
                uv.data[index].uv *= 4
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    weighted = obj.modifiers.new('Planar metal and rounded contour normals', 'WEIGHTED_NORMAL')
    weighted.keep_sharp = True
    weighted.weight = 50
    bpy.ops.object.modifier_apply(modifier=weighted.name)
    obj.select_set(False)


def combine(name, objects):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    result = bpy.context.object
    result.name = name
    bpy.context.scene.cursor.location = point(PIVOTS.get(name, (0, 0, 0)))
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    return result


def build():
    clear()
    bpy.ops.wm.obj_import(filepath=str(source()), forward_axis='NEGATIVE_Z', up_axis='Y')
    imported = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
    low, high = bounds(imported)
    center, scale = (low + high) * .5, .95 / max(high - low)
    for obj in imported:
        for vertex in obj.data.vertices:
            vertex.co = (obj.matrix_world @ vertex.co - center) * scale
        obj.matrix_world.identity()
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.mesh.separate(type='LOOSE')
        bpy.ops.object.mode_set(mode='OBJECT')
    parts = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
    if len(parts) != 92 or sum(triangles(obj) for obj in parts) != 30730:
        raise ValueError('Reviewed OBJ component topology changed.')

    def component(count):
        matches = [obj for obj in parts if triangles(obj) == count]
        if len(matches) != 1:
            raise ValueError(f'Expected a unique reviewed component with {count} triangles.')
        return matches[0]

    magazine, bolt, trigger = component(5304), component(374), component(168)
    wood_parts = {component(count) for count in (872, 790, 728, 644)}
    grip_bounds, support_bounds = bounds([component(790)]), bounds([component(872)])
    grip_z = sum(v.y for v in grip_bounds) * .5
    support_z = sum(v.y for v in support_bounds) * .5
    muzzle_part = max(parts, key=lambda obj: bounds([obj])[1].y)
    muzzle_low, muzzle_high = bounds([muzzle_part])
    barrel_x = (muzzle_low.x + muzzle_high.x) * .5
    barrel_y = (muzzle_low.z + muzzle_high.z) * .5
    metal = material('RifleMetal', 'rifle_metal', .85)
    wood = material('RifleWood', 'rifle_wood', 0)
    groups = {'RifleMetal': [], 'RifleWood': [], 'RifleMagazine': [magazine], 'RifleBolt': [bolt], 'RifleTrigger': [trigger]}
    for obj in parts:
        for vertex in obj.data.vertices:
            p = vertex.co
            if p.y <= support_z:
                forward = -.139 + (p.y - grip_z) / (support_z - grip_z) * (.205 + .139)
            else:
                forward = .205 + (p.y - support_z) / (muzzle_high.y - support_z) * (.552 - .205)
            # Counter the FBX -> Unity handedness reflection. The reviewed
            # charging handle/receiver controls must be on Unity +X (right).
            vertex.co = (barrel_x - p.x, -forward, p.z - barrel_y + .017)
        obj.data.materials.clear()
        obj.data.materials.append(wood if obj in wood_parts else metal)
        prepare_surface(obj, obj in wood_parts)
        if obj not in (magazine, bolt, trigger):
            groups['RifleWood' if obj in wood_parts else 'RifleMetal'].append(obj)
    outputs = [combine(name, objects) for name, objects in groups.items()]
    root = bpy.data.objects.new('trail_rifle', None)
    bpy.context.collection.objects.link(root)
    for obj in outputs:
        obj.parent = root
    for name, location in SOCKETS.items():
        node = bpy.data.objects.new(name, None)
        bpy.context.collection.objects.link(node)
        node.parent = root
        node.location = point(location)
    bpy.context.view_layer.update()
    low, high = bounds(outputs)
    bpy.ops.object.select_all(action='SELECT')
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(OUTPUT), use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', global_scale=1,
        axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=True,
        bake_anim=False, add_leaf_bones=False, mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False)
    report = {'file': OUTPUT.name, 'triangles': sum(triangles(obj) for obj in outputs),
        'dimensionsMetresXYZ': [high.x-low.x, high.z-low.z, high.y-low.y],
        'boundsUnity': {'minimum': [-high.x, low.z, -high.y], 'maximum': [-low.x, high.z, -low.y]},
        'parts': {obj.name: {'pivot': unity(obj.location), 'triangles': triangles(obj)} for obj in outputs},
        'markers': SOCKETS, 'sha256': hashlib.sha256(OUTPUT.read_bytes()).hexdigest()}
    validate(report)
    return report


def validate(report):
    clear()
    bpy.ops.import_scene.fbx(filepath=str(OUTPUT))
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
    low, high = bounds(meshes)
    restored = [high.x-low.x, high.z-low.z, high.y-low.y]
    if max(abs(a-b) for a,b in zip(restored, report['dimensionsMetresXYZ'])) > .001:
        raise ValueError('Rifle dimensions changed through FBX roundtrip.')
    for name, expected in {**SOCKETS, **PIVOTS}.items():
        obj = bpy.data.objects.get(name)
        if obj is None or max(abs(a-b) for a,b in zip(unity(obj.matrix_world.translation), expected)) > .001:
            raise ValueError(f'Rifle socket/pivot roundtrip failed: {name}')
    for obj in meshes:
        if not obj.data.uv_layers or not all(math.isfinite(c) for vertex in obj.data.vertices for c in vertex.co):
            raise ValueError(f'Invalid geometry/UV: {obj.name}')
        if any(abs(scale - 1) > .001 for scale in obj.scale):
            raise ValueError(f'Unexpected object scale: {obj.name}')
        if not all(math.isfinite(c) for normal in obj.data.corner_normals for c in normal.vector):
            raise ValueError(f'Invalid corner normals: {obj.name}')
    bolt = bpy.data.objects['RifleBolt']
    bolt_points = [unity(bolt.matrix_world @ vertex.co) for vertex in bolt.data.vertices]
    bolt_minimum = [min(p[i] for p in bolt_points) for i in range(3)]
    bolt_maximum = [max(p[i] for p in bolt_points) for i in range(3)]
    if bolt_minimum[0] < .005 or bolt_maximum[0] < .04:
        raise ValueError('Charging handle is not on the Unity right-hand side.')
    outer_tip = [p for p in bolt_points if p[0] > bolt_maximum[0] - .01]
    tip_centre = [sum(p[i] for p in outer_tip) / len(outer_tip) for i in range(3)]
    grip_error = math.sqrt(sum((a-b)**2 for a,b in zip(tip_centre, SOCKETS['RifleBoltGrip'])))
    if grip_error > .005:
        raise ValueError('Charging grip is not seated on the actual exterior handle tip.')
    report['chargingHandleTipCentre'] = tip_centre
    report['chargingGripTipErrorMetres'] = grip_error
    # Export the socket under the common root to avoid FBX's nested mesh/empty
    # axis bake ambiguity. RifleWeapon reparents it to the bolt preserving its
    # imported world pose before movement starts.
    report['chargingGripRuntimeParent'] = 'RifleBolt'
    report['boltUnityBounds'] = {'minimum': bolt_minimum, 'maximum': bolt_maximum}
    report['rightSideMechanismVerified'] = True
    report['roundtripVerified'] = True
    report['runtimeMeshCount'] = len(meshes)


def preview():
    # Read the export back; the preview verifies the delivered asset, not just an authoring scene.
    mats = {name: material(name, prefix, metallic) for name, prefix, metallic in
            [('RifleMetal', 'rifle_metal', .85), ('RifleWood', 'rifle_wood', 0)]}
    for obj in bpy.context.scene.objects:
        if obj.type != 'MESH': continue
        for slot in obj.material_slots:
            key = slot.material.name.split('.')[0]
            slot.material = mats[key]
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1400, 900
    scene.render.resolution_percentage = 100
    scene.world.color = (.1, .1, .1)
    scene.view_settings.view_transform = 'AgX'
    scene.render.image_settings.file_format = 'PNG'
    folder = ART / 'Preview~'
    folder.mkdir(exist_ok=True)
    for location, energy, size in [((1.2, -.8, 1.4), 80, 1.3), ((-.7, .4, .9), 120, 1), ((1, .7, .3), 35, 1.2)]:
        bpy.ops.object.light_add(type='AREA', location=location)
        light = bpy.context.object
        light.data.energy, light.data.size = energy, size
        light.rotation_euler = (-light.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.ops.object.camera_add(location=(1.4, .5, .4))
    camera = bpy.context.object
    camera.rotation_euler = (Vector((0, -.065, -.01)) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.type, camera.data.ortho_scale = 'ORTHO', 1.15
    scene.camera = camera
    scene.render.filepath = str(folder / 'trail_rifle_preview.png')
    bpy.ops.render.render(write_still=True)
    # The hip-fire anchor is (0.17,-0.10,0.45), yaw -10 degrees in Unity.
    # Place the camera at its equivalent offset behind the gun for a close view.
    camera.data.type, camera.data.lens = 'PERSP', 25
    # Blender's camera projection uses the opposite horizontal handedness to
    # the Unity +Z camera convention; offset the inspection camera accordingly.
    camera.location = point((.17, .10, -.45))
    camera.rotation_euler = (point((.17, .12, .9)) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = str(folder / 'trail_rifle_first_person.png')
    bpy.ops.render.render(write_still=True)


def main():
    if '--preview-only' in sys.argv:
        saved = json.loads((ART / 'rifle-manifest.json').read_text(encoding='utf-8'))
        validate(saved['model'])
        preview()
        return
    report = build()
    manifest = {'units': 'metres', 'axisUp': '+Y', 'axisForward': '+Z',
        'source': {'title': 'High-poly AK-47', 'author': 'Lamoot', 'license': 'CC0-1.0',
            'licenseUrl': 'https://creativecommons.org/publicdomain/zero/1.0/',
            'licenseEvidence': 'https://opengameart.org/content/high-poly-ak-47',
            'url': SOURCE_URL, 'bytes': 842609, 'sha256': SOURCE_HASH},
        'adaptation': 'Socket-fitted exterior with verified Unity +X charging handle, moving charging grip and right ejection socket; metre-scaled material UVs and outward weighted normals.',
        'model': report}
    (ART / 'rifle-manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    if '--preview' in sys.argv: preview()
    print('RIFLE_READY ' + json.dumps(report), flush=True)


if __name__ == '__main__':
    try:
        main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
