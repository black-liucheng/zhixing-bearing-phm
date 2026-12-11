using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    [RequireComponent(typeof(CharacterController))]
    public class InspectionPlayer : MonoBehaviour
    {
        CharacterController motor;
        Camera eye;
        float pitch;
        float fallSpeed;
        public float Sensitivity { get; set; } = 2.2f;
        public Camera Eye => eye;

        void Awake()
        {
            motor = GetComponent<CharacterController>();
            motor.height = 1.74f;
            motor.center = Vector3.up * 0.89f;
            motor.radius = 0.30f;
            motor.stepOffset = 0.18f;
            motor.minMoveDistance = 0f;
            gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");

            var head = new GameObject("Inspection Camera");
            head.transform.SetParent(transform, false);
            head.transform.localPosition = Vector3.up * 1.58f;
            head.tag = "MainCamera";
            eye = head.AddComponent<Camera>();
            eye.nearClipPlane = 0.04f;
            eye.fieldOfView = 65f;
            eye.eventMask = 0; // The station handles selection with one centre ray.
            head.AddComponent<AudioListener>();
        }

        public void Spawn(Vector3 spawn, Vector3 initialTarget)
        {
            motor.enabled = false;
            var angles = Quaternion.LookRotation(initialTarget - spawn - eye.transform.localPosition).eulerAngles;
            transform.SetPositionAndRotation(spawn, Quaternion.Euler(0, angles.y, 0));
            pitch = Mathf.DeltaAngle(0, angles.x);
            eye.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            fallSpeed = 0;
            motor.enabled = true;
        }

        public void Walk(Vector2 axes, Vector2 look, float dt)
        {
            transform.Rotate(0, look.x * Sensitivity, 0);
            pitch = Mathf.Clamp(pitch - look.y * Sensitivity, -80f, 80f);
            eye.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            var planar = transform.TransformDirection(Vector3.ClampMagnitude(new Vector3(axes.x, 0, axes.y), 1f));
            fallSpeed = motor.isGrounded ? -2f : Mathf.Max(fallSpeed - 18f * dt, -15f);
            motor.Move((2.6f * planar + fallSpeed * Vector3.up) * dt);
        }

        public AxleBoxPart Aim()
        {
            var ray = new Ray(eye.transform.position, eye.transform.forward);
            if (!Physics.Raycast(ray, out var hit, 2.25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
                return null;
            var target = hit.collider.GetComponent<AxleBoxInteractable>();
            return target != null ? target.Part : null;
        }
    }
}
