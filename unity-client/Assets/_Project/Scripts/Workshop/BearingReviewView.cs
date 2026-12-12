using System;
using UnityEngine;
using UnityEngine.Rendering;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public sealed class BearingReviewView : IDisposable
    {
        static readonly Color Selection = new Color32(88, 190, 215, 255);
        static readonly Color Damage = new Color32(234, 71, 54, 255);
        readonly GameObject rig;
        readonly Transform housing;
        readonly Transform fittings;
        readonly Transform bearing;
        readonly Transform[] groups;
        readonly Vector3[] assembled;
        readonly Vector3 housingPosition;
        readonly Vector3 fittingsPosition;
        readonly Vector3 away;
        readonly Camera camera;
        readonly RenderTexture target;
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();

        public Texture Image => target;
        public Renderer EvidenceRenderer { get; private set; }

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
                // The FBX separates the reference roller from the rest of the set.
                Require(bearing, "Roller").SetParent(groups[2], true);
                Require(bearing, "Seal").gameObject.SetActive(false);
                Require(bearing, "FaultOuter").gameObject.SetActive(false);
                Require(bearing, "FaultInner").gameObject.SetActive(false);
                assembled = Array.ConvertAll(groups, part => part.position);
                housingPosition = housing.position;
                fittingsPosition = fittings.position;
                float side = Mathf.Sign(source.bodyRenderer.bounds.center.x);
                away = Vector3.right * side * 0.4f;
                var center = groups[0].GetComponent<Renderer>().bounds.center;

                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
                var cameraObject = new GameObject("Review close-up");
                cameraObject.transform.SetParent(rig.transform, false);
                camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(24, 39, 47, 255);
                camera.orthographic = true;
                camera.nearClipPlane = 0.025f;
                camera.farClipPlane = 4f;
                camera.transform.position = center + new Vector3(side * 1.45f, 0.50f, 0.70f);
                camera.transform.LookAt(center);
                target = new RenderTexture(640, 480, 24);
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
            bool exposed = coverOpen && snapshot.state != "cover_opened";
            housing.position = housingPosition + (coverOpen ? away : Vector3.zero);
            fittings.position = fittingsPosition + (coverOpen ? away : Vector3.zero);
            housing.gameObject.SetActive(!exposed);
            fittings.gameObject.SetActive(!exposed);
            bearing.gameObject.SetActive(exposed);

            Vector3 right = camera != null ? camera.transform.right : Vector3.forward;
            Vector3 up = camera != null ? camera.transform.up : Vector3.up;
            for (int i = 0; i < groups.Length; i++)
            {
                float x = i % 2 == 0 ? -0.26f : 0.26f;
                float y = i < 2 ? 0.22f : -0.22f;
                groups[i].position = assembled[i] + (exposed ? right * x + up * y : Vector3.zero);
                foreach (var renderer in groups[i].GetComponentsInChildren<Renderer>())
                    Paint(renderer, i == selected && snapshot?.Revealed != true ? Selection : (Color?)null);
            }

            EvidenceRenderer = null;
            if (snapshot?.Revealed == true)
            {
                switch (snapshot.evidence_key)
                {
                    case "outer_damage": EvidenceRenderer = groups[0].GetComponent<Renderer>(); break;
                    case "inner_damage": EvidenceRenderer = groups[1].GetComponent<Renderer>(); break;
                    case "roller_damage": EvidenceRenderer = Require(groups[2], "Roller_0").GetComponent<Renderer>(); break;
                }
                if (EvidenceRenderer != null) Paint(EvidenceRenderer, Damage);
            }
            if (camera == null) return;
            camera.orthographicSize = exposed ? 0.49f : 0.38f;
            camera.Render();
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
