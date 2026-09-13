"""Adapt Microsoft's CC0 Barramundi into the continuous skinned river fish.

blender --background --disable-autoexec --python tools/forest/build_fish.py -- --preview
Use --stage to write only tools/forest/.cache/fish/candidate for review.
The downloaded GLB is hash checked; no source scripts are executed.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import shutil
import struct
import sys
import urllib.request
import zlib

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "tools/forest/.cache/fish"
ART = CACHE / "candidate" if "--stage" in sys.argv else ROOT / "src/ForestExpedition/Assets/Art"
SOURCE_PAGE = "https://github.com/KhronosGroup/glTF-Sample-Assets/blob/main/Models/BarramundiFish/README.md"
SOURCE_URL = "https://raw.githubusercontent.com/KhronosGroup/glTF-Sample-Assets/main/Models/BarramundiFish/glTF-Binary/BarramundiFish.glb"
SOURCE_HASH = "ecc3bafb6b00f2c8b810863c388e3768a7b7ea0d0335e8cb8c574c266e571f4a"


def source():
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / "barramundi.glb"
    reviewed = ROOT / "artifacts/forest/fish-source/barramundi.glb"
    if not path.exists() and reviewed.exists():
        if hashlib.sha256(reviewed.read_bytes()).hexdigest() == SOURCE_HASH:
            shutil.copyfile(reviewed, path)
    if not path.exists():
        request = urllib.request.Request(SOURCE_URL, headers={"User-Agent": "ForestExpeditionAssetFetcher/1.0"})
        with urllib.request.urlopen(request, timeout=45) as response:
            data = response.read(16 * 1024 * 1024 + 1)
        if len(data) > 16 * 1024 * 1024 or hashlib.sha256(data).hexdigest() != SOURCE_HASH:
            raise ValueError("Fish source did not match the reviewed hash/size limit.")
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest() != SOURCE_HASH:
        raise ValueError("Cached fish source hash changed.")
    return path


def unity(point):
    return [point.x, point.z, -point.y]


def bounds(mesh):
    points = [mesh.matrix_world @ vertex.co for vertex in mesh.data.vertices]
    return Vector([min(v[i] for v in points) for i in range(3)]), Vector([max(v[i] for v in points) for i in range(3)])


def components(mesh):
    neighbors = [set() for _ in mesh.data.vertices]
    for edge in mesh.data.edges:
        first, second = edge.vertices
        neighbors[first].add(second); neighbors[second].add(first)
    seen, result = set(), []
    for index in range(len(neighbors)):
        if index in seen:
            continue
        pending, group = [index], []
        while pending:
            vertex = pending.pop()
            if vertex in seen:
                continue
            seen.add(vertex); group.append(vertex)
            pending.extend(neighbors[vertex] - seen)
        result.append(group)
    return result


def save_data_png(name, pixels):
    """Write exact linear data bytes, without a display transfer function."""
    height, width, channels = pixels.shape
    if channels not in (3, 4):
        raise ValueError("Data PNG requires RGB or RGBA pixels.")
    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload) & 0xffffffff)
    # Blender image arrays start on the bottom scanline; PNG starts at the top.
    rows = b"".join(b"\0" + row.tobytes() for row in pixels[::-1])
    payload = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6 if channels == 4 else 2, 0, 0, 0))
    payload += chunk(b"IDAT", zlib.compress(rows, 6)) + chunk(b"IEND", b"")
    path = ART / "Textures" / name
    path.write_bytes(payload)
    return path


def material(source_path):
    data = source_path.read_bytes()
    json_length = struct.unpack_from("<I", data, 12)[0]
    document = json.loads(data[20:20 + json_length])
    binary = data[28 + json_length:]
    images = []
    for index, image in enumerate(document["images"]):
        view = document["bufferViews"][image["bufferView"]]
        offset = view.get("byteOffset", 0)
        pixels = binary[offset:offset + view["byteLength"]]
        path = CACHE / f"source_texture{index}.png"
        path.write_bytes(pixels); images.append(path)
    # Encoded base-colour and normal pixels remain byte-for-byte original.
    albedo_path = ART / "Textures/river_fish_albedo.png"
    normal_path = ART / "Textures/river_fish_normal.png"
    shutil.copyfile(images[0], albedo_path); shutil.copyfile(images[2], normal_path)
    orm = bpy.data.images.load(str(images[1]), check_existing=False)
    orm.colorspace_settings.name = "Non-Color"
    width, height = orm.size
    samples = np.empty(width * height * 4, dtype=np.float32); orm.pixels.foreach_get(samples)
    encoded = np.rint(np.clip(samples.reshape(height, width, 4), 0, 1) * 255).astype(np.uint8)
    roughness = np.repeat(encoded[:, :, 1:2], 3, axis=2)
    roughness_path = save_data_png("river_fish_roughness.png", roughness)
    mask = np.stack((encoded[:, :, 2], encoded[:, :, 0], np.full((height, width), 255, dtype=np.uint8),
        255 - encoded[:, :, 1]), axis=2)
    save_data_png("river_fish_mask.png", mask)
    result = bpy.data.materials.new("RiverFish"); result.use_nodes = True
    nodes, links = result.node_tree.nodes, result.node_tree.links
    shader = nodes.get("Principled BSDF")
    for name, path in (("albedo", albedo_path), ("normal", normal_path), ("roughness", roughness_path)):
        image = bpy.data.images.load(str(path), check_existing=False)
        image.colorspace_settings.name = "sRGB" if name == "albedo" else "Non-Color"
        node = nodes.new("ShaderNodeTexImage"); node.image = image
        if name == "normal":
            mapping = nodes.new("ShaderNodeNormalMap"); links.new(node.outputs["Color"], mapping.inputs["Color"])
            links.new(mapping.outputs["Normal"], shader.inputs["Normal"])
        else:
            links.new(node.outputs["Color"], shader.inputs["Base Color" if name == "albedo" else "Roughness"])
    packed = nodes.new("ShaderNodeTexImage"); packed.image = orm
    channels = nodes.new("ShaderNodeSeparateColor"); links.new(packed.outputs["Color"], channels.inputs["Color"])
    links.new(channels.outputs["Blue"], shader.inputs["Metallic"])
    shader.inputs["Alpha"].default_value = 1
    return result


def prepare():
    source_path = source()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source_path))
    mesh = next(obj for obj in bpy.context.scene.objects if obj.type == "MESH")
    original = mesh.matrix_world.copy()
    mesh.parent = None; mesh.matrix_world = original
    for obj in list(bpy.context.scene.objects):
        if obj != mesh:
            bpy.data.objects.remove(obj, do_unlink=True)
    lower, upper = bounds(mesh)
    center = (lower + upper) * .5
    scale = .48 / (upper.y - lower.y)
    normalize = Matrix.Scale(scale, 4) @ Matrix.Translation(-center)
    mesh.data.transform(normalize @ mesh.matrix_world); mesh.matrix_world = Matrix.Identity(4)
    mesh.name = "RiverFishSkin"; mesh.data.name = "RiverFishContinuousSurface"
    for polygon in mesh.data.polygons:
        polygon.use_smooth = True
    mesh.data.materials.clear(); mesh.data.materials.append(material(source_path))
    # The reviewed source has two UV-seam body halves and two double-sided pectoral fins.
    # Keep all vertices/UVs together, using topology only to identify the fin weights.
    fins = {"L": [], "R": []}
    for group in components(mesh):
        if len(group) < 200:
            side = "R" if sum(mesh.data.vertices[i].co.x for i in group) > 0 else "L"
            fins[side].extend(group)
    if any(len(group) != 179 for group in fins.values()):
        raise ValueError("Reviewed pectoral topology changed; inspect the source before assigning weights.")
    skeleton_data = bpy.data.armatures.new("RiverFishDeformSkeleton")
    skeleton = bpy.data.objects.new("RiverFishSkeleton", skeleton_data)
    bpy.context.scene.collection.objects.link(skeleton)
    bpy.context.view_layer.objects.active = skeleton; skeleton.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    body = skeleton_data.edit_bones.new("TroutBody"); body.head = (0, 0, 0); body.tail = (0, -.16, 0)
    tail = skeleton_data.edit_bones.new("TroutTail"); tail.head = (0, .065, 0); tail.tail = (0, .24, 0); tail.parent = body
    pivots = {}
    for side, vertices in fins.items():
        front = min(mesh.data.vertices[i].co.y for i in vertices)
        roots = [mesh.data.vertices[i].co for i in vertices if mesh.data.vertices[i].co.y < front + .008]
        pivot = sum(roots, Vector()) / len(roots)
        bone = skeleton_data.edit_bones.new("TroutPectoral_" + side)
        bone.head = pivot; bone.tail = pivot + Vector((.018 if side == "R" else -.018, .035, -.013)); bone.parent = body
        pivots[side] = (pivot, front)
    bpy.ops.object.mode_set(mode="OBJECT")
    groups = {bone.name: mesh.vertex_groups.new(name=bone.name) for bone in skeleton_data.bones}
    fin_side = {index: side for side, indices in fins.items() for index in indices}
    def smooth(value):
        value = min(1, max(0, value)); return value * value * (3 - 2 * value)
    for vertex in mesh.data.vertices:
        if vertex.index in fin_side:
            side = fin_side[vertex.index]
            influence = smooth((vertex.co.y - pivots[side][1]) / .015)
            secondary = "TroutPectoral_" + side
        else:
            influence = smooth((vertex.co.y + .025) / .17)
            secondary = "TroutTail"
        if influence < 1:
            groups["TroutBody"].add([vertex.index], 1 - influence, "REPLACE")
        if influence > 0:
            groups[secondary].add([vertex.index], influence, "REPLACE")
    mesh.parent = skeleton
    modifier = mesh.modifiers.new("Continuous swimming deformation", "ARMATURE"); modifier.object = skeleton
    bpy.context.view_layer.update()
    return skeleton, mesh


def export(skeleton, mesh):
    scene = bpy.context.scene; scene.unit_settings.system = "METRIC"; scene.unit_settings.scale_length = 1
    path = ART / "Models/trout.fbx"
    lower, upper = bounds(mesh); dimensions = upper - lower
    mesh.data.calc_loop_triangles(); triangles = len(mesh.data.loop_triangles)
    pivots = {bone.name: unity(skeleton.matrix_world @ bone.head_local) for bone in skeleton.data.bones}
    bpy.ops.object.select_all(action="DESELECT"); skeleton.select_set(True); mesh.select_set(True)
    bpy.context.view_layer.objects.active = skeleton
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={"MESH", "ARMATURE"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
        bake_space_transform=False, add_leaf_bones=False, use_armature_deform_only=True,
        bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")
    bpy.ops.object.select_all(action="SELECT"); bpy.ops.object.delete(use_global=False)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    imported = next(obj for obj in bpy.context.scene.objects if obj.type == "MESH")
    restored = next(obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE")
    low, high = bounds(imported)
    if max(abs(a - b) for a, b in zip(high - low, dimensions)) > .001:
        raise ValueError("Fish FBX metre scale or silhouette bounds changed.")
    for name, expected in pivots.items():
        bone = restored.data.bones.get(name)
        if bone is None:
            raise ValueError(f"Missing swimming bone: {name}")
        actual = unity(restored.matrix_world @ bone.head_local)
        if max(abs(a - b) for a, b in zip(actual, expected)) > .001:
            raise ValueError(f"Fish bone pivot changed: {name}")
    if not imported.data.uv_layers or not any(modifier.type == "ARMATURE" for modifier in imported.modifiers):
        raise ValueError("Fish FBX lost UVs or continuous skin.")
    if any(abs(sum(group.weight for group in vertex.groups) - 1) > .0001 for vertex in imported.data.vertices):
        raise ValueError("Fish vertex weights are missing or unnormalized.")
    def evaluated_points():
        evaluated = imported.evaluated_get(bpy.context.evaluated_depsgraph_get()); result = evaluated.to_mesh()
        points = [evaluated.matrix_world @ vertex.co for vertex in result.vertices]
        evaluated.to_mesh_clear(); return points
    before = evaluated_points()
    deformation = {}
    for name, radians, axis in (("TroutTail", .45, Vector((0, 0, 1))),
        ("TroutPectoral_L", .18, Vector((0, -1, 0))), ("TroutPectoral_R", -.18, Vector((0, -1, 0)))):
        bone = restored.pose.bones[name]; bone.rotation_mode = "QUATERNION"
        bone.rotation_quaternion = Quaternion(bone.bone.matrix_local.to_quaternion().inverted() @ axis, radians)
        bpy.context.view_layer.update()
        after = evaluated_points(); displacement = max((a - b).length for a, b in zip(before, after))
        if displacement < (.06 if name == "TroutTail" else .002):
            raise ValueError(f"Imported {name} did not deform the fish surface.")
        if name == "TroutTail" and max((a - b).length for a, b in zip(before, after) if a.y < -.1) > .0001:
            raise ValueError("Tail animation unexpectedly moved the head.")
        deformation[name] = displacement; bone.rotation_quaternion = Quaternion(); bpy.context.view_layer.update()
    imported.data.materials.clear(); imported.data.materials.append(bpy.data.materials["RiverFish"])
    maps = ["albedo", "normal", "roughness", "mask"]
    report = {"source": {"title": "Barramundi Fish", "author": "Microsoft", "page": SOURCE_PAGE,
        "download": SOURCE_URL, "license": "CC0-1.0", "licenseUrl": "https://creativecommons.org/publicdomain/zero/1.0/",
        "sha256": SOURCE_HASH}, "file": "Models/trout.fbx", "displayName": "River fish",
        "sha256": hashlib.sha256(path.read_bytes()).hexdigest(), "triangles": triangles,
        "vertices": len(imported.data.vertices), "dimensionsMetresXYZ": [dimensions.x, dimensions.z, dimensions.y],
        "up": "+Y", "forward": "+Z", "origin": "Centre of rest-pose bounds", "bones": pivots,
        "materialSlots": {"RiverFishSkin": ["RiverFish"]}, "roundtripVerified": True, "skinningPreserved": True,
        "deformationMetres": deformation, "animation": "Runtime tail and pectoral poses; no animation clips",
        "changes": ["Normalized to 0.48m length and centred origin", "Added four named deform bones and smooth normalized weights",
            "Preserved the complete original mesh, UVs and encoded albedo/normal maps", "Derived linear roughness and HDRP mask from source ORM"],
        "material": {"name": "RiverFish", "prefix": "river_fish", "opaque": True, "doubleSided": True,
            "maskChannels": "R metallic, G ambient occlusion, B detail=1, A smoothness=1-roughness",
            "maps": [{"file": f"Textures/river_fish_{suffix}.png",
                "sha256": hashlib.sha256((ART / "Textures" / f"river_fish_{suffix}.png").read_bytes()).hexdigest()} for suffix in maps]}}
    (ART / "fish-manifest.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return restored, imported


def preview(skeleton, mesh):
    lower, upper = bounds(mesh); center = (lower + upper) * .5; span = max(upper - lower)
    bpy.ops.object.camera_add(location=center + Vector((span * 1.9, span * .4, span * .32)))
    camera = bpy.context.object; camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"; camera.data.ortho_scale = span * 1.16
    scene = bpy.context.scene; scene.camera = camera
    scene.world = bpy.data.worlds.new("Neutral fish review"); scene.world.use_nodes = True
    scene.world.node_tree.nodes.get("Background").inputs[0].default_value = (.11, .14, .16, 1)
    scene.world.node_tree.nodes.get("Background").inputs[1].default_value = .4
    for offset, power in (((1, -.6, 1.5), 180), ((-1, .2, .6), 120)):
        bpy.ops.object.light_add(type="AREA", location=center + Vector(offset) * span)
        light = bpy.context.object; light.data.energy = power * span * span; light.data.size = span * 1.5
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.engine = "CYCLES"; scene.cycles.device = "CPU"; scene.cycles.samples = 24; scene.cycles.use_denoising = True
    scene.render.resolution_x = 1200; scene.render.resolution_y = 750; scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"; scene.render.film_transparent = False
    scene.render.filepath = str(ART / "Preview~/fish_preview.png"); bpy.ops.render.render(write_still=True)
    bone = skeleton.pose.bones["TroutTail"]
    bone.rotation_quaternion = Quaternion(bone.bone.matrix_local.to_quaternion().inverted() @ Vector((0, 0, 1)), .45)
    scene.render.filepath = str(ART / "Preview~/fish_swimming_preview.png"); bpy.ops.render.render(write_still=True)


def main():
    for folder in ("Models", "Textures", "Preview~"):
        (ART / folder).mkdir(parents=True, exist_ok=True)
    skeleton, mesh = prepare()
    restored, imported = export(skeleton, mesh)
    if "--preview" in sys.argv:
        preview(restored, imported)
    print("FISH_ASSET_READY " + str(ART), flush=True)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
