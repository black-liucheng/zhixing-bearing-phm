using System;
using UnityEngine;

namespace Zhixing.Workshop
{
    // Only the isolated review copy receives this material. The original FBX stays intact.
    internal sealed class ReviewSurface : IDisposable
    {
        readonly Material material;
        public Renderer Renderer { get; }

        public ReviewSurface(Renderer renderer, float side)
        {
            Renderer = renderer;
            var shader = Resources.Load<Shader>("ReviewBearingSurface");
            var bounds = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            var axial = renderer.transform.InverseTransformDirection(Vector3.right * side);
            var up = renderer.transform.InverseTransformDirection(Vector3.up);
            var cross = renderer.transform.InverseTransformDirection(Vector3.forward);
            material = new Material(shader) { name = "Inspection steel" };
            material.SetVector("_Axis", axial);
            material.SetVector("_RadialU", up);
            material.SetVector("_RadialV", cross);
            material.SetVector("_Center", bounds.center);
            material.SetVector("_Radii", new Vector4(HalfSize(bounds, axial), HalfSize(bounds, up), HalfSize(bounds, cross), 0));
            renderer.sharedMaterial = material;
        }

        public void ClearDamage() => material.SetFloat("_Mode", 0);

        public bool ApplyDamage(string cue)
        {
            if (material.GetFloat("_Mode") != 0) return false;
            switch (cue)
            {
                case "local_pits": material.SetFloat("_Mode", 1); return true;
                case "surface_line": material.SetFloat("_Mode", 2); return true;
                case "scored_surface": material.SetFloat("_Mode", 3); return true;
                default: return false;
            }
        }

        public void Update(bool selected, bool confirmed)
        {
            material.SetFloat("_Selection", selected ? 1 : 0);
            material.SetFloat("_Confirmed", confirmed ? 1 : 0);
        }

        static float HalfSize(Bounds bounds, Vector3 direction)
        {
            var normal = new Vector3(Mathf.Abs(direction.x), Mathf.Abs(direction.y), Mathf.Abs(direction.z));
            return Mathf.Max(0.0001f, Vector3.Dot(bounds.extents, normal));
        }

        public void Dispose() => UnityEngine.Object.Destroy(material);
    }
}
