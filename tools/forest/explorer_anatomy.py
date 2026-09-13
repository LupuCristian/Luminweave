"""Verified MakeHuman clothing/anatomy adaptation for the explorer asset builder.

This module reads data assets only; no MakeHuman application/plugin code runs.
"""
from __future__ import annotations
import hashlib,json,math,shutil,zipfile
from pathlib import Path
import bpy,bmesh
from mathutils import Matrix,Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
from mathutils.kdtree import KDTree

BASE_COMMIT="a8bc2d54ff0ac92e78ff71431b1023eda42bf482"
SOURCES={"base.obj":("makehuman/data/3dobjs/base.obj","8e761e6624b8f54536409135d1636da63b32486a90d4897f84e121d144f6fb4c"),
    "default.mhskel":("makehuman/data/rigs/default.mhskel","99f179bce0aa850b45d4191a1d0d234c5851f881c057439470ded3bddf729a24"),
    "default_weights.mhw":("makehuman/data/rigs/default_weights.mhw","0f3641d651ae3d00ad6b4ccee43142edb109d3bd909d27d9e4139ef1beed8625")}
ARCHIVE="https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip"
ARCHIVE_HASH="b542127a8e25547c7c29c19f2d1d2adb9a664c80396ecd694095dbc8028a0107"
ASSETS=("clothes/male_casualsuit05/","clothes/shoes02/","skins/young_caucasian_male/","eyes/low-poly/","eyes/materials/brown")
SCALE=.102

def sources(builder):
    root=builder.CACHE/"human";root.mkdir(parents=True,exist_ok=True)
    for name,(path,sha) in SOURCES.items():
        builder.download("https://raw.githubusercontent.com/makehumancommunity/makehuman/"+BASE_COMMIT+"/"+path,root/name,sha)
    archive=builder.download(ARCHIVE,root/"system.zip",ARCHIVE_HASH,340*1024*1024)
    with zipfile.ZipFile(archive) as source:
        for entry in source.infolist():
            path=Path(entry.filename)
            if path.is_absolute() or ".." in path.parts or entry.file_size>50*1024*1024:raise ValueError("Unsafe MakeHuman archive entry")
            if entry.filename.startswith(ASSETS) and not entry.is_dir():
                # Re-extract the bounded selected data to make cache tampering
                # unable to silently alter the resulting production model.
                source.extract(entry,root)
    return root

def read_obj(path):
    vertices=[];texcoords=[];faces=[];uv=[];groups=[];group=""
    for line in path.read_text().splitlines():
        values=line.split()
        if not values:continue
        if values[0]=="v":vertices.append(Vector(tuple(map(float,values[1:4]))))
        elif values[0]=="vt":texcoords.append(tuple(map(float,values[1:3])))
        elif values[0]=="g":group=" ".join(values[1:])
        elif values[0]=="f":
            corners=[value.split("/") for value in values[1:]]
            faces.append([int(corner[0])-1 for corner in corners]);uv.append([texcoords[int(corner[1])-1] if len(corner)>1 and corner[1] else (0,0) for corner in corners]);groups.append(group)
    return vertices,faces,uv,groups

def body_name(name):
    side="L" if name.endswith(".R") else "R"
    if name.startswith("upperleg"):return "Thigh_"+side
    if name.startswith("lowerleg"):return "Shin_"+side
    if name.startswith(("foot","toe")):return "Boot_"+side
    if name.startswith("upperarm"):return "UpperArm_"+side
    if name.startswith("lowerarm"):return "Forearm_"+side
    if name.startswith(("wrist","finger")):return "Hand_"+side
    if name.startswith(("head","neck","jaw","eye","special","tongue")):return "Head"
    return "Torso"

def material(builder,root,name,prefix,asset,skin=False):
    mat=bpy.data.materials.new(name);mat.use_nodes=True;mat.diffuse_color=(.25,.27,.24,1)
    bsdf=mat.node_tree.nodes.get("Principled BSDF");bsdf.inputs["Roughness"].default_value=.82
    source=root/asset
    mappings={"albedo":source.with_name(source.name+"_diffuse.png"),"normal":source.with_name(source.name+"_normal.png"),"ao":source.with_name(source.name+"_ao.png")}
    if skin:
        options=list((root/"skins/young_caucasian_male").glob("*.png"))
        mappings={"albedo":next(p for p in options if "diffuse" in p.name)}
    records=[]
    for suffix,path in mappings.items():
        if not path.exists():continue
        target=builder.ART/"Textures"/(prefix+"_"+suffix+".png");shutil.copyfile(path,target)
        image=bpy.data.images.load(str(target),check_existing=False);image.colorspace_settings.name="sRGB" if suffix=="albedo" else "Non-Color"
        tex=mat.node_tree.nodes.new("ShaderNodeTexImage");tex.image=image
        if suffix=="albedo":mat.node_tree.links.new(tex.outputs["Color"],bsdf.inputs["Base Color"])
        elif suffix=="normal":
            normal=mat.node_tree.nodes.new("ShaderNodeNormalMap");normal.inputs["Strength"].default_value=.65
            mat.node_tree.links.new(tex.outputs["Color"],normal.inputs["Color"]);mat.node_tree.links.new(normal.outputs["Normal"],bsdf.inputs["Normal"])
        records.append({"name":name,"prefix":prefix,"file":"Textures/"+target.name,"sha256":hashlib.sha256(target.read_bytes()).hexdigest(),"sourceFile":str(path.relative_to(root)),"license":"CC0-1.0"})
    return mat,records

def add_body(builder,rig,hands):
    root=sources(builder);base,base_faces,base_uv,groups=read_obj(root/"base.obj")
    source_rig=json.loads((root/"default.mhskel").read_text());source_weights=json.loads((root/"default_weights.mhw").read_text())["weights"]
    # MakeHuman's canonical pose is Y-up, in decimetre-sized coordinates.
    global_transform=Matrix.Translation(builder.point(0,.85,0))@Matrix.Scale(SCALE,4)
    conversion=Matrix(((1,0,0,0),(0,0,-1,0),(0,1,0,0),(0,0,0,1)))
    global_transform=Matrix.Translation(builder.point(0,.85,0))@conversion@Matrix.Scale(SCALE,4)
    joints={name:sum((base[i] for i in indices),Vector())/len(indices) for name,indices in source_rig["joints"].items()}
    def joint(bone,part="head"):return joints[source_rig["bones"][bone][part]]
    targets={"Torso":(builder.point(0,.96,0),builder.point(0,1.44,0)),"Head":(builder.point(0,1.535,0),builder.point(0,1.735,0))}
    transforms={"Torso":global_transform,"Head":global_transform}
    for sign,side,source_side in ((-1,"L","R"),(1,"R","L")):
        targets["Thigh_"+side]=(builder.point(sign*.14,.94,.012),builder.point(sign*.14,.50,.025))
        targets["Shin_"+side]=(builder.point(sign*.14,.50,.025),builder.point(sign*.14,.10,.012))
        targets["Boot_"+side]=(builder.point(sign*.14,.10,.012),builder.point(sign*.14,.05,.20))
        for name in ("UpperArm","Forearm","Hand"):
            bone=rig.data.bones[name+"_"+side];targets[name+"_"+side]=(bone.head_local.copy(),bone.tail_local.copy())
        pairs={"Thigh":("upperleg01.","lowerleg01."),"Shin":("lowerleg01.","foot."),"UpperArm":("upperarm01.","lowerarm01."),"Forearm":("lowerarm01.","wrist.")}
        for name,(first,last) in pairs.items():
            old_head=global_transform@joint(first+source_side);old_tail=global_transform@joint(last+source_side)
            transforms[name+"_"+side]=builder.segment_transform(old_head,old_tail,*targets[name+"_"+side])@global_transform
        # Keep the real shoe shape and sole level; only translate the ankle,
        # rather than stretching a boot toward a synthetic foot-bone endpoint.
        for name,bone in (("Boot","foot."),("Hand","wrist.")):
            transforms[name+"_"+side]=Matrix.Translation(targets[name+"_"+side][0]-(global_transform@joint(bone+source_side)))@global_transform
    weights=[{} for _ in base]
    for name,entries in source_weights.items():
        mapped=body_name(name)
        for index,weight in entries:weights[index][mapped]=weights[index].get(mapped,0)+weight
    for entries in weights:
        total=sum(entries.values())
        if total:entries.update({name:value/total for name,value in entries.items()})
    nearest=KDTree(len(base))
    for i,p in enumerate(base):nearest.insert(p,i)
    nearest.balance()
    bpy.context.view_layer.objects.active=rig;bpy.ops.object.mode_set(mode="EDIT")
    for name,(head,tail) in targets.items():
        if name in rig.data.edit_bones:continue
        bone=rig.data.edit_bones.new(name);bone.head=head;bone.tail=tail
    for side in ("L","R"):
        rig.data.edit_bones["Thigh_"+side].parent=rig.data.edit_bones["Torso"]
        rig.data.edit_bones["Shin_"+side].parent=rig.data.edit_bones["Thigh_"+side]
        rig.data.edit_bones["Boot_"+side].parent=rig.data.edit_bones["Shin_"+side]
    rig.data.edit_bones["Head"].parent=rig.data.edit_bones["Torso"]
    bpy.ops.object.mode_set(mode="OBJECT")
    materials=[];objects=[]
    def make_skin(name,vertices,faces,uv,vertex_weights,mat):
        used=sorted(set(i for face in faces for i in face));remap={old:new for new,old in enumerate(used)}
        positions=[]
        for i in used:
            entries=vertex_weights[i];total=sum(entries.values())
            if total<.001:raise ValueError("Clothing vertex has no anatomical weights")
            positions.append(sum((transforms[bone]@vertices[i]*weight for bone,weight in entries.items()),Vector())/total)
        data=bpy.data.meshes.new(name);data.from_pydata(positions,[],[[remap[i] for i in face] for face in faces]);data.update()
        obj=bpy.data.objects.new(name,data);bpy.context.collection.objects.link(obj);data.materials.append(mat)
        layer=data.uv_layers.new(name="Authored clothing UV")
        for face,corners in zip(data.polygons,uv):
            face.use_smooth=True
            for loop,texcoord in zip(face.loop_indices,corners):layer.data[loop].uv=texcoord
        for old,i in remap.items():
            for bone,weight in vertex_weights[old].items():
                group=obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone);group.add([i],weight,"REPLACE")
        # One topology subdivision retains actual seams/pockets while producing
        # a continuous knee and shoulder silhouette at close inspection range.
        bpy.context.view_layer.objects.active=obj;sub=obj.modifiers.new("Garment silhouette","SUBSURF");sub.levels=1;bpy.ops.object.modifier_apply(modifier=sub.name)
        deform=obj.modifiers.new("Anatomical garment skin","ARMATURE");deform.object=rig;deform.use_deform_preserve_volume=True;obj.parent=rig
        objects.append(obj);return obj
    for name,prefix,asset in (("ExplorerOutfit","explorer_outfit","clothes/male_casualsuit05/male_casualsuit05"),("ExplorerFootwear","explorer_footwear","clothes/shoes02/shoes02")):
        mat,records=material(builder,root,name,prefix,asset);materials.extend(records)
        vertices,faces,uv,_=read_obj(root/(asset+".obj"));vertex_weights=[]
        # Use the source clothing's barycentric MakeClothes correspondence to
        # transfer the official body weights, including knee/hip blends.
        rows=[];reading=False;offset_scale=[1,1,1]
        for line in (root/(asset+".mhclo")).read_text().splitlines():
            values=line.split()
            if values and values[0] in ("x_scale","y_scale","z_scale"):
                axis="xyz".index(values[0][0]);a,b=map(int,values[1:3]);offset_scale[axis]=abs(base[a][axis]-base[b][axis])/float(values[3])
            if values and values[0]=="verts":reading=True;continue
            if reading and values:
                if not values[0].lstrip('-').isdigit():
                    if rows:break
                    continue
                rows.append(values)
        if len(rows)!=len(vertices):raise ValueError(f"Clothing correspondence count mismatch: {name} {len(rows)} rows / {len(vertices)} vertices")
        for i,row in enumerate(rows):
            entries={}
            indices=list(map(int,row[:3])) if len(row)>1 else [int(row[0])]
            blend=list(map(float,row[3:6])) if len(row)>1 else [1]
            # The OBJ was authored on another MakeHuman shape. Fit its stored
            # barycentric correspondence to this exact base before retargeting;
            # using raw OBJ positions can misplace shoulders/feet by >10 cm.
            offset=Vector(tuple(float(value)*offset_scale[axis] for axis,value in enumerate(row[6:9]))) if len(row)>1 else Vector()
            vertices[i]=sum((base[index]*factor for index,factor in zip(indices,blend)),Vector())+offset
            for index,factor in zip(indices,blend):
                for bone,weight in weights[index].items():entries[bone]=entries.get(bone,0)+max(0,factor)*weight
            if not entries:entries=weights[nearest.find(vertices[i])[1]].copy()
            entries={bone:weight for bone,weight in entries.items() if weight>.001};total=sum(entries.values());vertex_weights.append({bone:weight/total for bone,weight in entries.items()})
        make_skin(name+"Skin",vertices,faces,uv,vertex_weights,mat)
    skinmat,records=material(builder,root,"ExplorerSkin","explorer_skin","",True);materials.extend(records)
    selected=[i for i,(face,group) in enumerate(zip(base_faces,groups)) if group=="body" and min(base[v].y for v in face)>5.65]
    make_skin("ExplorerHeadSkin",base,[base_faces[i] for i in selected],[base_uv[i] for i in selected],weights,skinmat)
    # Keep the covered chest/abdomen visible below the camera's shadow-only
    # head. A single shadow-only head/chest mesh exposed grass through the coat.
    chest=[i for i,(face,group) in enumerate(zip(base_faces,groups)) if group=="body"
        and min(base[v].y for v in face)>-.6 and min(base[v].y for v in face)<=5.65
        and all(abs(base[v].x)<2.05 for v in face)
        and all(sum(weight for bone,weight in weights[v].items() if bone in {"Torso","Head"})>.9 for v in face)]
    make_skin("ExplorerBodySkin",base,[base_faces[i] for i in chest],[base_uv[i] for i in chest],weights,skinmat)
    eye_path=root/"eyes/materials/brown_eye.png";eye_target=builder.ART/"Textures/explorer_eyes_albedo.png";shutil.copyfile(eye_path,eye_target)
    eye_mat=bpy.data.materials.new("ExplorerEyes");eye_mat.use_nodes=True
    eye_shader=eye_mat.node_tree.nodes.get("Principled BSDF");eye_shader.inputs["Roughness"].default_value=.22
    eye_image=eye_mat.node_tree.nodes.new("ShaderNodeTexImage");eye_image.image=bpy.data.images.load(str(eye_target),check_existing=False)
    eye_mat.node_tree.links.new(eye_image.outputs["Color"],eye_shader.inputs["Base Color"])
    vertices,faces,uv,_=read_obj(root/"eyes/low-poly/low-poly.obj")
    make_skin("ExplorerHeadEyes",vertices,faces,uv,[{"Head":1} for _ in vertices],eye_mat)
    materials.append({"name":"ExplorerEyes","prefix":"explorer_eyes","file":"Textures/explorer_eyes_albedo.png","sha256":hashlib.sha256(eye_target.read_bytes()).hexdigest(),"sourceFile":"eyes/materials/brown_eye.png","license":"CC0-1.0"})
    footwear=next(o for o in objects if o.name=="ExplorerFootwearSkin")
    for sign,side in ((-1,"L"),(1,"R")):
        sole=min(v.co.z for v in footwear.data.vertices if v.co.x*sign>0)
        marker=bpy.data.objects.new("Sole_"+side,None);bpy.context.collection.objects.link(marker)
        marker.location=builder.point(sign*.14,sole,.075);marker.parent=rig
    # The two licensed source rigs use different wrist blends. Match the
    # jacket cuff to the continuous arm before trimming the hidden glove
    # extension; residual torso weights otherwise pull an open notch away from
    # the hand when the rifle rises. Retain the source jacket blend at the elbow.
    hands.data.calc_loop_triangles()
    arm_triangles=[tuple(triangle.vertices) for triangle in hands.data.loop_triangles]
    arm_surface=BVHTree.FromPolygons([vertex.co for vertex in hands.data.vertices],arm_triangles,all_triangles=True)
    outfit=next(o for o in objects if o.name=="ExplorerOutfitSkin")
    for vertex in outfit.data.vertices:
        if abs(vertex.co.x)<.23 or not .83<vertex.co.z<1.02:continue
        old={outfit.vertex_groups[g.group].name:g.weight for g in vertex.groups}
        side="R" if vertex.co.x>0 else "L"
        if sum(old.get(name+"_"+side,0) for name in ("Forearm","Hand"))<.8:continue
        nearest_point,_,nearest_index,_=arm_surface.find_nearest(vertex.co)
        triangle=arm_triangles[nearest_index]
        factors=barycentric_transform(nearest_point,*(hands.data.vertices[i].co for i in triangle),Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1)))
        source={}
        for index,factor in zip(triangle,factors):
            for influence in hands.data.vertices[index].groups:
                name=hands.vertex_groups[influence.group].name
                source[name]=source.get(name,0)+influence.weight*max(0,factor)
        blend=max(0,min(1,(1.02-vertex.co.z)/.08));blend=blend*blend*(3-2*blend)
        combined={name:old.get(name,0)*(1-blend)+source.get(name,0)*blend for name in old.keys()|source.keys()}
        total=sum(combined.values())
        for group in outfit.vertex_groups:group.remove([vertex.index])
        for name,value in combined.items():
            if value<.00001:continue
            group=outfit.vertex_groups.get(name) or outfit.vertex_groups.new(name=name)
            group.add([vertex.index],value/total,"REPLACE")
    # Preserve the real glove and a 9.5 cm continuous leather undercuff. Its
    # closed upper end stays beneath the jacket even through wrist extension.
    # The previous 3 cm, 60%-radius open cut could expose background at the seam.
    bm=bmesh.new();bm.from_mesh(hands.data)
    remove=[v for v in bm.verts if v.co.z>.95]
    bmesh.ops.delete(bm,geom=remove,context="VERTS")
    openings=[edge for edge in bm.edges if edge.is_boundary]
    bmesh.ops.holes_fill(bm,edges=openings,sides=0)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(hands.data);bm.free()
    for vertex in hands.data.vertices:
        if vertex.co.z<=.856:continue
        side=1 if vertex.co.x>0 else -1
        centre=builder.point(side*(.28-(vertex.co.z-.855)*.044),vertex.co.z,.025-(vertex.co.z-.855)*.047)
        # Taper only the hidden gauntlet, keeping the anatomical wrist full.
        # A full-radius extension intersects the close-fitting jacket above
        # its cuff even though the two meshes now share deformation weights.
        taper=max(0,min(1,(vertex.co.z-.862)/.032));taper=taper*taper*(3-2*taper)
        inset=1-.50*taper
        vertex.co=centre+(vertex.co-centre)*inset
    for face in hands.data.polygons:face.material_index=1
    return objects,materials,{"repository":"https://github.com/makehumancommunity/makehuman/tree/"+BASE_COMMIT,
        "archive":ARCHIVE,"archiveSha256":ARCHIVE_HASH,"license":"CC0-1.0","authors":["MakeHuman Community","Data Collection AB","Joel Palmius","Jonas Hauquier"],
        "assets":["base.obj","default.mhskel","default_weights.mhw","male_casualsuit05","shoes02","young_caucasian_male","low-poly eyes","brown_eye"],"sourceHashes":{name:sha for name,(_,sha) in SOURCES.items()}}
