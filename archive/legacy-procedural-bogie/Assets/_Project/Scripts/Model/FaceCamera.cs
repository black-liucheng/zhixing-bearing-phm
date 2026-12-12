// 世界空间标签面向相机：编辑器中朝向场景相机，运行时朝向主相机。
// 归属：吴宣。由 BogieBuilder 挂到编号标签上。
using UnityEngine;

namespace Zhixing.Model
{
    [ExecuteAlways]
    public class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            Camera cam = null;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                var sv = UnityEditor.SceneView.lastActiveSceneView;
                if (sv != null) cam = sv.camera;
            }
#endif
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
        }
    }
}
