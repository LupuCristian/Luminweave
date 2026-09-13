"""Deterministic original camp meshes using the project's photographed materials.

blender --background --disable-autoexec --python tools/forest/build_camp.py -- --preview
Use --stage to keep exports in the ignored source cache before promotion.
"""
from __future__ import annotations
import hashlib,json,math,random,sys
from pathlib import Path
import bpy
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parent))
import build_wildlife as shapes

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/"src/ForestExpedition/Assets/Art"
OUTPUT=ROOT/"tools/forest/.cache/camp/candidate" if "--stage" in sys.argv else ROOT/"src/ForestExpedition/Assets/Resources/ForestCamp"
SLOTS={"CampCanvas":("explorer_fabric",(.60,.56,.42)),"CampGroundsheet":("explorer_leather",(.24,.27,.29)),
    "CampMetal":("rifle_metal",(.8,.8,.8)),"CampStone":("rock",(.8,.8,.8)),
    "CampBark":("bark",(.65,.62,.58)),"CampWood":("rifle_wood",(.75,.73,.69)),
    "CampCharred":("bark",(.10,.105,.11)),"CampAsh":("forest_floor",(.23,.235,.24))}

def material(name,prefix,tint):
    mat=bpy.data.materials.new(name);mat.use_nodes=True;mat.diffuse_color=(*tint,1)
    nodes=mat.node_tree.nodes;links=mat.node_tree.links;bsdf=nodes.get("Principled BSDF")
    bsdf.inputs["Metallic"].default_value=.8 if name=="CampMetal" else 0
    for suffix in ("albedo","normal","roughness"):
        path=ART/"Textures"/(prefix+"_"+suffix+".png")
        if not path.exists():path=path.with_suffix(".jpg")
        texture=nodes.new("ShaderNodeTexImage");texture.image=bpy.data.images.load(str(path),check_existing=True)
        texture.image.colorspace_settings.name="sRGB" if suffix=="albedo" else "Non-Color"
        if suffix=="albedo":
            mix=nodes.new("ShaderNodeMixRGB");mix.blend_type="MULTIPLY";mix.inputs[0].default_value=1;mix.inputs[2].default_value=(*tint,1)
            links.new(texture.outputs["Color"],mix.inputs[1]);links.new(mix.outputs["Color"],bsdf.inputs["Base Color"])
        elif suffix=="normal":
            normal=nodes.new("ShaderNodeNormalMap");normal.inputs["Strength"].default_value=.5
            links.new(texture.outputs["Color"],normal.inputs["Color"]);links.new(normal.outputs["Normal"],bsdf.inputs["Normal"])
        else:links.new(texture.outputs["Color"],bsdf.inputs["Roughness"])
    shapes.MATERIALS[name]=(mat,prefix)

def clear():
    for obj in list(bpy.context.scene.objects):bpy.data.objects.remove(obj,do_unlink=True)

def tube(name,points,radius,mat,sides=7):
    points=[Vector(p) for p in points];vertices=[];uv=[];faces=[]
    distance=0
    for i,p in enumerate(points):
        tangent=(points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
        right=tangent.cross(Vector((0,1,0)))
        if right.length<.01:right=tangent.cross(Vector((1,0,0)))
        right.normalize();up=tangent.cross(right).normalized()
        if i:distance+=(p-points[i-1]).length
        for k in range(sides):
            vertices.append(p+(right*math.cos(k/sides*math.tau)+up*math.sin(k/sides*math.tau))*radius)
            uv.append((distance/.3,k/sides))
    for i in range(len(points)-1):
        for k in range(sides):
            n=(k+1)%sides;faces.append((i*sides+k,i*sides+n,(i+1)*sides+n,(i+1)*sides+k))
    faces.extend((tuple(reversed(range(sides))),tuple((len(points)-1)*sides+k for k in range(sides))))
    return shapes.mesh(name,vertices,faces,mat,uv)

def fabric(name,vertices,faces):
    obj=shapes.mesh(name,vertices,faces,"CampCanvas",[(p[0]/.3,p[2]/.3+p[1]/.3) for p in vertices])
    # Fabric has real thin thickness so either side of an open doorway is visible
    # in the normal opaque material without relying on a double-sided shader.
    solid=obj.modifiers.new("Woven shell thickness","SOLIDIFY");solid.thickness=.002;solid.offset=0
    bpy.context.view_layer.objects.active=obj;bpy.ops.object.modifier_apply(modifier=solid.name)
    return obj

def roof(side,u,v):
    return (side*1.2*u,.055+1.545*(1-u)-.035*math.sin(math.pi*u)*math.sin(math.pi*v),-1.4+2.8*v)

def tent():
    clear()
    for side in (-1,1):
        rows=20;cols=28;vertices=[roof(side,i/rows,j/cols) for i in range(rows+1) for j in range(cols+1)];faces=[]
        for i in range(rows):
            for j in range(cols):
                a=i*(cols+1)+j;f=(a,a+1,a+cols+2,a+cols+1);faces.append(f if side>0 else tuple(reversed(f)))
        fabric("Tensioned flysheet "+str(side),vertices,faces)
        # Flat-felled seams and a reinforced rain edge follow the actual panels.
        for u in (.02,.48,.99):tube("Flysheet seam",[(x,y+.004,z) for x,y,z in (roof(side,u,j/28) for j in range(29))],.0022,"CampGroundsheet",5)
        vertices=[(side*1.2,.055,1.4),(0,1.6,1.4),(side*.34,1.13,1.405),(side*.46,.055,1.41)]
        fabric("Open entrance panel "+str(side),vertices,[(0,1,2,3)] if side<0 else [(3,2,1,0)])
        tube("Zipped doorway edge",[(side*.46,.055,1.413),(side*.42,.8,1.416),(side*.34,1.13,1.413),(0,1.28,1.41)],.004,"CampGroundsheet",8)
    fabric("Entrance peak",[(-.34,1.13,1.405),(0,1.6,1.4),(.34,1.13,1.405),(0,1.28,1.41)],[(0,1,2,3)])
    fabric("Closed rear wall",[(-1.2,.055,-1.4),(1.2,.055,-1.4),(0,1.6,-1.4)],[(0,1,2)])
    floor=[(-1.12,.025,-1.3),(1.12,.025,-1.3),(1.12,.025,1.32),(-1.12,.025,1.32)]
    shapes.mesh("Waterproof groundsheet",floor,[(3,2,1,0)],"CampGroundsheet",[(p[0]/.6,p[2]/.6) for p in floor])
    for z in (-1.36,1.36):
        tube("Aluminium A frame",[(-1.17,.04,z),(-.61,.82,z),(0,1.595,z),(.61,.82,z),(1.17,.04,z)],.011,"CampMetal",10)
    tube("Ridge pole",[(0,1.598,-1.39),(0,1.598,1.4)],.009,"CampMetal",8)
    for x in (-1,1):
        for z in (-1,1):
            start=Vector((x*.64,.80,z*1.35));end=Vector((x*1.85,.035,z*1.8))
            rope=[start.lerp(end,i/16)+Vector((0,-.045*math.sin(i/16*math.pi),0)) for i in range(17)]
            tube("Tensioned guy rope",rope,.003,"CampCanvas",6)
            tube("Ground stake",[end+Vector((x*.02,-.08,z*.02)),end+Vector((0,.12,0)),end+Vector((-x*.05,.15,-z*.05))],.006,"CampMetal",7)

def log_mesh(name,start,end,radius,mat="CampBark",seed=71):
    rng=random.Random(seed);start,end=Vector(start),Vector(end);axis=(end-start).normalized()
    right=axis.cross(Vector((0,1,0))).normalized();up=axis.cross(right).normalized()
    sides=24;rings=14;phase=[rng.uniform(-.055,.055) for _ in range(sides)];verts=[];uv=[];faces=[]
    for i in range(rings):
        center=start.lerp(end,i/(rings-1))
        for k in range(sides):
            angle=k/sides*math.tau;r=radius*(1+phase[k]+.025*math.sin(i*1.4+k*.7))
            verts.append(center+(right*math.cos(angle)+up*math.sin(angle))*r);uv.append((k/sides*radius*math.tau,i/(rings-1)*(end-start).length))
    for i in range(rings-1):
        for k in range(sides):
            n=(k+1)%sides;faces.append((i*sides+k,i*sides+n,(i+1)*sides+n,(i+1)*sides+k))
    bark=shapes.mesh(name,verts,faces,mat,uv)
    for i in (0,rings-1):
        cap=verts[i*sides:(i+1)*sides];indices=tuple(range(sides));indices=tuple(reversed(indices)) if i==0 else indices
        shapes.mesh(name+" cut end",cap,[indices],"CampWood",[(.5+.46*math.cos(k/sides*math.tau),.5+.46*math.sin(k/sides*math.tau)) for k in range(sides)])
    return bark

def fire_ring():
    clear();rng=random.Random(81)
    # The rock texture is a scan atlas. Preserve its source UVs rather than
    # projecting that atlas onto a sphere, which visibly repeats padded islands.
    bpy.ops.import_scene.fbx(filepath=str(ART/"Models/rock_a.fbx"),use_anim=False)
    source=next(o for o in bpy.context.scene.objects if o.type=="MESH")
    bpy.context.view_layer.objects.active=source
    decimate=source.modifiers.new("Small ring stone budget","DECIMATE")
    decimate.ratio=.07;bpy.ops.object.modifier_apply(modifier=decimate.name)
    points=[source.matrix_world@v.co for v in source.data.vertices]
    lower=Vector([min(p[i] for p in points) for i in range(3)])
    upper=Vector([max(p[i] for p in points) for i in range(3)])
    centre=(lower+upper)*.5;dimensions=upper-lower
    data=source.data.copy()
    for vertex,p in zip(data.vertices,points):
        vertex.co=Vector(((p.x-centre.x)/dimensions.x*.22,(p.y-centre.y)/dimensions.y*.24,(p.z-lower.z)/dimensions.z*.15))
    data.materials.clear();data.materials.append(shapes.MATERIALS["CampStone"][0])
    clear()
    for i in range(11):
        a=i/11*math.tau;r=.395+rng.uniform(-.015,.015)
        rock=bpy.data.objects.new("Scanned ring stone",data.copy());bpy.context.collection.objects.link(rock)
        rock.location=Vector((r*math.cos(a),-r*math.sin(a),.005))
        rock.rotation_euler.z=a+rng.uniform(-1,1)
        rock.scale=Vector((rng.uniform(.85,1.15),rng.uniform(.85,1.1),rng.uniform(.85,1.15)))
    count=40
    shapes.mesh("Ash bed",[(0,.011,0)]+[(.34*math.cos(i/count*math.tau),.012,.34*math.sin(i/count*math.tau)) for i in range(count)],
        [(0,(i+1)%count+1,i+1) for i in range(count)],"CampAsh",[(.5,.5)]+[(.5+.5*math.cos(i/count*math.tau),.5+.5*math.sin(i/count*math.tau)) for i in range(count)])
    for i in range(3):
        a=i*math.tau/3;start=(.27*math.cos(a),.045,.27*math.sin(a));end=(-.24*math.cos(a),.11,-.24*math.sin(a))
        log_mesh("Charred firewood",start,end,.032,"CampCharred",91+i)

def camp_log():
    clear();log_mesh("Fallen sitting log",(-.7,.175,0),(.7,.175,0),.175)
    log_mesh("Broken branch",(.32,.25,.09),(.35,.34,.2),.037,seed=93)

def export(name):
    path=OUTPUT/(name+".fbx");meshes=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    # Consistently orient every closed component before opaque Unity rendering.
    import bmesh
    for obj in meshes:
        bm=bmesh.new();bm.from_mesh(obj.data);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(obj.data);bm.free()
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={"MESH"},axis_forward="-Z",axis_up="Y",
        apply_unit_scale=True,apply_scale_options="FBX_SCALE_UNITS",bake_space_transform=True,bake_anim=False,path_mode="STRIP")
    clear();bpy.ops.import_scene.fbx(filepath=str(path),use_anim=False)
    meshes=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    points=[o.matrix_world@v.co for o in meshes for v in o.data.vertices]
    lower=[min(p[i] for p in points) for i in range(3)];upper=[max(p[i] for p in points) for i in range(3)]
    tris=sum(len(p.vertices)-2 for o in meshes for p in o.data.polygons)
    if tris>16000 or not all(o.data.uv_layers for o in meshes):raise ValueError("Camp mesh budget or UV validation failed")
    for obj in meshes:
        for slot in obj.material_slots:slot.material=shapes.MATERIALS[slot.material.name.split('.')[0]][0]
    return {"file":name+".fbx","sha256":hashlib.sha256(path.read_bytes()).hexdigest(),"triangles":tris,
        "boundsMinimumXYZ":[lower[0],lower[2],-upper[1]],"boundsMaximumXYZ":[upper[0],upper[2],-lower[1]],"roundtripVerified":True}

def preview(name):
    center=Vector((0,0,.75 if name=="tent" else .14));span=5 if name=="tent" else 2
    bpy.ops.object.camera_add(location=center+Vector((span*.75,-span,span*.55)))
    camera=bpy.context.object;camera.rotation_euler=(center-camera.location).to_track_quat("-Z","Y").to_euler();camera.data.type="ORTHO";camera.data.ortho_scale=span
    scene=bpy.context.scene;scene.camera=camera;scene.world.color=(.12,.12,.12)
    for pos,power in [((2,-3,5),750),((-3,-1,2),300)]:
        bpy.ops.object.light_add(type="AREA",location=pos);light=bpy.context.object;light.data.energy=power;light.data.size=4
        light.rotation_euler=(center-light.location).to_track_quat("-Z","Y").to_euler()
    scene.render.engine="CYCLES";scene.cycles.device="CPU";scene.cycles.samples=24;scene.cycles.use_denoising=True
    scene.render.resolution_x=1280;scene.render.resolution_y=1000;scene.render.resolution_percentage=100;scene.view_settings.view_transform="AgX"
    preview_path=ROOT/"artifacts/forest/camp"/(name+"-preview.png");preview_path.parent.mkdir(parents=True,exist_ok=True)
    scene.render.filepath=str(preview_path);bpy.ops.render.render(write_still=True)

def main():
    OUTPUT.mkdir(parents=True,exist_ok=True)
    for name,(prefix,tint) in SLOTS.items():material(name,prefix,tint)
    records=[]
    for name,build in (("tent",tent),("fire_ring",fire_ring),("camp_log",camp_log)):
        build();records.append(export(name))
        if "--preview" in sys.argv:preview(name)
    rock_path=ART/"Models/rock_a.fbx"
    manifest={"authorship":"Project-authored camp geometry with adapted CC0 scanned ring stones","sourceLicense":"Photographed material and scanned rock sources are CC0-1.0; see CAMP-SOURCES.md",
        "scannedStoneInput":{"file":"Models/rock_a.fbx","sha256":hashlib.sha256(rock_path.read_bytes()).hexdigest()},
        "units":"metres","up":"+Y","forward":"+Z","models":records,"materials":SLOTS,
        "collisionContract":{"tentInterior":[2.4,1.6,2.8],"openDoorFacing":"+Z","guyRopeFootprintXZ":[3.8,3.8],"fireDiameter":1.05,"logLength":1.4}}
    target=OUTPUT/"camp-manifest.json" if "--stage" in sys.argv else ART/"camp-manifest.json"
    target.write_text(json.dumps(manifest,indent=2)+"\n");print("CAMP_ASSETS_READY "+str(OUTPUT),flush=True)

if __name__=="__main__":
    try:main()
    except Exception:
        import traceback
        traceback.print_exc();sys.exit(1)
