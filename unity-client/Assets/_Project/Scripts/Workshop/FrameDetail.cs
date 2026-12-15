using UnityEngine;

namespace Zhixing.Workshop
{
    // The bay has already captured the original bounds and all four inspection targets.
    public sealed class FrameDetail : MonoBehaviour
    {
        Material paint;

        public bool Install(Transform model)
        {
            MeshRenderer original = null;
            foreach (var item in model.GetComponentsInChildren<MeshRenderer>(true))
                if (item.name == "FrameAndWheelsets") original = item;
            var wheels = Resources.Load<Mesh>("CRH380_Wheelsets");
            var frame = Resources.Load<Mesh>("CRH380_Frame");
            var shader = Resources.Load<Shader>("FrameFinish");
            var filter = original ? original.GetComponent<MeshFilter>() : null;
            if (!filter || !filter.sharedMesh || filter.sharedMesh.vertexCount != 13368 ||
                original.sharedMaterials.Length != 4 || !wheels || wheels.subMeshCount != 3 ||
                !frame || !shader || !shader.isSupported)
            {
                Debug.LogWarning("[FrameDetail] Incomplete frame asset set, keeping axle edition");
                return false;
            }

            var slots = original.sharedMaterials;
            System.Array.Resize(ref slots, 3);
            filter.sharedMesh = wheels;
            original.sharedMaterials = slots;
            var assembly = new GameObject("CRH380 / suspension and frame");
            assembly.transform.SetParent(transform, true);
            assembly.AddComponent<MeshFilter>().sharedMesh = frame;
            paint = new Material(shader) {name = "Bogie / enamel and steel"};
            assembly.AddComponent<MeshRenderer>().sharedMaterial = paint;
            Debug.Log($"[FrameDetail] installed {frame.GetIndexCount(0)/3} triangles, wheelsets {wheels.vertexCount} vertices");
            return true;
        }

        void OnDestroy()
        {
            if (paint) Destroy(paint);
        }
    }
}
