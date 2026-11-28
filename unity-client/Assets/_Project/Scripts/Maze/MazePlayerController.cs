// 迷宫示例：第一人称行走控制（WASD + 鼠标视角）。
// 仅用于演示，依赖旧版 Input Manager（本项目 Active Input Handling = Input Manager (Old)）。

using UnityEngine;

namespace Zhixing.Maze
{
    [RequireComponent(typeof(CharacterController))]
    public class MazePlayerController : MonoBehaviour
    {
        public float moveSpeed = 4f;
        public float sprintSpeed = 6.5f;
        public float mouseSensitivity = 2.2f;
        public float gravity = -20f;
        public Transform cameraPivot;

        CharacterController cc;
        float pitch;
        float verticalVelocity;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (cameraPivot == null && Camera.main != null)
                cameraPivot = Camera.main.transform;
        }

        void Start()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void Update()
        {
            // Esc 解锁鼠标，左键重新锁定
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (Cursor.lockState == CursorLockMode.Locked && cameraPivot != null)
            {
                transform.Rotate(0f, Input.GetAxis("Mouse X") * mouseSensitivity, 0f);
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity, -85f, 85f);
                cameraPivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
            }

            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            Vector3 dir = (transform.right * h + transform.forward * v).normalized;
            float speed = Input.GetKey(KeyCode.LeftShift) ? sprintSpeed : moveSpeed;

            if (cc.isGrounded) verticalVelocity = -2f;
            verticalVelocity += gravity * Time.deltaTime;

            Vector3 motion = dir * speed;
            motion.y = verticalVelocity;
            cc.Move(motion * Time.deltaTime);
        }
    }
}
