using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public static class InspectionBay
    {
        public static Bounds Build(Transform bay, Transform model, AxleBoxPart[] boxes)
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
                Block(bay, "Aisle marking", new Vector3(1.62f * side, 0.003f, 0), new Vector3(0.055f, 0.006f, 5.3f), safety, false);
                for (int i = -1; i <= 1; i++)
                {
                    Block(bay, "Column", new Vector3(5.8f * side, 2.25f, i * 4.5f), new Vector3(0.22f, 4.5f, 0.28f), steel);
                    Block(bay, "Column marking", new Vector3(5.66f * side, 0.95f, i * 4.5f), new Vector3(0.08f, 0.18f, 0.30f), safety, false);
                }
            }

            var renderers = model.GetComponentsInChildren<Renderer>();
            var modelBounds = renderers[0].bounds;
            foreach (var renderer in renderers) modelBounds.Encapsulate(renderer.bounds);

            // The imported mesh has no physical colliders. Keep the player outside its rendered bounds.
            var barrier = bay.gameObject.AddComponent<BoxCollider>();
            barrier.center = bay.InverseTransformPoint(modelBounds.center);
            barrier.size = modelBounds.size;

            foreach (var box in boxes)
            {
                var housing = box.bodyRenderer.bounds;
                var target = new GameObject("Inspection target " + box.position);
                target.transform.SetParent(bay, false);
                target.transform.position = housing.center;
                var area = target.AddComponent<AxleBoxInteractable>();
                area.Bind(box, housing, modelBounds);
            }
            return modelBounds;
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
