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
            ApplyFraming();
            ApplyView();
        }

        public void LateUpdate()
        {
            ApplyFraming();
            ApplyView();
        }

        /// <summary>Vertical FOV in landscape, and the floor the phone framing
        /// widens from. Unity's default 60° is what the scene was built
        /// against.</summary>
        public const float BaseVerticalFov = 60f;

        /// <summary>Phones get more vertical angle outright: the screen is
        /// small and held close, so the same 60° that frames a wave on a
        /// monitor shows a slice of one on a handset.</summary>
        public const float MobileVerticalFov = 70f;

        /// <summary>The width the shot must keep whatever the aspect. Unity's
        /// field of view is *vertical*, so a phone in portrait crops the
        /// horizontal to nothing — barely 30° at 60° vertical — and the wave
        /// arrives from off-frame. This is the number that stops that.</summary>
        internal const float MinimumHorizontalFov = 80f;

        /// <summary>Ceiling on the widening. Past this the lens distorts hard
        /// enough at the frame edge that the wave face reads wrong.</summary>
        public const float MaximumVerticalFov = 95f;

        /// <summary>Vertical FOV that yields <paramref name="horizontalFov"/>
        /// across the given width/height aspect.</summary>
        public static float VerticalFovFor(float horizontalFov, float aspect)
        {
            if (aspect <= 0f)
            {
                return horizontalFov;
            }

            var halfHorizontal = Mathf.Deg2Rad * horizontalFov * 0.5f;
            return 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(halfHorizontal) / aspect);
        }

        /// <summary>Widens the lens until the shot is at least
        /// <see cref="MinimumHorizontalFov"/> across, never below the platform
        /// baseline and never past <see cref="MaximumVerticalFov"/>. Landscape
        /// is already wider than the minimum, so it comes back as the baseline
        /// untouched; portrait is where this does its work.</summary>
        public static float FramingFov(float baseVerticalFov, float aspect) => Mathf.Clamp(
            Mathf.Max(baseVerticalFov, VerticalFovFor(MinimumHorizontalFov, aspect)),
            baseVerticalFov,
            Mathf.Max(baseVerticalFov, MaximumVerticalFov));

        // The lens widens on a handset, which shrinks the rider; the chase
        // camera compensates by sitting close (see ChaseDistance) and clearing
        // foam with angle rather than distance.
        // Touched on mobile only. Desktop has a keyboard, a mouse and a big
        // landscape window; its camera is left exactly as the scene set it.
        private void ApplyFraming()
        {
            if (!Application.isMobilePlatform || targetCamera == null || targetCamera.orthographic)
            {
                return;
            }

            var height = Mathf.Max(1f, Screen.height);
            targetCamera.fieldOfView = FramingFov(MobileVerticalFov, Screen.width / height);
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

        /// <summary>How far behind the rider the chase camera sits. Pulled back
        /// in hard from nine: at nine, on a handset lens, a prone rider was
        /// about five percent of frame height — a speck on empty water, which
        /// reads as no rider at all rather than as a distant one.</summary>
        private const float ChaseDistance = 4.5f;

        /// <summary>And how far above. Lowered with the distance but by less,
        /// so the look-down angle actually steepens (34° from 29°): the angle
        /// is what clears foam and lip, and backing straight off only ever
        /// made the rider smaller. Closer and steeper beats further and
        /// flatter on both counts, so there is no trade to split here.</summary>
        private const float ChaseHeight = 3f;

        /// <summary>Where the camera aims on the rider. Kept at chest height
        /// rather than the board so the steeper look-down still frames the
        /// figure and not the deck.</summary>
        private const float ChaseAimHeight = 0.8f;

        private void ApplyChaseView()
        {
            // GTA-style: directly behind and above the rider, looking the same
            // way they're facing — never parked in front looking back at them.
            // No wave-facing clamp here; once committed (paddling for it,
            // popped up, riding) the shot follows wherever they're actually
            // headed, not a fixed spectator angle.
            var forward = new Vector3(followTarget.forward.x, 0f, followTarget.forward.z);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var desired = followTarget.position - forward * ChaseDistance + Vector3.up * ChaseHeight;
            var blend = Application.isPlaying ? 1f - Mathf.Exp(-4f * Time.deltaTime) : 1f;
            var position = Vector3.Lerp(transform.position, desired, blend);
            var lookDirection = followTarget.position + Vector3.up * ChaseAimHeight - position;
            var targetRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            var rotation = Application.isPlaying
                ? Quaternion.Slerp(transform.rotation, targetRotation, blend)
                : targetRotation;
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
