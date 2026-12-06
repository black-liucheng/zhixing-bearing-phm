// 单个轴箱的状态控制：等级颜色（LevelPalette 同源四色）、故障部位高亮、悬停/选中反馈。
// 颜色只改 MPB（MaterialPropertyBlock），不生成材质实例。
// 归属：吴宣。由 BogieBuilder 自动挂到每个轴箱根物体，无需手动配置。
using UnityEngine;
using Zhixing.UI;

namespace Zhixing.Model
{
    public class AxleBoxPart : MonoBehaviour
    {
        [Tooltip("轴箱位置：1L / 1R / 2L / 2R，与 cases.json 的 position 一致")]
        public string position = "";

        [Tooltip("等级颜色作用对象（默认取子物体 Housing 的 Renderer）")]
        public Renderer bodyRenderer;

        Renderer _roller0;
        Material _rollerNormal, _faultMat;
        Transform _faultOuter, _faultInner;
        MaterialPropertyBlock _mpb;
        bool _resolved;
        bool _hover, _selected;
        internal bool SuppressFaultMarkers { get; set; }
        string _level = "", _fault = "";

        void ResolveRefs()
        {
            if (_resolved) return;
            if (bodyRenderer == null)
            {
                var t = transform.Find("Housing");
                bodyRenderer = t != null ? t.GetComponent<Renderer>() : GetComponentInChildren<Renderer>();
            }
            _faultOuter = transform.Find("Bearing/FaultOuter");
            _faultInner = transform.Find("Bearing/FaultInner");
            if (_faultOuter != null)
            {
                var r = _faultOuter.GetComponent<Renderer>();
                if (r != null) _faultMat = r.sharedMaterial;
            }
            var r0 = transform.Find("Bearing/Rollers/Roller_0");
            if (r0 != null)
            {
                _roller0 = r0.GetComponent<Renderer>();
                if (_roller0 != null) _rollerNormal = _roller0.sharedMaterial;
            }
            _mpb = new MaterialPropertyBlock();
            _resolved = true;
        }

        /// <summary>按预警等级给轴箱体上色：normal / attention / warning / severe，其余灰色（LevelPalette 约定）。</summary>
        public void SetLevel(string level)
        {
            _level = level ?? "";
            Apply();
        }

        /// <summary>按故障类别高亮轴承部位：inner 内圈 / outer 外圈 / ball 滚动体（第 0 号滚子变红），其余清除。</summary>
        public void HighlightFault(string label)
        {
            _fault = label ?? "";
            ResolveRefs();
            if (_faultOuter != null) _faultOuter.gameObject.SetActive(!SuppressFaultMarkers && _fault == "outer");
            if (_faultInner != null) _faultInner.gameObject.SetActive(!SuppressFaultMarkers && _fault == "inner");
            if (_roller0 != null && _faultMat != null && _rollerNormal != null)
                _roller0.sharedMaterial = !SuppressFaultMarkers && _fault == "ball" ? _faultMat : _rollerNormal;
        }

        public void SetHover(bool on) { _hover = on; Apply(); }
        public void SetSelected(bool on) { _selected = on; Apply(); }

        void Apply()
        {
            ResolveRefs();
            if (bodyRenderer == null || _mpb == null) return;
            bodyRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor("_Color", LevelPalette.Of(_level));
            Color e = Color.black;
            if (_hover) e = new Color(0.30f, 0.35f, 0.45f);
            if (_selected) e = new Color(0.45f, 0.52f, 0.68f);
            _mpb.SetColor("_EmissionColor", e);
            bodyRenderer.SetPropertyBlock(_mpb);
        }
    }
}
