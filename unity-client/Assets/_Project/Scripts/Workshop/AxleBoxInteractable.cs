using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    [RequireComponent(typeof(BoxCollider))]
    public class AxleBoxInteractable : MonoBehaviour
    {
        public AxleBoxPart Part { get; private set; }

        public void Bind(AxleBoxPart part, Bounds housing, Bounds bogie)
        {
            Part = part;
            float side = Mathf.Sign(housing.center.x - bogie.center.x);
            float outwardEdge = side < 0 ? bogie.min.x : bogie.max.x;
            var bounds = housing;
            bounds.Expand(new Vector3(0.24f, 0.38f, 0.40f));
            bounds.Encapsulate(new Vector3(outwardEdge + side * 0.25f, bounds.center.y, bounds.center.z));
            var area = GetComponent<BoxCollider>();
            area.center = transform.InverseTransformPoint(bounds.center);
            area.size = bounds.size;
            area.isTrigger = true;
        }
    }
}
