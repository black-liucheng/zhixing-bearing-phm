// 120km/h 速度级 B 型地铁拖车转向架 · 程序化建模
// 结构蓝本：机械帝国《120km速度级B型地铁拖车转向架 sw14 可编辑》模型文件清单
// （新轴箱左/右前、转臂式轴箱弹簧安装座一系/二系、双圈弹簧、轮对装配、
//   牵引拉杆/牵引座、抗侧滚扭杆、构架/新构架、制动等 49 个零件），
// 并结合文献《地铁车辆轴箱轴承异响故障分析研究》（BC2-0111 类双列圆柱滚子
// 轴承）与 T/CAMET 04025—2021 结构类型。
// 结构：两根车轴、四个车轮、四个转臂式轴箱（轴箱体/前后端盖/双列滚子轴承
// 含密封与保持架/转臂+橡胶节点/双圈弹簧/传感器块）、B 型构架（侧梁/端梁/
// 牵引横梁/牵引拉杆/抗侧滚扭杆）。
// 参数（B 型地铁）：轴重 14 t、车轮直径 840 mm、轴距 2200 mm、轨距 1435 mm。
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
        // ---------- 尺寸（米），B 型地铁拖车转向架近似比例，仅供演示 ----------
        public const float AxleLength = 2.05f;       // 车轴全长（轴颈外端距）
        public const float AxleRadius = 0.075f;      // 轴身半径 ~75 mm
        public const float WheelRadius = 0.42f;      // 车轮半径（840 mm 轮径）
        public const float WheelThickness = 0.135f;  // 轮宽 ~135 mm
        public const float WheelLateral = 0.72f;     // 车轮踏面中心横向距离（1435 轨距）
        public const float AxleBoxLateral = 0.98f;   // 轴箱中心横向距离
        public const float BearingLateral = 0.80f;   // 轴承（外露示意）横向距离
        public const float AxleCenterY = 0.5f;
        public const float Axle1Z = 1.10f;           // 轴 1（前），轴距 2200 mm
        public const float Axle2Z = -1.10f;          // 轴 2（后）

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
        /// <summary>在 parent 下生成完整 B 型地铁拖车转向架模型（BogieRoot 子物体）。labelFont 传中文字体时才生成中文轴号。</summary>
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

        // ---------- 转臂式轴箱（含双列滚子轴承、转臂定位、双圈弹簧、传感器） ----------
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

            // 转臂式定位：转臂沿纵向伸向转向架中心，末端为橡胶节点（连接构架）
            float dir = z > 0f ? 1f : -1f; // 朝转向架中心方向
            var arm = Box(go.transform, "SwingArm", new Vector3(0.10f, 0.09f, 0.55f), MetalMat);
            arm.transform.localPosition = new Vector3(0f, -0.02f, -dir * 0.30f);
            var joint = CylAlongY(go.transform, "ArmJoint", 0.12f, 0.05f, SealMat);
            joint.transform.localPosition = new Vector3(0f, 0.10f, -dir * 0.575f);

            // 弹簧安装座（转臂式轴箱弹簧安装座）
            var seat = Box(go.transform, "SpringSeat", new Vector3(0.18f, 0.04f, 0.20f), MetalMat);
            seat.transform.localPosition = new Vector3(0f, 0.16f, 0f);

            // 一系悬挂双圈弹簧（外圈 + 内圈，连接轴箱与构架侧梁）
            var springOut = CylAlongY(go.transform, "Spring_" + pos + "_Outer", 0.30f, 0.055f, DarkMat);
            springOut.transform.localPosition = new Vector3(0f, 0.33f, 0f);
            var springIn = CylAlongY(go.transform, "Spring_" + pos + "_Inner", 0.30f, 0.032f, SteelMat);
            springIn.transform.localPosition = new Vector3(0f, 0.33f, 0f);

            // 编号标签（世界空间 TMP；"1L" 是 ASCII，TMP 默认字体即可显示）
            var label = new GameObject("Label");
            label.transform.SetParent(go.transform, false);
            label.transform.localPosition = new Vector3(0f, 0.82f, 0.42f);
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

        // ---------- 构架：两根侧梁 + 两根端梁 + 牵引横梁 + 牵引拉杆 + 抗侧滚扭杆 ----------
        static void BuildFrame(Transform parent)
        {
            var frame = new GameObject("Frame");
            frame.transform.SetParent(parent, false);

            float beamY = AxleCenterY + 0.62f; // 侧梁/端梁高度（一系弹簧上方）

            // 侧梁（贯穿两轴箱上方，双圈弹簧的安装基座）
            foreach (var s in new[] { -1f, 1f })
            {
                var beam = Box(frame.transform, "SideBeam_" + (s < 0 ? "L" : "R"), new Vector3(0.22f, 0.16f, 3.4f), FrameMat);
                beam.transform.localPosition = new Vector3(s * AxleBoxLateral, beamY, 0f);
            }

            // 端梁（构架两端，连接两侧梁端部）
            var endF = Box(frame.transform, "EndBeam_F", new Vector3(1.98f, 0.14f, 0.20f), FrameMat);
            endF.transform.localPosition = new Vector3(0f, beamY, 1.06f);
            var endR = Box(frame.transform, "EndBeam_R", new Vector3(1.98f, 0.14f, 0.20f), FrameMat);
            endR.transform.localPosition = new Vector3(0f, beamY, -1.06f);

            // 牵引横梁（转向架中部，安装牵引拉杆）
            var tracBeam = Box(frame.transform, "TractionBeam", new Vector3(1.98f, 0.14f, 0.22f), FrameMat);
            tracBeam.transform.localPosition = new Vector3(0f, beamY - 0.06f, 0f);

            // 牵引拉杆（拖车转向架与车体的牵引连接，向车体外侧延伸示意）
            var draw = Box(frame.transform, "DrawBar", new Vector3(0.14f, 0.12f, 0.95f), DarkMat);
            draw.transform.localPosition = new Vector3(0f, beamY - 0.24f, 0.58f);
            var mount = Box(frame.transform, "DrawBarMount", new Vector3(0.34f, 0.10f, 0.16f), MetalMat);
            mount.transform.localPosition = new Vector3(0f, beamY - 0.30f, 0.12f);

            // 抗侧滚扭杆（横跨两侧的细杆 + 两根扭臂）
            var antiRoll = CylAlongX(frame.transform, "AntiRoll", 1.7f, 0.022f, SteelMat);
            antiRoll.transform.localPosition = new Vector3(0f, AxleCenterY + 0.36f, 0.50f);
            foreach (var s in new[] { -1f, 1f })
            {
                var armBox = Box(frame.transform, "AntiRollArm_" + (s < 0 ? "L" : "R"), new Vector3(0.05f, 0.26f, 0.06f), MetalMat);
                armBox.transform.localPosition = new Vector3(s * 0.85f, AxleCenterY + 0.30f, 0.50f);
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
