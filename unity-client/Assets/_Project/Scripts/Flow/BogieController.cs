// 转向架总控：读 cases.json，按 position 绑定四个轴箱；处理选中与「运行诊断」模拟。
// 「运行诊断」= 延迟 1.2 秒后展示已加载结果（手册 2.2 第 6 步约定），不走网络、不实时推理。
// 归属：吴宣。挂在 GameRoot 上，由编辑器菜单自动配置。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zhixing.Data;
using Zhixing.Model;

namespace Zhixing.Flow
{
    public class BogieController : MonoBehaviour
    {
        [Tooltip("cases.json 读取器（编辑器菜单自动挂好，勿删）")]
        public CaseLoader loader;

        [Tooltip("「运行诊断」模拟延迟（秒），手册约定 1.2 秒")]
        public float diagnoseDelay = 1.2f;

        [SerializeField] bool loadReplayOnStart = true;

        public AxleBoxPart CurrentBox { get; private set; }
        public CaseData CurrentCase { get; private set; }
        public bool IsRunning { get; private set; }

        /// <summary>选中变化（轴箱、案例数据）。UI 面板监听这个事件刷新。</summary>
        public event Action<AxleBoxPart, CaseData> SelectionChanged;
        /// <summary>「运行诊断」完成（案例数据）。UI 面板监听这个事件展示结果。</summary>
        public event Action<CaseData> DiagnosisCompleted;

        readonly Dictionary<string, CaseData> _byPosition = new Dictionary<string, CaseData>();

        void Start()
        {
            if (loadReplayOnStart)
            {
                ApplyCases();
                SelectDefault();
            }
        }

        public void ClearReplay()
        {
            StopAllCoroutines();
            IsRunning = false;
            _byPosition.Clear();
            CurrentBox = null;
            CurrentCase = null;
            foreach (var box in GetComponentsInChildren<AxleBoxPart>(true))
            {
                box.SetSelected(false);
                box.SetLevel(null);
                box.HighlightFault(null);
            }
        }

        /// <summary>重新读 cases.json，按 position 刷新全部轴箱的颜色与故障高亮。</summary>
        [ContextMenu("重新载入 cases.json 并刷新轴箱")]
        public void ApplyCases()
        {
            if (loader == null) loader = GetComponent<CaseLoader>();
            if (loader == null)
            {
                Debug.LogError("[BogieController] 缺少 CaseLoader 组件");
                return;
            }
            var cases = loader.LoadActiveCases();
            if (cases == null) return;

            _byPosition.Clear();
            var boxByPos = new Dictionary<string, AxleBoxPart>();
            foreach (var b in GetComponentsInChildren<AxleBoxPart>(true))
            {
                if (!string.IsNullOrEmpty(b.position) && !boxByPos.ContainsKey(b.position))
                    boxByPos[b.position] = b;
            }

            foreach (var c in cases)
            {
                _byPosition[c.position] = c;
                if (boxByPos.TryGetValue(c.position, out var box))
                {
                    box.SetLevel(c.level);
                    box.HighlightFault(c.label_pred);
                }
            }
            Debug.Log("[BogieController] 已绑定 " + _byPosition.Count + " 个案例到轴箱");
        }

        /// <summary>默认选中 1L（正常案例，与网页版默认一致）；没有 1L 时选第一个案例。</summary>
        public void SelectDefault()
        {
            if (_byPosition.ContainsKey("1L")) { SelectBox("1L"); return; }
            foreach (var kv in _byPosition) { SelectBox(kv.Key); return; }
        }

        public void Select(AxleBoxPart box)
        {
            if (box == null) return;
            if (!_byPosition.TryGetValue(box.position, out var data))
            {
                Debug.LogWarning("[BogieController] 该轴箱没有对应案例：" + box.position);
                return;
            }
            if (CurrentBox != null && CurrentBox != box) CurrentBox.SetSelected(false);
            CurrentBox = box;
            CurrentCase = data;
            CurrentBox.SetSelected(true);
            SelectionChanged?.Invoke(CurrentBox, CurrentCase);
            Debug.Log("[BogieController] 选中 " + box.position + "：" + data.PredCN + "，等级 " + data.LevelCN);
        }

        public void SelectBox(string position)
        {
            foreach (var b in GetComponentsInChildren<AxleBoxPart>(true))
            {
                if (b.position == position) { Select(b); return; }
            }
            Debug.LogWarning("[BogieController] 找不到轴箱：" + position);
        }

        /// <summary>按轴箱位置查案例（UI 面板与测试公用）。</summary>
        public CaseData FindCaseByPosition(string position)
        {
            if (string.IsNullOrEmpty(position)) return null;
            _byPosition.TryGetValue(position, out var data);
            return data;
        }

        /// <summary>「运行诊断」入口：延迟 diagnoseDelay 秒后触发 DiagnosisCompleted。UI 阶段给按钮接这里。</summary>
        [ContextMenu("运行诊断（模拟）")]
        public void RunDiagnosis()
        {
            if (IsRunning) return;
            if (CurrentCase == null)
            {
                Debug.LogWarning("[BogieController] 请先选中一个轴箱再诊断");
                return;
            }
            StartCoroutine(DoDiagnosis(CurrentCase));
        }

        IEnumerator DoDiagnosis(CaseData requestedCase)
        {
            IsRunning = true;
            Debug.Log("[BogieController] 运行诊断…（" + diagnoseDelay + " 秒模拟，结果来自本地 cases.json，不联网）");
            yield return new WaitForSeconds(diagnoseDelay);
            IsRunning = false;
            DiagnosisCompleted?.Invoke(requestedCase);
            Debug.Log("[BogieController] 诊断完成：" + requestedCase.PredCN
                + "，置信度 " + requestedCase.ConfidenceText
                + "，等级 " + requestedCase.LevelCN);
        }
    }
}
