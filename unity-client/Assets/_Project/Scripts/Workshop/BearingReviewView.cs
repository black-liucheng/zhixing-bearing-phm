using System;
using UnityEngine;
using UnityEngine.Rendering;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public sealed class BearingReviewView : IDisposable
    {
        static readonly Color Selection = new Color32(105, 178, 192, 255);
        readonly GameObject rig;
        readonly Transform housing, fittings, bearing;
        readonly Transform[] groups, pivots = new Transform[4];
        readonly Renderer[][] renderers = new Renderer[4][];
        readonly Vector3[] assembled = new Vector3[4];
        readonly Vector2[] offsets = new Vector2[4];
        readonly Quaternion[] rotation = new Quaternion[4];
        readonly ReviewSurface[] surfaces = new ReviewSurface[4];
        readonly Vector3 housingPosition, fittingsPosition, away, center;
        readonly float side;
        readonly Camera camera;
        readonly RenderTexture target;
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        bool exposed;
        int focusedPart = -1;
        float zoom = 1;

        public Texture Image => target;
        public Renderer EvidenceRenderer { get; private set; }
        public bool IsFocused => focusedPart >= 0;

        public BearingReviewView(AxleBoxPart source)
        {
            rig = new GameObject("Disassembly preview");
            try
            {
                var box = UnityEngine.Object.Instantiate(source.gameObject, rig.transform);
                box.transform.SetPositionAndRotation(source.transform.position + Vector3.down * 50f, source.transform.rotation);
                box.transform.localScale = source.transform.lossyScale;
                foreach (var collider in box.GetComponentsInChildren<Collider>(true)) collider.enabled = false;

                housing = Require(box.transform, "Housing");
                fittings = Require(box.transform, "Fittings");
                bearing = Require(box.transform, "Bearing");
                groups = new[] { Require(bearing, "Outer"), Require(bearing, "Inner"),
                    Require(bearing, "Rollers"), Require(bearing, "Cage") };
                Require(bearing, "Roller").SetParent(groups[2], true);
                Require(bearing, "Seal").gameObject.SetActive(false);
                Require(bearing, "FaultOuter").gameObject.SetActive(false);
                Require(bearing, "FaultInner").gameObject.SetActive(false);
                for (int i = 0; i < groups.Length; i++)
                {
                    renderers[i] = groups[i].GetComponentsInChildren<Renderer>();
                    assembled[i] = PartBounds(i).center;
                    pivots[i] = new GameObject("Review part pivot").transform;
                    pivots[i].SetParent(bearing, false);
                    pivots[i].position = assembled[i];
                    pivots[i].rotation = Quaternion.identity;
                    groups[i].SetParent(pivots[i], true);
                    rotation[i] = Quaternion.identity;
                }
                housingPosition = housing.position;
                fittingsPosition = fittings.position;
                side = Mathf.Sign(source.bodyRenderer.bounds.center.x);
                away = Vector3.right * side * 0.4f;
                center = assembled[0];

                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
                var cameraObject = new GameObject("Review close-up");
                cameraObject.transform.SetParent(rig.transform, false);
                camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(16, 29, 36, 255);
                camera.orthographic = true;
                camera.nearClipPlane = 0.025f;
                camera.farClipPlane = 4f;
                camera.transform.position = center + new Vector3(side * 1.45f, 0.50f, 0.70f);
                camera.transform.LookAt(center);
                target = new RenderTexture(840, 630, 24) { antiAliasing = 2 };
                camera.targetTexture = target;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Apply(ReviewSnapshot snapshot, int selected)
        {
            bool coverOpen = snapshot != null && snapshot.state != "not_started";
            exposed = coverOpen && snapshot.state != "cover_opened";
            housing.position = housingPosition + (coverOpen ? away : Vector3.zero);
            fittings.position = fittingsPosition + (coverOpen ? away : Vector3.zero);
            housing.gameObject.SetActive(!exposed);
            fittings.gameObject.SetActive(!exposed);
            bearing.gameObject.SetActive(exposed);

            var observations = snapshot?.observations;
            if (observations != null)
                foreach (var observation in observations)
                    if (observation != null && observation.surface != "even_surface")
                        ApplySurface(PartFromStep(observation.step), observation.surface);

            EvidenceRenderer = null;
            int affected = -1;
            if (snapshot?.Revealed == true)
            {
                switch (snapshot.evidence_key)
                {
                    case "outer_damage": affected = 0; break;
                    case "inner_damage": affected = 1; break;
                    case "roller_damage": affected = 2; break;
                }
                if (affected >= 0) EvidenceRenderer = CueRenderer(affected);
            }

            for (int i = 0; i < groups.Length; i++)
            {
                bool chosen = i == selected;
                foreach (var renderer in renderers[i])
                    Paint(renderer, chosen ? Selection : (Color?)null);
                surfaces[i]?.Update(chosen, i == affected);
            }
            Render();
        }

        public void Focus(int part)
        {
            if (focusedPart == part) return;
            focusedPart = part;
            zoom = 1;
            Render();
        }

        public void MovePart(int part, Vector2 viewportDelta)
        {
            if (!exposed || part < 0) return;
            float span = 2 * ViewSize;
            var delta = new Vector2(viewportDelta.x * span * Aspect, -viewportDelta.y * span);
            offsets[part] = Vector2.ClampMagnitude(offsets[part] + delta, 0.45f);
            Render();
        }

        public void RotatePart(int part, Vector2 delta)
        {
            if (!exposed || part < 0) return;
            rotation[part] = Quaternion.AngleAxis(delta.x * 0.55f, CameraUp) *
                Quaternion.AngleAxis(delta.y * 0.55f, CameraRight) * rotation[part];
            Render();
        }

        public void AdjustZoom(float amount)
        {
            zoom = Mathf.Clamp(zoom * Mathf.Exp(-amount * 0.10f), 0.75f, 2.4f);
            Render();
        }

        public void ResetView()
        {
            zoom = 1;
            for (int i = 0; i < offsets.Length; i++)
            {
                offsets[i] = Vector2.zero;
                rotation[i] = Quaternion.identity;
            }
            Render();
        }

        public int Pick(Vector2 viewportPoint)
        {
            if (!exposed || camera == null) return -1;
            var ray = camera.ViewportPointToRay(new Vector3(viewportPoint.x, 1 - viewportPoint.y));
            float closest = float.MaxValue;
            int selected = -1;
            for (int i = 0; i < groups.Length; i++)
            {
                if (!pivots[i].gameObject.activeInHierarchy) continue;
                if (PartBounds(i).IntersectRay(ray, out float distance) && distance < closest)
                {
                    selected = i;
                    closest = distance;
                }
            }
            return selected;
        }

        void Render()
        {
            if (exposed)
                for (int i = 0; i < pivots.Length; i++)
                {
                    bool focus = i == focusedPart;
                    float x = i % 2 == 0 ? -0.26f : 0.26f;
                    float y = i < 2 ? 0.22f : -0.22f;
                    pivots[i].gameObject.SetActive(focusedPart < 0 || focus);
                    var plane = focus ? offsets[i] : offsets[i] + new Vector2(x, y);
                    pivots[i].SetPositionAndRotation((focus ? center : assembled[i]) +
                        CameraRight * plane.x + CameraUp * plane.y, rotation[i]);
                }
            if (camera == null) return;
            camera.orthographicSize = ViewSize;
            camera.Render();
        }

        float ViewSize => (IsFocused ? 0.245f : exposed ? 0.51f : 0.40f) / zoom;
        float Aspect => target != null ? (float)target.width / target.height : 4f / 3f;
        Vector3 CameraRight => camera != null ? camera.transform.right : Vector3.forward;
        Vector3 CameraUp => camera != null ? camera.transform.up : Vector3.up;

        Bounds PartBounds(int part)
        {
            var set = renderers[part];
            var bounds = set[0].bounds;
            for (int i = 1; i < set.Length; i++) bounds.Encapsulate(set[i].bounds);
            return bounds;
        }

        static int PartFromStep(string step)
        {
            switch (step)
            {
                case "inspect_outer": return 0;
                case "inspect_inner": return 1;
                case "inspect_rollers": return 2;
                case "inspect_cage": return 3;
                default: return -1;
            }
        }

        Renderer CueRenderer(int part) => part == 2
            ? Require(groups[2], "Roller_0").GetComponent<Renderer>()
            : groups[part].GetComponent<Renderer>();

        void ApplySurface(int part, string cue)
        {
            if (part < 0 || part > 2 || surfaces[part] != null) return;
            var renderer = CueRenderer(part);
            surfaces[part] = new ReviewSurface(renderer, cue, side);
            if (part == 2)
            {
                // Tilt this simulated example at the roller's own center.
                var pivot = renderer.bounds.center;
                renderer.transform.RotateAround(pivot, Vector3.forward, side * 9f);
            }
        }

        void Paint(Renderer renderer, Color? color)
        {
            if (!color.HasValue) { renderer.SetPropertyBlock(null); return; }
            tint.SetColor("_Color", color.Value);
            tint.SetColor("_BaseColor", color.Value);
            renderer.SetPropertyBlock(tint);
        }

        static Transform Require(Transform parent, string path)
        {
            return parent.Find(path) ?? throw new InvalidOperationException("检修模型缺少分件：" + path);
        }

        public void Dispose()
        {
            foreach (var surface in surfaces) surface?.Dispose();
            if (camera != null) camera.targetTexture = null;
            if (target != null)
            {
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
            UnityEngine.Object.Destroy(rig);
        }
    }
}
