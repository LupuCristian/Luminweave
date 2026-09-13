"""Adapt the verified CC0 Kelgar rabbit, preserving its baked source animation.

blender --background --disable-autoexec --python tools/forest/build_rabbit.py -- --stage --preview
"""
from __future__ import annotations
import hashlib,json,subprocess,sys,urllib.request
from pathlib import Path
import bpy
from mathutils import Matrix,Vector

ROOT=Path(__file__).resolve().parents[2]
CACHE=ROOT/'tools/forest/.cache/rabbit'
ART=CACHE/'candidate' if '--stage' in sys.argv else ROOT/'src/ForestExpedition/Assets/Art'
URL='https://opengameart.org/sites/default/files/rabbit-FBX.7z'
ARCHIVE_HASH='dacae75ed379be049d7ab79ee228454f47333b91c2f023df4b969f3b1cf97715'
FBX_HASH='d6f76df69c142dc6b0e7e1d6790a8380c2a44fb48038ed3a1607e9d6cdc35016'

def source():
    CACHE.mkdir(parents=True,exist_ok=True);path=CACHE/'rabbit-FBX.7z'
    if not path.exists():
        with urllib.request.urlopen(urllib.request.Request(URL,headers={'User-Agent':'ForestExpedition/1.0'}),timeout=45) as response:data=response.read(6*1024*1024+1)
        if len(data)>6*1024*1024 or hashlib.sha256(data).hexdigest()!=ARCHIVE_HASH:raise ValueError('Rabbit archive differs from reviewed source')
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest()!=ARCHIVE_HASH:raise ValueError('Rabbit cache hash changed')
    allowed={'texture/Fur-skin.png','texture/rabbit-NORM.png','texture/rabbit-skinn.png','License.txt','rabbit.fbx','texture/'}
    if set(subprocess.check_output(['tar','-tf',str(path)],text=True).splitlines())!=allowed:raise ValueError('Unexpected rabbit archive paths')
    subprocess.run(['tar','-xf',str(path),'-C',str(CACHE)],check=True)
    fbx=CACHE/'rabbit.fbx'
    if hashlib.sha256(fbx.read_bytes()).hexdigest()!=FBX_HASH:raise ValueError('Rabbit source FBX changed')
    return fbx

def curves(action):
    if action.is_action_legacy:return action.fcurves
    return [curve for layer in action.layers for strip in layer.strips for slot in action.slots
        for curve in (strip.channelbag(slot).fcurves if strip.channelbag(slot) else [])]

def unity(value):return [value.x,value.z,-value.y]
def bounds(meshes):
    points=[o.matrix_world@v.co for o in meshes for v in o.data.vertices]
    return Vector([min(p[i] for p in points) for i in range(3)]),Vector([max(p[i] for p in points) for i in range(3)])

def material(name,prefix,albedo_file,normal_file=None):
    records=[];mat=bpy.data.materials.new(name);mat.use_nodes=True
    shader=mat.node_tree.nodes.get('Principled BSDF');shader.inputs['Roughness'].default_value=.86
    for suffix,filename in [('albedo',albedo_file),('normal',normal_file)]:
        if filename is None:continue
        source_path=CACHE/'texture'/filename;target=ART/'Textures'/(prefix+'_'+suffix+'.png');target.write_bytes(source_path.read_bytes())
        image=bpy.data.images.load(str(target),check_existing=False);image.colorspace_settings.name='sRGB' if suffix=='albedo' else 'Non-Color'
        node=mat.node_tree.nodes.new('ShaderNodeTexImage');node.image=image
        if suffix=='albedo':
            mat.node_tree.links.new(node.outputs['Color'],shader.inputs['Base Color'])
            if name=='RabbitFur':mat.node_tree.links.new(node.outputs['Alpha'],shader.inputs['Alpha'])
        else:
            normal=mat.node_tree.nodes.new('ShaderNodeNormalMap');normal.inputs['Strength'].default_value=.45
            mat.node_tree.links.new(node.outputs['Color'],normal.inputs['Color']);mat.node_tree.links.new(normal.outputs['Normal'],shader.inputs['Normal'])
        records.append({'name':name,'prefix':prefix,'file':'Textures/'+target.name,'sha256':hashlib.sha256(target.read_bytes()).hexdigest(),'sourceFile':'texture/'+filename,'license':'CC0-1.0'})
    return mat,records

def prepare():
    for o in list(bpy.context.scene.objects):bpy.data.objects.remove(o,do_unlink=True)
    bpy.ops.import_scene.fbx(filepath=str(source()),use_anim=True)
    rig=bpy.data.objects['Armature'];meshes=[bpy.data.objects['Rabbit'],bpy.data.objects['Fur']]
    rig.animation_data_clear();rig.data.pose_position='REST'
    for bone in rig.pose.bones:bone.matrix_basis=Matrix.Identity(4)
    bpy.context.view_layer.update();lower,upper=bounds(meshes);scale=.48/(upper.y-lower.y)
    normalize=Matrix.Scale(scale,4)@Matrix.Translation((0,-(upper.y+lower.y)*.5,-lower.z))
    original={obj:obj.matrix_world.copy() for obj in [rig]+meshes}
    for obj in [rig]+meshes:obj.matrix_world=normalize@original[obj]
    bpy.ops.object.select_all(action='DESELECT')
    for obj in [rig]+meshes:obj.select_set(True)
    bpy.context.view_layer.objects.active=rig;bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    for action in list(bpy.data.actions):
        name=action.name.rsplit('|',1)[-1]
        if name not in {'Running','Sitting.000','Guarding','Dead','Jump'}:bpy.data.actions.remove(action);continue
        action.name={'Sitting.000':'RabbitIdle','Running':'RabbitRun','Guarding':'RabbitAlert','Dead':'RabbitDead','Jump':'RabbitJump'}[name]
        action.use_fake_user=True
        for curve in curves(action):
            if curve.data_path.endswith('location'):
                for key in curve.keyframe_points:key.co.y*=scale;key.handle_left.y*=scale;key.handle_right.y*=scale
    bpy.context.view_layer.objects.active=rig;bpy.ops.object.mode_set(mode='EDIT')
    for bone in list(rig.data.edit_bones):
        if bone.name.startswith('IK_') or bone.name.endswith('_end'):rig.data.edit_bones.remove(bone)
    bpy.ops.object.mode_set(mode='OBJECT')
    # The FBX exporter rejects an entire action if even one channel names a
    # removed authoring/control bone. Retain the already-baked deform channels.
    for action in bpy.data.actions:
        for curve in list(action.fcurves):
            try:rig.path_resolve(curve.data_path)
            except ValueError:action.fcurves.remove(curve)
    for mesh in meshes:
        for vertex in mesh.data.vertices:
            total=sum(g.weight for g in vertex.groups)
            if total<.01:raise ValueError('Unweighted rabbit vertex')
            for group in vertex.groups:mesh.vertex_groups[group.group].add([vertex.index],group.weight/total,'REPLACE')
        bpy.context.view_layer.objects.active=mesh
        if mesh.name=='Rabbit':
            sub=mesh.modifiers.new('Rabbit silhouette','SUBSURF');sub.levels=1;bpy.ops.object.modifier_apply(modifier=sub.name)
        for polygon in mesh.data.polygons:polygon.use_smooth=True
    coat,records=material('RabbitCoat','rabbit_coat','rabbit-skinn.png','rabbit-NORM.png')
    fur,fur_records=material('RabbitFur','rabbit_fur','Fur-skin.png');records+=fur_records
    for mesh,mat in zip(meshes,(coat,fur)):mesh.data.materials.clear();mesh.data.materials.append(mat)
    rig.data.pose_position='POSE';rig.animation_data_create()
    for action in bpy.data.actions:
        track=rig.animation_data.nla_tracks.new();track.name=action.name
        strip=track.strips.new(action.name,1,action);strip.action_slot=action.slots[0]
    return rig,meshes,records

def export(rig,meshes,records):
    bpy.context.view_layer.update();expected={b.name:unity(rig.matrix_world@b.head_local) for b in rig.data.bones}
    expected_lower,expected_upper=bounds(meshes)
    path=ART/'Models/rabbit.fbx';bpy.ops.object.select_all(action='DESELECT')
    for o in [rig]+meshes:o.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={'MESH','ARMATURE'},axis_forward='-Z',axis_up='Y',
        apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=False,add_leaf_bones=False,use_armature_deform_only=True,
        bake_anim=True,bake_anim_use_all_actions=False,bake_anim_use_nla_strips=True,bake_anim_simplify_factor=0,path_mode='STRIP')
    for o in list(bpy.context.scene.objects):bpy.data.objects.remove(o,do_unlink=True)
    for action in list(bpy.data.actions):bpy.data.actions.remove(action)
    bpy.ops.import_scene.fbx(filepath=str(path),use_anim=True)
    rig=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE');meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
    for name,point in expected.items():
        actual=unity(rig.matrix_world@rig.data.bones[name].head_local)
        if max(abs(a-b) for a,b in zip(point,actual))>.001:raise ValueError('Rabbit pivot changed '+name)
    for mesh in meshes:
        if not mesh.data.uv_layers or not any(m.type=='ARMATURE' for m in mesh.modifiers):raise ValueError('Rabbit skin/UV missing')
        for vertex in mesh.data.vertices:
            if abs(sum(g.weight for g in vertex.groups)-1)>.002:raise ValueError('Rabbit weight normalization failed')
        for slot in mesh.material_slots:slot.material=bpy.data.materials[slot.material.name.split('.')[0]]
    run=next(a for a in bpy.data.actions if 'RabbitRun' in a.name)
    rig.animation_data_create();rig.animation_data.action=run;rig.animation_data.action_slot=run.slots[0]
    bpy.context.scene.frame_set(1);graph=bpy.context.evaluated_depsgraph_get()
    body=next(o for o in meshes if o.name.startswith('Rabbit'))
    before=[v.co.copy() for v in body.evaluated_get(graph).data.vertices]
    bpy.context.scene.frame_set(9);after=[v.co.copy() for v in body.evaluated_get(graph).data.vertices]
    displacement=max((a-b).length for a,b in zip(before,after))
    if not .025<displacement<.65:raise ValueError('Rabbit source run failed deformation/scale gate '+str(displacement))
    lower,upper=bounds(meshes);tris=sum(len(p.vertices)-2 for o in meshes for p in o.data.polygons)
    if tris>10000 or max(abs((upper-lower)[i]-(expected_upper-expected_lower)[i]) for i in range(3))>.001:
        raise ValueError('Rabbit geometry budget/roundtrip dimensions changed')
    required={'RabbitRun','RabbitIdle','RabbitAlert','RabbitDead','RabbitJump'}
    if not all(any(name in action.name for action in bpy.data.actions) for name in required):raise ValueError('A source animation was lost')
    pose_bounds=[]
    for action in bpy.data.actions:
        rig.animation_data.action=action;rig.animation_data.action_slot=action.slots[0]
        low=float('inf');high=float('-inf')
        first,last=action.frame_range
        for frame in (first,(first+last)*.5,last):
            bpy.context.scene.frame_set(round(frame))
            for obj in meshes:
                evaluated=obj.evaluated_get(graph)
                for vertex in evaluated.data.vertices:
                    height=(obj.matrix_world@vertex.co).z;low=min(low,height);high=max(high,height)
        pose_bounds.append({'clip':action.name,'minimumHeight':low,'maximumHeight':high})
    report={'source':{'page':'https://opengameart.org/content/rabbit-0','url':URL,'authors':['Čestmír Dammer (CDmir)','TinyWorlds'],
        'license':'CC0-1.0','archiveSha256':ARCHIVE_HASH,'fbxSha256':FBX_HASH},'file':'Models/rabbit.fbx','sha256':hashlib.sha256(path.read_bytes()).hexdigest(),
        'triangles':tris,'dimensionsMetresXYZ':[upper.x-lower.x,upper.z-lower.z,upper.y-lower.y],'bones':expected,
        'roundtripVerified':True,'runDeformationMetres':displacement,'animations':[{'name':a.name,'frames':list(a.frame_range)} for a in bpy.data.actions],
        'materials':records,'poseBoundsMetres':pose_bounds,'units':'metres','up':'+Y','forward':'+Z'}
    (ART/'rabbit-manifest.json').write_text(json.dumps(report,indent=2)+'\n')
    return rig,meshes

def preview(rig,meshes):
    idle=next(a for a in bpy.data.actions if 'RabbitIdle' in a.name);rig.animation_data.action=idle;rig.animation_data.action_slot=idle.slots[0];bpy.context.scene.frame_set(30)
    center=Vector((0,0,.19));bpy.ops.object.camera_add(location=center+Vector((.65,-.9,.4)))
    camera=bpy.context.object;camera.rotation_euler=(center-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.type='ORTHO';camera.data.ortho_scale=.66
    scene=bpy.context.scene;scene.camera=camera;scene.world.color=(.08,.08,.08)
    for pos,power in [((1,-2,3),250),((-2,-1,2),140)]:
        bpy.ops.object.light_add(type='AREA',location=pos);light=bpy.context.object;light.data.energy=power;light.data.size=2;light.rotation_euler=(center-light.location).to_track_quat('-Z','Y').to_euler()
    scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=32;scene.cycles.use_denoising=True
    scene.render.resolution_x=1100;scene.render.resolution_y=1000;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX';scene.render.filepath=str(ART/'Preview~/rabbit_preview.png')
    bpy.ops.render.render(write_still=True)

def main():
    for folder in ('Models','Textures','Preview~'):(ART/folder).mkdir(parents=True,exist_ok=True)
    rig,meshes,records=prepare();rig,meshes=export(rig,meshes,records)
    if '--preview' in sys.argv:preview(rig,meshes)
    print('RABBIT_ASSET_READY '+str(ART),flush=True)

if __name__=='__main__':
    try:main()
    except Exception:
        import traceback
        traceback.print_exc();sys.exit(1)
