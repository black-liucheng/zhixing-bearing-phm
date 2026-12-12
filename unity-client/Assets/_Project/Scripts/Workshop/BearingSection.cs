using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Zhixing.Workshop
{
    internal sealed class BearingSection : IDisposable
    {
        public static readonly Color[] Colors = {
            new Color32(140, 162, 198, 255), new Color32(87, 158, 203, 255),
            new Color32(123, 196, 182, 255), new Color32(228, 234, 237, 255),
            new Color32(209, 162, 93, 255)
        };

        readonly List<Part> parts = new List<Part>();
        readonly Material[][] palette = new Material[Colors.Length][];
        readonly Vector3 center, axle, radial;
        bool? transverse;

        public BearingSection(Renderer housing, Renderer[][] bearing, Vector3 center, Vector3 axle, Vector3 radial)
        {
            this.center = center;
            this.axle = axle;
            this.radial = radial;
            var shader = Resources.Load<Shader>("BearingSectionSurface");
            try
            {
                for (int i = 0; i < palette.Length; i++)
                    palette[i] = new[] { MaterialFor(shader, i, false), MaterialFor(shader, i, true) };
                parts.Add(new Part(housing, palette[0]));
                for (int i = 0; i < bearing.Length; i++)
                    foreach (var renderer in bearing[i])
                        parts.Add(new Part(renderer, palette[i + 1]));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Show(bool crosswise)
        {
            if (transverse == crosswise) return;
            var normal = crosswise ? axle : (Vector3.up - radial * 0.035f).normalized;
            var origin = crosswise ? center + axle * 0.055f : center;
            var plane = new Plane(normal, origin);
            foreach (var part in parts) part.Cut(plane, origin);
            transverse = crosswise;
        }

        public void Restore()
        {
            foreach (var part in parts) part.Restore();
            transverse = null;
        }

        static Material MaterialFor(Shader shader, int index, bool cap)
        {
            var material = new Material(shader) { name = cap ? "Section cut face" : "Section part" };
            material.SetColor("_Tint", Colors[index]);
            material.SetFloat("_Cap", cap ? 1 : 0);
            material.SetFloat("_Cull", (int)(cap ? CullMode.Off : CullMode.Back));
            if (index == 0)
            {
                material.SetFloat("_Opacity", cap ? 0.20f : 0.12f);
                material.SetFloat("_DepthWrite", 0);
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            return material;
        }

        public void Dispose()
        {
            Restore();
            foreach (var pair in palette)
                if (pair != null)
                    foreach (var material in pair) Object.Destroy(material);
        }

        sealed class Part
        {
            readonly Renderer renderer;
            readonly MeshFilter filter;
            readonly Mesh originalMesh;
            readonly Material[] originalMaterials, sectionMaterials;
            Mesh slice;

            public Part(Renderer renderer, Material[] sectionMaterials)
            {
                this.renderer = renderer;
                this.sectionMaterials = sectionMaterials;
                filter = renderer.GetComponent<MeshFilter>();
                originalMesh = filter.sharedMesh;
                originalMaterials = renderer.sharedMaterials;
                if (!originalMesh.isReadable)
                    throw new InvalidOperationException("剖面模型需要可读网格：" + originalMesh.name);
            }

            public void Cut(Plane plane, Vector3 origin)
            {
                Restore();
                slice = SectionMesh.Cut(originalMesh, filter.transform, plane, origin);
                filter.sharedMesh = slice;
                renderer.sharedMaterials = sectionMaterials;
            }

            public void Restore()
            {
                if (slice == null) return;
                filter.sharedMesh = originalMesh;
                renderer.sharedMaterials = originalMaterials;
                Object.Destroy(slice);
                slice = null;
            }
        }
    }
}
