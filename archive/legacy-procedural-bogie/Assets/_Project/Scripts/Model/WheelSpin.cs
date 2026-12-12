// 车轮慢速转动（仅演示观感，与诊断逻辑无关）。
// 归属：吴宣。由 BogieBuilder 挂到每个车轮上。
using UnityEngine;

namespace Zhixing.Model
{
    public class WheelSpin : MonoBehaviour
    {
        [Tooltip("每分钟转数")]
        public float rpm = 20f;

        void Update()
        {
            transform.Rotate(0f, rpm * 6f * Time.deltaTime, 0f, Space.Self);
        }
    }
}
