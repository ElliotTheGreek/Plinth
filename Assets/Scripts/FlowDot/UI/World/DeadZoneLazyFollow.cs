using UnityEngine;

namespace FlowDot.VR.UI.World
{
    /// <summary>
    /// Comfort-tuned head follow. Recenter the panel ONLY when the user's heading
    /// has been outside <see cref="dwellAngleDegrees"/> for <see cref="dwellSeconds"/>,
    /// then ease over <see cref="reCenterSeconds"/>. Avoids 1:1 head tracking which
    /// is a known nausea trigger in VR.
    ///
    /// Disabled automatically while a paired XRGrabInteractable is held — see
    /// PanelHandle.cs which toggles `enabled = false` on grab-enter.
    /// </summary>
    public class DeadZoneLazyFollow : MonoBehaviour
    {
        [Header("Source")]
        public Transform followTarget;       // typically Camera.main
        public float distance = 0.7f;        // metres in front of head
        public float verticalBias = -0.05f;  // metres below eye level

        [Header("Dead zone")]
        public float dwellAngleDegrees = 25f;
        public float dwellSeconds = 0.8f;
        public float reCenterSeconds = 0.6f;

        Vector3 _restPos;
        Quaternion _restRot;
        float _outsideTimer;
        float _easeTimer;
        bool _easing;
        Vector3 _easeFromPos;
        Quaternion _easeFromRot;

        void Awake()
        {
            if (followTarget == null && Camera.main != null) followTarget = Camera.main.transform;
            CapturePose();
        }

        void OnEnable()
        {
            CapturePose();
            _outsideTimer = 0f;
            _easing = false;
        }

        void LateUpdate()
        {
            if (followTarget == null) return;

            var headFwd = Flatten(followTarget.forward);
            var toPanel = Flatten(transform.position - followTarget.position);
            var angle = Vector3.Angle(headFwd, toPanel);

            if (_easing)
            {
                _easeTimer += Time.deltaTime;
                var t = Mathf.Clamp01(_easeTimer / Mathf.Max(0.0001f, reCenterSeconds));
                var eased = Mathf.SmoothStep(0f, 1f, t);
                var target = ComputeRestPose(out var targetRot);
                transform.position = Vector3.Lerp(_easeFromPos, target, eased);
                transform.rotation = Quaternion.Slerp(_easeFromRot, targetRot, eased);
                if (t >= 1f) _easing = false;
                return;
            }

            if (angle > dwellAngleDegrees)
            {
                _outsideTimer += Time.deltaTime;
                if (_outsideTimer >= dwellSeconds) StartEase();
            }
            else
            {
                _outsideTimer = 0f;
            }
        }

        public void SnapToTarget()
        {
            var p = ComputeRestPose(out var r);
            transform.SetPositionAndRotation(p, r);
            _outsideTimer = 0f;
            _easing = false;
        }

        void StartEase()
        {
            _easeFromPos = transform.position;
            _easeFromRot = transform.rotation;
            _easeTimer = 0f;
            _easing = true;
            _outsideTimer = 0f;
        }

        Vector3 ComputeRestPose(out Quaternion rot)
        {
            var fwd = Flatten(followTarget.forward).normalized;
            var pos = followTarget.position + fwd * distance + Vector3.up * verticalBias;
            rot = Quaternion.LookRotation(-fwd, Vector3.up); // face the user
            return pos;
        }

        void CapturePose()
        {
            _restPos = transform.position;
            _restRot = transform.rotation;
        }

        static Vector3 Flatten(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
