// AI 复核面板：挂在右侧诊断面板上，一个按钮 + 两段文本。
// 归属：吴宣。放置：Assets/_Project/Scripts/UI/ 或 Scripts/AI/。
//
// 接线（Inspector）：
//   assistant      → 场景里挂了 BearingAiAssistant 的物体
//   requestButton  → 「AI 复核」按钮
//   badgeText      → 小字标签（AI 辅助 / 离线）
//   bodyText       → 结果正文（TMP，需中文字体）
//   statusText     → 状态行（可选）
//
// HUD 切换案例时调用 ShowCase(caseData)，本脚本不自己去读 JSON。

using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zhixing.Data;

namespace Zhixing.AI
{
    public class AiNarrativePanel : MonoBehaviour
    {
        public BearingAiAssistant assistant;
        public Button requestButton;
        public TMP_Text badgeText;
        public TMP_Text bodyText;
        public TMP_Text statusText;

        [Tooltip("打字机速度，字/秒；设 0 表示直接显示全文")]
        public float charsPerSecond = 45f;

        private CaseData _current;
        private Coroutine _reveal;

        private void OnEnable()
        {
            if (assistant != null)
            {
                assistant.OnVerdict += HandleVerdict;
                assistant.OnStatus += HandleStatus;
            }
            if (requestButton != null)
            {
                requestButton.onClick.AddListener(RequestCurrent);
                requestButton.interactable = true;
            }
        }

        private void OnDisable()
        {
            if (assistant != null)
            {
                assistant.OnVerdict -= HandleVerdict;
                assistant.OnStatus -= HandleStatus;
            }
            if (requestButton != null) requestButton.onClick.RemoveListener(RequestCurrent);
            StopReveal();
        }

        /// <summary>HUD 每次切换案例都要调这个。</summary>
        public void ShowCase(CaseData data)
        {
            _current = data;
            StopReveal();

            if (badgeText != null) badgeText.text = "AI 辅助 · 不替代主判定";
            if (statusText != null) statusText.text = "";
            if (bodyText != null)
            {
                bodyText.text = "点「AI 复核」，让 DeepSeek 依据当前特征值给一段解读。";
                bodyText.maxVisibleCharacters = int.MaxValue;
            }
        }

        public void RequestCurrent()
        {
            if (assistant == null)
            {
                SetStatus("没有挂 BearingAiAssistant");
                return;
            }
            if (_current == null)
            {
                SetStatus("先选一个案例");
                return;
            }
            assistant.Request(_current);
        }

        private void HandleVerdict(AiVerdict v)
        {
            if (v == null || bodyText == null) return;

            if (badgeText != null)
            {
                badgeText.text = v.online ? "AI 复核 · 不替代主判定" : "离线解读 · 预生成文本";
            }

            StringBuilder sb = new StringBuilder();

            if (v.online)
            {
                string labelCN = string.IsNullOrEmpty(v.label) ? "—" : LabelCN.Of(v.label);
                sb.Append("AI 复核：").Append(labelCN);
                if (v.confidence > 0.001f)
                {
                    sb.Append("（").Append(Percent(v.confidence)).Append("）");
                }
                if (!v.agrees && _current != null)
                {
                    sb.Append("　≠ 主判定「").Append(LabelCN.Of(_current.label_pred)).Append("」");
                }
            }
            else
            {
                sb.Append("AI 解读（离线）");
            }

            if (!string.IsNullOrEmpty(v.evidence)) sb.Append("\n").Append(v.evidence);
            if (!string.IsNullOrEmpty(v.advice)) sb.Append("\n建议：").Append(v.advice);
            if (!string.IsNullOrEmpty(v.caution)) sb.Append("\n").Append(v.caution);
            if (!string.IsNullOrEmpty(v.error)) sb.Append("\n（").Append(v.error).Append("）");

            StopReveal();
            _reveal = StartCoroutine(Reveal(sb.ToString()));
        }

        private void HandleStatus(string s)
        {
            SetStatus(s);
            if (requestButton != null && assistant != null)
            {
                requestButton.interactable = !assistant.IsBusy;
            }
        }

        private void SetStatus(string s)
        {
            if (statusText != null) statusText.text = s;
        }

        private IEnumerator Reveal(string full)
        {
            bodyText.text = full;
            bodyText.maxVisibleCharacters = 0;

            if (charsPerSecond <= 0f)
            {
                bodyText.maxVisibleCharacters = int.MaxValue;
                _reveal = null;
                yield break;
            }

            int total = full.Length;
            float shown = 0f;
            while (shown < total)
            {
                shown += charsPerSecond * Time.deltaTime;
                int n = (int)shown;
                bodyText.maxVisibleCharacters = n;
                yield return null;
            }

            bodyText.maxVisibleCharacters = int.MaxValue;
            _reveal = null;
        }

        private void StopReveal()
        {
            if (_reveal != null)
            {
                StopCoroutine(_reveal);
                _reveal = null;
            }
            if (bodyText != null) bodyText.maxVisibleCharacters = int.MaxValue;
        }

        private static string Percent(float v)
        {
            int p = (int)(v * 100f + 0.5f);
            return p + "%";
        }
    }
}
