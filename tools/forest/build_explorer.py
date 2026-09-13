"""Build continuous CC0 anatomy, fitted outdoor clothing and articulated gloves.

blender --background --disable-autoexec --python tools/forest/build_explorer.py -- --stage --preview
Omit --stage to promote the verified FBX and photographed material maps.
"""
from __future__ import annotations

import hashlib
import json
import math
from pathlib import Path
import shutil
import subprocess
import sys
import urllib.request

import bpy
import bmesh
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_wildlife as original
import explorer_anatomy

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "tools/forest/.cache/explorer"
ART = CACHE / "candidate" if "--stage" in sys.argv else ROOT / "src/ForestExpedition/Assets/Art"
SOURCE_URL = "https://opengameart.org/sites/default/files/fps%20arms.7z"
SOURCE_HASH = "31f6c7bd5caea8856c4aafca8461f38a3c8bfdd3d8f05c898e403b9475e54562"
MAPS = (
    ("brown_leather", "ExplorerLeather", "explorer_leather", "albedo", "albedo", "e3d2b4be0c73560e7ca061743a803531bff565a50ba6eee3ad77c6001d775feb"),
    ("brown_leather", "ExplorerLeather", "explorer_leather", "normal", "nor_gl", "a9a3f2bf3d04c0ffefc97fbe6aa7b9ed56992359a9a97e37571faa6a15aeefd3"),
    ("brown_leather", "ExplorerLeather", "explorer_leather", "roughness", "rough", "f41d74519a09f24e5a58b0c3bd2f2439f292ab8c3553d6e88ed0cbca690c6e73"),
    ("stretch_poplin", "ExplorerFabric", "explorer_fabric", "albedo", "diff", "1963cd120367ff214d8aa1381a032294c386128be7fb1d72d690c7db26b35898"),
    ("stretch_poplin", "ExplorerFabric", "explorer_fabric", "normal", "nor_gl", "f1eaad0dfdcf128c65a39ec395b885796eac8b1e6a7fd5ff53e8dcb51a5a32b2"),
    ("stretch_poplin", "ExplorerFabric", "explorer_fabric", "roughness", "rough", "75c83c146680866d66cb6e63b4e177a5a38c73374435db6da3a8678df6800bd4"),
)


def download(url, path, expected, limit=32 * 1024 * 1024):
    if not path.exists():
        request = urllib.request.Request(url, headers={"User-Agent": "ForestExpedition/1.0"})
        with urllib.request.urlopen(request, timeout=45) as response:
            data = response.read(limit + 1)
        if len(data) > limit or hashlib.sha256(data).hexdigest() != expected:
            raise ValueError("Source hash/size mismatch: " + url)
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError("Cached source hash mismatch: " + str(path))
    return path


def source():
    archive = download(SOURCE_URL, CACHE / "fps-arms.7z", SOURCE_HASH, 2 * 1024 * 1024)
    allowed = {"new_diff.png", "FPS ARMS RIG 1 test anim.blend", "FPS ARMS RIG 1.blend", "FPS ARMS RIG 1 test.fbx", "FPS ARMS RIG 1.fbx"}
    entries = subprocess.check_output(["tar", "-tf", str(archive)], text=True).splitlines()
    if set(entries) != allowed: raise ValueError("Unexpected paths in the verified arms archive")
    path = CACHE / "FPS ARMS RIG 1.blend"
    if not path.exists(): subprocess.run(["tar", "-xf", str(archive), "-C", str(CACHE)], check=True)
    if hashlib.sha256(path.read_bytes()).hexdigest() != "5c41f224f40525fa2f09c1168b3df638fc0b401ba5e59ae7fad6f88369fd6f82":
        raise ValueError("Extracted arms blend differs from the verified archive")
    return path


def materials():
    result = {}
    for slug, name, prefix, suffix, source_suffix, expected in MAPS:
        url = f"https://dl.polyhaven.org/file/ph-assets/Textures/png/2k/{slug}/{slug}_{source_suffix}_2k.png"
        cached = download(url, CACHE / f"{slug}_{suffix}.png", expected)
        target = ART / "Textures" / f"{prefix}_{suffix}.png"
        shutil.copyfile(cached, target)
        image = bpy.data.images.load(str(target), check_existing=False)
        image.colorspace_settings.name = "sRGB" if suffix == "albedo" else "Non-Color"
        if name not in result:
            material = bpy.data.materials.new(name); material.use_nodes = True
            material.diffuse_color = (.16, .10, .055, 1) if name == "ExplorerLeather" else (.15, .20, .12, 1)
            result[name] = material
        material = result[name]; nodes = material.node_tree.nodes; links = material.node_tree.links
        shader = nodes.get("Principled BSDF"); texture = nodes.new("ShaderNodeTexImage"); texture.image = image
        if suffix == "albedo":
            tint=nodes.new("ShaderNodeMixRGB");tint.blend_type="MULTIPLY";tint.inputs[0].default_value=1
            tint.inputs[2].default_value=(1,1,1,1) if name=="ExplorerLeather" else (.28,.31,.45,1)
            links.new(texture.outputs["Color"],tint.inputs[1]);links.new(tint.outputs["Color"],shader.inputs["Base Color"])
        elif suffix == "roughness": links.new(texture.outputs["Color"], shader.inputs["Roughness"])
        else:
            normal = nodes.new("ShaderNodeNormalMap"); normal.inputs["Strength"].default_value = .4
            links.new(texture.outputs["Color"], normal.inputs["Color"]); links.new(normal.outputs["Normal"], shader.inputs["Normal"])
    return result


def original_body():
    # Reuse the original body generator in an isolated output directory. Only its
    # torso, trousers, boots and shadow head are retained; no rigid arms survive.
    original.ART = CACHE / "original"; original.MODELS = original.ART / "Models"; original.TEXTURES = original.ART / "Textures"
    original.MODELS.mkdir(parents=True, exist_ok=True); original.TEXTURES.mkdir(parents=True, exist_ok=True)
    for name, prefix, color, kind in (
        ("ExplorerJacket", "explorer_jacket", (.082,.122,.105), "cloth"),
        ("ExplorerTrousers", "explorer_trousers", (.11,.13,.11), "cloth"),
        ("ExplorerBoots", "explorer_boots", (.04,.028,.021), "leather"),
        ("ExplorerGloves", "explorer_gloves", (.042,.039,.034), "leather")):
        original.make_material(name, prefix, color, kind)
    original.explorer()
    for obj in list(bpy.context.scene.objects):
        if obj.name.startswith(("UpperArm_", "Forearm_", "Hand_", "Grip_")):
            bpy.data.objects.remove(obj, do_unlink=True)
    return [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]


def point(x, y, z): return Vector((x, -z, y))
def unity(v): return [v.x, v.z, -v.y]


def mapped_name(name):
    side = "R" if name.endswith(".L") else "L"
    stem = name.rsplit(".", 1)[0]
    simple = {"upper_arm": "UpperArm", "forearm": "Forearm", "hand": "Hand"}
    if stem in simple: return simple[stem] + "_" + side
    if stem.startswith("palm_"): return "Palm" + stem[5:].title() + "_" + side
    finger, number = stem.rsplit(".", 1)
    return finger.removeprefix("f_").title() + "_" + side + "_" + number


def segment_transform(old_head, old_tail, new_head, new_tail):
    before, after = old_tail - old_head, new_tail - new_head
    rotation = before.rotation_difference(after).to_matrix().to_4x4()
    axis = before.normalized()
    stretch = Matrix.Identity(3)
    amount = after.length / before.length - 1
    for row in range(3):
        for column in range(3): stretch[row][column] += axis[row] * axis[column] * amount
    return Matrix.Translation(new_head) @ rotation @ stretch.to_4x4() @ Matrix.Translation(-old_head)


def arms(source_path, mats, cuffs=True):
    with bpy.data.libraries.load(str(source_path), link=False) as (available, loaded):
        loaded.objects = [name for name in available.objects if name.startswith("caucasian_male_1")]
    for obj in loaded.objects: bpy.context.collection.objects.link(obj)
    source_mesh = next(obj for obj in loaded.objects if obj.type == "MESH")
    source_rig = next(obj for obj in loaded.objects if obj.type == "ARMATURE")
    editable=bmesh.new(); editable.from_mesh(source_mesh.data)
    unused=[vertex for vertex in editable.verts if not vertex.link_faces]
    bmesh.ops.delete(editable, geom=unused, context="VERTS")
    editable.to_mesh(source_mesh.data); editable.free()
    source_rig.animation_data_clear(); source_mesh.animation_data_clear()
    source_rig.data.pose_position = "REST"
    scale = Matrix.Scale(.11, 4)
    bones = {bone.name: (scale @ source_rig.matrix_world @ bone.head_local,
        scale @ source_rig.matrix_world @ bone.tail_local, bone.parent.name if bone.parent else None)
        for bone in source_rig.data.bones if ".control" not in bone.name}
    transforms, replacements = {}, {}
    for side, source_side in ((-1, "R"), (1, "L")):
        upper = "upper_arm." + source_side; fore = "forearm." + source_side; hand = "hand." + source_side
        shoulder, elbow, wrist = point(side*.235, 1.43, 0), point(side*.268, 1.13, .012), point(side*.28, .855, .025)
        transforms[upper] = segment_transform(*bones[upper][:2], shoulder, elbow)
        transforms[fore] = segment_transform(*bones[fore][:2], elbow, wrist)
        for name in ("clavicle." + source_side, "deltoid." + source_side):
            transforms[name] = transforms[upper]; replacements[name] = upper
        old_wrist = bones[hand][0]
        down = (bones["f_middle.01." + source_side][0] - old_wrist).normalized()
        width = bones["f_index.01." + source_side][0] - bones["f_pinky.01." + source_side][0]
        width = (width - down * width.dot(down)).normalized()
        source_basis = Matrix((width, down, width.cross(down))).transposed()
        target_width, target_down = Vector((-side,0,0)), Vector((0,0,-1))
        target_basis = Matrix((target_width, target_down, target_width.cross(target_down))).transposed()
        hand_transform = Matrix.Translation(wrist) @ (target_basis @ source_basis.transposed()).to_4x4() @ Matrix.Scale(.88,4) @ Matrix.Translation(-old_wrist)
        for name in bones:
            if name.endswith("." + source_side) and name not in transforms: transforms[name] = hand_transform
    vertices, weights = [], []
    for vertex in source_mesh.data.vertices:
        original_point = scale @ source_mesh.matrix_world @ vertex.co
        position = Vector(); influences = {}
        total = 0
        for group in vertex.groups:
            name = source_mesh.vertex_groups[group.group].name
            if name not in transforms: continue
            position += (transforms[name] @ original_point) * group.weight; total += group.weight
            name = replacements.get(name, name)
            influences[mapped_name(name)] = influences.get(mapped_name(name), 0) + group.weight
        if total <= 0: raise ValueError(f"Source arm vertex {vertex.index} {list(original_point)} has no retained skin weight: {[(source_mesh.vertex_groups[g.group].name,g.weight) for g in vertex.groups]}")
        vertices.append(position / total); weights.append({k:v/total for k,v in influences.items()})
    mesh_data = bpy.data.meshes.new("Continuous gloves and sleeves")
    mesh_data.from_pydata(vertices, [], [list(p.vertices) for p in source_mesh.data.polygons]); mesh_data.update()
    skin = bpy.data.objects.new("ExplorerArmsSkin", mesh_data); bpy.context.collection.objects.link(skin)
    for material in (mats["ExplorerFabric"], mats["ExplorerLeather"]): mesh_data.materials.append(material)
    for index, vertex in enumerate(mesh_data.vertices):
        # Fitted cloth volume follows the anatomical source instead of cylinders.
        cloth = max(0, min(1, (vertex.co.z - .883) / .04))
        seam = math.atan2(vertex.normal.y, vertex.normal.x)
        folds = (math.sin(vertex.co.z * 104 + seam * 2.2) + math.sin(vertex.co.z * 153 - seam * 1.3)*.35) * .0018
        envelope = math.exp(-((vertex.co.z-1.105)/.09)**2) + math.exp(-((vertex.co.z-.93)/.065)**2)
        vertex.co += vertex.normal * (.0018 + cloth * (.010 + folds * envelope))
    mesh_data.update()
    uv = mesh_data.uv_layers.new(name="Material scale UV")
    source_uv = source_mesh.data.uv_layers.active
    for polygon in mesh_data.polygons:
        center = sum((mesh_data.vertices[i].co for i in polygon.vertices), Vector()) / len(polygon.vertices)
        polygon.material_index = 0 if center.z > .892 else 1
        # Keep the glove continuous leather; a face-selected cloth patch creates
        # a conspicuous polygon boundary under close first-person inspection.
        polygon.use_smooth = True
        for loop_index in polygon.loop_indices:
            if polygon.material_index == 1:
                uv.data[loop_index].uv = source_uv.data[loop_index].uv * 5.0
            else:
                p = mesh_data.vertices[mesh_data.loops[loop_index].vertex_index].co
                side = 1 if p.x > 0 else -1
                angle = math.atan2(p.y + .02, p.x - side*.265)
                uv.data[loop_index].uv = (angle / (2*math.pi) * .33/.3, p.z/.3)
    rig_data = bpy.data.armatures.new("Explorer anatomical skeleton")
    rig = bpy.data.objects.new("ExplorerRig", rig_data); bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig; rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for name, (head, tail, parent) in bones.items():
        if name in replacements: continue
        bone = rig_data.edit_bones.new(mapped_name(name)); bone.head = transforms[name] @ head; bone.tail = transforms[name] @ tail
        # The transformed source roll is retained for skinning and finger curling.
        old = source_rig.data.bones[name]
        bone.align_roll((transforms[name].to_3x3() @ source_rig.matrix_world.to_3x3() @ old.z_axis).normalized())
    for name, (_, _, parent) in bones.items():
        if name in replacements: continue
        bone = rig_data.edit_bones[mapped_name(name)]
        if name.startswith("upper_arm."): continue
        if name.startswith("hand."): parent = "forearm." + name.rsplit(".",1)[1]
        if parent in replacements: parent = replacements[parent]
        if parent is not None and parent in transforms: bone.parent = rig_data.edit_bones.get(mapped_name(parent))
    bpy.ops.object.mode_set(mode="OBJECT")
    for name in {name for entry in weights for name in entry}:
        group = skin.vertex_groups.new(name=name)
        for index, entry in enumerate(weights):
            if name in entry: group.add([index], entry[name], "REPLACE")
    skin.parent = rig
    subdiv = skin.modifiers.new("Hand silhouette refinement", "SUBSURF"); subdiv.levels=1
    bpy.context.view_layer.objects.active=skin
    bpy.ops.object.modifier_apply(modifier=subdiv.name)
    deform = skin.modifiers.new("Continuous anatomical skin", "ARMATURE"); deform.object = rig; deform.use_deform_preserve_volume = True
    for side in ("L", "R"):
        bone = rig.data.bones["Hand_"+side]
        grip = bpy.data.objects.new("Grip_"+side, None); bpy.context.collection.objects.link(grip)
        grip.location = bone.head_local + Vector((0,-.040,-.090))
        grip.parent=rig
    # Fit the cuff to the actual subdivided skin, including its wrist weights.
    # A guessed cylinder intersected the sleeve and had inward-facing quads.
    original.MATERIALS["ExplorerFabric"] = (mats["ExplorerFabric"], {})
    original.MATERIALS["ExplorerLeather"] = (mats["ExplorerLeather"], {})
    surface=BVHTree.FromPolygons([v.co for v in skin.data.vertices], [list(p.vertices) for p in skin.data.polygons])
    nearest=KDTree(len(skin.data.vertices))
    for vertex in skin.data.vertices: nearest.insert(vertex.co,vertex.index)
    nearest.balance()
    def cuff_point(side,y,angle,lift):
        origin=point(side*(.28-(y-.855)*.044),y,.025-(y-.855)*.047)
        direction=Vector((math.cos(angle),-math.sin(angle),0))
        hit,normal,_,_=surface.ray_cast(origin,direction,.12)
        if hit is None: raise ValueError("Cuff ray missed the anatomical wrist")
        return unity(hit+direction*lift)
    details=[]
    for side,label in (((-1,"L"),(1,"R")) if cuffs else ()):
        rings=9; count=48; cuff_vertices=[]; cuff_faces=[]; cuff_uv=[]
        for inner in (False,True):
            for ring in range(rings):
                y=.873+ring*.004
                lift=.0004 if inner else .0023+.0004*math.sin(ring/(rings-1)*math.pi)
                for i in range(count):
                    cuff_vertices.append(cuff_point(side,y,i/count*math.tau,lift))
                    cuff_uv.append((i/count*.24/.3,y/.3))
        offset=rings*count
        for ring in range(rings-1):
            for i in range(count):
                n=(i+1)%count
                face=(ring*count+i,(ring+1)*count+i,(ring+1)*count+n,ring*count+n)
                cuff_faces.append(face)
                cuff_faces.append(tuple(offset+v for v in reversed(face)))
        for i in range(count):
            n=(i+1)%count; last=(rings-1)*count
            cuff_faces.append((i,n,offset+n,offset+i))
            cuff_faces.append((last+i,offset+last+i,offset+last+n,last+n))
        cuff=original.mesh("Explorer cuff "+label,cuff_vertices,cuff_faces,"ExplorerFabric",cuff_uv)
        details.append((cuff,label))
        # Short six-sided stitch tubes avoid the high ring count of the general
        # anatomy segment helper; they remain geometry, with proper closed ends.
        for y in (.878,.9):
            for i in range(32):
                a=i/32*math.tau;b=a+.105
                first=Vector(cuff_point(side,y,a,.0031));last=Vector(cuff_point(side,y,b,.0031))
                tangent=(last-first).normalized(); across=tangent.cross(Vector((0,1,0))).normalized()
                up=tangent.cross(across).normalized();vertices=[]
                for center in (first,last):
                    vertices.extend(center+(across*math.cos(j/6*math.tau)+up*math.sin(j/6*math.tau))*.00032 for j in range(6))
                faces=[(j,(j+1)%6,(j+1)%6+6,j+6) for j in range(6)]
                faces.extend((tuple(reversed(range(6))),tuple(range(6,12))))
                details.append((original.mesh("Cuff seam stitch",vertices,faces,"ExplorerLeather"),label))
    for obj,label in details:
        obj.data.uv_layers.active.name=skin.data.uv_layers.active.name
        for vertex in obj.data.vertices:
            _,index,_=nearest.find(vertex.co)
            for influence in skin.data.vertices[index].groups:
                name=skin.vertex_groups[influence.group].name
                group=obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
                group.add([vertex.index],influence.weight,"REPLACE")
    bpy.ops.object.select_all(action="DESELECT")
    skin.select_set(True)
    for obj,_ in details: obj.select_set(True)
    bpy.context.view_layer.objects.active=skin
    if details:bpy.ops.object.join()
    bpy.data.objects.remove(source_mesh, do_unlink=True); bpy.data.objects.remove(source_rig, do_unlink=True)
    return rig, skin


def bounds(meshes):
    points=[obj.matrix_world @ vertex.co for obj in meshes for vertex in obj.data.vertices]
    return Vector([min(p[i] for p in points) for i in range(3)]), Vector([max(p[i] for p in points) for i in range(3)])


def export(rig, meshes, extra_materials=None, body_source=None):
    path=ART/"Models/explorer_body.fbx"
    bpy.context.view_layer.update()
    expected={bone.name:unity(rig.matrix_world @ bone.head_local) for bone in rig.data.bones}
    markers={obj.name:unity(obj.matrix_world.translation) for obj in bpy.context.scene.objects if obj.type=="EMPTY"}
    bpy.ops.object.select_all(action="DESELECT")
    for obj in meshes+[rig]+[o for o in bpy.context.scene.objects if o.type=="EMPTY"]: obj.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={"MESH","ARMATURE","EMPTY"},
        axis_forward="-Z",axis_up="Y",apply_unit_scale=True,apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=False,add_leaf_bones=False,use_armature_deform_only=True,bake_anim=False,mesh_smooth_type="FACE",path_mode="STRIP")
    for obj in list(bpy.context.scene.objects): bpy.data.objects.remove(obj,do_unlink=True)
    bpy.ops.import_scene.fbx(filepath=str(path),use_anim=False,automatic_bone_orientation=False)
    imported=[obj for obj in bpy.context.scene.objects if obj.type=="MESH"]
    imported_rig=next(obj for obj in bpy.context.scene.objects if obj.type=="ARMATURE")
    for name,expected_point in expected.items():
        actual=unity(imported_rig.matrix_world @ imported_rig.data.bones[name].head_local)
        if max(abs(a-b) for a,b in zip(expected_point,actual))>.001: raise ValueError("Explorer pivot changed: "+name)
    for name,expected_point in markers.items():
        actual=unity(bpy.data.objects[name].matrix_world.translation)
        if max(abs(a-b) for a,b in zip(expected_point,actual))>.001: raise ValueError("Explorer grip changed: "+name)
    skin=next(obj for obj in imported if obj.name.startswith("ExplorerArmsSkin"))
    if not skin.data.uv_layers or not any(m.type=="ARMATURE" for m in skin.modifiers): raise ValueError("Missing continuous skin/UV")
    glove_topology=bmesh.new();glove_topology.from_mesh(skin.data)
    open_glove_edges=sum(edge.is_boundary for edge in glove_topology.edges);glove_topology.free()
    if open_glove_edges:raise ValueError("The fitted glove wrist must be closed beneath the jacket")
    outfit=next((o for o in imported if o.name.startswith("ExplorerOutfitSkin")),skin)
    arm_normals=[]
    for face in outfit.data.polygons:
        center=outfit.matrix_world @ face.center
        if .96<center.z<1.08 and abs(center.x)>.23:
            side=1 if center.x>0 else -1
            radial=center-point(side*(.28-(center.z-.855)*.044),center.z,.025-(center.z-.855)*.047)
            arm_normals.append((outfit.matrix_world.to_3x3() @ face.normal).normalized().dot(radial.normalized()))
    if not arm_normals or sum(arm_normals)/len(arm_normals)<.6: raise ValueError("Imported sleeve has inward or invalid surface normals")
    if sum(p.use_smooth for p in skin.data.polygons)<len(skin.data.polygons)*.98: raise ValueError("Imported anatomical surface lost smooth normals")
    for mesh in imported:
        if not any(m.type=="ARMATURE" for m in mesh.modifiers):continue
        for vertex in mesh.data.vertices:
            if abs(sum(group.weight for group in vertex.groups)-1)>.002: raise ValueError("Non-normalized imported skin weights")
    graph=bpy.context.evaluated_depsgraph_get()
    before=[v.co.copy() for v in skin.evaluated_get(graph).data.vertices]
    finger=imported_rig.pose.bones["Index_R_02"]; finger.rotation_mode="XYZ"; finger.rotation_euler.x=.8
    bpy.context.view_layer.update(); after=[v.co.copy() for v in skin.evaluated_get(graph).data.vertices]
    displacement=max((a-b).length for a,b in zip(before,after))
    if displacement<.006: raise ValueError("Imported finger did not deform")
    finger.rotation_euler.x=0
    knee_displacement=0
    if "Shin_R" in imported_rig.pose.bones:
        bpy.context.view_layer.update();before=[v.co.copy() for v in outfit.evaluated_get(graph).data.vertices]
        knee=imported_rig.pose.bones["Shin_R"];knee.rotation_mode="XYZ";knee.rotation_euler.x=.45
        bpy.context.view_layer.update();after=[v.co.copy() for v in outfit.evaluated_get(graph).data.vertices]
        knee_displacement=max((a-b).length for a,b in zip(before,after));knee.rotation_euler.x=0
        if knee_displacement<.06:raise ValueError("Imported knee did not deform the continuous trousers")
    for obj in imported:
        for slot in obj.material_slots:
            name=slot.material.name.split(".")[0]
            if name in bpy.data.materials: slot.material=bpy.data.materials[name]
    lower,upper=bounds(imported)
    report={"source":{"title":"fps arms (rigged only)","authors":["para","MakeHuman team"],
        "page":"https://opengameart.org/content/fps-arms-rigged-only","download":SOURCE_URL,"license":"CC0-1.0","sha256":SOURCE_HASH},
        "file":"Models/explorer_body.fbx","sha256":hashlib.sha256(path.read_bytes()).hexdigest(),
        "triangles":sum(len(p.vertices)-2 for obj in imported for p in obj.data.polygons),
        "skinTriangles":sum(len(p.vertices)-2 for p in skin.data.polygons),"bones":expected,"markers":markers,
        "roundtripVerified":True,"fingerDeformationMetres":displacement,"kneeDeformationMetres":knee_displacement,
        "gloveBoundaryEdges":open_glove_edges,"wristContinuationMetres":.095,
        "cuffWeights":"Interpolated from the continuous arm surface; transitions back to source garment weights above the wrist",
        "sleeveNormalMinimumOutwardDot":min(arm_normals),"sleeveNormalMeanOutwardDot":sum(arm_normals)/len(arm_normals),
        "smoothSkinFaceFraction":sum(p.use_smooth for p in skin.data.polygons)/len(skin.data.polygons),"units":"metres","up":"+Y","forward":"+Z",
        "dimensionsMetresXYZ":[upper.x-lower.x,upper.z-lower.z,upper.y-lower.y],"materials":[{"name":name,"prefix":prefix,"source":slug,
            "file":f"Textures/{prefix}_{suffix}.png","sha256":expected_hash}
            for slug,name,prefix,suffix,_,expected_hash in MAPS]}
    report["materials"].extend(extra_materials or [])
    if body_source:report["bodySource"]=body_source
    (ART/"explorer-manifest.json").write_text(json.dumps(report,indent=2)+"\n")
    return imported_rig,imported,skin


def preview(rig,meshes,skin,full=False):
    # An actual reimported finger curl and elbow bend demonstrate the continuous skin.
    for obj in list(bpy.context.scene.objects):
        if obj.type in {"LIGHT", "CAMERA"}: bpy.data.objects.remove(obj,do_unlink=True)
    for side in ("L","R"):
        for finger in ("Index","Middle","Ring","Pinky"):
            for i,angle in enumerate((.8,1.0,.65),1):
                bone=rig.pose.bones[f"{finger}_{side}_{i:02}"]
                axis=bone.bone.matrix_local.to_3x3().inverted() @ Vector((1,0,0))
                bone.rotation_mode="QUATERNION"; bone.rotation_quaternion=__import__('mathutils').Quaternion(axis,-angle)
    bpy.context.view_layer.update()
    for obj in meshes:
        obj.hide_render=not full and obj!=skin and not obj.name.startswith("ExplorerOutfitSkin")
    center=Vector((0,0,.86)) if full else Vector((.285,-.015,.825)); span=2.08 if full else .42
    bpy.ops.object.camera_add(location=center+(Vector((2.6,-4,1.1)) if full else Vector((.40,-.53,.17))))
    camera=bpy.context.object; camera.rotation_euler=(center-camera.location).to_track_quat("-Z","Y").to_euler()
    camera.data.type="ORTHO"; camera.data.ortho_scale=span
    scene=bpy.context.scene; scene.camera=camera; scene.world.color=(.09,.09,.09)
    for location,power,size in [((1,-2,3),350,2),((-2,-1,1),180,2),((0,2,3),450,2)]:
        bpy.ops.object.light_add(type="AREA",location=center+Vector(location))
        light=bpy.context.object; light.data.energy=power;light.data.size=size
        light.rotation_euler=(center-light.location).to_track_quat("-Z","Y").to_euler()
    scene.render.engine="CYCLES";scene.cycles.device="CPU";scene.cycles.samples=24;scene.cycles.use_denoising=True
    scene.render.resolution_x=1200;scene.render.resolution_y=1100;scene.render.resolution_percentage=100
    scene.view_settings.view_transform="AgX";scene.render.filepath=str(ART/"Preview~"/("explorer_body_preview.png" if full else "explorer_glove_preview.png"))
    bpy.ops.render.render(write_still=True)


def main():
    CACHE.mkdir(parents=True,exist_ok=True)
    for folder in ("Models","Textures","Preview~"): (ART/folder).mkdir(parents=True,exist_ok=True)
    source_path=source()
    for obj in list(bpy.context.scene.objects):bpy.data.objects.remove(obj,do_unlink=True)
    mats=materials()
    rig,skin=arms(source_path,mats,cuffs=False)
    body,body_materials,body_source=explorer_anatomy.add_body(sys.modules[__name__],rig,skin)
    rig,meshes,skin=export(rig,body+[skin],body_materials,body_source)
    if "--preview" in sys.argv:
        preview(rig,meshes,skin);preview(rig,meshes,skin,True)
    print("EXPLORER_ASSET_READY "+str(ART),flush=True)


if __name__=="__main__":
    try: main()
    except Exception:
        import traceback
        traceback.print_exc();sys.exit(1)
