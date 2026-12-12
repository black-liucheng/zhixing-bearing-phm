// 轴箱点击/悬停入口：转发给 BogieController 统一处理。
// 归属：吴宣。与 AxleBoxPart 一起由 BogieBuilder 自动挂到每个轴箱上，无需手动配置。
using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Flow
{
    public class AxleBoxController : MonoBehaviour
    {
        AxleBoxPart _part;
        BogieController _bogie;

        void Awake()
        {
            _part = GetComponent<AxleBoxPart>();
            _bogie = GetComponentInParent<BogieController>();
        }

        void OnMouseDown()
        {
            if (_bogie == null) _bogie = GetComponentInParent<BogieController>();
            if (_bogie != null && _part != null) _bogie.Select(_part);
        }

        void OnMouseEnter() { if (_part != null) _part.SetHover(true); }
        void OnMouseExit() { if (_part != null) _part.SetHover(false); }
    }
}
