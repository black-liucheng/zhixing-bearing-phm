// 轴箱模型行为自检（编辑器内运行，不打进 exe）。
// 2026-12-04 修复：补 using UnityEditor.SceneManagement；ExitedPlayMode → ExitingPlayMode。
// 验证程序化建模的结构、坐标、碰撞体、等级四色映射、故障高亮与 cases.json 数据绑定。
// 两种用法：
//   1) 菜单：智行/轴箱模型/运行行为自检（结果看 Console）
//   2) 命令行：-batchmode -executeMethod BogieModelSelfCheck.RunBatch（失败时以退出码 1 结束）
// 归属：吴宣。测试读真实 StreamingAssets/cases.json，不写死案例数据，不改任何资产。
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Zhixing.Data;
using Zhixing.Flow;
using Zhixing.Model;
using Zhixing.UI;

public static class BogieModelSelfCheck
{
    static int _fail;
    static int _total;

    static void Check(bool ok, string what)
    {
        _total++;
        if (ok) Debug.Log("[自检] PASS " + what);
        else { _fail++; Debug.LogError("[自检] FAIL " + what); }
    }

    static int CountDeep(Transform root, string prefix)
    {
        int n = 0;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith(prefix)) n++;
        return n;
    }

    [MenuItem("智行/轴箱模型/运行行为自检", false, 5)]
    public static void RunFromMenu()
    {
        bool ok = RunAllChecks();
        EditorUtility.DisplayDialog("行为自检", ok
            ? "全部通过（" + _total + " 项）。Console 里可看明细。"
            : "有 " + _fail + " 项失败，看 Console 红色条目。", "好");
    }

    /// <summary>批处理入口：失败时以退出码 1 结束。</summary>
    public static void RunBatch()
    {
        if (!RunAllChecks()) EditorApplication.Exit(1);
    }

    // ---------- Play 冒烟：无头进 Play，验证「能进 Play」+ 总控初始化 + 车轮转动 ----------
    static int _playFrames;
    static Quaternion _wheelRot0;
    static bool _playFailed;
    static string _playFailReason;

    /// <summary>批处理入口：无头进 Play 冒烟（-executeMethod BogieModelSelfCheck.RunPlaySmokeBatch）。</summary>
    public static void RunPlaySmokeBatch()
    {
        EditorApplication.delayCall += EnterPlaySmoke;
    }

    static void EnterPlaySmoke()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Main.unity");
        _playFrames = 0;
        _playFailed = false;
        _playFailReason = "";
        EditorApplication.playModeStateChanged += OnPlaySmokeState;
        EditorApplication.EnterPlaymode();
    }

    static void OnPlaySmokeState(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            _playFrames = 0;
            var wheel = GameObject.Find("GameRoot/BogieRoot/Axle_1/Wheel");
            _wheelRot0 = wheel != null ? wheel.transform.rotation : Quaternion.identity;
            if (wheel == null)
            {
                _playFailed = true;
                _playFailReason = "找不到车轮 GameRoot/BogieRoot/Axle_1/Wheel";
            }
            EditorApplication.update += OnPlaySmokeUpdate;
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            EditorApplication.playModeStateChanged -= OnPlaySmokeState;
            Debug.Log(_playFailed
                ? "[自检] Play 冒烟失败：" + _playFailReason
                : "[自检] Play 冒烟通过：能进 Play，总控初始化、默认选中、车轮转动均正常");
            EditorApplication.Exit(_playFailed ? 1 : 0);
        }
    }

    static void OnPlaySmokeUpdate()
    {
        _playFrames++;
        if (_playFrames < 10) return;
        EditorApplication.update -= OnPlaySmokeUpdate;

        if (!_playFailed)
        {
            var root = GameObject.Find("GameRoot");
            if (root == null) { _playFailed = true; _playFailReason = "场景里没有 GameRoot"; }
            else
            {
                var bogie = root.GetComponent<BogieController>();
                if (bogie == null) { _playFailed = true; _playFailReason = "GameRoot 缺 BogieController"; }
                else if (bogie.CurrentCase == null) { _playFailed = true; _playFailReason = "Start 后 CurrentCase 为空（cases.json 没绑定）"; }
                else if (bogie.CurrentBox == null || bogie.CurrentBox.position != "1L") { _playFailed = true; _playFailReason = "默认选中不是 1L"; }

                var parts = Object.FindObjectsOfType<AxleBoxPart>();
                if (parts.Length != 4) { _playFailed = true; _playFailReason = "Play 中轴箱数量 " + parts.Length + " ≠ 4"; }

                var wheel = GameObject.Find("GameRoot/BogieRoot/Axle_1/Wheel");
                if (wheel != null && Quaternion.Angle(_wheelRot0, wheel.transform.rotation) < 1f)
                {
                    _playFailed = true;
                    _playFailReason = "车轮 10 帧内没有转动（WheelSpin 未生效）";
                }
            }
        }
        EditorApplication.ExitPlaymode();
    }

    public static bool RunAllChecks()
    {
        _fail = 0;
        _total = 0;

        var rootGo = new GameObject("SelfCheckRoot");
        try
        {
            CheckModelStructure(BogieBuilder.Build(rootGo.transform).transform);
            CheckDataBinding();
        }
        catch (System.Exception e)
        {
            _fail++;
            Debug.LogError("[自检] 异常终止：" + e);
        }
        finally
        {
            Object.DestroyImmediate(rootGo);
        }

        Debug.Log(_fail == 0
            ? "[自检] 全部通过（" + _total + " 项）"
            : "[自检] 失败 " + _fail + " / " + _total + " 项");
        return _fail == 0;
    }

    static void CheckModelStructure(Transform root)
    {
        Check(root.childCount == 7, "结构：BogieRoot 下 2 轴 + 4 轴箱 + 1 构架");
        Check(CountDeep(root, "Axle_") == 2, "结构：2 根车轴");
        Check(root.GetComponentsInChildren<WheelSpin>(true).Length == 4, "结构：4 个车轮（含 WheelSpin）");
        Check(CountDeep(root, "WheelTire_") == 64, "结构：4 车轮 × 16 片轮箍");
        Check(CountDeep(root, "WheelDisc") == 4, "结构：4 轮盘");
        Check(CountDeep(root, "WheelHub") == 4, "结构：4 轮毂");
        Check(CountDeep(root, "WheelHole_") == 24, "结构：4 车轮 × 6 减重孔");
        Check(CountDeep(root, "GearBody") == 2, "结构：2 传动齿轮体");
        Check(CountDeep(root, "GearTeeth_") == 40, "结构：2 齿轮 × 20 齿");
        Check(CountDeep(root, "GearHub") == 2, "结构：2 齿轮毂");
        Check(CountDeep(root, "GearCase") == 8, "结构：2 齿轮箱 × 4 板");
        Check(CountDeep(root, "WheelSeat_") == 4, "结构：4 车轮压装挡肩");
        Check(CountDeep(root, "GearSeat_") == 4, "结构：4 齿轮压装挡肩");
        Check(CountDeep(root, "AxleBox_") == 4, "结构：4 个轴箱");
        Check(CountDeep(root, "Spring_") == 8, "结构：4 轴箱 × 双圈弹簧（8 柱）");
        Check(CountDeep(root, "Roller_") == 80, "结构：4 轴承 × 20 滚子（双列）");
        Check(CountDeep(root, "OuterSeg_") == 64, "结构：4 轴承 × 16 片外圈壳");
        Check(CountDeep(root, "OuterRib_") == 12, "结构：4 轴承 × 3 处外圈挡边");
        Check(CountDeep(root, "InnerRing_") == 8, "结构：4 轴承 × 双内圈");
        Check(CountDeep(root, "InnerRib_") == 8, "结构：4 轴承 × 2 处内圈挡边");
        Check(CountDeep(root, "CageBar_") == 80, "结构：4 轴承 × 20 兜孔隔条");
        Check(CountDeep(root, "CageMid") == 4, "结构：4 轴承 × 保持架中圈");
        Check(CountDeep(root, "Seal") == 16, "结构：4 轴承 × 迷宫双级密封（4 盘）");
        Check(CountDeep(root, "Bolt_") == 48, "结构：8 端盖 × 6 螺栓");
        Check(CountDeep(root, "Boss_") == 48, "结构：4 轴箱 × 12 螺栓凸台");
        Check(CountDeep(root, "HousingRib_") == 16, "结构：4 轴箱 × 4 角筋板");
        Check(CountDeep(root, "DustRing_") == 8, "结构：4 轴箱 × 2 防尘挡圈");
        Check(CountDeep(root, "GreaseNipple") == 8, "结构：4 轴箱 × 注油嘴（嘴+头）");
        Check(CountDeep(root, "TempSensor") == 4, "结构：4 轴箱 × 温度传感器");
        Check(CountDeep(root, "Journal_") == 4, "结构：2 轴 × 2 轴颈台阶");
        Check(CountDeep(root, "SwingArm") == 4, "结构：4 转臂（转臂式轴箱定位）");
        Check(CountDeep(root, "ArmJoint") == 4, "结构：4 橡胶节点");
        Check(CountDeep(root, "EndBeam_") == 2, "结构：2 端梁");
        Check(CountDeep(root, "TractionBeam") == 1, "结构：1 牵引横梁");
        Check(CountDeep(root, "DrawBar") == 2, "结构：牵引拉杆与安装座");
        Check(CountDeep(root, "AntiRoll") == 3, "结构：抗侧滚扭杆与两根扭臂");
        Check(CountDeep(root, "BrakeDisc") == 8, "结构：4 制动盘 + 4 轮毂（盘形制动）");
        Check(CountDeep(root, "Caliper") == 16, "结构：4 夹钳（钳体+双闸片+吊架）");
        Check(CountDeep(root, "Tread") == 12, "结构：4 踏面制动单元（闸瓦+吊杆+制动缸）");

        foreach (var pos in BogieBuilder.Positions)
            Check(root.Find("AxleBox_" + pos) != null, "结构：存在轴箱 " + pos);

        var b1L = root.Find("AxleBox_1L");
        var b2R = root.Find("AxleBox_2R");
        if (b1L != null)
            Check(Mathf.Abs(b1L.localPosition.x + BogieBuilder.AxleBoxLateral) < 0.001f
                && Mathf.Abs(b1L.localPosition.z - BogieBuilder.Axle1Z) < 0.001f, "坐标：1L 在左前（-0.98, +1.10）");
        if (b2R != null)
            Check(Mathf.Abs(b2R.localPosition.x - BogieBuilder.AxleBoxLateral) < 0.001f
                && Mathf.Abs(b2R.localPosition.z - BogieBuilder.Axle2Z) < 0.001f, "坐标：2R 在右后（+0.98, -1.10）");

        var cols = root.GetComponentsInChildren<Collider>(true);
        Check(cols.Length == 4, "碰撞体：只有 4 个（每个轴箱体一个）");
        int boxCol = 0;
        foreach (var c in cols)
            if (c is BoxCollider && c.transform.name == "Housing") boxCol++;
        Check(boxCol == 4, "碰撞体：全部是轴箱体自身的 BoxCollider");

        foreach (var pos in BogieBuilder.Positions)
        {
            var box = root.Find("AxleBox_" + pos);
            if (box == null) continue;
            var part = box.GetComponent<AxleBoxPart>();
            var ctrl = box.GetComponent<AxleBoxController>();
            Check(part != null && ctrl != null, "组件：" + pos + " 挂有 AxleBoxPart 与 AxleBoxController");
            if (part != null) Check(part.position == pos, "组件：" + pos + " 的 position 字段正确");
            var label = box.Find("Label");
            Check(label != null && label.GetComponent<TMPro.TextMeshPro>() != null
                && label.GetComponent<TMPro.TextMeshPro>().text == pos, "标签：" + pos + " 编号正确");
        }
        var spins = root.Find("Axle_1") != null ? root.Find("Axle_1").GetComponentsInChildren<WheelSpin>(true) : null;
        Check(spins != null && spins.Length == 2, "车轮：轴 1 两个轮子都有 WheelSpin");
    }

    static void CheckDataBinding()
    {
        var root = new GameObject("SelfCheckGameRoot");
        try
        {
            var loader = root.AddComponent<CaseLoader>();
            var bogie = root.AddComponent<BogieController>();
            BogieBuilder.Build(root.transform);
            bogie.ApplyCases();

            foreach (var pos in BogieBuilder.Positions)
            {
                var part = root.transform.Find("BogieRoot/AxleBox_" + pos).GetComponent<AxleBoxPart>();
                var caseData = bogie.FindCaseByPosition(pos);
                if (part == null || caseData == null)
                {
                    Check(false, "数据绑定：" + pos + " 有案例");
                    continue;
                }
                var housing = part.transform.Find("Housing").GetComponent<Renderer>();
                var mpb = new MaterialPropertyBlock();
                housing.GetPropertyBlock(mpb);
                Color c = mpb.GetColor("_Color");
                Color want = LevelPalette.Of(caseData.level);
                Check(Mathf.Abs(want.r - c.r) < 0.001f && Mathf.Abs(want.g - c.g) < 0.001f && Mathf.Abs(want.b - c.b) < 0.001f,
                    "颜色：" + pos + " = " + caseData.level + "（" + caseData.LevelCN + "）");
                CheckFault(part, caseData.label_pred);
            }

            var scenario = loader.Load()?.scenario;
            if (scenario != null)
            {
                foreach (var binding in scenario.bindings)
                    Check(bogie.FindCaseByPosition(binding.position)?.case_id == binding.case_id,
                        "场次绑定：" + binding.position + " = " + binding.case_id);
            }

            var sample = root.transform.Find("BogieRoot/AxleBox_1R").GetComponent<AxleBoxPart>();
            foreach (string label in new[] { "ball", "inner", "outer", "normal" })
            {
                sample.HighlightFault(label);
                CheckFault(sample, label);
            }

            bogie.SelectDefault();
            Check(bogie.CurrentBox != null && bogie.CurrentBox.position == "1L", "默认选中：1L");
            Check(bogie.CurrentCase == bogie.FindCaseByPosition("1L") && bogie.CurrentCase != null,
                "默认案例：场次的 1L");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    static void CheckFault(AxleBoxPart part, string expected)
    {
        var outer = part.transform.Find("Bearing/FaultOuter");
        var inner = part.transform.Find("Bearing/FaultInner");
        var roller = part.transform.Find("Bearing/Rollers/Roller_0")?.GetComponent<Renderer>();
        bool ok = outer != null && inner != null && roller != null
            && outer.gameObject.activeSelf == (expected == "outer")
            && inner.gameObject.activeSelf == (expected == "inner")
            && (roller.sharedMaterial == BogieBuilder.FaultMat) == (expected == "ball");
        Check(ok, "故障标记：" + part.position + "（" + expected + "）");
    }
}
