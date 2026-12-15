using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    // Installed only after InspectionBay has computed every original hit volume.
    public sealed class AxleDetail : MonoBehaviour
    {
        Material finish, separator;
        Mesh trim, ties;

        public void Install(AxleBoxPart[] boxes, bool hasFrame)
        {
            var casting = Resources.Load<Mesh>("CRH380_Cast");
            var fittings = Resources.Load<Mesh>("CRH380_Fittings");
            var shader = Resources.Load<Shader>("AxleFinish");
            if (!casting || !fittings || !shader || !shader.isSupported || !casting.isReadable)
            {
                Debug.LogWarning("[AxleDetail] Geometry unavailable, using G exterior");
                return;
            }

            finish = new Material(shader) {name = "Axle / shot-peened steel"};
            separator = new Material(shader) {name = "Axle / cage"};
            separator.SetFloat("_Separator", 1);
            trim = new CaseTrim().Cover();
            if (!hasFrame) ties = new CaseTrim().Bracket();
            foreach (var box in boxes)
            {
                var casing = box.bodyRenderer;
                var hardware = box.transform.Find("Fittings").GetComponent<Renderer>();
                var center = casing.bounds.center;
                var scale = new Vector3(Mathf.Sign(center.x), 1, Mathf.Sign(center.z));
                Mount(casing, center, scale, casting);
                Mount(hardware, center, scale, fittings);
                Add(hardware.transform, center, scale, trim);
                if (ties) Add(transform, center, scale, ties);
                var cage = box.transform.Find("Bearing/Cage").GetComponent<Renderer>();
                if (cage) cage.sharedMaterial = separator;
                Debug.Log($"[AxleDetail] {box.position} housing={center:F3} scale={scale} trigger unchanged");
            }
        }

        void Mount(Renderer original, Vector3 center, Vector3 scale, Mesh mesh)
        {
            Add(original.transform, center, scale, mesh);
            original.enabled = false;
        }

        void Add(Transform parent, Vector3 center, Vector3 scale, Mesh mesh)
        {
            var detail = new GameObject(mesh.name);
            detail.transform.position = center;
            detail.transform.localScale = scale;
            detail.transform.SetParent(parent, true);
            detail.AddComponent<MeshFilter>().sharedMesh = mesh;
            detail.AddComponent<MeshRenderer>().sharedMaterial = finish;
        }

        void OnDestroy()
        {
            if (finish) Destroy(finish);
            if (separator) Destroy(separator);
            if (trim) Destroy(trim);
            if (ties) Destroy(ties);
        }
    }
}
