using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaveLabCamera : MonoBehaviour
    {
        public enum ViewMode
        {
            Overview,
            Shoreline,
            Side,
            Overhead,
            FollowCrest,
            Chase
        }

        [SerializeField] private Camera targetCamera;
        [SerializeField] private ViewMode view = ViewMode.FollowCrest;
        [SerializeField] private Vector3 lookAt = new Vector3(0f, 0f, 16f);
        [SerializeField] private Transform followTarget;

        private Vector3 _crestPosition;
        private Vector2 _crestDirection = Vector2.up;
        private float _crestRadius;
        private bool _hasCrest;
        private RiderPose _followPose = RiderPose.Prone;

        public Camera Camera => targetCamera;

        public ViewMode View => view;

        public void Bind(Camera camera)
        {
            targetCamera = camera;
        }

        public void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponent<Camera>();
            }
            ApplyView();
        }

        public void LateUpdate()
        {
            ApplyView();
        }

        public void SetView(ViewMode value)
        {
            view = value;
            ApplyView();
        }

        /// <summary>Feed the strongest-lip anchor each frame; FollowCrest parks
        /// the camera in the pocket looking back into the curl. The target is
        /// sticky — between waves the camera holds the last real lip instead of
        /// snapping to a fallback framing.</summary>
        public void SetCrestTarget(Vector3 position, Vector2 direction, float radius, float curl)
        {
            if (curl < 0.3f || radius < 0.3f)
            {
                return;
            }

            _crestPosition = position;
            _crestDirection = direction.sqrMagnitude > 1e-6f ? direction.normalized : _crestDirection;
            _crestRadius = radius;
            _hasCrest = true;
        }

        public void SetFollowTarget(Transform target)
        {
            followTarget = target;
            if (target == null)
            {
                _followPose = RiderPose.Prone;
            }
        }

        /// <summary>Feed the rider's current pose each frame so Follow Wave can
        /// tell "sitting, turning to catch a set" from "committed and riding"
        /// without the camera reaching into surfer internals itself.</summary>
        public void SetFollowPose(RiderPose pose)
        {
            _followPose = pose;
        }

        private void ApplyView()
        {
            if (targetCamera == null)
            {
                return;
            }

            // Follow Wave and Chase both resolve to the same adaptive follow
            // camera whenever a surfer exists: sitting and turning to catch a
            // set keeps the wave visible at the frame's edge to gauge it,
            // anything past that (paddling for it, popped up, riding) is a
            // strict follow with no wave framing to distract from riding.
            if (followTarget != null && (view == ViewMode.Chase || view == ViewMode.FollowCrest))
            {
                if (_followPose == RiderPose.Sitting)
                {
                    ApplyFollowGaugeView();
                }
                else
                {
                    ApplyChaseView();
                }
                return;
            }

            if (view == ViewMode.FollowCrest && _hasCrest)
            {
                ApplyCrestView();
                return;
            }

            // Framed for the 60×120 m pool (break zone z ≈ +12..+48).
            var position = view switch
            {
                ViewMode.Shoreline => new Vector3(0f, 4.5f, 52f),
                ViewMode.Side => new Vector3(-38f, 8f, 16f),
                ViewMode.Overhead => new Vector3(0f, 55f, 16f),
                ViewMode.FollowCrest => new Vector3(0f, 3.2f, -24f),
                _ => new Vector3(0f, 34f, -56f)
            };
            var target = view == ViewMode.Overhead ? new Vector3(0f, 0f, 16f) : lookAt;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }

        // Waves travel toward +Z (the shore). Both follow views are a spectator
        // in the channel: they track their target from the shore side but the
        // yaw never swings past this limit — the camera never turns its back on
        // the incoming wave.
        private const float MaxLookAwayFromWaveDegrees = 75f;

        // Sit-view framing. Minimum is set so a head-high wave a few board
        // lengths out still fits above the rider; the maximum stops a distant
        // crest anchor pulling the camera into an aerial.
        internal const float SitMinDistance = 14f;
        internal const float SitMaxDistance = 30f;
        internal const float SitCrestRange = 45f;

        public static Vector3 ClampFacingTheWave(Vector3 lookDirection)
        {
            var flat = new Vector3(lookDirection.x, 0f, lookDirection.z);
            var flatMagnitude = flat.magnitude;
            if (flatMagnitude < 1e-4f)
            {
                return lookDirection;
            }

            var yaw = Vector3.SignedAngle(Vector3.back, flat / flatMagnitude, Vector3.up);
            var clampedYaw = Mathf.Clamp(yaw, -MaxLookAwayFromWaveDegrees, MaxLookAwayFromWaveDegrees);
            if (Mathf.Approximately(clampedYaw, yaw))
            {
                return lookDirection;
            }

            var clampedFlat = Quaternion.AngleAxis(clampedYaw, Vector3.up) * (Vector3.back * flatMagnitude);
            return new Vector3(clampedFlat.x, lookDirection.y, clampedFlat.z);
        }

        // Pocket shot: out in front of the door, just above the crest, looking
        // back into the oncoming curl — same framing the capture harness proved
        // out. Smoothed so the anchor hopping between waves glides, not snaps.
        private void ApplyCrestView()
        {
            var forward = new Vector3(_crestDirection.x, 0f, _crestDirection.y);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, forward).normalized;
            var desired = _crestPosition + forward * (_crestRadius * 2.2f + 2f) + side * 6f;
            desired.y = _crestPosition.y + 0.6f;
            var blend = Application.isPlaying ? 1f - Mathf.Exp(-3f * Time.deltaTime) : 1f;
            var position = Vector3.Lerp(transform.position, desired, blend);
            var lookTarget = _crestPosition - side * 4f;
            var lookDirection = ClampFacingTheWave(lookTarget - position);
            var targetRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            var rotation = Application.isPlaying
                ? Quaternion.Slerp(transform.rotation, targetRotation, blend)
                : targetRotation;
            transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>Sitting is when you size up the set, so the shot pulls back
        /// onto the shore side of the rider and climbs until both they and the
        /// wave they're waiting on are in frame — an over-the-shoulder shot at
        /// water level put the wave behind the rider's own head, which is
        /// exactly the thing you sit up to see.</summary>
        private void ApplyFollowGaugeView()
        {
            var surferPosition = followTarget.position;

            // Waves run shoreward (+Z), so the set is seaward of the rider
            // unless a live crest anchor says otherwise.
            var toCrest = Vector3.back;
            var crestDistance = 0f;
            if (_hasCrest)
            {
                var offset = _crestPosition - surferPosition;
                offset.y = 0f;
                var magnitude = offset.magnitude;
                // The crest anchor is deliberately sticky (see SetCrestTarget),
                // so a stale lip half a domain away would otherwise yank the
                // camera between sets. Past catching range, ignore it and frame
                // straight out to sea.
                if (magnitude > 1f && magnitude < SitCrestRange)
                {
                    toCrest = offset / magnitude;
                    crestDistance = magnitude;
                }
            }

            var distance = Mathf.Clamp(
                SitMinDistance + crestDistance * 0.45f, SitMinDistance, SitMaxDistance);
            var desired = surferPosition - toCrest * distance + Vector3.up * (distance * 0.55f);
            var blend = Application.isPlaying ? 1f - Mathf.Exp(-3f * Time.deltaTime) : 1f;
            var position = Vector3.Lerp(transform.position, desired, blend);

            // Aim between the rider and the water they're watching, so neither
            // sits on the frame edge.
            var lookTarget = surferPosition + toCrest * (crestDistance * 0.45f) + Vector3.up * 0.8f;
            var lookDirection = ClampFacingTheWave(lookTarget - position);
            var targetRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            var rotation = Application.isPlaying
                ? Quaternion.Slerp(transform.rotation, targetRotation, blend)
                : targetRotation;
            transform.SetPositionAndRotation(position, rotation);
        }

        private void ApplyChaseView()
        {
            // GTA-style: directly behind and above the rider, looking the same
            // way they're facing — never parked in front looking back at them.
            // No wave-facing clamp here; once committed (paddling for it,
            // popped up, riding) the shot follows wherever they're actually
            // headed, not a fixed spectator angle.
            var forward = new Vector3(followTarget.forward.x, 0f, followTarget.forward.z);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var desired = followTarget.position - forward * 6f + Vector3.up * 3f;
            var blend = Application.isPlaying ? 1f - Mathf.Exp(-4f * Time.deltaTime) : 1f;
            var position = Vector3.Lerp(transform.position, desired, blend);
            var lookDirection = followTarget.position + Vector3.up * 0.8f - position;
            var targetRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            var rotation = Application.isPlaying
                ? Quaternion.Slerp(transform.rotation, targetRotation, blend)
                : targetRotation;
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
