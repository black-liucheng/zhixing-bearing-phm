// 120km/h 速度级 B 型地铁拖车转向架 · 复杂轴箱轴承程序化建模
// 结构蓝本：机械帝国《120km速度级B型地铁拖车转向架》文件清单 + free3d《Bogie》
// （1435mm 标准轨距、轴箱轴承滚子、盘形制动 + 踏面制动）+ 沐风图纸《机车驱动
// 轮对》（轮对 + 轮轴 + 齿轮 + 轴箱轴承压装结构：详细车轮含轮箍/轮盘/轮毂/减重孔、
// 20 齿传动齿轮与开式齿轮箱、车轮与齿轮压装挡肩）+ 文献
// 《地铁车辆轴箱轴承异响故障分析研究》（BC2-0111 类双列圆柱滚子轴承）、
// T/CAMET 04025—2021《城市轨道交通 滚动轴承 地铁车辆轴箱轴承》。
// 轴箱为工程级细节建模：
//   轴箱体：箱体 + 四角筋板 + 12 螺栓凸台 + 注油嘴 + 传感器安装座；
//   前端盖/后端盖：盖盘 + 中心凸台 + 中心孔 + 各 6 颗端盖螺栓；
//   轴承：分段式外圈壳（16 片）+ 三处外圈挡边 + 双内圈带挡边 + 双列 20 滚子
//         + 冲压保持架（两端圈/中圈 + 20 根兜孔隔条）+ 两端迷宫式双级密封；
//   防尘挡圈 ×2、车轴轴颈台阶、振动传感器 + 温度传感器；
//   转臂式定位（转臂 + 橡胶节点）+ 双圈弹簧一系悬挂。
// 参数（B 型地铁）：轴重 14 t、轮径 840 mm、轴距 2200 mm、轨距 1435 mm。
// 纯代码 + Unity 基础几何体，无外部资源，可进 git。归属：吴宣。单位：米。
// 坐标约定：车轴沿 X；1L/2L 在 x<0，1R/2R 在 x>0；轴 1 在 z>0（前），轴 2 在 z<0（后）；轴心高 0.5。

using TMPro;
using UnityEngine;
using Zhixing.Flow;

namespace Zhixing.Model
{
    public static class BogieBuilder
    {
        // ---------- 尺寸（米），B 型地铁拖车转向架近似比例 ----------
        public const float AxleLength = 2.05f;
        public const float AxleRadius = 0.075f;
        public const float JournalRadius = 0.095f;   // 轴颈半径（轴承安装位）
        public const float JournalLength = 0.32f;
        public const float WheelRadius = 0.42f;
        public const float WheelThickness = 0.135f;
        public const float WheelLateral = 0.72f;
        public const float AxleBoxLateral = 0.98f;
        public const float BearingLateral = 0.80f;
        public const float AxleCenterY = 0.5f;
        public const float Axle1Z = 1.10f;
        public const float Axle2Z = -1.10f;

        public static readonly string[] Positions = { "1L", "1R", "2L", "2R" };

        // ---------- 材质（懒创建） ----------
        static Material _body, _metal, _dark, _steel, _ball, _cage, _sensor, _seal, _fault, _frame;

        static Material Mat(ref Material slot, string name, Color color, float metallic, float smoothness,
            bool emission = false, Color? emissionColor = null)
        {
            if (slot != null) return slot;
            var shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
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

        // ---------- 车轴（含轴颈台阶）+ 车轮 ----------
        static void BuildAxle(Transform parent, string name, float z, TMP_FontAsset font)
        {
            var axle = new GameObject(name);
            axle.transform.SetParent(parent, false);
            axle.transform.localPosition = new Vector3(0f, AxleCenterY, z);

            var shaft = CylAlongX(axle.transform, "Shaft", AxleLength, AxleRadius, MetalMat);

            // 轴颈（轴承安装位，比轴身粗）
            foreach (var s in new[] { -1f, 1f })
            {
                var journal = CylAlongX(axle.transform, s < 0 ? "Journal_L" : "Journal_R", JournalLength, JournalRadius, SteelMat);
                journal.transform.localPosition = new Vector3(s * BearingLateral, 0f, 0f);
            }

            // 压装台阶：车轮压装位挡肩 + 齿轮压装位挡肩（驱动轮对压装结构）
            foreach (var s in new[] { -1f, 1f })
            {
                var seat = CylAlongX(axle.transform, s < 0 ? "WheelSeat_L" : "WheelSeat_R", 0.02f, 0.11f, SteelMat);
                seat.transform.localPosition = new Vector3(s * 0.66f, 0f, 0f);
            }
            var gearSeatA = CylAlongX(axle.transform, "GearSeat_A", 0.02f, 0.11f, SteelMat);
            gearSeatA.transform.localPosition = new Vector3(-0.31f, 0f, 0f);
            var gearSeatB = CylAlongX(axle.transform, "GearSeat_B", 0.02f, 0.11f, SteelMat);
            gearSeatB.transform.localPosition = new Vector3(-0.25f, 0f, 0f);

            foreach (var s in new[] { -1f, 1f })
                BuildWheel(axle.transform, s);

            // 传动齿轮 + 齿轮箱（机车驱动轮对特征：齿轮与轮轴压装）
            BuildGear(axle.transform);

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

        // 详细车轮：轮箍（分段圆环壳）+ 轮盘 + 轮毂 + 6 个减重孔示意
        static void BuildWheel(Transform axle, float side)
        {
            var wheel = new GameObject("Wheel");
            wheel.transform.SetParent(axle, false);
            wheel.transform.localPosition = new Vector3(side * WheelLateral, 0f, 0f);
            wheel.AddComponent<WheelSpin>();

            RingShell(wheel.transform, "WheelTire", 16, WheelRadius, 0.05f, WheelThickness, DarkMat);

            var disc = CylAlongX(wheel.transform, "WheelDisc", 0.02f, 0.36f, MetalMat);
            disc.transform.localPosition = new Vector3(-side * 0.055f, 0f, 0f);

            var hub = CylAlongX(wheel.transform, "WheelHub", 0.10f, 0.16f, SteelMat);
            hub.transform.localPosition = Vector3.zero;

            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f;
                var hole = CylAlongX(wheel.transform, "WheelHole_" + i, 0.025f, 0.06f, DarkMat);
                hole.transform.localPosition = new Vector3(-side * 0.055f, Mathf.Sin(a) * 0.26f, Mathf.Cos(a) * 0.26f);
            }
        }

        // 传动齿轮（20 齿，与轮轴压装）+ 开式齿轮箱
        static void BuildGear(Transform axle)
        {
            var gear = new GameObject("Gear");
            gear.transform.SetParent(axle, false);
            gear.transform.localPosition = new Vector3(-0.28f, 0f, 0f);

            var body = CylAlongX(gear.transform, "GearBody", 0.06f, 0.30f, SteelMat);
            var hub = CylAlongX(gear.transform, "GearHub", 0.09f, 0.10f, MetalMat);

            for (int i = 0; i < 20; i++)
            {
                float a = i * Mathf.PI * 2f / 20f;
                var tooth = Box(gear.transform, "GearTeeth_" + i, new Vector3(0.06f, 0.045f, 0.040f), SteelMat);
                tooth.transform.localPosition = new Vector3(0f, Mathf.Sin(a) * 0.325f, Mathf.Cos(a) * 0.325f);
                tooth.transform.localRotation = Quaternion.Euler(a * Mathf.Rad2Deg, 0f, 0f);
            }

            // 开式齿轮箱：顶板 + 两侧板 + 端板（前侧开口可见齿轮）
            var top = Box(gear.transform, "GearCaseTop", new Vector3(0.30f, 0.05f, 0.55f), MetalMat);
            top.transform.localPosition = new Vector3(0f, 0.52f, 0f);
            var sideA = Box(gear.transform, "GearCaseSideA", new Vector3(0.03f, 0.50f, 0.55f), MetalMat);
            sideA.transform.localPosition = new Vector3(-0.14f, 0f, 0f);
            var sideB = Box(gear.transform, "GearCaseSideB", new Vector3(0.03f, 0.50f, 0.55f), MetalMat);
            sideB.transform.localPosition = new Vector3(0.14f, 0f, 0f);
            var end = Box(gear.transform, "GearCaseEnd", new Vector3(0.30f, 0.50f, 0.04f), MetalMat);
            end.transform.localPosition = new Vector3(0f, 0f, -0.28f);
        }

        // ---------- 复杂轴箱（工程级细节） ----------
        static void BuildAxleBox(Transform parent, string pos, float side, float z, TMP_FontAsset font)
        {
            var go = new GameObject("AxleBox_" + pos);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(side * AxleBoxLateral, AxleCenterY, z);

            BuildHousing(go.transform, side);
            BuildBearing(go.transform, side);
            BuildSwingArmAndSprings(go.transform, pos, side, z);
            BuildSensors(go.transform);
            BuildLabel(go.transform, pos, font);

            var part = go.AddComponent<AxleBoxPart>();
            part.position = pos;
            go.AddComponent<AxleBoxController>();
        }

        // 轴箱体：箱体 + 四角筋板 + 12 螺栓凸台 + 注油嘴 + 传感器安装座
        static void BuildHousing(Transform box, float side)
        {
            var housing = Box(box, "Housing", new Vector3(0.34f, 0.30f, 0.40f), BodyMat);
            housing.AddComponent<BoxCollider>();

            // 四角竖向筋板
            foreach (var sx in new[] { -1f, 1f })
                foreach (var sz in new[] { -1f, 1f })
                {
                    var rib = Box(box, "HousingRib_" + (sx < 0 ? "L" : "R") + (sz < 0 ? "R" : "F"),
                        new Vector3(0.10f, 0.30f, 0.035f), MetalMat);
                    rib.transform.localPosition = new Vector3(sx * 0.10f, 0f, sz * 0.215f);
                }

            // 端盖螺栓凸台（前后端面各 6 个，与端盖螺栓圈同半径）
            BossCircle(box.transform, "Boss_F", 6, 0.10f, 0.158f);
            BossCircle(box.transform, "Boss_R", 6, 0.10f, -0.158f);

            // 注油嘴（顶部）
            var nipple = CylAlongY(box.transform, "GreaseNipple", 0.05f, 0.014f, SteelMat);
            nipple.transform.localPosition = new Vector3(0f, 0.175f, 0.14f);
            var nippleHead = Sphere(box.transform, "GreaseNippleHead", 0.018f, SteelMat);
            nippleHead.transform.localPosition = new Vector3(0f, 0.205f, 0.14f);

            // 传感器安装座（顶部后侧）
            var mount = Box(box.transform, "SensorMount", new Vector3(0.14f, 0.03f, 0.14f), MetalMat);
            mount.transform.localPosition = new Vector3(0f, 0.165f, -0.12f);

            // 前端盖：盖盘 + 中心凸台 + 中心孔 + 6 颗螺栓
            var capDisc = CylAlongX(box.transform, "CapDisc", 0.035f, 0.13f, MetalMat);
            capDisc.transform.localPosition = new Vector3(side * 0.21f, 0f, 0f);
            var capHub = CylAlongX(box.transform, "CapHub", 0.05f, 0.07f, MetalMat);
            capHub.transform.localPosition = new Vector3(side * 0.235f, 0f, 0f);
            var capBore = CylAlongX(box.transform, "CapBore", 0.02f, 0.05f, DarkMat);
            capBore.transform.localPosition = new Vector3(side * 0.256f, 0f, 0f);
            BoltCircle(box.transform, "Bolt_F", 6, 0.10f, side * 0.232f);

            // 后端盖：盖盘 + 中心凸台 + 中心孔 + 6 颗螺栓
            var rearDisc = CylAlongX(box.transform, "RearCapDisc", 0.03f, 0.115f, MetalMat);
            rearDisc.transform.localPosition = new Vector3(-side * 0.195f, 0f, 0f);
            var rearHub = CylAlongX(box.transform, "RearCapHub", 0.04f, 0.06f, MetalMat);
            rearHub.transform.localPosition = new Vector3(-side * 0.225f, 0f, 0f);
            var rearBore = CylAlongX(box.transform, "RearCapBore", 0.02f, 0.045f, DarkMat);
            rearBore.transform.localPosition = new Vector3(-side * 0.246f, 0f, 0f);
            BoltCircle(box.transform, "Bolt_R", 6, 0.09f, -side * 0.212f);

            // 防尘挡圈（车轴上、轴箱两端面处）
            foreach (var s in new[] { -1f, 1f })
            {
                var dust = CylAlongX(box.transform, s < 0 ? "DustRing_L" : "DustRing_R", 0.014f, 0.085f, DarkMat);
                dust.transform.localPosition = new Vector3(s * 0.172f, 0f, 0f);
            }
        }

        // 双列圆柱滚子轴承（工程级）：分段外圈壳 + 挡边 + 双内圈 + 滚子 + 冲压保持架 + 迷宫密封
        static void BuildBearing(Transform box, float side)
        {
            var bearing = new GameObject("Bearing");
            bearing.transform.SetParent(box, false);
            bearing.transform.localPosition = new Vector3(-side * (AxleBoxLateral - BearingLateral), 0f, 0f);

            // 外圈：16 片分段壳（内部可见滚子）+ 三处挡边（两端 + 中部）
            RingShell(bearing.transform, "OuterSeg", 16, 0.155f, 0.02f, 0.20f, SteelMat);
            var ribA = CylAlongX(bearing.transform, "OuterRib_A", 0.018f, 0.168f, SteelMat);
            ribA.transform.localPosition = new Vector3(-0.105f, 0f, 0f);
            var ribMid = CylAlongX(bearing.transform, "OuterRib_Mid", 0.016f, 0.168f, SteelMat);
            ribMid.transform.localPosition = Vector3.zero;
            var ribB = CylAlongX(bearing.transform, "OuterRib_B", 0.018f, 0.168f, SteelMat);
            ribB.transform.localPosition = new Vector3(0.105f, 0f, 0f);

            // 双内圈（两段）+ 内侧挡边
            var innerA = CylAlongX(bearing.transform, "InnerRing_A", 0.082f, 0.093f, SteelMat);
            innerA.transform.localPosition = new Vector3(-0.048f, 0f, 0f);
            var innerRibA = CylAlongX(bearing.transform, "InnerRib_A", 0.014f, 0.116f, SteelMat);
            innerRibA.transform.localPosition = new Vector3(-0.093f, 0f, 0f);
            var innerB = CylAlongX(bearing.transform, "InnerRing_B", 0.082f, 0.093f, SteelMat);
            innerB.transform.localPosition = new Vector3(0.048f, 0f, 0f);
            var innerRibB = CylAlongX(bearing.transform, "InnerRib_B", 0.014f, 0.116f, SteelMat);
            innerRibB.transform.localPosition = new Vector3(0.093f, 0f, 0f);

            // 双列滚子：每列 10 个
            var rollers = new GameObject("Rollers");
            rollers.transform.SetParent(bearing.transform, false);
            int rollerIdx = 0;
            foreach (var rowX in new[] { -0.045f, 0.045f })
            {
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI * 2f / 10f;
                    var roller = CylAlongX(rollers.transform, "Roller_" + rollerIdx++, 0.075f, 0.020f, RollerMat);
                    roller.transform.localPosition = new Vector3(rowX, Mathf.Sin(a) * 0.128f, Mathf.Cos(a) * 0.128f);
                }
            }

            // 冲压保持架：两端圈 + 中圈 + 每列 10 根兜孔隔条
            var cageA = CylAlongX(bearing.transform, "CageA", 0.012f, 0.135f, CageMat);
            cageA.transform.localPosition = new Vector3(-0.088f, 0f, 0f);
            var cageMid = CylAlongX(bearing.transform, "CageMid", 0.012f, 0.135f, CageMat);
            cageMid.transform.localPosition = Vector3.zero;
            var cageB = CylAlongX(bearing.transform, "CageB", 0.012f, 0.135f, CageMat);
            cageB.transform.localPosition = new Vector3(0.088f, 0f, 0f);
            int barIdx = 0;
            foreach (var rowX in new[] { -0.045f, 0.045f })
            {
                for (int i = 0; i < 10; i++)
                {
                    float a = (i + 0.5f) * Mathf.PI * 2f / 10f; // 与滚子错开半格
                    var bar = Box(bearing.transform, "CageBar_" + barIdx++, new Vector3(0.075f, 0.012f, 0.018f), CageMat);
                    bar.transform.localPosition = new Vector3(rowX, Mathf.Sin(a) * 0.140f, Mathf.Cos(a) * 0.140f);
                    bar.transform.localRotation = Quaternion.Euler(a * Mathf.Rad2Deg, 0f, 0f);
                }
            }

            // 迷宫式双级密封（两端：外级大圈 + 内级小圈，错台布置）
            var sealA = CylAlongX(bearing.transform, "SealA", 0.014f, 0.118f, SealMat);
            sealA.transform.localPosition = new Vector3(-0.125f, 0f, 0f);
            var sealA2 = CylAlongX(bearing.transform, "SealA2", 0.010f, 0.102f, SealMat);
            sealA2.transform.localPosition = new Vector3(-0.112f, 0f, 0f);
            var sealB = CylAlongX(bearing.transform, "SealB", 0.014f, 0.118f, SealMat);
            sealB.transform.localPosition = new Vector3(0.125f, 0f, 0f);
            var sealB2 = CylAlongX(bearing.transform, "SealB2", 0.010f, 0.102f, SealMat);
            sealB2.transform.localPosition = new Vector3(0.112f, 0f, 0f);

            // 故障部位标记（默认隐藏）
            var fOuter = Sphere(bearing.transform, "FaultOuter", 0.028f, FaultMat);
            fOuter.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            fOuter.SetActive(false);
            var fInner = Sphere(bearing.transform, "FaultInner", 0.024f, FaultMat);
            fInner.transform.localPosition = new Vector3(0f, 0.095f, 0f);
            fInner.SetActive(false);
        }

        // 转臂式定位 + 弹簧安装座 + 双圈弹簧
        static void BuildSwingArmAndSprings(Transform box, string pos, float side, float z)
        {
            float dir = z > 0f ? 1f : -1f;
            var arm = Box(box, "SwingArm", new Vector3(0.10f, 0.09f, 0.55f), MetalMat);
            arm.transform.localPosition = new Vector3(0f, -0.02f, -dir * 0.30f);
            var joint = CylAlongY(box, "ArmJoint", 0.12f, 0.05f, SealMat);
            joint.transform.localPosition = new Vector3(0f, 0.10f, -dir * 0.575f);

            var seat = Box(box, "SpringSeat", new Vector3(0.18f, 0.04f, 0.20f), MetalMat);
            seat.transform.localPosition = new Vector3(0f, 0.16f, 0f);

            var springOut = CylAlongY(box, "Spring_" + pos + "_Outer", 0.30f, 0.055f, DarkMat);
            springOut.transform.localPosition = new Vector3(0f, 0.33f, 0f);
            var springIn = CylAlongY(box, "Spring_" + pos + "_Inner", 0.30f, 0.032f, SteelMat);
            springIn.transform.localPosition = new Vector3(0f, 0.33f, 0f);
        }

        // 传感器组：振动传感器 + 支架 + 线缆 + 温度传感器
        static void BuildSensors(Transform box)
        {
            var bracket = Box(box, "SensorBracket", new Vector3(0.12f, 0.015f, 0.09f), MetalMat);
            bracket.transform.localPosition = new Vector3(0f, 0.185f, -0.12f);
            var sensor = Box(box, "Sensor", new Vector3(0.08f, 0.05f, 0.07f), SensorMat);
            sensor.transform.localPosition = new Vector3(0f, 0.215f, -0.12f);
            var wire = CylAlongY(box, "Wire", 0.08f, 0.012f, DarkMat);
            wire.transform.localPosition = new Vector3(0f, 0.255f, -0.12f);
            var temp = CylAlongY(box, "TempSensor", 0.035f, 0.02f, SensorMat);
            temp.transform.localPosition = new Vector3(0.05f, 0.19f, -0.16f);
        }

        static void BuildLabel(Transform box, string pos, TMP_FontAsset font)
        {
            var label = new GameObject("Label");
            label.transform.SetParent(box, false);
            label.transform.localPosition = new Vector3(0f, 0.82f, 0.42f);
            var tmp = label.AddComponent<TextMeshPro>();
            tmp.text = pos;
            tmp.fontSize = 0.9f;
            tmp.alignment = TextAlignmentOptions.Center;
            var f = font != null ? font : DefaultTmpFont();
            if (f != null) tmp.font = f;
            label.AddComponent<FaceCamera>();
        }

        // ---------- 构架：两根侧梁 + 两根端梁 + 牵引横梁 + 牵引拉杆 + 抗侧滚扭杆 ----------
        static void BuildFrame(Transform parent)
        {
            var frame = new GameObject("Frame");
            frame.transform.SetParent(parent, false);

            float beamY = AxleCenterY + 0.62f;

            foreach (var s in new[] { -1f, 1f })
            {
                var beam = Box(frame.transform, "SideBeam_" + (s < 0 ? "L" : "R"), new Vector3(0.22f, 0.16f, 3.4f), FrameMat);
                beam.transform.localPosition = new Vector3(s * AxleBoxLateral, beamY, 0f);
            }

            var endF = Box(frame.transform, "EndBeam_F", new Vector3(1.98f, 0.14f, 0.20f), FrameMat);
            endF.transform.localPosition = new Vector3(0f, beamY, 1.06f);
            var endR = Box(frame.transform, "EndBeam_R", new Vector3(1.98f, 0.14f, 0.20f), FrameMat);
            endR.transform.localPosition = new Vector3(0f, beamY, -1.06f);

            var tracBeam = Box(frame.transform, "TractionBeam", new Vector3(1.98f, 0.14f, 0.22f), FrameMat);
            tracBeam.transform.localPosition = new Vector3(0f, beamY - 0.06f, 0f);

            var draw = Box(frame.transform, "DrawBar", new Vector3(0.14f, 0.12f, 0.95f), DarkMat);
            draw.transform.localPosition = new Vector3(0f, beamY - 0.24f, 0.58f);
            var mount = Box(frame.transform, "DrawBarMount", new Vector3(0.34f, 0.10f, 0.16f), MetalMat);
            mount.transform.localPosition = new Vector3(0f, beamY - 0.30f, 0.12f);

            var antiRoll = CylAlongX(frame.transform, "AntiRoll", 1.7f, 0.022f, SteelMat);
            antiRoll.transform.localPosition = new Vector3(0f, AxleCenterY + 0.36f, 0.50f);
            foreach (var s in new[] { -1f, 1f })
            {
                var armBox = Box(frame.transform, "AntiRollArm_" + (s < 0 ? "L" : "R"), new Vector3(0.05f, 0.26f, 0.06f), MetalMat);
                armBox.transform.localPosition = new Vector3(s * 0.85f, AxleCenterY + 0.30f, 0.50f);
            }

            BuildBrakes(frame.transform);
        }

        // ---------- 制动系统：盘形制动（轴装制动盘+夹钳单元）+ 踏面制动单元 ----------
        // 依据 free3d《Bogie》模型（1435mm 轨距，含 axle bearing、disk brakes 与 wheel brakes）
        static void BuildBrakes(Transform frame)
        {
            var brakes = new GameObject("BrakeSystem");
            brakes.transform.SetParent(frame, false);

            // 盘形制动：每根车轴 2 个制动盘（车轮内侧）+ 夹钳单元
            foreach (var z in new[] { Axle1Z, Axle2Z })
            {
                foreach (var s in new[] { -1f, 1f })
                {
                    string tag = (z > 0 ? "1" : "2") + (s < 0 ? "L" : "R");

                    // 制动盘（轴装）+ 轮毂
                    var disc = CylAlongX(brakes.transform, "BrakeDisc_" + tag, 0.035f, 0.30f, DarkMat);
                    disc.transform.localPosition = new Vector3(s * 0.42f, AxleCenterY, z);
                    var hub = CylAlongX(brakes.transform, "BrakeDiscHub_" + tag, 0.06f, 0.09f, SteelMat);
                    hub.transform.localPosition = new Vector3(s * 0.42f, AxleCenterY, z);

                    // 夹钳单元：钳体 + 两块闸片 + 安装吊架（挂在侧梁下方）
                    var caliper = Box(brakes.transform, "Caliper_" + tag, new Vector3(0.10f, 0.22f, 0.14f), MetalMat);
                    caliper.transform.localPosition = new Vector3(s * 0.42f, AxleCenterY + 0.36f, z);
                    var padA = Box(brakes.transform, "CaliperPad_" + tag + "A", new Vector3(0.02f, 0.10f, 0.12f), SealMat);
                    padA.transform.localPosition = new Vector3(s * 0.42f, AxleCenterY + 0.245f, z);
                    var padB = Box(brakes.transform, "CaliperPad_" + tag + "B", new Vector3(0.02f, 0.10f, 0.12f), SealMat);
                    padB.transform.localPosition = new Vector3(s * 0.42f, AxleCenterY + 0.475f, z);
                    var bracket = Box(brakes.transform, "CaliperBracket_" + tag, new Vector3(0.04f, 0.16f, 0.06f), FrameMat);
                    bracket.transform.localPosition = new Vector3(s * 0.42f, AxleCenterY + 0.62f, z);
                }
            }

            // 踏面制动单元：每轮 1 套（闸瓦 + 吊杆 + 制动缸），挂在侧梁上
            foreach (var z in new[] { Axle1Z, Axle2Z })
            {
                foreach (var s in new[] { -1f, 1f })
                {
                    string tag = (z > 0 ? "1" : "2") + (s < 0 ? "L" : "R");
                    float x = s * WheelLateral;

                    var shoe = Box(brakes.transform, "TreadShoe_" + tag, new Vector3(0.10f, 0.06f, 0.16f), DarkMat);
                    shoe.transform.localPosition = new Vector3(x, AxleCenterY + WheelRadius - 0.02f, z);
                    var hanger = Box(brakes.transform, "TreadHanger_" + tag, new Vector3(0.03f, 0.22f, 0.05f), MetalMat);
                    hanger.transform.localPosition = new Vector3(x, AxleCenterY + WheelRadius + 0.10f, z);
                    var cyl = CylAlongZ(brakes.transform, "TreadCyl_" + tag, 0.26f, 0.045f, SensorMat);
                    cyl.transform.localPosition = new Vector3(x, AxleCenterY + 0.62f, z);
                }
            }
        }

        // ---------- 几何工具 ----------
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

        static GameObject CylAlongZ(Transform parent, string name, float length, float radius, Material mat)
            => Primitive(parent, name, PrimitiveType.Cylinder, mat, new Vector3(radius, length / 2f, radius), Vector3.zero, Quaternion.Euler(90f, 0f, 0f));

        static GameObject Box(Transform parent, string name, Vector3 size, Material mat)
            => Primitive(parent, name, PrimitiveType.Cube, mat, size, Vector3.zero, Quaternion.identity);

        static GameObject Sphere(Transform parent, string name, float radius, Material mat)
            => Primitive(parent, name, PrimitiveType.Sphere, mat, Vector3.one * (radius * 2f), Vector3.zero, Quaternion.identity);

        /// <summary>分段圆环壳：segments 片平板围成一圈（内部中空，可看到滚子）。</summary>
        static void RingShell(Transform parent, string prefix, int segments, float radius, float thickness, float length, Material mat)
        {
            float step = Mathf.PI * 2f / segments;
            float tanSize = 2f * radius * Mathf.Tan(step / 2f) * 1.02f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * step;
                var seg = Box(parent, prefix + "_" + i, new Vector3(length, thickness, tanSize), mat);
                seg.transform.localPosition = new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius);
                seg.transform.localRotation = Quaternion.Euler(a * Mathf.Rad2Deg, 0f, 0f);
            }
        }

        /// <summary>端盖螺栓圈：count 颗螺栓头，均布在半径 radius 的圆上（x 为轴向位置）。</summary>
        static void BoltCircle(Transform parent, string prefix, int count, float radius, float x)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var head = CylAlongX(parent, prefix + "_" + i, 0.02f, 0.016f, SteelMat);
                head.transform.localPosition = new Vector3(x, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius);
            }
        }

        /// <summary>轴箱体螺栓凸台圈。</summary>
        static void BossCircle(Transform parent, string prefix, int count, float radius, float x)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var boss = CylAlongX(parent, prefix + "_" + i, 0.025f, 0.045f, MetalMat);
                boss.transform.localPosition = new Vector3(x, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius);
            }
        }

        static TMP_FontAsset DefaultTmpFont()
        {
            try { return TMP_Settings.defaultFontAsset; }
            catch { return null; }
        }
    }
}
