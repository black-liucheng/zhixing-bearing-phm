"""Blender: open 轴箱轴承模型_v1.blend, then run this script in background.

The source is kept intact. The FBX uses grouped meshes and needs only the
engine's built-in model importer.
"""
import math
from pathlib import Path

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
    obj.name = name
    obj.parent = parent


def annulus(obj, radius, bore, length):
    # Build the ring around its local Z axis, then use the corrected axle
    # rotation shared by the other cylindrical parts.
    vertices = []
    sides = 64
    for z, r in ((-length / 2, radius), (length / 2, radius),
                 (-length / 2, bore), (length / 2, bore)):
        vertices.extend((r * math.cos(i * math.tau / sides),
                         r * math.sin(i * math.tau / sides), z)
                        for i in range(sides))
    faces = []
    for i in range(sides):
        j = (i + 1) % sides
        faces.extend(((i, j, sides + j, sides + i),
                      (2*sides + j, 2*sides + i, 3*sides + i, 3*sides + j),
                      (sides + i, sides + j, 3*sides + j, 3*sides + i),
                      (j, i, 2*sides + i, 2*sides + j)))
    mesh = bpy.data.meshes.new(obj.name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    mesh.materials.append(obj.data.materials[0])
    obj.data = mesh
    obj.scale = (1, 1, 1)


def coil(obj, radius, wire, height):
    turns, steps, sides = 7, 168, 8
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
    mesh = bpy.data.meshes.new(obj.name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    mesh.materials.append(obj.data.materials[0])
    for face in mesh.polygons:
        face.use_smooth = True
    obj.data = mesh
    obj.scale = (1, 1, 1)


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
    elif part == "Spring_Outer":
        obj.location.y += 0.018
        coil(obj, 0.049, 0.007, 0.35)
    elif part == "Spring_Inner":
        obj.location.y += 0.018
        coil(obj, 0.028, 0.005, 0.35)
    elif part in ("ArmJoint", "GreaseNipple", "Wire"):
        obj.rotation_euler = (-math.pi / 2, 0, 0)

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
    path = Path(__file__).resolve().parents[1] / "unity-client/Assets/_Project/Models/InspectionBogie.fbx"
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True,
                             object_types={"EMPTY", "MESH"}, bake_anim=False,
                             axis_forward="-Z", axis_up="Y")


export()
