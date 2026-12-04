// 转向架局部结构 · 程序化建模
// 两根车轴、四个车轮、四个轴箱（1L/1R/2L/2R），轴箱含轴箱体、前端盖、后端盖、
// 双列圆柱滚子轴承（外圈/内圈/双列滚子/保持架/两端密封圈，BC2-0111 类地铁轴箱
// 轴承结构，依据《地铁车辆轴箱轴承异响故障分析研究》与 T/CAMET 04025—2021）、传感器块。
// 纯代码 + Unity 基础几何体，无外部资源，三台机器生成结果一致，可进 git。
// 归属：吴宣（转向架/轴箱三维建模）。单位：米。
// 坐标约定：车轴沿 X；1L/2L 在 x<0，1R/2R 在 x>0；轴 1 在 z>0（前），轴 2 在 z<0（后）；轴心高 0.5。

using TMPro;
using UnityEngine;
using Zhixing.Flow;

namespace Zhixing.Model
{
    public static class BogieBuilder
    {
        // ---------- 尺寸（米），地铁轮对常见比例的近似，仅供演示 ----------
        public const float AxleLength = 2.3f;
        public const float AxleRadius = 0.08f;
        public const float WheelRadius = 0.42f;
        public const float WheelThickness = 0.12f;
        public const float WheelLateral = 0.95f;    // 车轮中心距轴心横向距离
        public const float AxleBoxLateral = 1.30f;  // 轴箱中心横向距离
        public const float BearingLateral = 1.10f;  // 轴承（外露示意）横向距离
        public const float AxleCenterY = 0.5f;
        public const float Axle1Z = 0.95f;          // 轴 1（前）
        public const float Axle2Z = -0.95f;         // 轴 2（后）

        public static readonly string[] Positions = { "1L", "1R", "2L", "2R" };

        // ---------- 材质（懒创建；菜单生成时随场景保存，无需外部 .mat 文件） ----------
        static Material _body, _metal, _dark, _steel, _ball, _cage, _sensor, _seal, _fault, _frame;

        static Material Mat(ref Material slot, string name, Color color, float metallic, float smoothness,
            bool emission = false, Color? emissionColor = null)
        {
            if (slot != null) return slot;
            var shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit"); // 双保险，本工程走 Built-in
            var m = new Material(shader) { name = name };
            m.color = color;
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Glossiness", smoothness);
            if (emission)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emissionColor ?? Color.black);
            }
            slot = m;
            return m;
        }

        public static Material BodyMat   => Mat(ref _body,   "Bogie/Body",   new Color(0.52f, 0.55f, 0.60f), 0.10f, 0.50f, true); // 等级色走 MPB
        public static Material MetalMat  => Mat(ref _metal,  "Bogie/Metal",  new Color(0.55f, 0.57f, 0.62f), 0.80f, 0.35f);
        public static Material DarkMat   => Mat(ref _dark,   "Bogie/Dark",   new Color(0.22f, 0.23f, 0.27f), 0.40f, 0.30f);
        public static Material SteelMat  => Mat(ref _steel,  "Bogie/Steel",  new Color(0.76f, 0.79f, 0.83f), 0.90f, 0.50f);
        public static Material RollerMat => Mat(ref _ball,   "Bogie/Roller", new Color(0.85f, 0.87f, 0.90f), 1.00f, 0.60f);
        public static Material CageMat   => Mat(ref _cage,   "Bogie/Cage",   new Color(0.62f, 0.52f, 0.30f), 0.60f, 0.40f);
        public static Material SensorMat => Mat(ref _sensor, "Bogie/Sensor", new Color(0.10f, 0.16f, 0.35f), 0.30f, 0.50f);
        public static Material SealMat   => Mat(ref _seal,   "Bogie/Seal",   new Color(0.12f, 0.13f, 0.15f), 0.20f, 0.45f);
        public static Material FaultMat  => Mat(ref _fault,  "Bogie/Fault",  new Color(0.85f, 0.10f, 0.08f), 0.00f, 0.60f, true, new Color(0.9f, 0.05f, 0.05f) * 1.4f);
        public static Material FrameMat  => Mat(ref _frame,  "Bogie/Frame",  new Color(0.32f, 0.42f, 0.33f), 0.50f, 0.40f);

        // ---------- 入口 ----------
        /// <summary>在 parent 下生成完整转向架模型（BogieRoot 子物体）。labelFont 传中文字体时才生成中文轴号。</summary>
        public static GameObject Build(Transform parent, TMP_FontAsset labelFont = null)
        {
            var root = new GameObject("BogieRoot");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;

            BuildAxle(root.transform, "Axle_1", Axle1Z, labelFont);
            BuildAxle(root.transform, "Axle_2", Axle2Z, labelFont);

            foreach (var pos in Positions)
            {
                float z = pos.StartsWith("1") ? Axle1Z : Axle2Z;
                float side = pos.EndsWith("L") ? -1f : 1f;
                BuildAxleBox(root.transform, pos, side, z, labelFont);
            }

            BuildFrame(root.transform);
            return root;
        }

        // ---------- 车轴 + 车轮 ----------
        static void BuildAxle(Transform parent, string name, float z, TMP_FontAsset font)
        {
            // 空容器（无旋转）：子物体的局部坐标 = 世界坐标，避免旋转圆柱带来的方向错乱
            var axle = new GameObject(name);
            axle.transform.SetParent(parent, false);
            axle.transform.localPosition = new Vector3(0f, AxleCenterY, z);

            var shaft = CylAlongX(axle.transform, "Shaft", AxleLength, AxleRadius, MetalMat);

            foreach (var s in new[] { -1f, 1f })
                BuildWheel(axle.transform, s);

            // 中文轴号（需要中文字体才生成，否则只有四个轴箱的 ASCII 编号）
            if (font != null)
            {
                var label = new GameObject("AxleLabel");
                label.transform.SetParent(axle.transform, false);
                label.transform.localPosition = new Vector3(0f, -0.34f, 0f);
                var tmp = label.AddComponent<TextMeshPro>();
                tmp.text = name.EndsWith("1") ? "轴一" : "轴二";
                tmp.fontSize = 0.6f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.font = font;
                label.AddComponent<FaceCamera>();
            }
        }

        static void BuildWheel(Transform axle, float side)
        {
            var wheel = CylAlongX(axle, "Wheel", WheelThickness, WheelRadius, DarkMat);
            wheel.transform.localPosition = new Vector3(side * WheelLateral, 0f, 0f);
            wheel.AddComponent<WheelSpin>();
        }

        // ---------- 轴箱（含轴承与传感器） ----------
        static void BuildAxleBox(Transform parent, string pos, float side, float z, TMP_FontAsset font)
        {
            var go = new GameObject("AxleBox_" + pos);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(side * AxleBoxLateral, AxleCenterY, z);

            // 轴箱体（全模型唯一带碰撞体的点击区域）
            var housing = Box(go.transform, "Housing", new Vector3(0.30f, 0.28f, 0.34f), BodyMat);
            housing.transform.localPosition = Vector3.zero;
            housing.AddComponent<BoxCollider>();

            // 前端盖（朝外侧）
            var cap = CylAlongX(go.transform, "Cap", 0.08f, 0.13f, MetalMat);
            cap.transform.localPosition = new Vector3(side * 0.19f, 0f, 0f);

            // 后端盖（朝轮对侧，含防尘挡圈示意）
            var rearCap = CylAlongX(go.transform, "RearCap", 0.06f, 0.115f, MetalMat);
            rearCap.transform.localPosition = new Vector3(-side * 0.18f, 0f, 0f);

            // 传感器块 + 线缆（轴箱顶面，即“传感器安装位置”）
            var sensor = Box(go.transform, "Sensor", new Vector3(0.09f, 0.06f, 0.08f), SensorMat);
            sensor.transform.localPosition = new Vector3(0f, 0.17f, 0.10f);
            var wire = CylAlongY(go.transform, "Wire", 0.05f, 0.012f, DarkMat);
            wire.transform.localPosition = new Vector3(0f, 0.145f, 0.10f);

            // 轴承（朝轮对一侧外露示意）：双列圆柱滚子，BC2-0111 类结构
            var bearing = new GameObject("Bearing");
            bearing.transform.SetParent(go.transform, false);
            bearing.transform.localPosition = new Vector3(-side * (AxleBoxLateral - BearingLateral), 0f, 0f);

            var outer = CylAlongX(bearing.transform, "OuterRing", 0.17f, 0.16f, SteelMat);
            var inner = CylAlongX(bearing.transform, "InnerRing", 0.24f, 0.095f, SteelMat);

            // 双列滚子：每列 10 个，沿车轴方向两排
            var rollers = new GameObject("Rollers");
            rollers.transform.SetParent(bearing.transform, false);
            int rollerIdx = 0;
            foreach (var rowX in new[] { -0.045f, 0.045f })
            {
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI * 2f / 10f;
                    var roller = CylAlongX(rollers.transform, "Roller_" + rollerIdx++, 0.09f, 0.021f, RollerMat);
                    roller.transform.localPosition = new Vector3(rowX, Mathf.Sin(a) * 0.128f, Mathf.Cos(a) * 0.128f);
                }
            }

            // 保持架：两端架圈 + 中隔圈（三片薄圆盘，对应双列结构）
            var cageA = CylAlongX(bearing.transform, "CageA", 0.02f, 0.138f, CageMat);
            cageA.transform.localPosition = new Vector3(0f, 0f, -0.075f);
            var cageMid = CylAlongX(bearing.transform, "CageMid", 0.015f, 0.138f, CageMat);
            cageMid.transform.localPosition = Vector3.zero;
            var cageB = CylAlongX(bearing.transform, "CageB", 0.02f, 0.138f, CageMat);
            cageB.transform.localPosition = new Vector3(0f, 0f, 0.075f);

            // 密封：轴承两端橡胶密封圈
            var sealA = CylAlongX(bearing.transform, "SealA", 0.025f, 0.115f, SealMat);
            sealA.transform.localPosition = new Vector3(0f, 0f, -0.095f);
            var sealB = CylAlongX(bearing.transform, "SealB", 0.025f, 0.115f, SealMat);
            sealB.transform.localPosition = new Vector3(0f, 0f, 0.095f);

            // 故障部位标记（默认隐藏）：外圈在上、内圈在下；滚动体故障用 Roller_0 变色
            var fOuter = Sphere(bearing.transform, "FaultOuter", 0.028f, FaultMat);
            fOuter.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            fOuter.SetActive(false);
            var fInner = Sphere(bearing.transform, "FaultInner", 0.024f, FaultMat);
            fInner.transform.localPosition = new Vector3(0f, 0.095f, 0f);
            fInner.SetActive(false);

            // 编号标签（世界空间 TMP；"1L" 是 ASCII，TMP 默认字体即可显示）
            var label = new GameObject("Label");
            label.transform.SetParent(go.transform, false);
            label.transform.localPosition = new Vector3(0f, 0.80f, 0.36f);
            var tmp = label.AddComponent<TextMeshPro>();
            tmp.text = pos;
            tmp.fontSize = 0.9f;
            tmp.alignment = TextAlignmentOptions.Center;
            var f = font != null ? font : DefaultTmpFont();
            if (f != null) tmp.font = f;
            label.AddComponent<FaceCamera>();

            // 脚本挂载（AxleBoxPart 内部按需解析子物体，先后顺序安全）
            var part = go.AddComponent<AxleBoxPart>();
            part.position = pos;
            go.AddComponent<AxleBoxController>();
        }

        // ---------- 构架：两根侧梁 + 弹簧示意 + 一根横梁 ----------
        static void BuildFrame(Transform parent)
        {
            var frame = new GameObject("Frame");
            frame.transform.SetParent(parent, false);

            float beamY = AxleCenterY + 0.54f;
            foreach (var s in new[] { -1f, 1f })
            {
                var beam = Box(frame.transform, "SideBeam_" + (s < 0 ? "L" : "R"), new Vector3(0.24f, 0.14f, 2.9f), FrameMat);
                beam.transform.localPosition = new Vector3(s * AxleBoxLateral, beamY, 0f);
            }
            var cross = Box(frame.transform, "CrossBeam", new Vector3(1.6f, 0.12f, 0.22f), FrameMat);
            cross.transform.localPosition = new Vector3(0f, beamY, 0f);

            // 每个轴箱两根弹簧（示意）
            foreach (var pos in Positions)
            {
                float z = pos.StartsWith("1") ? Axle1Z : Axle2Z;
                float side = pos.EndsWith("L") ? -1f : 1f;
                foreach (var dz in new[] { -0.12f, 0.12f })
                {
                    var spring = CylAlongY(frame.transform, "Spring_" + pos + (dz < 0 ? "F" : "R"), 0.24f, 0.045f, DarkMat);
                    spring.transform.localPosition = new Vector3(side * AxleBoxLateral, 0.78f, z + dz);
                }
            }
        }

        // ---------- 基础几何体工具 ----------
        static void StripCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            if (Application.isPlaying) Object.Destroy(col);
            else Object.DestroyImmediate(col);
        }

        static GameObject Primitive(Transform parent, string name, PrimitiveType type, Material mat,
            Vector3 scale, Vector3 pos, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            StripCollider(go);
            return go;
        }

        static GameObject CylAlongX(Transform parent, string name, float length, float radius, Material mat)
            => Primitive(parent, name, PrimitiveType.Cylinder, mat, new Vector3(length / 2f, radius, radius), Vector3.zero, Quaternion.Euler(0f, 0f, 90f));

        static GameObject CylAlongY(Transform parent, string name, float length, float radius, Material mat)
            => Primitive(parent, name, PrimitiveType.Cylinder, mat, new Vector3(radius, length / 2f, radius), Vector3.zero, Quaternion.identity);

        static GameObject Box(Transform parent, string name, Vector3 size, Material mat)
            => Primitive(parent, name, PrimitiveType.Cube, mat, size, Vector3.zero, Quaternion.identity);

        static GameObject Sphere(Transform parent, string name, float radius, Material mat)
            => Primitive(parent, name, PrimitiveType.Sphere, mat, Vector3.one * (radius * 2f), Vector3.zero, Quaternion.identity);

        static TMP_FontAsset DefaultTmpFont()
        {
            try { return TMP_Settings.defaultFontAsset; }
            catch { return null; }
        }
    }
}
