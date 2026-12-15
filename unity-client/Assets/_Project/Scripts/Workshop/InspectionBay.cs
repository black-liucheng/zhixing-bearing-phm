using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public static class InspectionBay
    {
        public static Bounds Build(Transform bay, Transform model, AxleBoxPart[] boxes)
        {
            var hall = new GameObject("02 / Maintenance hall");
            hall.transform.SetParent(bay, false);
            hall.AddComponent<DepotInterior>().Build(model);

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
            bool hasFrame = bay.gameObject.AddComponent<FrameDetail>().Install(model);
            bay.gameObject.AddComponent<AxleDetail>().Install(boxes, hasFrame);
            return modelBounds;
        }
    }
}
