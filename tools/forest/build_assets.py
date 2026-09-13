"""Create metre-scale Unity FBX assets using Blender 4.5 in background mode.

blender --background --python tools/forest/build_assets.py
Photographed color/normal/roughness/alpha maps are fetched by fetch_assets.py.
Tree branches are authored meshes, never conical foliage primitives.
"""

from __future__ import annotations

import json
import math
from pathlib import Path
import random
import shutil
import sys

import bpy
import bmesh
from mathutils import Quaternion, Vector

REPOSITORY = Path(__file__).resolve().parents[2]
ART = REPOSITORY / "src" / "ForestExpedition" / "Assets" / "Art"
TEXTURES = ART / "Textures"
MODELS = ART / "Models"
SOURCES = ART / "SourceData~"
REPORT: dict[str, dict] = {}


class MeshBuilder:
    def __init__(self) -> None:
        self.vertices: list[tuple[float, float, float]] = []
        self.faces: list[tuple[int, ...]] = []
        self.uvs: list[list[tuple[float, float]]] = []

    def polygon(self, vertices: list[Vector], uv: list[tuple[float, float]]) -> None:
        base = len(self.vertices)
        self.vertices.extend(tuple(vertex) for vertex in vertices)
        self.faces.append(tuple(range(base, base + len(vertices))))
        self.uvs.append(uv)

    def tube(self, points: list[Vector], radii: list[float], sides: int = 6) -> None:
        rings = []
        distance = [0.0]
        for index, center in enumerate(points):
            direction = points[min(index + 1, len(points) - 1)] - points[max(index - 1, 0)]
            direction.normalize()
            guide = Vector((0, 0, 1)) if abs(direction.z) < 0.9 else Vector((1, 0, 0))
            tangent = direction.cross(guide).normalized()
            bitangent = direction.cross(tangent).normalized()
            rings.append([center + (tangent * math.cos(step / sides * math.tau) + bitangent * math.sin(step / sides * math.tau)) * radii[index] for step in range(sides)])
            if index:
                distance.append(distance[-1] + (center - points[index - 1]).length)
        for ring in range(len(rings) - 1):
            for step in range(sides):
                following = (step + 1) % sides
                self.polygon(
                    [rings[ring][step], rings[ring][following], rings[ring + 1][following], rings[ring + 1][step]],
                    [(step / sides, distance[ring]), ((step + 1) / sides, distance[ring]), ((step + 1) / sides, distance[ring + 1]), (step / sides, distance[ring + 1])],
                )

    def object(self, name: str, material: bpy.types.Material, smooth: bool = False) -> bpy.types.Object:
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        layer = mesh.uv_layers.new(name="UVMap")
        for polygon, coordinates in zip(mesh.polygons, self.uvs):
            polygon.use_smooth = smooth
            for loop, uv in zip(polygon.loop_indices, coordinates):
                layer.data[loop].uv = uv
        if smooth:
            editable = bmesh.new()
            editable.from_mesh(mesh)
            bmesh.ops.remove_doubles(editable, verts=list(editable.verts), dist=0.000001)
            editable.to_mesh(mesh)
            editable.free()
            mesh.update()
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj


def clear_scene() -> None:
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.context.scene.unit_settings.scale_length = 1.0


def material(name: str, prefix: str, alpha: bool = False) -> bpy.types.Material:
    result = next((candidate for candidate in bpy.data.materials if candidate.get("forest_texture_prefix") == prefix and candidate.get("forest_material_name") == name), None)
    if result:
        return result
    result = bpy.data.materials.new(name)
    result["forest_texture_prefix"] = prefix
    result["forest_material_name"] = name
    result.use_nodes = True
    result.use_backface_culling = False
    nodes = result.node_tree.nodes
    shader = nodes.get("Principled BSDF")
    color = nodes.new("ShaderNodeTexImage")
    color.image = bpy.data.images.load(str(TEXTURES / f"{prefix}_albedo.{'png' if alpha else 'jpg'}"), check_existing=True)
    result.node_tree.links.new(color.outputs["Color"], shader.inputs["Base Color"])
    if alpha:
        result.node_tree.links.new(color.outputs["Alpha"], shader.inputs["Alpha"])
        result.surface_render_method = "DITHERED"
    for suffix, socket in [("roughness", "Roughness"), ("normal", "Normal")]:
        texture = nodes.new("ShaderNodeTexImage")
        texture.image = bpy.data.images.load(str(TEXTURES / f"{prefix}_{suffix}.jpg"), check_existing=True)
        texture.image.colorspace_settings.name = "Non-Color"
        if suffix == "normal":
            normal = nodes.new("ShaderNodeNormalMap")
            result.node_tree.links.new(texture.outputs["Color"], normal.inputs["Color"])
            result.node_tree.links.new(normal.outputs["Normal"], shader.inputs[socket])
        else:
            result.node_tree.links.new(texture.outputs["Color"], shader.inputs[socket])
    return result


def export(name: str, objects: list[bpy.types.Object]) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.context.view_layer.update()
    bounds = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
    triangles = sum(sum(len(face.vertices) - 2 for face in obj.data.polygons) for obj in objects)
    dimensions = [max(point[index] for point in bounds) - min(point[index] for point in bounds) for index in range(3)]
    filename = MODELS / f"{name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(filename), use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        global_scale=1.0, axis_forward="-Z", axis_up="Y",
        use_space_transform=True, bake_space_transform=True,
        add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE",
        path_mode="STRIP", embed_textures=False, use_mesh_modifiers=True,
    )
    REPORT[name] = {
        "file": filename.name, "triangles": triangles,
        "dimensionsMetresXYZ": [round(dimensions[0], 4), round(dimensions[2], 4), round(dimensions[1], 4)],
        "meshes": [obj.name for obj in objects],
        "materials": sorted({slot.material.name for obj in objects for slot in obj.material_slots if slot.material}),
        "bytes": filename.stat().st_size,
    }
    print(f"Exported {name}: {triangles:,} triangles, {REPORT[name]['dimensionsMetresXYZ']} m", flush=True)


# This boundary follows the photographed twig in the atlas's top-left quadrant.
# It avoids the opaque pinecone and texture-dilation regions elsewhere in the atlas.
TWIG_OUTLINE = [
    (0.12, 0.018), (0.221, 0.075), (0.238, 0.18), (0.214, 0.28),
    (0.168, 0.454), (0.09, 0.454), (0.023, 0.34), (0.003, 0.19), (0.047, 0.086),
]


def twig_card(mesh: MeshBuilder, origin: Vector, direction: Vector, side: Vector, length: float, width: float) -> None:
    vertices = [origin + side * ((u - 0.135) / 0.25 * width) + direction * ((0.454 - v) / 0.436 * length) for u, v in TWIG_OUTLINE]
    mesh.polygon(vertices, [(u, 1 - v) for u, v in TWIG_OUTLINE])


def tree(name: str, seed: int, height: float, width: float, low_detail: bool = False) -> None:
    clear_scene()
    randomizer = random.Random(seed)
    wood = MeshBuilder()
    needles = MeshBuilder()
    lean = Vector((randomizer.uniform(-0.48, 0.48), randomizer.uniform(-0.35, 0.35), 0))
    trunk_points = []
    trunk_radii = []
    for index in range(19):
        fraction = index / 18
        trunk_points.append(Vector((lean.x * fraction + math.sin(fraction * 5) * 0.035, lean.y * fraction, height * fraction)))
        trunk_radii.append((0.29 * (1 - fraction) ** 1.2 + 0.007) * (1 + 0.48 * math.exp(-fraction * 30)))
    wood.tube(trunk_points, trunk_radii, 8 if low_detail else 12)
    # Both detail levels consume the same random sequence and retain branch centres.
    # Only cross sections / duplicate cards are reduced in the distant version.
    for root in range(6):
        angle = root * math.tau / 6 + randomizer.uniform(-0.25, 0.25)
        radial = Vector((math.cos(angle), math.sin(angle), 0))
        reach = randomizer.uniform(0.6, 1.05)
        wood.tube([Vector((0, 0, 0.48)), radial * 0.34 + Vector((0, 0, 0.18)),
                   radial * reach + Vector((0, 0, 0.015))], [0.12, 0.10, 0.012], 5 if low_detail else 8)
    for stub in range(7):
        angle = randomizer.uniform(0, math.tau)
        origin = Vector((0, 0, height * randomizer.uniform(0.08, 0.28)))
        radial = Vector((math.cos(angle), math.sin(angle), 0.15))
        reach = randomizer.uniform(0.23, 0.85)
        wood.tube([origin, origin + radial * reach * 0.75, origin + radial * reach + Vector((0, 0, -0.08))],
                  [0.045, 0.021, 0.007], 4 if low_detail else 6)
    whorls = 15
    for level in range(whorls):
        height_fraction = 0.24 + (level / whorls) * 0.73
        branch_height = height * height_fraction
        canopy_fraction = (height_fraction - 0.24) / 0.76
        branch_length = width * (1 - canopy_fraction) ** 0.65
        branch_count = randomizer.choice((5, 6, 7))
        angle_offset = level * 2.3999632297 + randomizer.uniform(-0.4, 0.4)
        for branch in range(branch_count):
            angle = angle_offset + branch / branch_count * math.tau + randomizer.uniform(-0.15, 0.15)
            length = branch_length * randomizer.uniform(0.58, 1.2) * (0.88 + 0.18 * math.sin(angle * 2 + seed))
            radial = Vector((math.cos(angle), math.sin(angle), 0))
            sideways = Vector((-math.sin(angle), math.cos(angle), 0))
            origin = Vector((lean.x * height_fraction, lean.y * height_fraction, branch_height + randomizer.uniform(-0.18, 0.18)))
            droop = length * randomizer.uniform(0.18, 0.39)

            def branch_point(fraction: float) -> Vector:
                return origin + radial * (length * fraction) + sideways * (math.sin(fraction * 2.6) * length * 0.06) + Vector((0, 0, -droop * math.sin(fraction * 1.5) + fraction ** 3 * 0.18))

            wood.tube([branch_point(step / 4) for step in range(5)], [max(0.004, (1 - step / 4) * 0.034 * (1 - canopy_fraction) + 0.003) for step in range(5)], 4 if low_detail else 6)
            clusters = 5
            for cluster in range(clusters):
                fraction = 0.25 + cluster / max(1, clusters - 1) * 0.72
                base = branch_point(fraction)
                for sign in (-1, 1):
                    direction = (radial * 0.66 + sideways * (sign * 0.8) + Vector((0, 0, 0.25 + canopy_fraction * 0.25))).normalized()
                    side = direction.cross(Vector((0, 0, 1))).normalized()
                    card_length = 0.86 * (0.65 + length * 0.21) * randomizer.uniform(0.8, 1.2)
                    card_width = card_length * 0.62
                    if not low_detail or cluster % 2 == 0:
                        twig_card(needles, base, direction, side, card_length * (1.35 if low_detail else 1), card_width * (1.2 if low_detail else 1))
                    if not low_detail:
                        wood.tube([base, base + direction * card_length * 0.55, base + direction * card_length * 0.88],
                                  [0.009, 0.005, 0.0015], 3)
                        crossed = (side * 0.22 + direction.cross(side) * 0.97).normalized()
                        twig_card(needles, base, direction, crossed, card_length * 0.9, card_width)
            twig_card(needles, branch_point(0.95), (radial + Vector((0, 0, 0.55))).normalized(), sideways, 0.9, 0.52)
    objects = [wood.object("Bark", material("Bark", "bark"), True), needles.object("Needles", material("Needles", "pine_needles", True))]
    export(name, objects)


def imported(asset: str, names: list[str], mesh_name: str, prefix: str, max_triangles: int) -> None:
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=str(SOURCES / asset / f"{asset}.gltf"))
    candidates = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    candidates.sort(key=lambda obj: obj.name)
    if not candidates:
        raise ValueError(f"No mesh in source {asset}")
    for index, name in enumerate(names):
        original = candidates[index % len(candidates)]
        obj = original.copy()
        obj.data = original.data.copy()
        bpy.context.collection.objects.link(obj)
        obj.name = mesh_name
        obj.data.materials.clear()
        obj.data.materials.append(material(mesh_name, prefix, prefix in ("fern", "grass")))
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
        corners = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
        center = Vector(((max(v.x for v in corners) + min(v.x for v in corners)) / 2, (max(v.y for v in corners) + min(v.y for v in corners)) / 2, min(v.z for v in corners)))
        obj.location -= center
        bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
        triangles = sum(len(face.vertices) - 2 for face in obj.data.polygons)
        if triangles > max_triangles:
            modifier = obj.modifiers.new("Runtime triangle budget", "DECIMATE")
            modifier.ratio = max_triangles / triangles
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        export(name, [obj])
        bpy.data.objects.remove(obj, do_unlink=True)


def stick() -> None:
    clear_scene()
    mesh = MeshBuilder()
    points = [Vector((0.035 * math.sin(index * 0.65), 0.016 * math.sin(index * 1.1), index / 10 * 1.15)) for index in range(11)]
    mesh.tube(points, [0.029 * (1 - index / 22) * (1 + 0.09 * math.sin(index * 2)) for index in range(11)], 10)
    mesh.tube([points[7], points[7] + Vector((0.1, 0, 0.08)), points[7] + Vector((0.13, 0, 0.09))], [0.014, 0.01, 0.004], 7)
    export("stick", [mesh.object("Bark", material("Bark", "bark"), True)])


def fallen_log() -> None:
    clear_scene()
    randomizer = random.Random(8113)
    bark = MeshBuilder()
    end_grain = MeshBuilder()
    points = [Vector((-2.35 + index / 20 * 4.7, math.sin(index * 0.23) * 0.08, 0.26 + math.sin(index / 20 * math.pi) * 0.11)) for index in range(21)]
    radii = [0.235 * (1 - index / 20 * 0.26) * (1 + 0.025 * math.sin(index * 2.8)) for index in range(21)]
    bark.tube(points, radii, 28)
    for index in (3, 5, 7, 10, 13, 16, 18):
        angle = randomizer.uniform(0.3, math.pi - 0.3)
        direction = Vector((randomizer.uniform(-0.5, 0.5), math.cos(angle), math.sin(angle))).normalized()
        length = randomizer.uniform(0.25, 0.48)
        bark.tube([points[index], points[index] + direction * length * 0.65, points[index] + direction * length], [0.052, 0.028, 0.018], 9)
    for end in (0, 20):
        center = points[end]
        sign = -1 if end == 0 else 1
        radius = radii[end]
        segments = 40
        rings = []
        for ring in range(13):
            fraction = ring / 12
            rings.append([
                center + Vector((sign * (0.004 + math.sin(fraction * math.tau * 5.8) * 0.003 + fraction ** 4 * math.sin(angle * 7.1 + end) * 0.025), math.cos(angle) * radius * fraction, math.sin(angle) * radius * fraction))
                for angle in (step / segments * math.tau for step in range(segments))
            ])
        for ring in range(1, len(rings)):
            for step in range(segments):
                following = (step + 1) % segments
                vertices = [rings[ring - 1][step], rings[ring][step], rings[ring][following], rings[ring - 1][following]]
                if sign < 0:
                    vertices.reverse()
                end_grain.polygon(vertices, [(0, 0), (1, 0), (1, 1), (0, 1)])
    wood_end = bpy.data.materials.get("WoodEnd") or bpy.data.materials.new("WoodEnd")
    wood_end.diffuse_color = (0.48, 0.35, 0.18, 1)
    wood_end.use_nodes = True
    shader = wood_end.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (0.48, 0.35, 0.18, 1)
    shader.inputs["Roughness"].default_value = 0.9
    objects = [bark.object("Bark", material("Bark", "bark"), True), end_grain.object("WoodEnd", wood_end)]
    minimum = min(vertex.co.z for obj in objects for vertex in obj.data.vertices)
    for obj in objects:
        for vertex in obj.data.vertices:
            vertex.co.z -= minimum
    export("fallen_log", objects)


def broadleaf(name: str, low_detail: bool = False) -> None:
    clear_scene()
    randomizer = random.Random(61733)
    wood = MeshBuilder()
    leaves = MeshBuilder()
    stem = [Vector((0.05 * math.sin(step * 0.5), step * 0.011, step / 10 * 2.25)) for step in range(11)]
    wood.tube(stem, [0.21 - step * 0.005 for step in range(11)], 6 if low_detail else 9)
    tips = [Vector((-1.35, -0.9, 9.4)), Vector((0.7, 1.3, 8.5)), Vector((2.0, -0.65, 8.0))]

    def leaf(origin: Vector, direction: Vector, side: Vector, length: float, atlas: int) -> None:
        width = length * 0.69
        row, column = divmod(atlas % 9, 3)
        left, right = column / 3, (column + 1) / 3
        bottom, top = 1 - (row + 1) / 3, 1 - row / 3
        normal = side.cross(direction).normalized()
        tip = origin + direction * length
        # A lightly twisted quad gives each scanned leaf depth while reserving
        # enough geometry for a dense crown of correctly scaled individual leaves.
        leaves.polygon([
            origin - side * width / 2, origin + side * width / 2,
            tip + side * width / 2 + normal * (length * 0.08),
            tip - side * width / 2 - normal * (length * 0.035),
        ], [(left, bottom), (right, bottom), (right, top), (left, top)])

    for leader, tip in enumerate(tips):
        start = stem[-1]

        def leader_point(fraction: float) -> Vector:
            return start.lerp(tip, fraction) + Vector((math.sin(fraction * math.pi) * (0.2 + leader * 0.12), math.sin(fraction * 4.2 + leader) * fraction * 0.18, 0))

        wood.tube([leader_point(step / 10) for step in range(11)], [max(0.011, 0.13 * (1 - step / 10) ** 1.2) for step in range(11)], 5 if low_detail else 6)
        for branch in range(7):
            fraction = 0.24 + branch * 0.112 + randomizer.uniform(-0.02, 0.02)
            origin = leader_point(fraction)
            angle = branch * 2.3999632297 + leader * 1.9 + randomizer.uniform(-0.35, 0.35)
            outward = Vector((math.cos(angle), math.sin(angle), 0))
            sideways = Vector((-math.sin(angle), math.cos(angle), 0))
            branch_length = (1.45 + math.sin(fraction * math.pi) * 1.3) * randomizer.uniform(0.8, 1.15) * 0.8

            def branch_point(distance: float) -> Vector:
                return origin + outward * (distance * branch_length) + sideways * (math.sin(distance * math.pi) * 0.23) + Vector((0, 0, math.sin(distance * 1.9) * 0.6 - distance ** 3 * 0.13))

            steps = 3 if low_detail else 5
            wood.tube([branch_point(step / (steps - 1)) for step in range(steps)], [0.038 * (1 - step / (steps - 1)) + 0.006 for step in range(steps)], 4)
            for twig in range(4):
                twig_fraction = 0.28 + twig * 0.22
                attachment = branch_point(twig_fraction)
                sign = -1 if twig % 2 else 1
                twig_direction = (outward * 0.65 + sideways * sign * 0.95 + Vector((0, 0, randomizer.uniform(-0.35, 0.65)))).normalized()
                twig_length = randomizer.uniform(0.45, 0.7)
                twig_side = twig_direction.cross(Vector((0, 0, 1))).normalized()
                fork = attachment + twig_direction * (twig_length * 0.35)
                if not low_detail:
                    wood.tube([attachment, fork], [0.014, 0.007], 4)
                for shoot in range(6):
                    shoot_outward = twig_side.copy()
                    shoot_outward.rotate(Quaternion(twig_direction, shoot * 2.3999632297 + randomizer.uniform(-0.25, 0.25)))
                    shoot_direction = (twig_direction * 0.65 + shoot_outward * randomizer.uniform(0.65, 1.0)).normalized()
                    shoot_length = twig_length * randomizer.uniform(0.7, 1.1)
                    shoot_side = shoot_direction.cross(Vector((0, 0, 1))).normalized()
                    if not low_detail:
                        wood.tube([fork, fork + shoot_direction * shoot_length], [0.006, 0.0015], 3)
                    # Both levels consume identical random values; far leaves
                    # sample the same connected shoots rather than a new crown.
                    for index in range(10):
                        distance = 0.08 + (index + randomizer.uniform(-0.35, 0.35)) / 9 * 0.9
                        leaf_outward = shoot_side.copy()
                        leaf_outward.rotate(Quaternion(shoot_direction, index * 2.3999632297 + randomizer.uniform(-0.3, 0.3)))
                        leaf_direction = (shoot_direction * randomizer.uniform(0.15, 0.75) + leaf_outward).normalized()
                        leaf_side = leaf_direction.cross(Vector((0, 0, 1))).normalized()
                        leaf_side.rotate(Quaternion(leaf_direction, randomizer.uniform(-1.35, 1.35)))
                        leaf_length = randomizer.uniform(0.12, 0.18)
                        atlas = randomizer.randrange(9)
                        leaf_origin = fork + shoot_direction * (shoot_length * distance)
                        if not low_detail or index == shoot % 5:
                            leaf(leaf_origin, leaf_direction, leaf_side, leaf_length * (2.1 if low_detail else 1), atlas)
    objects = [wood.object("BirchBark", material("BirchBark", "birch_bark"), True), leaves.object("BirchLeaves", material("BirchLeaves", "birch_leaves", True))]
    export(name, objects)


def validate_exports() -> None:
    for name, expected in REPORT.items():
        clear_scene()
        bpy.ops.import_scene.fbx(filepath=str(MODELS / f"{name}.fbx"))
        objects = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
        bounds = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
        dimensions = [max(point[index] for point in bounds) - min(point[index] for point in bounds) for index in (0, 2, 1)]
        if any(abs(actual - wanted) > 0.001 for actual, wanted in zip(dimensions, expected["dimensionsMetresXYZ"])):
            raise ValueError(f"FBX dimensions changed during export/import for {name}: {dimensions}")
        for obj in objects:
            if not obj.data.uv_layers:
                raise ValueError(f"FBX UVs missing: {name}/{obj.name}")
            if not all(math.isfinite(component) for vertex in obj.data.vertices for component in vertex.co):
                raise ValueError(f"Non-finite FBX geometry: {name}/{obj.name}")
        print(f"Validated FBX roundtrip: {name}", flush=True)


def preview(model_name: str = "pine_a", output_folder: Path | None = None) -> None:
    clear_scene()
    bpy.ops.import_scene.fbx(filepath=str(MODELS / f"{model_name}.fbx"))
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH":
            obj.data.materials.clear()
            if "BirchLeaves" in obj.name:
                surface = material("BirchLeaves", "birch_leaves", True)
            elif "BirchBark" in obj.name:
                surface = material("BirchBark", "birch_bark")
            else:
                surface = material("Needles", "pine_needles", True) if "Needles" in obj.name else material("Bark", "bark")
            obj.data.materials.append(surface)
    bpy.ops.mesh.primitive_plane_add(size=80)
    floor = bpy.context.object
    floor.name = "Preview ground"
    floor.data.materials.append(material("Preview ground", "forest_floor"))
    for item in floor.data.uv_layers.active.data:
        item.uv *= 24
    bpy.ops.object.camera_add(location=(15, -20, 9))
    camera = bpy.context.object
    target = Vector((0, 0, 6.2))
    if model_name.startswith("birch"):
        camera.location = (11, -15, 8)
        target.z = 5.0
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.lens = 45
    scene = bpy.context.scene
    scene.camera = camera
    scene.world.use_nodes = True
    world = scene.world.node_tree
    sky = world.nodes.new("ShaderNodeTexSky")
    sky.sky_type = "NISHITA"
    sky.sun_elevation = math.radians(30)
    sky.sun_rotation = math.radians(135)
    world.links.new(sky.outputs["Color"], world.nodes.get("Background").inputs["Color"])
    world.nodes.get("Background").inputs["Strength"].default_value = 0.06
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.cycles.transparent_max_bounces = 16
    scene.render.resolution_x = 960
    scene.render.resolution_y = 960
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = -0.5
    output = output_folder or ART / "Preview~"
    output.mkdir(parents=True, exist_ok=True)
    scene.render.filepath = str(output / f"{'pine' if model_name == 'pine_a' else model_name}_preview.png")
    bpy.ops.render.render(write_still=True)
    print(f"Rendered actual exported tree: {scene.render.filepath}", flush=True)


def main() -> None:
    global MODELS
    MODELS.mkdir(parents=True, exist_ok=True)
    if not (TEXTURES / "pine_needles_albedo.png").exists():
        raise FileNotFoundError("Run fetch_assets.py before building geometry.")
    if "--preview-only" in sys.argv:
        preview()
        return
    if "--trees-only" in sys.argv:
        manifest_path = ART / "model-manifest.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        for name, seed, height, width in (("pine_a", 4301, 12.8, 2.7), ("pine_b", 9917, 15.4, 3.1)):
            tree(name, seed, height, width)
            tree(name + "_lod", seed, height, width, True)
        validate_exports()
        manifest["models"].update(REPORT)
        manifest["treeConstruction"] = "Irregular connected branch and twig meshes with basal roots, dead lower limbs and photographed crossed needle cards. Both detail levels preserve identical seeded branch centres."
        manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
        if "--preview" in sys.argv:
            preview()
        return
    if "--stage-birch" in sys.argv:
        stage = REPOSITORY / "tools" / "forest" / ".cache" / "birch"
        MODELS = stage / "Models"
        MODELS.mkdir(parents=True, exist_ok=True)
        broadleaf("birch")
        broadleaf("birch_lod", True)
        validate_exports()
        (stage / "model-manifest.json").write_text(json.dumps(REPORT, indent=2) + "\n", encoding="utf-8")
        (stage / "Textures").mkdir(exist_ok=True)
        for texture in TEXTURES.glob("birch_*"):
            if texture.suffix in (".jpg", ".png"):
                shutil.copy2(texture, stage / "Textures" / texture.name)
        preview("birch", stage / "Preview")
        print(f"Broadleaf assets staged at {stage}; live Assets remain unchanged.", flush=True)
        return
    tree("pine_a", 4301, 12.8, 2.7)
    tree("pine_b", 9917, 15.4, 3.1)
    tree("pine_a_lod", 4301, 12.8, 2.7, True)
    tree("pine_b_lod", 9917, 15.4, 3.1, True)
    imported("rock_moss_set_01", ["rock_a", "rock_b"], "Rock", "rock", 6500)
    imported("fern_02", ["fern"], "Fern", "fern", 3000)
    imported("grass_medium_02", ["grass_clump"], "Grass", "grass", 1600)
    stick()
    fallen_log()
    broadleaf("birch")
    broadleaf("birch_lod", True)
    validate_exports()
    (ART / "model-manifest.json").write_text(json.dumps({
        "format": "FBX", "axisUp": "+Y", "units": "metres", "models": REPORT,
        "treeConstruction": "Seeded connected branch meshes with crossed photographed needle cards; atlas UVs exclude pinecones and padding.",
    }, indent=2) + "\n", encoding="utf-8")
    print("All Forest Expedition models exported.", flush=True)
    if "--preview" in sys.argv:
        preview()


if __name__ == "__main__":
    try:
        main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
