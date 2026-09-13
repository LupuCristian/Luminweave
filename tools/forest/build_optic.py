"""Author the compact field optic and verify its exported fit against the rifle.

Blender --background --disable-autoexec --python tools/forest/build_optic.py -- --preview
The CPU-only preview imports the delivered FBX alongside the existing rifle.
"""
from __future__ import annotations

import hashlib
import json
import math
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_rifle import ART, ROOT, bounds, clear, material as rifle_material, point, triangles, unity

OUTPUT = ROOT / 'src/ForestExpedition/Assets/Resources/WeaponOptics/field_optic.fbx'
AXIS_HEIGHT = .098
LENS_Z = -.134
PALETTE = {
    'OpticMetal': ((.073, .082, .084, 1), .78, .30),
    'OpticRubber': ((.018, .021, .022, 1), .02, .67),
    'OpticFasteners': ((.16, .17, .17, 1), .85, .26),
    'OpticMarkings': ((.55, .56, .48, 1), .45, .38),
    'OpticObjectiveGlass': ((.018, .064, .075, 1), .65, .08),
}
MATERIALS = {}


def finish(obj, name, surface, bevel=0):
    obj.name = name
    obj.data.materials.append(MATERIALS[surface])
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel:
        modifier = obj.modifiers.new('Machined edge chamfers', 'BEVEL')
        modifier.width, modifier.segments = bevel, 2
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    topology = bmesh.new()
    topology.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(topology, faces=topology.faces)
    for face in topology.faces: face.smooth = True
    for edge in topology.edges:
        edge.smooth = edge.is_manifold and edge.calc_face_angle() < math.radians(38)
    topology.to_mesh(obj.data)
    topology.free()
    modifier = obj.modifiers.new('Machined contour normals', 'WEIGHTED_NORMAL')
    modifier.keep_sharp = True
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    return obj


def block(name, center, size, surface='OpticMetal', bevel=.0007):
    bpy.ops.mesh.primitive_cube_add(size=1, location=point(center))
    obj = bpy.context.object
    obj.scale = (size[0], size[2], size[1])
    return finish(obj, name, surface, bevel)


def lathe(name, profile, surface='OpticMetal', center=(0, 0, 0), axis=(0, 0, 1), sides=64):
    """A closed radial/axial section; explicit profile corners retain chamfers."""
    origin = point(center)
    rotation = Vector((0, -1, 0)).rotation_difference(point(axis))
    vertices = [origin + rotation @ point((r*math.cos(a*2*math.pi/sides),
                  r*math.sin(a*2*math.pi/sides), z)) for z,r in profile for a in range(sides)]
    faces = [(ring*sides+i, ring*sides+(i+1)%sides,
              ((ring+1)%len(profile))*sides+(i+1)%sides, ((ring+1)%len(profile))*sides+i)
             for ring in range(len(profile)) for i in range(sides)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces); mesh.update()
    obj = bpy.data.objects.new(name, mesh); bpy.context.collection.objects.link(obj)
    return finish(obj, name, surface)


def band(name, z, radius, length, inner, surface='OpticMetal', center=(0,0,0), axis=(0,0,1), sides=64):
    bevel = min(.00055, length*.22)
    return lathe(name, [(z-length/2, inner), (z-length/2, radius-bevel),
        (z-length/2+bevel, radius), (z+length/2-bevel, radius),
        (z+length/2, radius-bevel), (z+length/2, inner)], surface, center, axis, sides)


def bolt(name, center, axis):
    band(name, 0, .00265, .0022, 0, 'OpticFasteners', center, axis, 6)
    end = tuple(center[i]+axis[i]*.00113 for i in range(3))
    band(name+' recessed drive', 0, .00125, .00008, 0, 'OpticRubber', end, axis, 6)


def build():
    clear()
    for key,(color,metallic,roughness) in PALETTE.items():
        mat = bpy.data.materials.new(key); mat.use_nodes=True
        shader = mat.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value = color
        shader.inputs['Metallic'].default_value = metallic
        shader.inputs['Roughness'].default_value = roughness
        MATERIALS[key] = mat
    # All optic-local mesh coordinates share the optical axis. The mount reaches
    # the measured receiver top at .060 m, not an assumed barrel-origin height.
    lathe('Continuous tapered body', [(-.131,.020),(-.131,.0224),(-.129,.023),
        (-.112,.023),(-.108,.0215),(-.087,.016),(-.083,.0155),(.087,.0155),
        (.094,.016),(.118,.0205),(.132,.021),(.137,.021),(.139,.0202),
        (.139,.0187),(.134,.0187),(.114,.0182),(.089,.0138),(-.081,.0138),
        (-.107,.019),(-.131,.020)])
    band('Ocular retaining bevel', -.132, .0235, .004, .020)
    band('Rubber eye guard', -.133, .024, .006, .020, 'OpticRubber')
    for index in range(8):
        band('Fine diopter ridge', -.125+index*.00155, .0237, .0007, .0227, 'OpticRubber')
    band('Objective retaining ring', .134, .0214, .005, .0187)
    band('Objective blue coating', .133, .0188, .0005, 0, 'OpticObjectiveGlass')
    # A low continuous side adapter meets the left receiver wall and wraps onto
    # a 6 mm rail. Ring bases are only 5 mm tall and share the continuous rail.
    block('Receiver side plate', (-.026,.043-AXIS_HEIGHT,-.011), (.006,.040,.138), bevel=.0014)
    block('Adapter upper bridge', (-.008,.066-AXIS_HEIGHT,-.005), (.039,.007,.156), bevel=.001)
    block('Continuous receiver rail', (0,.072-AXIS_HEIGHT,-.004), (.025,.006,.174), bevel=.0008)
    for z in (-.060,.060):
        block('Rail clamp foot', (0,.077-AXIS_HEIGHT,z), (.025,.005,.016))
        band('Close fitting tube ring', z, .0187, .013, .01535)
        for x in (-.0191,.0191):
            block('Split ring clamp lug', (x,-.001,z), (.0056,.007,.010), bevel=.0006)
            bolt('Ring cap screw', (x+math.copysign(.0031,x),-.001,z), (math.copysign(1,x),0,0))
        # Visible split beneath the upper cap, without breaking the main tube.
        for x in (-.0191,.0191):
            block('Ring joint seam', (x,-.001,z), (.0058,.00038,.0102), 'OpticRubber', 0)
    for z in (-.052,.035):
        bolt('Side adapter anchor', (-.0303,.042-AXIS_HEIGHT,z), (-1,0,0))
    # Compact adjustment caps and readable index marks, with fine knurling.
    for label,axis,center in [('Elevation',(0,1,0),(0,.019,.014)),('Windage',(1,0,0),(.019,0,.014))]:
        band(label+' shoulder', 0, .010, .009, 0, center=center, axis=axis)
        cap = tuple(center[i]+axis[i]*.0055 for i in range(3))
        band(label+' adjustment cap', 0, .0105, .006, 0, center=cap, axis=axis)
        # Geometry ribs catch grazing light even without a normal-map texture.
        tangent = Vector((1,0,0)) if axis[1] else Vector((0,1,0))
        cross = Vector(axis).cross(tangent)
        for index in range(32):
            angle=index*math.pi/16
            radial=tangent*math.cos(angle)+cross*math.sin(angle)
            location=tuple(cap[i]+radial[i]*.0105 for i in range(3))
            band(label+' knurl',0,.00042,.0042,0,center=location,axis=axis,sides=6)
    for i in range(9):
        a=(i-4)*.20
        position=(math.sin(a)*.02374,math.cos(a)*.02374,-.115)
        mark=block('Diopter index',position,(.00042,.00018,.0017 if i%2==0 else .0010),'OpticMarkings',0)
        mark.rotation_euler[1]=-a
    outputs=[]
    for surface in PALETTE:
        meshes=[obj for obj in bpy.context.scene.objects if obj.type=='MESH' and obj.data.materials[0].name==surface]
        bpy.ops.object.select_all(action='DESELECT')
        for obj in meshes: obj.select_set(True)
        bpy.context.view_layer.objects.active=meshes[0]
        if len(meshes)>1: bpy.ops.object.join()
        obj=bpy.context.object; obj.name=surface
        bpy.context.scene.cursor.location=(0,0,0); bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
        outputs.append(obj)
    root=bpy.data.objects.new('field_optic',None); bpy.context.collection.objects.link(root)
    for obj in outputs: obj.parent=root
    marker=bpy.data.objects.new('OcularLens',None); bpy.context.collection.objects.link(marker)
    marker.parent=root; marker.location=point((0,0,LENS_Z))
    bpy.ops.object.select_all(action='SELECT')
    OUTPUT.parent.mkdir(parents=True,exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(OUTPUT),use_selection=True,object_types={'MESH','EMPTY'},
        apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',global_scale=1,
        axis_forward='-Z',axis_up='Y',use_space_transform=True,bake_space_transform=True,
        bake_anim=False,add_leaf_bones=False,mesh_smooth_type='FACE',path_mode='STRIP',embed_textures=False)
    report={'file':str(OUTPUT.relative_to(ROOT)).replace('\\','/'),'bytes':OUTPUT.stat().st_size,
        'sha256':hashlib.sha256(OUTPUT.read_bytes()).hexdigest(),
        'ocularDiameterMetres':.048,'tubeDiameterMetres':.031,'objectiveDiameterMetres':.0428,
        'lengthMetres':.275,'axisHeightMetres':AXIS_HEIGHT,'lensRadiusMetres':.020,'lensLocalZ':LENS_Z,
        'triangles':sum(triangles(obj) for obj in outputs),'materialSlots':list(PALETTE)}
    verify(report)
    (ART/'optic-manifest.json').write_text(json.dumps({'source':'Original project-authored static game optic; no downloaded scope model.',
        'generator':'tools/forest/build_optic.py','units':'metres','axisUp':'+Y','axisForward':'+Z','model':report},indent=2)+'\n',encoding='utf-8')
    return report


def verify(report):
    clear(); bpy.ops.import_scene.fbx(filepath=str(OUTPUT),use_anim=False)
    meshes=[obj for obj in bpy.context.scene.objects if obj.type=='MESH']
    low,high=bounds(meshes)
    if abs(high.y-low.y-.275)>.0003: raise ValueError('Optic FBX length changed.')
    if len(meshes)!=len(PALETTE): raise ValueError('Optic material groups changed.')
    marker=bpy.data.objects.get('OcularLens')
    if marker is None or (marker.matrix_world.translation-point((0,0,LENS_Z))).length>.0001:
        raise ValueError('Lens marker did not survive export.')
    for obj in meshes:
        if any(abs(scale-1)>.0001 for scale in obj.scale): raise ValueError('Unexpected optic scale.')
        if not all(math.isfinite(c) for v in obj.data.vertices for c in v.co): raise ValueError('Invalid mesh vertex.')
    # The delivered mount overlaps the actual receiver-side vertices. Measure
    # the underlying receiver crown rather than the taller forward sight.
    bpy.ops.import_scene.fbx(filepath=str(ART/'Models/trail_rifle.fbx'),use_anim=False)
    rifle=bpy.data.objects['RifleMetal']
    points=[rifle.matrix_world@v.co for v in rifle.data.vertices]
    receiver=[p for p in points if -.08 < -p.y < .025 and abs(p.x)<.021]
    top=max(p.z for p in receiver)
    if not .056 < top < .065: raise ValueError('Rifle receiver changed; refit scope mount.')
    report.update(roundtripVerified=True,runtimeMeshCount=len(meshes),receiverTopMetres=top,
                  railUndersideMetres=.069,ringFootBottomMetres=.0745,
                  boundsUnity={'minimum':unity(Vector((low.x,high.y,low.z))),
                               'maximum':unity(Vector((high.x,low.y,high.z)))})
    # Preview uses the exported asset, offset exactly as the game does.
    optic=bpy.data.objects['field_optic']; optic.location+=point((0,AXIS_HEIGHT,0))


def preview():
    for obj in bpy.context.scene.objects:
        if obj.type!='MESH': continue
        for slot in obj.material_slots:
            key=slot.material.name.split('.')[0]
            if key in PALETTE:
                color,metallic,roughness=PALETTE[key]
                mat=bpy.data.materials.new(key+' preview'); mat.use_nodes=True
                shader=mat.node_tree.nodes.get('Principled BSDF')
                shader.inputs['Base Color'].default_value=color
                shader.inputs['Metallic'].default_value=metallic
                shader.inputs['Roughness'].default_value=roughness
                slot.material=mat
            elif key in ('RifleMetal','RifleWood'):
                slot.material=rifle_material(key+' preview','rifle_metal' if key=='RifleMetal' else 'rifle_wood',.85 if key=='RifleMetal' else 0)
    scene=bpy.context.scene; scene.render.engine='CYCLES'; scene.cycles.device='CPU'
    scene.cycles.samples=32; scene.cycles.use_denoising=True
    scene.render.threads_mode='FIXED'; scene.render.threads=6
    scene.render.resolution_x,scene.render.resolution_y=1500,940
    scene.render.resolution_percentage=100; scene.render.image_settings.file_format='PNG'
    scene.world.color=(.13,.13,.13); scene.view_settings.view_transform='AgX'
    for location,energy,size in [((-.65,.25,.9),95,.9),((.5,-.4,.55),75,.7),((.25,.65,.2),45,.6)]:
        bpy.ops.object.light_add(type='AREA',location=location); light=bpy.context.object
        light.data.energy,light.data.size=energy,size
        light.rotation_euler=(-light.location).to_track_quat('-Z','Y').to_euler()
    bpy.ops.object.camera_add(location=point((-.50,.36,-.47))); camera=bpy.context.object
    camera.rotation_euler=(point((0,.032,-.005))-camera.location).to_track_quat('-Z','Y').to_euler()
    camera.data.type='ORTHO'; camera.data.ortho_scale=.49; scene.camera=camera
    folder=ROOT/'artifacts/forest/screenshots'; folder.mkdir(parents=True,exist_ok=True)
    scene.render.filepath=str(folder/'optic-compact-mount-preview.png'); bpy.ops.render.render(write_still=True)
    # Blender's camera handedness mirrors the Unity +Z-forward view convention.
    camera.location=point((.20,.17,-.40))
    camera.rotation_euler=(point((.025,.19,.85))-camera.location).to_track_quat('-Z','Y').to_euler()
    camera.data.type='PERSP'; camera.data.lens=26
    scene.render.filepath=str(folder/'optic-compact-carried-preview.png'); bpy.ops.render.render(write_still=True)


if __name__=='__main__':
    try:
        if '--preview-only' in sys.argv:
            report=json.loads((ART/'optic-manifest.json').read_text(encoding='utf-8'))['model']
            verify(report)
        else:
            report=build()
        if '--preview' in sys.argv or '--preview-only' in sys.argv: preview()
        print('OPTIC_READY '+json.dumps(report),flush=True)
    except Exception:
        import traceback
        traceback.print_exc(); sys.exit(1)
