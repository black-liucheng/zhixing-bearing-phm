using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Flow
{
    public sealed class MetroStationTraversal : MonoBehaviour
    {
        public InspectionDashboard dashboard;
        public Camera viewCamera;
        public GameObject stationWorld;
        public Light[] inspectionLights;
        public CharacterController player;
        public Transform avatar;
        public Transform leftArm;
        public Transform rightArm;
        public Transform leftLeg;
        public Transform rightLeg;
        public AxleBoxPart[] targets;

        const float Reach = 1.77f;
        public static readonly Vector3 SpawnPoint = new Vector3(3.16f, 0.026f, -4.62f);
        public static readonly Vector2 SpawnView = new Vector2(-25f, 11f);

        float _yaw;
        float _pitch;
        float _stride;
        float _movement;

        public bool Inspecting { get; private set; }
        internal AxleBoxPart Nearby
        {
            get
            {
                AxleBoxPart closest = null;
                float distance = Reach * Reach;
                foreach (var box in targets)
                {
                    if (!CanSeeTarget(box)) continue;
                    Vector3 point = AccessPoint(box);
                    var delta = point - player.transform.position;
                    delta.y = 0;
                    if (delta.sqrMagnitude >= distance) continue;
                    closest = box;
                    distance = delta.sqrMagnitude;
                }
                return closest;
            }
        }

        void Start() => ResetTraversal();

        internal static Vector3 AccessPoint(AxleBoxPart box)
        {
            var center = box.bodyRenderer.bounds.center;
            return center + Vector3.right * (0.96f * Mathf.Sign(center.x));
        }

        internal bool CanSeeTarget(AxleBoxPart box)
        {
            var point = AccessPoint(box);
            var position = player.transform.position;
            return position.x * Mathf.Sign(point.x) > 1.2f && Mathf.Abs(point.z - position.z) < 5.5f;
        }

        internal void SetInspecting(bool inspecting)
        {
            Inspecting = inspecting;
            stationWorld.SetActive(!inspecting);
            avatar.gameObject.SetActive(!inspecting);
            viewCamera.enabled = !inspecting;
            dashboard.modelCamera.enabled = inspecting;
            foreach (var light in inspectionLights) light.enabled = inspecting;
            RenderSettings.fog = !inspecting;
            if (dashboard.track != null) dashboard.track.SetActive(inspecting);
            if (!inspecting) PositionCamera();
        }

        internal void ResetTraversal()
        {
            player.enabled = false;
            player.transform.position = SpawnPoint;
            player.enabled = true;
            _yaw = SpawnView.x;
            _pitch = SpawnView.y;
            _movement = _stride = 0f;
            avatar.rotation = Quaternion.Euler(0f, -16f, 0f);
            PoseAvatar(0f);
            SetInspecting(false);
        }

        void Update()
        {
            if (Inspecting)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) dashboard.ReturnToStation();
                return;
            }
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return))
            {
                if (dashboard.BeginStationBriefing()) return;
            }
            if (!dashboard.StationControlsReady) return;
            if (Input.GetKeyDown(KeyCode.E) && Nearby is AxleBoxPart box)
            {
                dashboard.EnterStationTarget(box);
                return;
            }
            if (Input.GetMouseButton(1))
            {
                _yaw += Input.GetAxisRaw("Mouse X") * 3.4f;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxisRaw("Mouse Y") * 2.5f, -8f, 48f);
            }
            float x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) -
                      (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            float z = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) -
                      (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
            var motion = Quaternion.Euler(0, _yaw, 0) * Vector3.ClampMagnitude(new Vector3(x, 0, z), 1f);
            Walk(motion, Time.deltaTime);
            PositionCamera();
        }

        void Walk(Vector3 motion, float deltaTime)
        {
            var before = player.transform.position;
            player.Move(motion * (2.65f * deltaTime));
            float distance = Vector3.Distance(before, player.transform.position);
            if (motion.sqrMagnitude > 0.01f)
                avatar.rotation = Quaternion.RotateTowards(avatar.rotation,
                    Quaternion.LookRotation(motion), 660f * deltaTime);
            _stride += distance * 9.4f;
            _movement = Mathf.MoveTowards(_movement, distance > 0.001f ? 1f : 0f, 7f * deltaTime);
            PoseAvatar(Mathf.Sin(_stride) * _movement);
        }

        void PoseAvatar(float swing)
        {
            leftArm.localRotation = Quaternion.Euler(swing * 23f - 3f, 0f, -7f);
            rightArm.localRotation = Quaternion.Euler(-swing * 23f - 3f, 0f, 7f);
            leftLeg.localRotation = Quaternion.Euler(-swing * 22f, 0f, 0f);
            rightLeg.localRotation = Quaternion.Euler(swing * 22f, 0f, 0f);
        }

        void PositionCamera()
        {
            var orbit = Quaternion.Euler(_pitch, _yaw, 0f);
            var target = player.transform.position + Vector3.up * 1.22f + orbit * (Vector3.right * 0.53f);
            var back = orbit * Vector3.back;
            float distance = 3.45f;
            if (Physics.SphereCast(target, 0.19f, back, out var hit, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(0.32f, hit.distance - 0.07f);
            viewCamera.transform.SetPositionAndRotation(target + back * distance, orbit);
        }
    }
}
