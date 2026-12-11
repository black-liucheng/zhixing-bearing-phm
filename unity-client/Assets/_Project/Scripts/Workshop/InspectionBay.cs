using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public static class InspectionBay
    {
        public static void Build(Transform bay, AxleBoxPart[] boxes)
        {
            var concrete = new Color(0.31f, 0.36f, 0.38f);
            var steel = new Color(0.14f, 0.22f, 0.25f);
            var safety = new Color(0.95f, 0.65f, 0.12f);
            Block(bay, "Service floor", new Vector3(0, -0.10f, 0), new Vector3(12, 0.20f, 14), concrete);
            Block(bay, "Ceiling", new Vector3(0, 4.55f, 0), new Vector3(12, 0.16f, 14), concrete);
            foreach (float side in new[] { -1f, 1f })
            {
                Block(bay, "Side wall", new Vector3(6 * side, 2.25f, 0), new Vector3(0.16f, 4.5f, 14), concrete);
                Block(bay, "End wall", new Vector3(0, 2.25f, 7 * side), new Vector3(12, 4.5f, 0.16f), concrete);
                Block(bay, "Track", new Vector3(BogieBuilder.WheelLateral * side, 0.04f, 0), new Vector3(0.09f, 0.08f, 13.6f), steel);
                Block(bay, "Aisle marking", new Vector3(1.62f * side, 0.003f, 0), new Vector3(0.055f, 0.006f, 5.3f), safety, false);
                for (int i = -1; i <= 1; i++)
                {
                    Block(bay, "Column", new Vector3(5.8f * side, 2.25f, i * 4.5f), new Vector3(0.22f, 4.5f, 0.28f), steel);
                    Block(bay, "Column marking", new Vector3(5.66f * side, 0.95f, i * 4.5f), new Vector3(0.08f, 0.18f, 0.30f), safety, false);
                }
                var lamp = new GameObject("Work light");
                lamp.transform.SetParent(bay, false);
                lamp.transform.localRotation = Quaternion.Euler(50, side * 72f, 0);
                var light = lamp.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = side < 0 ? 1.15f : 0.65f;
            }

            // The display model has no wheel/frame collision. This envelope keeps
            // the viewer outside it while leaving the four outward-facing targets exposed.
            var barrier = bay.gameObject.AddComponent<BoxCollider>();
            barrier.center = new Vector3(0, 0.72f, 0);
            barrier.size = new Vector3(2.12f, 1.44f, 3.50f);

            foreach (var box in boxes)
            {
                var target = new GameObject("Inspection target");
                target.transform.SetParent(box.transform, false);
                target.AddComponent<AxleBoxInteractable>();
            }
        }

        static void Block(Transform parent, string name, Vector3 position, Vector3 size, Color color, bool solid = true)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            block.GetComponent<Collider>().enabled = solid;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_Color", color);
            block.GetComponent<Renderer>().SetPropertyBlock(properties);
        }
    }
}
