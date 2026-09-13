"""Import the pinned CC0 Kelgar doe as a continuous skinned game animal.

blender --background --disable-autoexec --python tools/forest/build_deer.py -- --preview
Use --stage to write an ignored review candidate instead of production assets.
The source .blend opens with embedded scripts disabled; animation drivers and
authoring constraints are removed before exporting the runtime deform skeleton.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import sys
import urllib.request

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "tools/forest/.cache/deer"
ART = CACHE / "candidate" if "--stage" in sys.argv else ROOT / "src/ForestExpedition/Assets/Art"
SOURCE_PAGE = "https://opengameart.org/content/deer-female"
SOURCE_URL = "https://opengameart.org/sites/default/files/doe.blend"
SOURCE_HASH = "577b9e48ce7cee955c6dac1b0a70333eccdfcad3f11eaa1f96a15900b64ca25e"
MAPPING = {"Hip": "DeerPelvis", "Backbone": "DeerSpineRear", "Backbone.001": "DeerShoulders",
    "Backbone.002": "DeerHead", "Head": "DeerSkull", "Head_L.001": "DeerEar_R", "Head_R.001": "DeerEar_L"}
for source_side, runtime_side in (("L", "R"), ("R", "L")):
    for suffix, target in (("", "DeerLegFront"), (".001", "DeerKneeFront"), (".002", "DeerHoofFront")):
        MAPPING[f"Frontleg_{source_side}{suffix}"] = f"{target}_{runtime_side}"
    for suffix, target in (("", "DeerLegBack"), (".001", "DeerHockBack"), (".002", "DeerHoofBack")):
        MAPPING[f"Backleg_{source_side}{suffix}"] = f"{target}_{runtime_side}"


def source():
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / "doe.blend"
    if not path.exists():
        request = urllib.request.Request(SOURCE_URL, headers={"User-Agent": "ForestExpeditionAssetFetcher/1.0"})
        with urllib.request.urlopen(request, timeout=45) as response: data = response.read(8 * 1024 * 1024 + 1)
        if len(data) > 8 * 1024 * 1024 or hashlib.sha256(data).hexdigest() != SOURCE_HASH:
            raise ValueError("Deer source did not match the reviewed hash/size limit.")
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest() != SOURCE_HASH: raise ValueError("Cached deer source hash changed.")
    return path


def unity(value): return [value.x, value.z, -value.y]


def bounds(meshes):
    points = [obj.matrix_world @ vertex.co for obj in meshes for vertex in obj.data.vertices]
    return Vector([min(v[i] for v in points) for i in range(3)]), Vector([max(v[i] for v in points) for i in range(3)])


def save_linear_map(prefix, suffix, pixels):
    height, width = pixels.shape[:2]
    rgba = np.ones((height, width, 4), dtype=np.float32)
    rgba[:, :, :3] = pixels[:, :, None] if pixels.ndim == 2 else pixels
    image = bpy.data.images.new(f"{prefix}_{suffix}", width=width, height=height)
    image.colorspace_settings.name = "Non-Color"
    image.pixels.foreach_set(rgba.ravel())
    image.filepath_raw = str(ART / "Textures" / f"{prefix}_{suffix}.png")
    image.file_format = "PNG"; image.save(); image.reload()
    return image


def surface(name, prefix, packed_name):
    packed = bpy.data.images[packed_name]
    # Preserve the original encoded diffuse pixels exactly; do not re-encode sRGB.
    output = ART / "Textures" / f"{prefix}_albedo.png"
    output.write_bytes(packed.packed_file.data)
    albedo = bpy.data.images.load(str(output), check_existing=False)
    albedo.colorspace_settings.name = "sRGB"
    width, height = albedo.size
    samples = np.empty(width * height * 4, dtype=np.float32); albedo.pixels.foreach_get(samples)
    color = samples.reshape(height, width, 4)[:, :, :3]
    luminance = np.sum(color * np.array([.2126, .7152, .0722]), axis=2)
    # Subtle micro-relief from existing fur detail, without baking painted shadows into deep bumps.
    dy, dx = np.gradient(luminance)
    normal = np.stack((-dx * .24, -dy * .24, np.ones_like(dx)), axis=2)
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    normal_image = save_linear_map(prefix, "normal", normal * .5 + .5)
    roughness_image = save_linear_map(prefix, "roughness", np.clip(.78 + (luminance - .3) * .04, .73, .84))
    material = bpy.data.materials.new(name); material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    shader = nodes.get("Principled BSDF"); shader.inputs["Roughness"].default_value = .8
    for suffix, image in (("albedo", albedo), ("normal", normal_image), ("roughness", roughness_image)):
        node = nodes.new("ShaderNodeTexImage"); node.image = image
        if suffix == "normal":
            bump = nodes.new("ShaderNodeNormalMap"); links.new(node.outputs["Color"], bump.inputs["Color"])
            links.new(bump.outputs["Normal"], shader.inputs["Normal"])
        else: links.new(node.outputs["Color"], shader.inputs["Base Color" if suffix == "albedo" else "Roughness"])
    return material


def prepare():
    bpy.ops.wm.open_mainfile(filepath=str(source()), load_ui=False, use_scripts=False)
    if bpy.context.object is not None and bpy.context.object.mode != "OBJECT": bpy.ops.object.mode_set(mode="OBJECT")
    armature = bpy.data.objects["Armature"]
    meshes = [bpy.data.objects[name] for name in ("Body", "Head", "Eyes")]
    for obj in list(bpy.context.scene.objects):
        if obj not in meshes and obj != armature: bpy.data.objects.remove(obj, do_unlink=True)
    armature.animation_data_clear(); armature.data.pose_position = "REST"
    for bone in armature.pose.bones:
        for constraint in list(bone.constraints): bone.constraints.remove(constraint)
        bone.matrix_basis = Matrix.Identity(4)
    for mesh in meshes: mesh.animation_data_clear()
    bpy.context.view_layer.update()
    # Rest-space bounds avoid carrying the source file's saved look-around pose.
    lower, upper = bounds(meshes)
    scale = 1.24 / (upper.z - lower.z)
    center_y = (armature.matrix_world @ armature.data.bones["Frontleg_L"].head_local).y
    center_y += (armature.matrix_world @ armature.data.bones["Backleg_L"].head_local).y
    center_y *= .5
    normalize = Matrix.Scale(scale, 4) @ Matrix.Translation((0, -center_y, -lower.z))
    original = {obj: obj.matrix_world.copy() for obj in [armature] + meshes}
    for obj in [armature] + meshes: obj.matrix_world = normalize @ original[obj]
    bpy.ops.object.select_all(action="DESELECT")
    for obj in [armature] + meshes: obj.select_set(True)
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # Keep one subdivision pass as actual geometry, retaining skin weights and UVs.
    for mesh in meshes:
        bpy.ops.object.select_all(action="DESELECT"); mesh.select_set(True); bpy.context.view_layer.objects.active = mesh
        if mesh.name != "Eyes":
            subdivision = mesh.modifiers.new("Game silhouette refinement", "SUBSURF"); subdivision.levels = 1
            bpy.ops.object.modifier_apply(modifier=subdivision.name)
        for polygon in mesh.data.polygons: polygon.use_smooth = True
    bpy.ops.object.select_all(action="DESELECT"); armature.select_set(True); bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="EDIT")
    for bone in list(armature.data.edit_bones):
        if bone.name.startswith("IK-"): armature.data.edit_bones.remove(bone)
    for old, new in MAPPING.items(): armature.data.edit_bones[old].name = new
    # Nonvisual contact markers come from the actual weighted hoof sole vertices.
    for position in ("Front", "Back"):
        for side in ("L", "R"):
            hoof_name = f"DeerHoof{position}_{side}"
            points = []
            for mesh in meshes:
                group = mesh.vertex_groups.get(hoof_name)
                if group is None: continue
                for vertex in mesh.data.vertices:
                    if any(weight.group == group.index and weight.weight > .65 for weight in vertex.groups):
                        points.append(mesh.matrix_world @ vertex.co)
            if not points: raise ValueError(f"Missing weighted hoof surface: {hoof_name}")
            minimum = min(point.z for point in points)
            base = [point for point in points if point.z < minimum + .003]
            center = sum(base, Vector()) / len(base)
            sole = armature.data.edit_bones.new(f"DeerSole{position}_{side}")
            sole.head = armature.matrix_world.inverted() @ center
            sole.tail = sole.head + Vector((0, 0, .012))
            sole.parent = armature.data.edit_bones[hoof_name]
            sole.use_deform = True
    bpy.ops.object.mode_set(mode="OBJECT")
    armature.name = "DeerSkeleton"; armature.data.name = "DeerDeformSkeleton"
    # Game coordinates are Blender X,-Y,Z -> Unity X,Y,Z. No object/bone scale remains.
    armature.data.pose_position = "POSE"
    coat = surface("DeerCoat", "deer_coat", "doe-body")
    face = surface("DeerFace", "deer_face", "doe-head")
    if bpy.data.materials.get("Eye") is not None: bpy.data.materials["Eye"].name = "SourceEye"
    eye = bpy.data.materials.new("Eye"); eye.use_nodes = True
    eye.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (.005, .004, .003, 1)
    eye.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value = .13
    for mesh, new_name in zip(meshes, ("DeerCoatSkin", "DeerFaceSkin", "DeerEyesSkin")):
        mesh.name = new_name
        for index, material in enumerate(mesh.data.materials):
            mesh.data.materials[index] = coat if material.name == "body" else face if material.name == "head" else eye
    bpy.context.view_layer.update()
    return armature, meshes


def export(armature, meshes):
    bpy.context.scene.unit_settings.system = "METRIC"; bpy.context.scene.unit_settings.scale_length = 1
    output = ART / "Models/deer.fbx"
    bpy.ops.object.select_all(action="DESELECT")
    for obj in [armature] + meshes: obj.select_set(True)
    bpy.context.view_layer.objects.active = armature
    lower, upper = bounds(meshes)
    dimensions = upper - lower
    triangles = sum(len(p.vertices) - 2 for obj in meshes for p in obj.data.polygons)
    pivots = {bone.name: unity(armature.matrix_world @ bone.head_local) for bone in armature.data.bones}
    bpy.ops.export_scene.fbx(filepath=str(output), use_selection=True, object_types={"MESH", "ARMATURE"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
        bake_space_transform=False, add_leaf_bones=False, use_armature_deform_only=True,
        bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")
    material_slots = {obj.name: [material.name for material in obj.data.materials] for obj in meshes}
    bpy.ops.object.select_all(action="SELECT"); bpy.ops.object.delete(use_global=False)
    bpy.ops.import_scene.fbx(filepath=str(output), use_anim=False)
    restored = next(obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE")
    imported_meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    for bone_name, expected in pivots.items():
        bone = restored.data.bones.get(bone_name)
        if bone is None: raise ValueError(f"Missing exported deform bone: {bone_name}")
        point = unity(restored.matrix_world @ bone.head_local)
        if max(abs(a - b) for a, b in zip(point, expected)) > .001: raise ValueError(f"Bone pivot changed: {bone_name}")
    low, high = bounds(imported_meshes)
    if max(abs(a - b) for a, b in zip(high - low, dimensions)) > .003: raise ValueError("Deer FBX dimensions changed")
    for obj in imported_meshes:
        if not obj.data.uv_layers or not any(m.type == "ARMATURE" for m in obj.modifiers):
            raise ValueError("Deer skinning or UVs were lost")
        if len(obj.vertex_groups) == 0: raise ValueError("Deer skin weights were lost")
    def evaluated_points():
        graph = bpy.context.evaluated_depsgraph_get()
        result = []
        for obj in imported_meshes:
            evaluated = obj.evaluated_get(graph); mesh = evaluated.to_mesh()
            result.extend([evaluated.matrix_world @ vertex.co for vertex in mesh.vertices])
            evaluated.to_mesh_clear()
        return result
    before = evaluated_points()
    neck = restored.pose.bones["DeerHead"]
    neck.rotation_mode = "QUATERNION"
    axis = neck.bone.matrix_local.to_quaternion().inverted() @ Vector((1, 0, 0))
    neck.rotation_quaternion = Quaternion(axis, .35)
    bpy.context.view_layer.update()
    displacement = max((a - b).length for a, b in zip(before, evaluated_points()))
    neck.rotation_quaternion = Quaternion(); bpy.context.view_layer.update()
    if displacement < .08: raise ValueError("Exported neck did not deform the continuous skin")
    report = {"source": {"title": "Deer Female", "authors": ["CDmir", "TinyWorlds"], "page": SOURCE_PAGE,
        "download": SOURCE_URL, "license": "CC0-1.0", "licenseUrl": "https://creativecommons.org/publicdomain/zero/1.0/",
        "sha256": SOURCE_HASH}, "file": "Models/deer.fbx", "sha256": hashlib.sha256(output.read_bytes()).hexdigest(),
        "triangles": triangles, "dimensionsMetresXYZ": [dimensions.x, dimensions.z, dimensions.y],
        "up": "+Y", "forward": "+Z", "bones": pivots, "materialSlots": material_slots,
        "roundtripVerified": True, "skinningPreserved": True, "neckDeformationMetres": displacement,
        "animation": "Runtime planted-foot IK and perception poses; source control actions omitted",
        "changes": ["Normalized rest pose to 1.24m height", "Refined continuous skinned silhouette once", "Named deform joints for runtime IK",
        "Retained original diffuse maps", "Added subtle derived micro-normal and roughness maps", "Removed source authoring constraints, drivers and actions"],
        "materials": {name: {"prefix": prefix, "maps": [{"file": f"Textures/{prefix}_{suffix}.png",
            "sha256": hashlib.sha256((ART / "Textures" / f"{prefix}_{suffix}.png").read_bytes()).hexdigest()} for suffix in ("albedo", "normal", "roughness")]}
            for name, prefix in (("DeerCoat", "deer_coat"), ("DeerFace", "deer_face"))}}
    (ART / "deer-manifest.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return imported_meshes


def preview(meshes):
    # Rebind imported material names to the source PBR nodes for an actual FBX preview.
    for obj in meshes:
        for slot in obj.material_slots:
            name = slot.material.name.split(".")[0]
            if name in ("DeerCoat", "DeerFace", "Eye"): slot.material = bpy.data.materials[name]
    lower, upper = bounds(meshes); center = (lower + upper) * .5; span = max(upper - lower)
    bpy.ops.object.camera_add(location=center + Vector((span * 1.4, -span * 1.5, span * .48)))
    camera = bpy.context.object; camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"; camera.data.ortho_scale = span * 1.28
    scene = bpy.context.scene; scene.camera = camera; scene.world.color = (.08, .08, .08)
    for offset, power, size in [((2,-3,4), 650, 5), ((-3,-1,2), 400, 4), ((1,3,4), 750, 3)]:
        bpy.ops.object.light_add(type="AREA", location=center + Vector(offset) * span)
        light = bpy.context.object; light.data.energy = power * span * span; light.data.size = size * span
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.engine = "CYCLES"; scene.cycles.samples = 32; scene.cycles.use_denoising = True
    scene.render.resolution_x = 1200; scene.render.resolution_y = 1000; scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"; scene.render.film_transparent = False
    scene.render.filepath = str(ART / "Preview~" / "deer_preview.png")
    bpy.ops.render.render(write_still=True)


def main():
    for name in ("Models", "Textures", "Preview~"): (ART / name).mkdir(parents=True, exist_ok=True)
    armature, meshes = prepare()
    imported = export(armature, meshes)
    if "--preview" in sys.argv: preview(imported)
    print("DEER_ASSET_READY " + str(ART), flush=True)


if __name__ == "__main__":
    try: main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
