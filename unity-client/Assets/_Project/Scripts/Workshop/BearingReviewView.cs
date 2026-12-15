using System;
using UnityEngine;
using UnityEngine.Rendering;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public sealed partial class BearingReviewView : IDisposable
    {
        static readonly Color Selection = new Color32(105, 178, 192, 255);
        readonly GameObject rig;
        readonly Transform housing, fittings, bearing;
        readonly Transform[] groups, pivots = new Transform[4];
        readonly Renderer[][] renderers = new Renderer[4][];
        readonly Vector3[] assembled = new Vector3[4];
        readonly Vector2[] offsets = new Vector2[4];
        readonly Quaternion[] rotation = new Quaternion[4];
        readonly ReviewSurface[][] surfaces = new ReviewSurface[3][];
        readonly float[] detailSizes = new float[4];
        readonly float[] rollerDetailSizes;
        readonly Vector3 center, axle, radial, rollerCenter;
        readonly Vector3 rollerRestPosition;
        readonly Quaternion rollerRestRotation;
        readonly float side;
        readonly Camera camera;
        readonly RenderTexture target;
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        BearingSection section;
        Vector2 sectionOrbit;
        float rollerSkew;
        bool exposed;
        int focusedPart = -1;
        int rollerIndex;
        float zoom = 1;

        public Texture Image => target;
        public Renderer EvidenceRenderer { get; private set; }
        public bool Healthy { get; private set; }
        public bool IsFocused => focusedPart >= 0;

        public void Compare(bool healthy, ReviewSnapshot snapshot, int selected)
        {
            if (Healthy == healthy) return;
            Healthy = healthy;
            foreach (var group in surfaces)
                foreach (var surface in group) surface.ClearDamage();
            Apply(snapshot, selected);
        }
        public bool IsRollerFocused => focusedPart == 2;
        public bool IsSection { get; private set; }
        public bool IsTransverse { get; private set; }
        public int RollerIndex => rollerIndex;
        public int RollerCount => renderers[2].Length;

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
                    if (i == 2)
                        Array.Sort(renderers[i], (a, b) => RollerNumber(a).CompareTo(RollerNumber(b)));
                    var bounds = PartBounds(i);
                    assembled[i] = bounds.center;
                    detailSizes[i] = bounds.extents.magnitude * 1.16f;
                    pivots[i] = new GameObject("Review part pivot").transform;
                    pivots[i].SetParent(bearing, false);
                    pivots[i].position = assembled[i];
                    pivots[i].rotation = Quaternion.identity;
                    groups[i].SetParent(pivots[i], true);
                    rotation[i] = Quaternion.identity;
                }
                rollerDetailSizes = Array.ConvertAll(renderers[2], roller => roller.bounds.extents.magnitude * 1.06f);
                side = Mathf.Sign(source.bodyRenderer.bounds.center.x);
                axle = Vector3.right * side;
                center = assembled[0];
                var roller = CueRenderer(2);
                rollerCenter = roller.bounds.center;
                radial = Vector3.ProjectOnPlane(rollerCenter - center, axle).normalized;
                rollerRestPosition = roller.transform.localPosition;
                rollerRestRotation = roller.transform.localRotation;
                for (int part = 0; part < surfaces.Length; part++)
                {
                    surfaces[part] = Array.ConvertAll(renderers[part], renderer => new ReviewSurface(renderer, side));
                }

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
                AimCamera();
                target = new RenderTexture(1120, 840, 24) { antiAliasing = 4 };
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
            bool coverOpen = snapshot?.HasStep("open_cover") == true;
            exposed = snapshot?.HasStep("expose_bearing") == true;
            bool sectionVisible = coverOpen && !exposed;
            if (IsSection != sectionVisible)
            {
                IsSection = sectionVisible;
                zoom = 1;
                AimCamera();
            }
            if (!IsSection) section?.Restore();
            housing.gameObject.SetActive(!exposed);
            fittings.gameObject.SetActive(!exposed && !IsSection);
            bearing.gameObject.SetActive(exposed || IsSection);
            SetRollerSkew(Healthy ? 0 : snapshot?.section?.roller_skew_degrees ?? 0);

            var observations = snapshot?.observations;
            if (!Healthy && observations != null)
                foreach (var observation in observations)
                    if (observation != null && observation.surface != "even_surface")
                        ApplySurface(PartFromStep(observation.step), observation.surface);

            EvidenceRenderer = null;
            int affected = -1;
            if (!Healthy && snapshot?.Revealed == true)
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
                if (i < surfaces.Length)
                {
                    foreach (var surface in surfaces[i])
                        surface.Update(chosen, surface.Renderer == EvidenceRenderer);
                }
                else
                {
                    foreach (var renderer in renderers[i])
                        Paint(renderer, chosen ? Selection : (Color?)null);
                }
            }
            if (IsSection)
            {
                if (section == null)
                {
                    var casting = housing.Find("CRH380_Cast");
                    if (casting)
                    {
                        // Adapt the isolated section sleeve to the training bearing, not the world collider.
                        // Section only, once per preview. Reference bore ~109 mm, training race radius 175 mm.
                        casting.position = center;
                        casting.localScale = Vector3.Scale(casting.localScale, new Vector3(1.04f, 1.61f, 1.61f));
                    }
                    section = new BearingSection((casting ? casting : housing).GetComponent<Renderer>(),
                        renderers, center, axle, radial);
                }
                section.Show(IsTransverse);
            }
            Render();
        }

        public void ShowSectionPlane(bool transverse)
        {
            if (!IsSection || IsTransverse == transverse) return;
            IsTransverse = transverse;
            section.Show(IsTransverse);
            ResetView();
        }

        public void RotateSection(Vector2 delta)
        {
            if (!IsSection) return;
            sectionOrbit.x = Mathf.Clamp(sectionOrbit.x + delta.x * 0.38f, -55, 55);
            sectionOrbit.y = Mathf.Clamp(sectionOrbit.y - delta.y * 0.38f, -38, 38);
            AimCamera();
            Render();
        }

        public bool ProjectRollerAxis(bool actual, out Vector2 from, out Vector2 to)
        {
            from = to = default;
            if (!IsSection || camera == null) return false;
            var direction = actual ? RollerTilt(rollerSkew) * axle : axle;
            from = camera.WorldToViewportPoint(rollerCenter - direction * 0.060f);
            to = camera.WorldToViewportPoint(rollerCenter + direction * 0.060f);
            return true;
        }

        public void Focus(int part)
        {
            if (focusedPart == part) return;
            focusedPart = part;
            zoom = 1;
            AimCamera();
            Render();
        }

        void AimCamera()
        {
            if (camera == null) return;
            if (IsSection)
            {
                var direction = IsTransverse ? axle * 1.48f + Vector3.up * 0.30f + radial * 0.32f :
                    Vector3.up * 1.40f + axle * 0.30f + radial * 0.20f;
                var up = IsTransverse ? Vector3.up : -radial;
                var basis = Quaternion.LookRotation(-direction, up);
                var orbit = Quaternion.AngleAxis(sectionOrbit.x, basis * Vector3.up) *
                    Quaternion.AngleAxis(sectionOrbit.y, basis * Vector3.right);
                var aim = center + axle * 0.065f;
                camera.transform.position = aim + orbit * direction;
                camera.transform.LookAt(aim, orbit * up);
                return;
            }
            var offset = IsRollerFocused ? new Vector3(side * 1.50f, 0.43f, 0.63f) :
                new Vector3(side * 1.24f, 0.70f, 0.95f);
            var targetPoint = center;
            if (!exposed && housing.Find("CRH380_Cast"))
                targetPoint += axle * .18f + Vector3.up * .17f - Vector3.forward * Mathf.Sign(center.z) * .13f;
            camera.transform.position = targetPoint + offset;
            camera.transform.LookAt(targetPoint);
        }

        public void ChangeRoller(int direction)
        {
            if (!IsRollerFocused) return;
            rollerIndex = (rollerIndex + direction + RollerCount) % RollerCount;
            offsets[2] = Vector2.zero;
            rotation[2] = Quaternion.identity;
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
            sectionOrbit = Vector2.zero;
            if (IsSection) AimCamera();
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
                var bounds = IsRollerFocused && i == 2 ? renderers[2][rollerIndex].bounds : PartBounds(i);
                if (bounds.IntersectRay(ray, out float distance) && distance < closest)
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
            {
                for (int i = 0; i < RollerCount; i++)
                    renderers[2][i].forceRenderingOff = IsRollerFocused && i != rollerIndex;
                for (int i = 0; i < pivots.Length; i++)
                {
                    bool focus = i == focusedPart;
                    float x = i % 2 == 0 ? -0.26f : 0.26f;
                    float y = i < 2 ? 0.22f : -0.22f;
                    bool mounting=bench?.phase=="restore" && focusedPart<0;
                    bool visible=bench==null || focus || (focusedPart<0 && !bench.Has(i));
                    pivots[i].gameObject.SetActive((focusedPart < 0 || focus) && visible);
                    if(mounting)
                    {
                        pivots[i].SetPositionAndRotation(assembled[i],Quaternion.identity);
                        continue;
                    }
                    var plane = focus ? offsets[i] : offsets[i] + new Vector2(x, y);
                    var position = (focus ? center : assembled[i]) + CameraRight * plane.x + CameraUp * plane.y;
                    pivots[i].SetPositionAndRotation(position, rotation[i]);
                    if (focus && i == 2)
                        pivots[i].position += position - renderers[2][rollerIndex].bounds.center;
                }
            }
            if (camera == null) return;
            if(bench!=null && !IsSection && (bench.phase=="bolt" || bench.phase=="cover" ||
                (bench.phase=="restore" && !bench.Has(5))))
            {
                housing.gameObject.SetActive(true);
                fittings.gameObject.SetActive(true);
                bearing.gameObject.SetActive(false);
                camera.transform.position=capPoint+axle*1.5f+Vector3.up*.17f+Vector3.forward*.24f;
                camera.transform.LookAt(capPoint);
                camera.orthographicSize=.255f;
                camera.Render();
                return;
            }
            camera.orthographicSize = bench?.phase=="restore" && !IsFocused ? .266f : ViewSize;
            camera.Render();
        }

        float ViewSize
        {
            get
            {
                if (IsSection) return (IsTransverse ? 0.228f : 0.25f) / zoom;
                if (IsRollerFocused) return rollerDetailSizes[rollerIndex] / zoom;
                if (IsFocused) return detailSizes[focusedPart] / zoom;
                return (exposed ? 0.51f : 0.53f) / zoom;
            }
        }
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

        static int RollerNumber(Renderer renderer) =>
            renderer.name.StartsWith("Roller_", StringComparison.Ordinal) &&
            int.TryParse(renderer.name.Substring("Roller_".Length), out var number) ? number : int.MaxValue;

        Renderer CueRenderer(int part) => renderers[part][0];

        void ApplySurface(int part, string cue)
        {
            if (part < 0 || part >= surfaces.Length) return;
            surfaces[part][0].ApplyDamage(cue);
        }

        Quaternion RollerTilt(float degrees) => Quaternion.AngleAxis(degrees, Vector3.Cross(axle, radial));

        void SetRollerSkew(float degrees)
        {
            if (Mathf.Approximately(degrees, rollerSkew)) return;
            section?.Restore();
            rollerSkew = degrees;
            var roller = CueRenderer(2).transform;
            roller.localPosition = rollerRestPosition;
            roller.localRotation = rollerRestRotation;
            var pivot = roller.TransformPoint(roller.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            roller.RotateAround(pivot, Vector3.Cross(axle, radial), rollerSkew);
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
            DisposeBoard();
            section?.Dispose();
            foreach (var group in surfaces)
                if (group != null)
                    foreach (var surface in group) surface?.Dispose();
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
