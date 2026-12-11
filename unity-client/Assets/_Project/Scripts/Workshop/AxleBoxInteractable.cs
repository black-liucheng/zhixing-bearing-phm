using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    [RequireComponent(typeof(BoxCollider))]
    public class AxleBoxInteractable : MonoBehaviour
    {
        public AxleBoxPart Part { get; private set; }

        void Awake()
        {
            Part = GetComponentInParent<AxleBoxPart>();
            var area = GetComponent<BoxCollider>();
            area.size = new Vector3(0.68f, 0.72f, 0.80f);
            area.isTrigger = true;
        }
    }
}
