using System;
using System.Linq;
using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Flow
{
    // Moves the imported meshes apart for inspection and restores the assembled bogie on exit.
    internal sealed class BearingInspectionView
    {
        internal sealed class Part
        {
            public readonly string Code;
            public readonly string Name;
            public readonly string Description;
            public readonly Color Color;
            public string Mark { get; set; }
            public int MarkCount { get; set; }
            public GameObject Wear { get; set; }
            public string MarkLabel => Mark == "scuff" ? (MarkCount == 1 ? "一道浅擦痕" : "多道浅擦痕") :
                Mark == "spall" ? "剥落" : "点蚀";
            public Color MarkColor => Mark == "scuff" ? new Color32(255, 197, 92, 255) :
                new Color32(255, 105, 92, 255);
            readonly Renderer[] _meshes;
            readonly Vector3[] _positions;
            readonly MaterialPropertyBlock[] _originals;

            public Part(string code, string name, string description, Color color, Transform bearing, params string[] paths)
            {
                Code = code;
                Name = name;
                Description = description;
                Color = color;
                _meshes = paths.Select(path => bearing.Find(path).GetComponent<Renderer>()).ToArray();
                _positions = _meshes.Select(mesh => mesh.transform.localPosition).ToArray();
                _originals = _meshes.Select(mesh =>
                {
                    var block = new MaterialPropertyBlock();
                    mesh.GetPropertyBlock(block);
                    return block;
                }).ToArray();
            }

            public Bounds Bounds
            {
                get
                {
                    var bounds = _meshes[0].bounds;
                    foreach (var mesh in _meshes) bounds.Encapsulate(mesh.bounds);
                    return bounds;
                }
            }

            public void Move(Vector3 offset)
            {
                foreach (var mesh in _meshes)
                {
                    mesh.transform.position += offset;
                    mesh.forceRenderingOff = false;
                }
            }

            public bool Hit(Ray ray, out float distance)
            {
                distance = float.PositiveInfinity;
                foreach (var mesh in _meshes)
                    if (mesh.bounds.IntersectRay(ray, out float hit)) distance = Mathf.Min(distance, hit);
                return !float.IsInfinity(distance);
            }

            public void Paint(MaterialPropertyBlock block, bool selected)
            {
                block.Clear();
                var surface = string.IsNullOrEmpty(Mark) ? Color : UnityEngine.Color.Lerp(Color, MarkColor, 0.46f);
                if (selected) surface = UnityEngine.Color.Lerp(surface, UnityEngine.Color.white, 0.15f);
                block.SetColor("_Color", surface);
                block.SetFloat("_Metallic", 0.14f);
                block.SetFloat("_Glossiness", selected ? 0.58f : 0.43f);
                foreach (var mesh in _meshes) mesh.SetPropertyBlock(block);
            }

            public Vector3 ObservationPoint(float side)
            {
                // Ring observations sit on the facing end of the annulus.
                // Roller observations reference the independently modeled first roller.
                Bounds target = Code == "ball" ? _meshes[1].bounds : Bounds;
                Vector3 offset = Vector3.right * (target.extents.x + 0.0018f) * side;
                if (Code != "ball")
                {
                    float radius = Code == "outer" ? 0.161f : 0.098f;
                    offset += new Vector3(0, radius * 0.70f, radius * 0.714f * side);
                }
                return target.center + offset;
            }

            public void SetVisible(bool visible)
            {
                foreach (var mesh in _meshes) mesh.forceRenderingOff = !visible;
                if (Wear != null) Wear.SetActive(visible);
            }

            public void Restore()
            {
                for (int i = 0; i < _meshes.Length; i++)
                {
                    _meshes[i].transform.localPosition = _positions[i];
                    _meshes[i].SetPropertyBlock(_originals[i]);
                }
            }
        }

        readonly MaterialPropertyBlock _paint = new MaterialPropertyBlock();
        readonly Renderer[] _sceneMeshes;
        readonly GameObject _track;
        readonly GameObject _wearAsset;
        public AxleBoxPart Box { get; private set; }
        public Part[] Parts { get; private set; } = Array.Empty<Part>();
        public Part Selected { get; private set; }
        public Vector3 Center { get; private set; }
        public float Side { get; private set; }
        public bool Closeup { get; private set; }
        internal bool HasVisibleMark => Parts.Any(part => part.Wear != null && part.Wear.activeSelf);

        public BearingInspectionView(Renderer[] sceneMeshes, GameObject track)
        {
            _sceneMeshes = sceneMeshes;
            _track = track;
            _wearAsset = Resources.Load<GameObject>("InspectionWear");
        }

        public void Open(AxleBoxPart box)
        {
            Close();
            var bearing = box.transform.Find("Bearing");
            Parts = new[]
            {
                new Part("outer", "外圈", "外圈包住滚子，目视检查端面和可见滚道。",
                    new Color32(216, 137, 80, 255), bearing, "Outer"),
                new Part("ball", "滚动体", "双列滚子在内外圈之间滚动，可检查外露端面。",
                    new Color32(196, 208, 225, 255), bearing, "Roller", "Rollers/Roller_0", "Cage"),
                new Part("inner", "内圈", "内圈套在车轴上，可检查可见的端面和挡边。",
                    new Color32(103, 169, 231, 255), bearing, "Inner")
            };
            Box = box;
            Center = Parts[0].Bounds.center;
            Side = Mathf.Sign(box.bodyRenderer.bounds.center.x);
            foreach (var mesh in _sceneMeshes) mesh.forceRenderingOff = true;
            for (int i = 0; i < Parts.Length; i++)
                Parts[i].Move(Vector3.forward * (i - 1) * 0.43f * Side);
            if (_track != null) _track.SetActive(false);
            SetCloseup(false);
        }

        public void Select(Part part)
        {
            if (part == Selected) return;
            Selected = part;
            SetCloseup(false);
        }

        public void SetCloseup(bool close)
        {
            Closeup = close && Selected != null;
            foreach (var item in Parts)
            {
                item.SetVisible(!Closeup || item == Selected);
                item.Paint(_paint, item == Selected);
            }
        }

        public void ShowMark(Part part, InspectionSession.Clue clue)
        {
            string mark = clue?.mark;
            int markCount = clue?.mark_count ?? 0;
            if (part.Mark == mark && part.MarkCount == markCount) return;
            RemoveWear(part);
            part.Mark = mark;
            part.MarkCount = markCount;
            part.Paint(_paint, part == Selected);
            if (string.IsNullOrEmpty(mark) || _wearAsset == null) return;
            var wear = UnityEngine.Object.Instantiate(_wearAsset);
            part.Wear = wear;
            wear.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            wear.transform.localScale = Vector3.one;
            Bounds? markBounds = null;
            int shown = 0;
            foreach (var renderer in wear.GetComponentsInChildren<Renderer>())
            {
                var ancestor = renderer.transform;
                while (ancestor.parent != null && ancestor.parent != wear.transform &&
                       ancestor.name != "scuff" && ancestor.name != "spall" && ancestor.name != "pit")
                    ancestor = ancestor.parent;
                renderer.enabled = ancestor.name == mark && (markCount <= 0 || shown < markCount);
                if (!renderer.enabled) continue;
                shown++;
                var bounds = markBounds ?? renderer.bounds;
                bounds.Encapsulate(renderer.bounds);
                markBounds = bounds;
            }
            if (!markBounds.HasValue)
            {
                RemoveWear(part);
                return;
            }
            // Use the imported bounds to size the patch in world units.
            Vector3 extent = markBounds.Value.size;
            Vector3 normal = extent.x <= extent.y && extent.x <= extent.z ? Vector3.right :
                             extent.y <= extent.z ? Vector3.up : Vector3.forward;
            Vector3 longAxis = extent.x >= extent.y && extent.x >= extent.z ? Vector3.right :
                               extent.y >= extent.z ? Vector3.up : Vector3.forward;
            float width = part.Code == "ball" ? 0.022f : mark == "scuff" ? 0.050f : 0.060f;
            float size = width / Vector3.Dot(extent, longAxis);
            wear.transform.localScale = Vector3.one * size;
            Vector3 outward = Vector3.right * Side;
            var rotation = Quaternion.FromToRotation(normal, outward);
            if (part.Code != "ball")
            {
                Vector3 tangent = Vector3.Cross(outward, new Vector3(0f, 0.70f, 0.714f * Side));
                float angle = Vector3.SignedAngle(rotation * longAxis, tangent, outward);
                rotation = Quaternion.AngleAxis(angle, outward) * rotation;
            }
            var center = rotation * (markBounds.Value.center * size);
            wear.transform.SetPositionAndRotation(part.ObservationPoint(Side) - center, rotation);
            wear.SetActive(!Closeup || part == Selected);
        }

        static void RemoveWear(Part part)
        {
            if (part.Wear == null) return;
            part.Wear.SetActive(false);
            UnityEngine.Object.Destroy(part.Wear);
            part.Wear = null;
        }

        public Part Pick(Ray ray)
        {
            Part closest = null;
            float distance = float.PositiveInfinity;
            foreach (var part in Parts)
            {
                if (Closeup && part != Selected) continue;
                if (part.Hit(ray, out float hit) && hit < distance)
                {
                    closest = part;
                    distance = hit;
                }
            }
            return closest;
        }

        public void Close()
        {
            if (Box == null) return;
            foreach (var part in Parts)
            {
                RemoveWear(part);
                part.Restore();
            }
            foreach (var mesh in _sceneMeshes) mesh.forceRenderingOff = false;
            if (_track != null) _track.SetActive(true);
            Parts = Array.Empty<Part>();
            Box = null;
            Selected = null;
            Closeup = false;
        }
    }
}
