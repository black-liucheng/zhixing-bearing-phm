// 迷宫示例：终点触发器。玩家碰到终点后变色、计时停止，按 R 重开当前场景。

using UnityEngine;
using UnityEngine.SceneManagement;

namespace Zhixing.Maze
{
    public class MazeGoal : MonoBehaviour
    {
        public Color reachedColor = new Color(0.35f, 1f, 0.5f);
        public float rotateSpeed = 60f;

        bool reached;
        float elapsed;
        Renderer rend;
        GUIStyle style;
        GUIStyle winStyle;

        void Awake()
        {
            rend = GetComponent<Renderer>();
        }

        void Update()
        {
            if (!reached)
            {
                elapsed += Time.deltaTime;
                transform.Rotate(0f, rotateSpeed * Time.deltaTime, 0f);
            }

            if (reached && Input.GetKeyDown(KeyCode.R))
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        void OnTriggerEnter(Collider other)
        {
            if (reached || other.GetComponent<MazePlayerController>() == null) return;

            reached = true;
            if (rend != null && rend.material != null)
                rend.material.color = reachedColor;

            Debug.Log(string.Format("[Maze] 到达终点，用时 {0:F1} 秒", elapsed));
        }

        void OnGUI()
        {
            if (style == null)
            {
                Font font = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei", "SimHei", "Arial" }, 20);
                style = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = false };
                winStyle = new GUIStyle(style) { fontSize = 26 };
                if (font != null)
                {
                    style.font = font;
                    winStyle.font = font;
                }
            }

            if (!reached)
            {
                style.normal.textColor = new Color(1f, 1f, 1f, 0.92f);
                GUI.Label(new Rect(16f, 14f, 900f, 30f),
                    string.Format("走到绿色方块即通关    用时 {0:F1}s", elapsed), style);
                GUI.Label(new Rect(16f, 40f, 900f, 30f),
                    "WASD 移动 · 鼠标转向 · Shift 加速 · Esc 解锁鼠标", style);
            }
            else
            {
                winStyle.normal.textColor = new Color(0.45f, 1f, 0.6f);
                GUI.Label(new Rect(16f, 14f, 900f, 40f),
                    string.Format("通关！用时 {0:F1} 秒", elapsed), winStyle);
                style.normal.textColor = new Color(1f, 1f, 1f, 0.92f);
                GUI.Label(new Rect(16f, 52f, 900f, 30f), "按 R 重新开始", style);
            }
        }
    }
}
