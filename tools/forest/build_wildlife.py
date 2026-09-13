"""Author articulated wildlife and an outdoor explorer in Blender, in metre units.

Run: blender --background --python tools/forest/build_wildlife.py -- --preview
All geometry and procedural surface maps are original project assets. No network
or add-ons are required. Each moving part retains a named anatomical joint pivot.
The authoring helpers accept Unity coordinates: X right, Y up, Z forward.
"""
from __future__ import annotations

import hashlib
import json
import math
from pathlib import Path
import random
import sys

import bpy
import numpy as np
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "src/ForestExpedition/Assets/Art"
MODELS = ART / "Models"
TEXTURES = ART / "Textures"
REPORT = {}
MATERIALS = {}
RNG = random.Random(67349)


def point(position):
    x, y, z = position
    return Vector((x, -z, y))


def clear():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.context.scene.unit_settings.scale_length = 1


def write_map(prefix, suffix, values):
    if suffix == "albedo":
        # Authoring colours are linear reflectance. PNG bytes are interpreted as
        # sRGB by Unity, so encode them explicitly before writing the byte image.
        # Normal and roughness maps remain unencoded linear data.
        values = np.where(values <= .0031308, values * 12.92,
            1.055 * np.power(np.maximum(values, 0), 1 / 2.4) - .055)
    height, width = values.shape[:2]
    rgba = np.ones((height, width, 4), dtype=np.float32)
    if values.ndim == 2:
        rgba[:, :, :3] = values[:, :, None]
    else:
        rgba[:, :, :3] = values[:, :, :3]
    image = bpy.data.images.new(f"{prefix}_{suffix}", width=width, height=height)
    image.colorspace_settings.name = "sRGB" if suffix == "albedo" else "Non-Color"
    image.pixels.foreach_set(rgba.ravel())
    image.filepath_raw = str(TEXTURES / f"{prefix}_{suffix}.png")
    image.file_format = "PNG"
    image.save()
    image.reload()
    return image


def make_material(name, prefix, base, kind="cloth", roughness=.68):
    size = 1024 if kind in ("trout", "fur", "feather") else 512
    v, u = np.mgrid[0:size, 0:size].astype(np.float32) / size
    randomizer = np.random.default_rng(991 + sum(map(ord, prefix)))
    noise = randomizer.normal(0, 1, (size, size)).astype(np.float32)
    color = np.broadcast_to(np.array(base, dtype=np.float32), (size, size, 3)).copy()
    height = noise * .035
    if kind == "trout":
        # Ring UV v=0 points to the animal's right; v=.25 is its dorsal ridge.
        dorsal = np.clip(np.sin(v * math.tau) * .5 + .5, 0, 1)
        belly = np.array((.71, .71, .54)); back = np.array((.18, .24, .13))
        color = belly[None, None, :] * (1-dorsal[:, :, None]) + back[None, None, :] * dorsal[:, :, None]
        scales_x = u * 74 + np.floor(v * 35) % 2 * .5
        scales_y = (v * 35) % 1
        scales = np.exp(-(((scales_x % 1)-.5)**2 * 30 + (scales_y-.15)**2*100))
        color += scales[:, :, None] * .027
        height = scales * .028 + noise * .008
        for _ in range(155):
            cu, cv = randomizer.random(), randomizer.uniform(.025, .485)
            dist = ((u-cu)/randomizer.uniform(.003, .007))**2 + ((v-cv)/randomizer.uniform(.004,.009))**2
            outer = np.exp(-dist * .5)[:, :, None]
            inner = np.exp(-dist * 2.4)[:, :, None]
            color = color * (1-outer*.3) + outer * np.array((.48,.45,.28))*.3
            tint = np.array((.31,.065,.033)) if randomizer.random() < .28 else np.array((.035,.033,.022))
            color = color * (1-inner*.95) + tint*inner*.95
        roughness = .31
    elif kind == "fin":
        rays = np.sin(u * 92 + v * 20) * .06
        color += rays[:, :, None] + noise[:, :, None]*.012
        height = rays * .45
    elif kind == "feather":
        shaft = np.exp(-((u-.5)*75)**2)
        barbs = np.sin(v*950 + abs(u-.5)*220) * .018
        sheen = (np.sin(v*6 + u*4)+1)*.5
        color += barbs[:, :, None] + shaft[:, :, None]*.035
        color[:, :, 2] += sheen*.020
        color[:, :, 1] += sheen*.008
        height = shaft*.19 + barbs + noise*.008
    elif kind == "fur":
        fur = np.sin(u * 1750 + np.sin(v*48)*3) * .020
        patches = np.sin(u*17 + np.cos(v*21))*np.sin(v*12)*.035
        color += fur[:, :, None] + patches[:, :, None]
        height = fur + noise*.021
    elif kind == "leather":
        pores = np.maximum(noise,0)*.021
        creases = np.sin(u*97 + np.sin(v*41))*np.sin(v*119)*.012
        color += (noise*.012 + creases)[:, :, None]
        height = pores + creases
    elif kind == "cloth":
        weave = ((np.sin(u*math.tau*160)>0).astype(np.float32) + (np.sin(v*math.tau*160)>0).astype(np.float32)-1)*.016
        wear = np.sin(u*13)*np.sin(v*19)*.016
        color += (weave + wear + noise*.009)[:, :, None]
        height = weave + noise*.014
    elif kind == "wood":
        grain=np.sin(u*190 + np.sin(v*13)*3 + np.sin(u*40+v*3))*np.sin(u*43+v*2)*.038
        color += grain[:, :, None]+noise[:, :, None]*.01
        height=grain*.10+noise*.006
    elif kind == "metal":
        scratches=(np.sin(v*1600+u*4)>.998).astype(np.float32)*.07
        mottling=np.sin(u*21)*np.sin(v*17)*.009
        color+=(noise*.005+scratches+mottling)[:,:,None]
        height=noise*.004
    else:
        color += noise[:, :, None]*.003
    height_y, height_x = np.gradient(height)
    normal = np.stack((-height_x*4, -height_y*4, np.ones_like(height)),axis=-1)
    normal /= np.linalg.norm(normal,axis=-1,keepdims=True)
    maps = {
        "albedo": write_map(prefix,"albedo",np.clip(color, .002, 1)),
        "normal": write_map(prefix,"normal",normal*.5+.5),
        "roughness": write_map(prefix,"roughness",np.clip(roughness+noise*.018,0,1)),
    }
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.diffuse_color = (*base,1)
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = roughness
    if kind=="metal": shader.inputs["Metallic"].default_value=.85
    for suffix, image in maps.items():
        node = mat.node_tree.nodes.new("ShaderNodeTexImage"); node.image = image
        if suffix == "normal":
            bump = mat.node_tree.nodes.new("ShaderNodeNormalMap")
            mat.node_tree.links.new(node.outputs["Color"],bump.inputs["Color"])
            mat.node_tree.links.new(bump.outputs["Normal"],shader.inputs["Normal"])
        else:
            mat.node_tree.links.new(node.outputs["Color"],shader.inputs["Base Color" if suffix=="albedo" else "Roughness"])
    MATERIALS[name] = (mat,prefix)
    return mat


def mat(name):
    return MATERIALS[name][0]


def mesh(name, vertices, faces, material, uvs=None):
    data = bpy.data.meshes.new(name)
    data.from_pydata([point(p) for p in vertices],[],faces)
    data.update()
    data.materials.append(mat(material))
    layer = data.uv_layers.new(name="UVMap")
    for polygon in data.polygons:
        polygon.use_smooth = True
        for loop in polygon.loop_indices:
            layer.data[loop].uv = uvs[data.loops[loop].vertex_index] if uvs else (0,0)
    obj = bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(obj)
    return obj


def ellipsoid(name, center, dimensions, material, segments=24, rings=14, rotation=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments,ring_count=rings,location=point(center))
    obj = bpy.context.object; obj.name = name
    obj.scale = (dimensions[0]/2,dimensions[2]/2,dimensions[1]/2)
    if rotation:
        obj.rotation_euler = point(rotation).to_track_quat("Z","Y").to_euler()
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    for polygon in obj.data.polygons: polygon.use_smooth = True
    obj.data.materials.append(mat(material))
    return obj


def segment(name, start, end, radius_start, radius_end, material, sides=16, bulge=1.07):
    a,b = Vector(start),Vector(end)
    direction = (b-a).normalized()
    side = direction.cross(Vector((0,1,0)) if abs(direction.y)<.9 else Vector((1,0,0))).normalized()
    other = direction.cross(side).normalized()
    vertices=[]; uvs=[]
    for r,t in enumerate((0,.08,.25,.5,.75,.92,1)):
        radius = (radius_start*(1-t)+radius_end*t)*(1+(bulge-1)*math.sin(t*math.pi))
        for s in range(sides+1):
            angle=s/sides*math.tau
            vertices.append(a+(b-a)*t + radius*(side*math.cos(angle)+other*math.sin(angle)))
            uvs.append((s/sides,t))
    faces=[]
    for r in range(6):
        for s in range(sides):
            i=r*(sides+1)+s
            faces.append((i,i+1,i+sides+2,i+sides+1))
    faces.extend((tuple(reversed(range(sides+1))),tuple(6*(sides+1)+s for s in range(sides+1))))
    return mesh(name,vertices,faces,material,uvs)


def loft(name, rings, material, sides=32):
    """Longitudinal rings are (z, center_y, radius_x, radius_y)."""
    vertices=[]; uvs=[]
    for r,(z,y,rx,ry) in enumerate(rings):
        for s in range(sides+1):
            angle=s/sides*math.tau
            vertices.append((math.cos(angle)*rx,y+math.sin(angle)*ry,z))
            uvs.append((r/(len(rings)-1),s/sides))
    faces=[]
    for r in range(len(rings)-1):
        for s in range(sides):
            i=r*(sides+1)+s
            faces.append((i,i+sides+1,i+sides+2,i+1))
    faces.extend((tuple(reversed(range(sides))),tuple((len(rings)-1)*(sides+1)+s for s in range(sides))))
    # Recalculate outward normals in Blender below; loft direction is intentionally arbitrary.
    return mesh(name,vertices,faces,material,uvs)


def leaf(name, start, end, width, material, curve=.018):
    """A closed cambered feather/fin blade, rather than an unlit flat card."""
    a,b=Vector(start),Vector(end); direction=(b-a).normalized()
    side=direction.cross(Vector((0,1,0)))
    if side.length<.01: side=direction.cross(Vector((1,0,0)))
    side.normalize(); up=side.cross(direction).normalized()
    vertices=[]; uvs=[]
    for layer in (-1,1):
        for i in range(9):
            t=i/8
            w=width*(math.sin(t*math.pi)**.65)*(.58+.42*t)
            center=a+(b-a)*t+up*(curve*math.sin(t*math.pi)+layer*.0011)
            for cross in (-1,0,1):
                vertices.append(center+side*w*cross*.5+up*(1-abs(cross))*.003)
                uvs.append(((cross+1)/2,t))
    faces=[]
    for layer in range(2):
        for row in range(8):
            for col in range(2):
                i=layer*27+row*3+col
                faces.append((i,i+3,i+4,i+1) if layer else (i,i+1,i+4,i+3))
    for row in range(8):
        for col in (0,2):
            i=row*3+col
            faces.append((i,i+27,i+30,i+3))
    return mesh(name,vertices,faces,material,uvs)


def combine(name, objects, pivot=(0,0,0)):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects: obj.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.object.join()
    obj=bpy.context.object; obj.name=name
    bpy.context.scene.cursor.location=point(pivot)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
    # All authoring operators and loft directions converge to outward smooth normals.
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def organic(name, objects, voxel=.012, pivot=(0,0,0)):
    """Fuse overlapping anatomical volumes before adding eyes, seams or hooves."""
    obj=combine(name,objects,pivot)
    remesh=obj.modifiers.new("Anatomical surface union","REMESH")
    remesh.mode="VOXEL";remesh.voxel_size=voxel;remesh.use_smooth_shade=True
    bpy.ops.object.modifier_apply(modifier=remesh.name)
    smoothing=obj.modifiers.new("Soft tissue transitions","SMOOTH")
    smoothing.factor=.65;smoothing.iterations=4
    bpy.ops.object.modifier_apply(modifier=smoothing.name)
    decimate=obj.modifiers.new("Runtime surface budget","DECIMATE")
    decimate.ratio=.42
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    # Remeshing invalidates old UVs. A deterministic spherical UV projection keeps
    # the procedural fur/cloth pattern continuous across the blended anatomy.
    bpy.ops.object.mode_set(mode="EDIT");bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.sphere_project(direction="ALIGN_TO_OBJECT",correct_aspect=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def marker(name, location, parent=None):
    obj=bpy.data.objects.new(name,None); bpy.context.collection.objects.link(obj)
    obj.location=point(location)
    bpy.context.view_layer.update()
    if parent:
        world=obj.matrix_world.copy(); obj.parent=parent; obj.matrix_world=world
    return obj


def fin(name, origin, outline, material):
    """Continuous fin membrane with a slight thickness, closed around its rim."""
    vertices=[origin,*outline]
    normal=(Vector(outline[0])-Vector(origin)).cross(Vector(outline[-1])-Vector(origin)).normalized()
    count=len(vertices)
    vertices.extend([Vector(v)+normal*.001 for v in vertices])
    faces=[]
    for index in range(1,count-1):
        faces.extend(((0,index,index+1),(count,count+index+1,count+index)))
    for index in range(count):
        nxt=(index+1)%count
        faces.append((index,nxt,nxt+count,index+count))
    return mesh(name,vertices,faces,material,[(i/max(1,count-1),j) for j in (0,1) for i in range(count)])


def export(name, parts, markers=()):
    root=marker(name,(0,0,0))
    for obj in parts:
        world=obj.matrix_world.copy(); obj.parent=root; obj.matrix_world=world
    for obj in markers:
        if obj.parent is None:
            world=obj.matrix_world.copy();obj.parent=root;obj.matrix_world=world
    bpy.context.view_layer.update()
    bounds=[obj.matrix_world@Vector(c) for obj in parts for c in obj.bound_box]
    dims=[max(v[i] for v in bounds)-min(v[i] for v in bounds) for i in range(3)]
    part_info={obj.name:{"pivot":[round(obj.location.x,5),round(obj.location.z,5),round(-obj.location.y,5)],"materials":[slot.material.name for slot in obj.material_slots]} for obj in parts}
    triangles=sum(sum(len(p.vertices)-2 for p in obj.data.polygons) for obj in parts)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in [root,*parts,*markers]: obj.select_set(True)
    bpy.context.view_layer.objects.active=root
    path=MODELS/f"{name}.fbx"
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={"MESH","EMPTY"},
        apply_unit_scale=True,apply_scale_options="FBX_SCALE_UNITS",global_scale=1,
        axis_forward="-Z",axis_up="Y",use_space_transform=True,bake_space_transform=True,
        bake_anim=False,add_leaf_bones=False,mesh_smooth_type="FACE",path_mode="STRIP",embed_textures=False)
    marker_info={obj.name:[round(obj.matrix_world.translation.x,5),round(obj.matrix_world.translation.z,5),round(-obj.matrix_world.translation.y,5)] for obj in markers}
    REPORT[name]={"file":path.name,"triangles":triangles,"dimensionsMetresXYZ":[round(dims[0],4),round(dims[2],4),round(dims[1],4)],"parts":part_info,"markers":marker_info,"sha256":hashlib.sha256(path.read_bytes()).hexdigest()}
    print(f"WILDLIFE_EXPORT {name} triangles={triangles} bounds={REPORT[name]['dimensionsMetresXYZ']}",flush=True)


def trout():
    clear()
    body=loft("Trout skin",[(.205,.008,.002,.005),(.193,.009,.018,.018),(.16,.009,.030,.035),(.12,.005,.038,.051),(.06,0,.041,.061),(0,0,.038,.057),(-.06,0,.028,.045),(-.115,0,.017,.029),(-.153,0,.009,.018),(-.176,0,.007,.013)],"TroutSkin",48)
    body_parts=[body]
    for side in (-1,1):
        body_parts.append(ellipsoid("Trout golden iris",(side*.029,.027,.159),(.011,.013,.013),"TroutFin",20,12))
        body_parts.append(ellipsoid("Trout pupil",(side*.033,.028,.162),(.005,.008,.008),"Eye",20,12))
        body_parts.append(segment("Trout gill cover",(side*.029,-.023,.126),(side*.034,.035,.111),.002,.001,"TroutFin",8))
        body_parts.append(segment("Trout mouth",(side*.004,-.004,.203),(side*.016,-.006,.181),.0008,.0005,"Eye",6))
    # Fin rays use a thin organic fan profile and visible ridges.
    dorsal=[]
    for index in range(11):
        t=index/10
        tip=(-.001,.105-math.sin(t*2)*.015,.015-t*.068)
        dorsal.append(tip)
        body_parts.append(segment("Dorsal fin ray",(-.001,.039,.042-t*.070),tip,.0006,.0002,"TroutFin",6))
    body_parts.append(fin("Dorsal membrane",(0,.045,.040),dorsal+[(0,.037,-.063)],"TroutFin"))
    body_parts.append(leaf("Adipose fin",(0,.025,-.11),(0,.047,-.12),.022,"TroutFin",.001))
    body_parts.append(leaf("Anal fin",(0,-.030,-.06),(0,-.071,-.100),.037,"TroutFin",.001))
    tail_parts=[];tail_edge=[]
    for index in range(17):
        angle=-.95+index/16*1.9
        tip=(0,math.sin(angle)*.067,-.225-abs(math.sin(angle))*.014)
        tail_edge.append(tip)
        tail_parts.append(segment("Tail ray",(0,0,-.16),tip,.0005,.0002,"TroutFin",6))
    tail_parts.append(fin("Tail membrane",(0,0,-.16),tail_edge,"TroutFin"))
    parts=[combine("TroutBody",body_parts),combine("TroutTail",tail_parts,(0,0,-.155))]
    for side,label in ((-1,"L"),(1,"R")):
        parts.append(combine(f"TroutPectoral_{label}",[leaf("Pectoral fin",(side*.029,-.014,.102),(side*.081,-.051,.052),.041,"TroutFin",.003)],(side*.029,-.014,.102)))
    export("trout",parts)


def raven():
    clear()
    body_parts=[loft("Raven torso",[(.16,.015,.005,.006),(.12,.004,.046,.055),(.04,0,.073,.076),(-.04,-.006,.074,.078),(-.13,-.010,.047,.051),(-.185,-.005,.014,.019)],"RavenFeather",36)]
    # Layering catches soft sky highlights without a uniformly smooth plastic surface.
    for side in (-1,1):
        for row in range(3):
            for i in range(9):
                z=.115-i*.03
                x=side*(.025+row*.020)
                body_parts.append(leaf("Contour feather",(x,.055-row*.015,z),(x+side*.009,.046-row*.015,z-.075),.030,"RavenFeather",.006))
    head_parts=[ellipsoid("Raven skull",(0,.055,.163),(.093,.108,.125),"RavenFeather",32,20),segment("Raven neck",(0,.018,.084),(0,.052,.154),.044,.040,"RavenFeather",24)]
    head_parts.append(loft("Raven curved beak",[(.202,.053,.031,.026),(.234,.049,.023,.020),(.268,.040,.011,.012),(.293,.025,.001,.002)],"RavenBeak",24))
    for side in (-1,1):
        head_parts.append(ellipsoid("Raven eye socket",(side*.039,.073,.184),(.012,.018,.019),"RavenBeak",20,12))
        head_parts.append(ellipsoid("Raven eye",(side*.045,.074,.187),(.008,.011,.011),"Eye",20,12))
        head_parts.append(segment("Raven mandible seam",(side*.020,.033,.222),(side*.003,.024,.287),.0007,.0004,"Eye",6))
        for i in range(7):
            head_parts.append(leaf("Raven throat hackle",(side*.024,.013,.166-i*.006),(side*(.025+i*.003),-.045,.147-i*.008),.013,"RavenFeather",.004))
    parts=[combine("RavenBody",body_parts),combine("RavenHead",head_parts,(0,.021,.112))]
    for side,label in ((-1,"L"),(1,"R")):
        wing=[]
        wing.append(segment("Raven upper wing",(side*.043,.025,.035),(side*.235,.035,.015),.024,.016,"RavenFeather",20))
        wing.append(segment("Raven forewing",(side*.235,.035,.015),(side*.395,.020,.050),.016,.009,"RavenFeather",20))
        for i in range(12):
            t=i/11
            wing.append(leaf("Raven secondary",(side*(.100+t*.260),.024,.011),(side*(.085+t*.290),-.005,-.180+t*.040),.051,"RavenFeather",.014))
        for i in range(10):
            t=i/9
            wing.append(leaf("Raven primary",(side*(.32+t*.065),.019,.036),(side*(.415+math.sin(t*2.2)*.145),-.018,-.17+t*.25),.044,"RavenFeather",.018))
        for row in range(2):
            for i in range(16):
                t=i/15
                wing.append(leaf("Raven covert",(side*(.055+t*.36),.060+row*.003,.079-row*.035),(side*(.070+t*.36),.052+row*.002,-.045-row*.035),.038,"RavenFeather",.004))
        parts.append(combine(f"RavenWing_{label}",wing,(side*.055,.025,.035)))
    tail=[leaf("Raven tail feather",((i-3)*.007,-.004,-.135),((i-3)*.024,-.014,-.32+abs(i-3)*.013),.036,"RavenFeather",.010) for i in range(7)]
    parts.append(combine("RavenTail",tail,(0,-.003,-.139)))
    feet=[]
    for side in (-1,1):
        feet.append(segment("Raven shin",(side*.030,-.046,-.080),(side*.032,-.095,-.13),.007,.005,"RavenBeak",10))
        for toe in range(3):
            start=(side*.032,-.095,-.13); end=(side*.032+(toe-1)*.014,-.109,-.17)
            feet.append(segment("Raven toe",start,end,.003,.001,"RavenBeak",8))
    parts.append(combine("RavenFeet",feet,(0,-.040,-.080)))
    export("raven",parts)


def deer():
    clear()
    body=[loft("Deer trunk",[(.50,.96,.065,.115),(.42,.93,.166,.253),(.26,.93,.211,.281),(0,.95,.208,.248),(-.25,.98,.199,.241),(-.40,.99,.156,.232),(-.48,.98,.062,.132)],"DeerFur",40)]
    body.append(ellipsoid("Deer chest",(0,.89,.37),(.30,.46,.27),"DeerFur",24,16))
    body=[organic("Deer trunk union",body,.014)]
    body.append(ellipsoid("Deer white rump",(0,.99,-.454),(.24,.29,.035),"DeerPale",24,16))
    head=[segment("Deer sloping neck",(0,1.035,.32),(0,1.42,.56),.145,.088,"DeerFur",28,1.03),ellipsoid("Deer skull",(0,1.48,.61),(.174,.235,.285),"DeerFur",32,20),segment("Deer muzzle",(0,1.46,.665),(0,1.405,.827),.075,.044,"DeerFur",24),ellipsoid("Deer nose",(0,1.415,.824),(.082,.063,.051),"DeerDark",24,16),ellipsoid("Deer chin",(0,1.38,.782),(.082,.022,.10),"DeerPale",20,12)]
    head=[organic("Deer soft anatomy",head[:3],.009),*head[3:]]
    for side in (-1,1):
        head.append(ellipsoid("Deer eye socket",(side*.078,1.504,.657),(.026,.036,.053),"DeerDark",20,12))
        head.append(ellipsoid("Deer eye",(side*.091,1.506,.665),(.019,.021,.030),"Eye",20,14))
        head.append(leaf("Deer outer ear",(side*.065,1.555,.57),(side*.22,1.755,.53),.109,"DeerFur",.018))
        head.append(leaf("Deer inner ear",(side*.080,1.583,.582),(side*.199,1.731,.542),.069,"DeerPale",.010))
        head.append(segment("Deer mouth",(side*.040,1.391,.772),(side*.026,1.392,.842),.0015,.001,"DeerDark",8))
    parts=[combine("DeerBody",body),combine("DeerHead",head,(0,1.12,.39))]
    for front,z in ((True,.32),(False,-.33)):
        for side,label in ((-1,"L"),(1,"R")):
            x=side*.136
            hip=(x,1.045,z)
            knee=(x,.55,z+.026 if front else z+.12)
            ankle=(x,.17,z+.003 if front else z-.043)
            toes=(x,.066,z+.042)
            limb=[ellipsoid("Deer shoulder" if front else "Deer haunch",(x,.92,z),(.19,.39,.25 if front else .30),"DeerFur",24,16),segment("Deer upper leg",hip,knee,.079 if front else .096,.031,"DeerFur",18),ellipsoid("Deer knee",knee,(.066,.079,.073),"DeerFur",18,12),segment("Deer cannon",knee,ankle,.030,.015,"DeerFur",16),segment("Deer fetlock",ankle,toes,.019,.026,"DeerFur",14)]
            limb=[organic("Deer leg anatomy",limb,.012,pivot=hip)]
            for toe in (-1,1):
                limb.append(ellipsoid("Deer split hoof",(x+toe*.014,.040,toes[2]+.003),(.026,.065,.080),"DeerDark",16,10))
            parts.append(combine(f"DeerLeg{'Front' if front else 'Back'}_{label}",limb,hip))
    parts.append(combine("DeerTail",[segment("Deer tail",(0,1.12,-.428),(0,1.02,-.568),.037,.015,"DeerFur",16)],(0,1.12,-.428)))
    export("deer",parts)


def explorer():
    clear()
    torso=[loft("Explorer jacket",[(-.135,1.195,.04,.19),(-.11,1.205,.186,.256),(-.05,1.210,.204,.275),(.025,1.205,.205,.267),(.10,1.205,.169,.227),(.14,1.205,.05,.16)],"ExplorerJacket",36)]
    # A loft above uses fore/aft cross sections to create a tailored jacket volume.
    torso.append(ellipsoid("Explorer collar",(0,1.475,0),(.224,.090,.177),"ExplorerJacket",24,16))
    torso.append(segment("Jacket zip",(0,.967,.129),(0,1.474,.106),.004,.003,"ExplorerBoots",8))
    for side in (-1,1):
        torso.append(segment("Jacket pocket zip",(side*.078,1.093,.132),(side*.15,1.207,.112),.0025,.0025,"ExplorerBoots",8))
        for index in range(9):
            y=1.010+index*.05
            torso.append(segment("Jacket stitch",(side*.005,y,.137),(side*.011,y+.004,.137),.0006,.0006,"ExplorerGloves",5))
        torso.append(segment("Shoulder seam",(side*.09,1.456,.056),(side*.235,1.414,.045),.002,.002,"ExplorerGloves",8))
    torso.append(ellipsoid("Explorer belt",(0,.978,0),(.37,.043,.215),"ExplorerBoots",24,12))
    parts=[combine("Torso",torso,(0,.96,0))]
    for side,label in ((-1,"L"),(1,"R")):
        hip=(side*.14,.94,0); knee=(side*.14,.50,.023); ankle=(side*.14,.10,.0)
        thigh=[segment("Trouser thigh",hip,knee,.105,.076,"ExplorerTrousers",24,1.04),ellipsoid("Trouser hip",(side*.123,.916,0),(.225,.180,.228),"ExplorerTrousers",24,16),ellipsoid("Thigh cargo pocket",(side*.223,.716,.018),(.025,.155,.122),"ExplorerJacket",20,12)]
        shin=[segment("Trouser shin",knee,ankle,.077,.059,"ExplorerTrousers",24,1.04)]
        for i in range(3):
            y=.26+i*.054
            shin.append(ellipsoid("Trouser fold",(side*.14,y,.0),(.127,.014,.119),"ExplorerTrousers",20,10))
        boot=[ellipsoid("Hiking boot",(side*.14,.075,.068),(.166,.143,.297),"ExplorerBoots",28,18),ellipsoid("Hiking ankle",(side*.14,.156,.002),(.139,.171,.166),"ExplorerBoots",24,16),ellipsoid("Hiking sole",(side*.14,.023,.068),(.170,.035,.309),"ExplorerGloves",28,10)]
        for i in range(6):
            z=.012+i*.024
            boot.append(segment("Boot lace",(side*.14-.033,.150-i*.004,z),(side*.14+.033,.147-i*.004,z+.017),.0023,.0023,"ExplorerJacket",8))
        for i in range(8):
            z=-.062+i*.032
            boot.append(segment("Boot tread",(side*.14-.073,.021,z),(side*.14+.073,.021,z),.008,.008,"ExplorerBoots",6))
        parts.extend((combine(f"Thigh_{label}",thigh,hip),combine(f"Shin_{label}",shin,knee),combine(f"Boot_{label}",boot,ankle)))
        shoulder=(side*.25,1.43,0); elbow=(side*.28,1.12,.01); wrist=(side*.28,.86,.023)
        upper=[segment("Jacket upper sleeve",shoulder,elbow,.096,.073,"ExplorerJacket",24,1.07),ellipsoid("Jacket shoulder",(side*.235,1.403,0),(.205,.187,.207),"ExplorerJacket",24,16)]
        lower=[segment("Jacket fore sleeve",elbow,wrist,.074,.051,"ExplorerJacket",24,1.05),segment("Jacket wrist cuff",(side*.28,.895,.022),(side*.28,.861,.023),.054,.052,"ExplorerBoots",20)]
        for i in range(3):
            lower.append(ellipsoid("Sleeve crease",(side*.28,.937+i*.045,.015),(.119,.013,.116),"ExplorerJacket",20,10))
        parts.extend((combine(f"UpperArm_{label}",upper,shoulder),combine(f"Forearm_{label}",lower,elbow)))
        hand=[ellipsoid("Gloved palm",(side*.28,.824,.034),(.082,.088,.040),"ExplorerGloves",24,16)]
        for finger in range(4):
            x=side*.28+(finger-1.5)*.018
            y=.805-abs(finger-1.35)*.003
            if side==1:
                positions=[(x,y,.036),(x,y-.032,.049),(x,y-.038,.082),(x,y-.018,.091)]
            else:
                positions=[(x,y,.036),(x,y-.033,.046),(x,y-.052,.064),(x,y-.047,.080)]
            for j in range(3):
                hand.append(segment("Glove finger",positions[j],positions[j+1],.009-j*.001,.008-j*.001,"ExplorerGloves",12,1.04))
                hand.append(ellipsoid("Glove knuckle",positions[j+1],(.016,.018,.017),"ExplorerGloves",14,8))
        thumb_start=(side*.28-side*.039,.823,.038)
        thumb_mid=(side*.28-side*.048,.804,.066)
        thumb_end=(side*.28-side*.024,.794,.083)
        hand.extend((segment("Glove thumb",thumb_start,thumb_mid,.012,.011,"ExplorerGloves",14),segment("Glove thumb tip",thumb_mid,thumb_end,.011,.009,"ExplorerGloves",14)))
        hand_obj=combine(f"Hand_{label}",hand,wrist);parts.append(hand_obj)
        # FBX baked mesh axes do not preserve child empty matrices consistently.
        # Export a root sibling and reparent to Hand_R in the runtime body rig.
        if label=="R": grip=marker("Grip_R",(side*.28,.795,.058))
    # Head is independently hidden for first person, while its silhouette casts a shadow.
    head=[ellipsoid("Explorer hood",(0,1.60,-.017),(.222,.261,.218),"ExplorerJacket",28,18),ellipsoid("Explorer balaclava",(0,1.588,.070),(.156,.180,.079),"ExplorerGloves",24,16)]
    parts.append(combine("Head",head,(0,1.485,0)))
    export("explorer_body",parts,[grip])


def bevel_box(name,center,size,material,bevel=.004):
    bpy.ops.mesh.primitive_cube_add(size=1,location=point(center))
    obj=bpy.context.object;obj.name=name
    obj.scale=(size[0],size[2],size[1])
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    obj.data.materials.append(mat(material))
    modifier=obj.modifiers.new("Machined edge radius","BEVEL")
    modifier.width=bevel;modifier.segments=3
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    modifier=obj.modifiers.new("Weighted planar normals","WEIGHTED_NORMAL")
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.ops.object.mode_set(mode="EDIT");bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.cube_project(cube_size=.2);bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def profile(name,outline,width,material,bevel=.003):
    vertices=[(x,y,z) for x in (-width/2,width/2) for y,z in outline]
    count=len(outline)
    faces=[tuple(reversed(range(count))),tuple(range(count,count*2))]
    faces.extend((i,(i+1)%count,(i+1)%count+count,i+count) for i in range(count))
    obj=mesh(name,vertices,faces,material,[(z*4,y*4) for x,y,z in vertices])
    bpy.context.view_layer.objects.active=obj;obj.select_set(True)
    modifier=obj.modifiers.new("Worn silhouette bevel","BEVEL");modifier.width=bevel;modifier.segments=3
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    return obj


def rifle():
    clear()
    parts=[]
    receiver=[bevel_box("Rifle receiver",(0,.005,-.035),(.063,.064,.262),"RifleMetal"),ellipsoid("Rifle dust cover",(0,.039,-.023),(.061,.044,.241),"RifleMetal",32,16),bevel_box("Rear trunnion",(0,.005,-.171),(.063,.060,.032),"RifleMetal"),bevel_box("Front trunnion",(0,.004,.104),(.067,.077,.037),"RifleMetal")]
    for side in (-1,1):
        for z in (-.144,-.104,.073,.097):
            receiver.append(ellipsoid("Receiver rivet",(side*.032,.004,z),(.003,.009,.009),"RifleMetal",14,8))
    receiver.append(bevel_box("Ejection port",(.032,.018,.016),(.004,.024,.074),"Eye",.001))
    receiver.append(segment("Charging handle",(.028,.020,.046),(.063,.025,.038),.006,.007,"RifleMetal",16))
    receiver.append(segment("Selector",(.034,.012,-.116),(.034,-.006,-.019),.003,.005,"RifleMetal",10))
    # A fictional game prop exterior; deliberately no functional internal mechanism.
    receiver.append(segment("Barrel",(0,.017,.110),(0,.017,.548),.012,.009,"RifleMetal",24,1.0))
    receiver.append(segment("Upper tube",(0,.051,.140),(0,.051,.391),.012,.009,"RifleMetal",20,1.0))
    for z in (.302,.402,.516):
        receiver.append(segment("Barrel band",(0,.017,z-.010),(0,.017,z+.010),.016,.016,"RifleMetal",24,1.0))
    receiver.append(bevel_box("Front sight base",(0,.050,.497),(.026,.071,.024),"RifleMetal",.002))
    receiver.append(segment("Front sight post",(0,.072,.497),(0,.102,.497),.003,.002,"RifleMetal",12))
    for side in (-1,1):
        receiver.append(segment("Front sight wing",(side*.010,.068,.497),(side*.014,.106,.497),.003,.003,"RifleMetal",12))
        receiver.append(bevel_box("Rear sight ear",(side*.012,.082,.076),(.006,.018,.025),"RifleMetal",.001))
    receiver.append(bevel_box("Rear sight leaf",(0,.066,.063),(.029,.008,.075),"RifleMetal",.001))
    receiver.append(ellipsoid("Dark muzzle recess",(0,.017,.552),(.013,.013,.001),"Eye",24,12))
    for i in range(4):
        receiver.append(segment("Trigger guard",[(0,-.031,-.122),(0,-.068,-.115),(0,-.072,-.055),(0,-.034,-.041)][i],[(0,-.031,-.122),(0,-.068,-.115),(0,-.072,-.055),(0,-.034,-.041)][(i+1)%4],.003,.003,"RifleMetal",10))
    receiver.append(segment("Trigger",(0,-.031,-.071),(0,-.057,-.084),.003,.002,"RifleMetal",10))
    parts.append(combine("RifleMetal",receiver))
    wood=[profile("Walnut buttstock",[(.023,-.171),(.021,-.388),(-.110,-.404),(-.115,-.350),(-.055,-.222),(-.041,-.171)],.044,"RifleWood",.012),profile("Walnut pistol grip",[(-.030,-.126),(-.039,-.089),(-.168,-.135),(-.166,-.177)],.043,"RifleWood",.008),bevel_box("Walnut lower handguard",(0,-.009,.192),(.058,.054,.152),"RifleWood",.011),bevel_box("Walnut upper handguard",(0,.050,.206),(.046,.033,.127),"RifleWood",.009)]
    parts.append(combine("RifleWood",wood))
    details=[profile("Stock buttplate",[(.022,-.390),(.020,-.408),(-.113,-.424),(-.117,-.405)],.047,"RifleMetal",.003)]
    for side in (-1,1):
        for i in range(6):
            details.append(bevel_box("Handguard vent",(side*.024,.051,.164+i*.014),(.004,.008,.006),"Eye",.001))
    parts.append(combine("RifleDetails",details))
    magazine=[]
    outline=[(-.030,-.018),(-.031,.057),(-.101,.070),(-.183,.103),(-.246,.148),(-.274,.094),(-.213,.044),(-.127,.003)]
    magazine.append(profile("Curved steel magazine",outline,.040,"RifleMetal",.004))
    for side in (-1,1):
        for offset in (-.012,.005,.022):
            curve=[(side*.021,-.060,.011+offset),(side*.021,-.123,.032+offset),(side*.021,-.187,.062+offset),(side*.021,-.241,.103+offset)]
            for a,b in zip(curve,curve[1:]): magazine.append(segment("Magazine pressed rib",a,b,.002,.002,"RifleMetal",8,1.0))
    parts.append(combine("RifleMagazine",magazine,(0,-.035,.020)))
    for name,position in (("RifleGrip",(0,-.106,-.139)),("RifleSupport",(0,-.035,.205)),("RifleMuzzle",(0,.017,.559)),("Grip_R",(0,-.106,-.139)),("Grip_L",(0,-.035,.205))):
        marker(name,position)
    markers=[o for o in bpy.context.scene.objects if o.type=="EMPTY"]
    export("trail_rifle",parts,markers)


def preview(name):
    clear()
    bpy.ops.import_scene.fbx(filepath=str(MODELS/f"{name}.fbx"))
    objects=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    for obj in objects:
        for slot in obj.material_slots:
            key=slot.material.name.split(".")[0]
            if key in MATERIALS: slot.material=mat(key)
    bounds=[o.matrix_world@Vector(p) for o in objects for p in o.bound_box]
    lower=Vector([min(p[i] for p in bounds) for i in range(3)])
    upper=Vector([max(p[i] for p in bounds) for i in range(3)])
    center=(lower+upper)/2; span=max(upper-lower)
    bpy.ops.object.camera_add(location=center+Vector((span*1.55,-span*1.65,span*.85)))
    camera=bpy.context.object
    camera.rotation_euler=(center-camera.location).to_track_quat("-Z","Y").to_euler()
    camera.data.type="ORTHO";camera.data.ortho_scale=span*1.30
    scene=bpy.context.scene;scene.camera=camera
    scene.world.color=(.10,.10,.10)
    for location,power,size in [((2,-3,4),700,5),((-3,-1,2),500,4),((1,3,4),850,3)]:
        bpy.ops.object.light_add(type="AREA",location=center+Vector(location)*span)
        light=bpy.context.object;light.data.energy=power*span*span;light.data.shape="DISK";light.data.size=size*span
        light.rotation_euler=(center-light.location).to_track_quat("-Z","Y").to_euler()
    scene.render.engine="CYCLES";scene.cycles.samples=32;scene.cycles.use_denoising=True
    scene.render.resolution_x=1000;scene.render.resolution_y=900;scene.render.resolution_percentage=100
    scene.view_settings.view_transform="AgX"
    folder=ART/"Preview~";folder.mkdir(exist_ok=True)
    scene.render.filepath=str(folder/f"{name}_preview.png")
    bpy.ops.render.render(write_still=True)


def validate():
    for name,report in REPORT.items():
        clear();bpy.ops.import_scene.fbx(filepath=str(MODELS/report["file"]))
        meshes=[o for o in bpy.context.scene.objects if o.type=="MESH"]
        bounds=[o.matrix_world@Vector(c) for o in meshes for c in o.bound_box]
        dims=[max(v[i] for v in bounds)-min(v[i] for v in bounds) for i in range(3)]
        restored=[dims[0],dims[2],dims[1]]
        if max(abs(a-b) for a,b in zip(restored,report["dimensionsMetresXYZ"]))>.001:
            raise RuntimeError(f"FBX roundtrip dimensions changed: {name}: {restored}")
        for obj in meshes:
            if not obj.data.uv_layers or not all(math.isfinite(c) for v in obj.data.vertices for c in v.co):
                raise RuntimeError(f"Invalid mesh or UVs: {obj.name}")
        report["outwardNormalAudit"]={}
        for obj in meshes:
            if obj.name not in ("Torso","Thigh_L","Shin_L","TroutBody","DeerBody","RavenBody"):
                continue
            vertices=[vertex.co for vertex in obj.data.vertices]
            audit=[]
            for axis in range(3):
                lower=min(v[axis] for v in vertices);upper=max(v[axis] for v in vertices)
                for sign in (-1,1):
                    threshold=lower+(upper-lower)*(.12 if sign<0 else .88)
                    dots=[face.normal[axis]*sign for face in obj.data.polygons
                        if (face.center[axis]-threshold)*sign>0]
                    if dots:
                        average=sum(dots)/len(dots)
                        audit.append(round(average,4))
                        if average<-.15:
                            raise RuntimeError(f"Inward exterior normals: {name}/{obj.name}, axis {axis}, sign {sign}")
            report["outwardNormalAudit"][obj.name]=audit
        report["roundtripVerified"]=True
        # Convert imported Blender-space world pivots back to Unity-space contract.
        for part,info in report["parts"].items():
            obj=next(o for o in meshes if o.name==part)
            position=obj.matrix_world.translation
            restored_pivot=[position.x,position.z,-position.y]
            if max(abs(a-b) for a,b in zip(restored_pivot,info["pivot"]))>.001:
                raise RuntimeError(f"Joint pivot changed in export: {name}/{part}")
        for marker_name,expected in report["markers"].items():
            obj=next(o for o in bpy.context.scene.objects if o.name==marker_name)
            position=obj.matrix_world.translation
            if max(abs(a-b) for a,b in zip((position.x,position.z,-position.y),expected))>.001:
                raise RuntimeError(f"Grip marker changed in export: {name}/{marker_name}")


def main():
    MODELS.mkdir(parents=True,exist_ok=True);TEXTURES.mkdir(parents=True,exist_ok=True)
    make_material("TroutSkin","trout_skin",(.42,.45,.30),"trout",.31)
    make_material("TroutFin","trout_fin",(.32,.28,.15),"fin",.40)
    make_material("RavenFeather","raven_feather",(.012,.016,.021),"feather",.60)
    make_material("RavenBeak","raven_beak",(.021,.024,.026),"leather",.36)
    make_material("DeerFur","deer_fur",(.33,.185,.088),"fur",.79)
    make_material("DeerPale","deer_pale",(.58,.48,.33),"fur",.81)
    make_material("DeerDark","deer_dark",(.046,.030,.021),"leather",.46)
    make_material("ExplorerJacket","explorer_jacket",(.082,.122,.105),"cloth",.74)
    make_material("ExplorerTrousers","explorer_trousers",(.125,.133,.116),"cloth",.83)
    make_material("ExplorerBoots","explorer_boots",(.055,.037,.024),"leather",.56)
    make_material("ExplorerGloves","explorer_gloves",(.039,.043,.039),"leather",.66)
    make_material("Eye","wildlife_eye",(.005,.004,.003),"eye",.13)
    make_material("RifleMetal","rifle_metal",(.045,.050,.052),"metal",.41)
    make_material("RifleWood","rifle_wood",(.225,.092,.035),"wood",.52)
    trout();raven();deer();explorer();rifle();validate()
    manifest={"units":"metres","axisUp":"+Y","axisForward":"+Z","source":"Original deterministic Blender mesh and surface-map authoring in tools/forest/build_wildlife.py","models":REPORT,"materials":{name:{"prefix":prefix,"maps":[{"file":f"{prefix}_{suffix}.png","sha256":hashlib.sha256((TEXTURES/f"{prefix}_{suffix}.png").read_bytes()).hexdigest()} for suffix in ("albedo","normal","roughness")]} for name,(_,prefix) in MATERIALS.items()}}
    (ART/"wildlife-manifest.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
    if "--preview" in sys.argv:
        for name in REPORT: preview(name)
    print("WILDLIFE_ASSETS_READY",flush=True)


if __name__=="__main__":
    try: main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
