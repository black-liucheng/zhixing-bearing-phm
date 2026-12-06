"""Blender: open 轴箱轴承模型_v1.blend, then run this script in background.

The source is kept intact. The FBX uses grouped meshes and needs only the
engine's built-in model importer.
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix


POSITIONS = ("1L", "1R", "2L", "2R")
BEARING_PREFIXES = ("Outer", "Inner", "Roller", "Cage", "Seal", "Fault")
TO_Z_UP = Matrix.Rotation(math.pi / 2, 4, "X")


def parent_object(name, parent=None):
    node = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(node)
    node.parent = parent
    return node


def group_meshes(objects, name, parent):
    if not objects:
        return
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    obj = objects[0]
    apply_mesh_scale(obj)
    obj.name = name
    obj.parent = parent


def annulus(obj, radius, bore, length):
    bevel = min(length * 0.16, (radius - bore) * 0.23, 0.002)
    half = length / 2
    revolved_profile(obj, (
        (-half + bevel, radius), (half - bevel, radius),
        (half, radius - bevel), (half, bore + bevel),
        (half - bevel, bore), (-half + bevel, bore),
        (-half, bore + bevel), (-half, radius - bevel),
    ))


def revolved_profile(obj, profile, sides=48, smooth_profile=False):
    """Create a closed surface of revolution around the part's local Z axis."""
    vertices = [(r * math.cos(i * math.tau / sides),
                 r * math.sin(i * math.tau / sides), z)
                for z, r in profile for i in range(sides)]
    faces = []
    for ring in range(len(profile)):
        a = ring * sides
        b = ((ring + 1) % len(profile)) * sides
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((a + i, a + j, b + j, b + i))
    replace_mesh(obj, vertices, faces)
    for face in obj.data.polygons:
        ring = face.index // sides
        face.use_smooth = smooth_profile or profile[ring][0] != profile[(ring + 1) % len(profile)][0]


def replace_mesh(obj, vertices, faces):
    mesh = bpy.data.meshes.new(obj.name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    mesh.materials.append(obj.data.materials[0])
    obj.data = mesh
    obj.scale = (1, 1, 1)


def coil(obj, radius, wire, height):
    turns, steps, sides = 7, 112, 8
    vertices = []
    for step in range(steps + 1):
        angle = step * math.tau * turns / steps
        y = height * (step / steps - 0.5)
        for side in range(sides):
            tilt = side * math.tau / sides
            r = radius + wire * math.cos(tilt)
            vertices.append((r * math.cos(angle), y + wire * math.sin(tilt), r * math.sin(angle)))
    faces = [(step*sides + side, (step+1)*sides + side, (step+1)*sides + (side+1) % sides,
              step*sides + (side+1) % sides)
             for step in range(steps) for side in range(sides)]
    faces.extend((tuple(reversed(range(sides))),
                  tuple(range(steps * sides, (steps + 1) * sides))))
    replace_mesh(obj, vertices, faces)
    for face in obj.data.polygons:
        face.use_smooth = face.loop_total == 4


def sealing_ring(obj, radius, tube):
    profile = tuple((tube * math.sin(i * math.tau / 10),
                     radius + tube * math.cos(i * math.tau / 10)) for i in range(10))
    revolved_profile(obj, profile, sides=44, smooth_profile=True)


def apply_mesh_scale(obj):
    obj.data.transform(Matrix.Diagonal((*obj.scale, 1)))
    obj.scale = (1, 1, 1)


def bevel_housing(obj):
    apply_mesh_scale(obj)
    bevel = obj.modifiers.new("Cast housing edge radius", "BEVEL")
    bevel.width = 0.008
    bevel.segments = 3
    bevel.harden_normals = True


def cut_wheel_discs(parts, meshes):
    for position in POSITIONS:
        prefix = "Wheel_" + position
        disc = parts[prefix + "_Disc"]
        cutters = bpy.data.collections.new(prefix + "_cutters")
        bpy.context.scene.collection.children.link(cutters)
        for index in range(6):
            cutter = parts[f"{prefix}_Hole{index}"]
            cutter.scale.z *= 4
            cutters.objects.link(cutter)
            meshes.remove(cutter)
        cut = disc.modifiers.new("Six wheel web openings", "BOOLEAN")
        cut.operation = "DIFFERENCE"
        cut.solver = "EXACT"
        cut.operand_type = "COLLECTION"
        cut.collection = cutters
        bpy.context.view_layer.objects.active = disc
        bpy.ops.object.modifier_apply(modifier=cut.name)
        # Exact Boolean can leave coincident vertices where a cutter meets the
        # cap's triangulation. Weld only the machined disc, before assembly.
        mesh = bmesh.new()
        mesh.from_mesh(disc.data)
        bmesh.ops.remove_doubles(mesh, verts=list(mesh.verts), dist=0.00001)
        bmesh.ops.recalc_face_normals(mesh, faces=list(mesh.faces))
        mesh.to_mesh(disc.data)
        mesh.free()
        disc.data.update()
        for cutter in list(cutters.objects):
            bpy.data.objects.remove(cutter, do_unlink=True)
        bpy.data.collections.remove(cutters)


def prepare(obj):
    if (abs(obj.rotation_euler.x - math.pi / 2) < 1e-4
            and "_CageBar_" not in obj.name):
        obj.rotation_euler = (0, math.pi / 2, 0)

    part = obj.name.split("_", 1)[-1]
    if part == "OuterRing":
        annulus(obj, 0.175, 0.148, 0.226)
    elif part.startswith("OuterRib"):
        annulus(obj, 0.168, 0.126, 0.016)
    elif part.startswith("InnerRing"):
        annulus(obj, 0.093, 0.080, 0.082)
    elif part.startswith("InnerRib"):
        annulus(obj, 0.116, 0.080, 0.014)
    elif part == "Housing":
        bevel_housing(obj)
    elif part in ("CageA", "CageB", "CageMid"):
        sealing_ring(obj, 0.135, 0.006)
    elif part in ("SealA", "SealB"):
        sealing_ring(obj, 0.110, 0.008)
    elif part in ("SealA2", "SealB2"):
        sealing_ring(obj, 0.094, 0.006)
    elif obj.name.startswith("Wheel_") and obj.name.endswith("_Tire"):
        tread = (
            (-0.067, 0.415), (-0.057, 0.420), (0.034, 0.418), (0.041, 0.420),
            (0.063, 0.420), (0.067, 0.414), (0.067, 0.350), (-0.067, 0.350),
        )
        if obj.name.endswith("R_Tire"):
            tread = tuple((-z, r) for z, r in reversed(tread))
        revolved_profile(obj, tread, sides=64)
    elif obj.name.startswith("Wheel_") and obj.name.endswith("_Disc"):
        annulus(obj, 0.36, 0.135, 0.020)
    elif part == "Spring_Outer":
        obj.location.y += 0.018
        coil(obj, 0.049, 0.007, 0.35)
    elif part == "Spring_Inner":
        obj.location.y += 0.018
        coil(obj, 0.028, 0.005, 0.35)
    elif part in ("ArmJoint", "GreaseNipple", "Wire"):
        obj.rotation_euler = (-math.pi / 2, 0, 0)
    elif part.startswith("Roller_"):
        for face in obj.data.polygons:
            face.use_smooth = face.loop_total == 4

    bpy.context.view_layer.update()
    obj.matrix_world = TO_Z_UP @ obj.matrix_world


def export():
    root = parent_object("Bogie")
    meshes = [obj for obj in bpy.context.scene.objects
              if obj.type == "MESH" and obj.name != "Ground"]
    parts = {obj.name: obj for obj in meshes}
    for obj in meshes:
        obj.hide_set(False)
        prepare(obj)

    cut_wheel_discs(parts, meshes)
    bpy.context.view_layer.update()
    group_meshes([obj for obj in meshes if obj.name[:2] not in POSITIONS],
                 "FrameAndWheelsets", root)
    for pos in POSITIONS:
        node = parent_object("AxleBox_" + pos, root)
        cutaway = parent_object("Bearing_" + pos, node)
        rollers = parent_object("Rollers_" + pos, cutaway)
        part_set = {name[3:]: obj for name, obj in parts.items() if name.startswith(pos + "_")}
        for part, parent in (("Housing", node), ("FaultInner", cutaway),
                             ("FaultOuter", cutaway), ("Roller_0", rollers)):
            group_meshes([part_set.pop(part)], part + "_" + pos, parent)
        for prefix in ("Outer", "Inner", "Roller", "Cage", "Seal"):
            names = [name for name in part_set if name.startswith(prefix)]
            group_meshes([part_set.pop(name) for name in names], prefix + "_" + pos, cutaway)
        assert all(not name.startswith(BEARING_PREFIXES) for name in part_set)
        group_meshes(list(part_set.values()), "Fittings_" + pos, node)

    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for obj in root.children_recursive:
        obj.select_set(True)
    project = Path(__file__).resolve().parents[1]
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    path = Path(args[0]) if args else project / "unity-client/Assets/_Project/Models/InspectionBogie.fbx"
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True,
                             object_types={"EMPTY", "MESH"}, bake_anim=False,
                             axis_forward="-Z", axis_up="Y")
    if len(args) > 1:
        for obj in bpy.context.scene.objects:
            if obj.type in {"CAMERA", "LIGHT"} or obj.name == "Ground":
                obj.matrix_world = TO_Z_UP @ obj.matrix_world
        for node in root.children_recursive:
            if node.name.startswith("Fault"):
                node.hide_set(True)
                node.hide_render = True
        bpy.ops.wm.save_as_mainfile(filepath=str(Path(args[1]).resolve()))


export()
