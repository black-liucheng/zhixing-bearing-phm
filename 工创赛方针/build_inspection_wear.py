"""Build the small, reusable geometry for simulated inspection marks."""
import math
from pathlib import Path

import bmesh
import bpy


def material(name, color):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1.0)
    return mat


def plate(name, outline, height, mat, parent):
    count = len(outline)
    # Blender XZ becomes Unity XY, so Unity can aim the asset's Z axis at an end face.
    verts = [(x, -z, y) for z in (0, height) for x, y in outline]
    faces = [tuple(reversed(range(count))), tuple(range(count, 2 * count))]
    for i in range(count):
        j = (i + 1) % count
        faces.append((i, j, count + j, count + i))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    mesh.materials.append(mat)
    bm = bmesh.new()
    try:
        bm.from_mesh(mesh)
        assert all(edge.is_manifold for edge in bm.edges), name
        assert all(face.calc_area() > 1e-10 for face in bm.faces), name
    finally:
        bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent = parent


def group(name, root=None):
    obj = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent = root
    return obj


def patch(cx, cy, rx, ry, factors):
    return [(cx + rx * r * math.cos(i * math.tau / len(factors)),
             cy + ry * r * math.sin(i * math.tau / len(factors)))
            for i, r in enumerate(factors)]


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = group("InspectionWear")
    scuff = group("scuff", root)
    spall = group("spall", root)
    pit = group("pit", root)
    faint = material("Burnished steel", (0.28, 0.17, 0.10))
    dark = material("Worn substrate", (0.065, 0.045, 0.03))
    edge = material("Exposed edge", (0.51, 0.35, 0.19))
    for i in range(3):
        outline = patch(0.04 * i, (i - 1) * 0.17, 0.48 - i * 0.08, 0.035, (1, .92, .78, 1, .8, 1, .9, .75))
        plate("Surface rub", outline, .027, faint, scuff)
    profile = (1, .8, 1, .75, .88, 1, .77, .92, .72)
    plate("Chipped edge", patch(0, 0, .48, .32, profile), .024, edge, spall)
    for cx, cy, rx, ry in ((-.11, .05, .27, .2), (.25, -.08, .13, .095)):
        plate("Flaked area", patch(cx, cy, rx, ry, profile), .041, dark, spall)
    for cx, cy, radius in ((-.24, .02, .12), (.03, -.11, .11), (.24, .09, .07)):
        plate("Pitting cluster", patch(cx, cy, radius, radius * .82, profile), .03, dark, pit)

    target = Path(__file__).resolve().parents[1] / "unity-client/Assets/_Project/Resources/InspectionWear.fbx"
    target.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(target), object_types={"EMPTY", "MESH"}, bake_anim=False,
                             axis_forward="-Z", axis_up="Y")


if __name__ == "__main__":
    main()
