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
            Chase,
            Behind,
            Wide,
            Shoulder
        }

        [SerializeField] private Camera targetCamera;
        [SerializeField] private ViewMode view = ViewMode.FollowCrest;
        [SerializeField] private Vector3 lookAt = new Vector3(0f, 0f, 16f);
        [SerializeField] private Transform followTarget;

        private Vector3 _crestPosition;
        private Vector2 _crestDirection = Vector2.up;
        private float _crestRadius;
        private bool _hasCrest;
        private bool _snapFollow;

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

            // Snap, don't glide. The smoothing keeps a moving rider from
            // jittering, but on the frame a surfer first appears the camera is
            // still parked 40 m out to sea, and easing in from there spends a
            // second showing empty water. A Mac player that never takes focus
            // freezes on exactly those frames, which is how a surfer that did
            // spawn gets reported missing.
            _snapFollow = true;
            ApplyView();
            _snapFollow = false;
        }

        /// <summary>Per-frame follow weight, or a hard 1 when the shot has to
        /// land this frame: outside play mode, or on a target change.</summary>
        private float FollowBlend(float responsiveness) =>
            Application.isPlaying && !_snapFollow
                ? 1f - Mathf.Exp(-responsiveness * Time.deltaTime)
                : 1f;

        private void ApplyView()
        {
            if (targetCamera == null)
            {
                return;
            }

            // Follow Wave and Chase both resolve to the same follow camera
            // whenever a surfer exists, and it is the same shot in every pose.
            // Swapping framing on the pose meant the rider changed size and
            // position the instant they sat down, which reads as losing them
            // rather than as a camera move.
            if (followTarget != null)
            {
                switch (view)
                {
                    case ViewMode.Chase:
                    case ViewMode.FollowCrest:
                        ApplyChaseView();
                        return;
                    case ViewMode.Behind:
                        ApplyRiderView(BehindDistance, BehindHeight, BehindAimAhead, 0.9f, 4f, false);
                        return;
                    case ViewMode.Wide:
                        ApplyRiderView(WideDistance, WideHeight, WideAimAhead, 0.6f, 2f, false);
                        return;
                    case ViewMode.Shoulder:
                        ApplyRiderView(ShoulderDistance, ShoulderHeight, ShoulderAimAhead, 1f, 6f, true);
                        return;
                }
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

        /// <summary>How far the camera sits from the rider. Far enough that
        /// the water they are paddling into shares the frame with them, close
        /// enough that a prone rider is still a fifth of the frame's height on
        /// a handset lens rather than the speck nine metres produced.</summary>
        // Shots that sit *behind* the rider, seaward of them, looking shoreward
        // down the line the way a surfer actually sees a wave. None of these
        // pass through ClampFacingTheWave: that clamp exists to keep the
        // spectator views from turning their back on the swell, and a
        // behind-the-rider shot points at +Z by definition, which the clamp
        // would refuse.
        private const float BehindDistance = 7f;
        private const float BehindHeight = 2.6f;
        private const float BehindAimAhead = 6f;

        private const float WideDistance = 16f;
        private const float WideHeight = 7f;
        private const float WideAimAhead = 10f;

        private const float ShoulderDistance = 4.5f;
        private const float ShoulderHeight = 1.9f;
        private const float ShoulderAimAhead = 8f;

        private const float ChaseDistance = 6.5f;

        /// <summary>And how far above. Keeps roughly a thirty-degree look-down,
        /// which is what clears foam and lip; the wave beyond the rider is far
        /// enough away that the angle costs it nothing.</summary>
        private const float ChaseHeight = 3.5f;

        /// <summary>Where the camera aims on the rider. Chest height rather
        /// than the deck, so the look-down frames the figure.</summary>
        private const float ChaseAimHeight = 0.8f;

        /// <summary>How much of the gap between the rider and the sea the aim
        /// point is pushed into. Biasing the shot seaward gives the incoming
        /// set the top of the frame instead of the sky.</summary>
        private const float ChaseSeawardBias = 4f;

        /// <summary>Parks the camera behind the rider and looks past them
        /// down-wave. <paramref name="headingLocked"/> picks which "behind"
        /// this is: false is world-behind — always seaward of the board, so a
        /// paddle-around turns the surfer in frame instead of swinging the
        /// whole shot through 180 degrees; true is board-behind, which orbits
        /// with the nose so a carve reads as the world turning under you.</summary>
        private void ApplyRiderView(
            float distance,
            float height,
            float aimAhead,
            float aimHeight,
            float responsiveness,
            bool headingLocked)
        {
            var heading = Vector3.forward;
            if (headingLocked)
            {
                var forward = followTarget.forward;
                var flat = new Vector3(forward.x, 0f, forward.z);
                if (flat.sqrMagnitude > 1e-4f)
                {
                    heading = flat.normalized;
                }
            }

            var desired = followTarget.position - heading * distance + Vector3.up * height;
            var blend = FollowBlend(responsiveness);
            var position = Vector3.Lerp(transform.position, desired, blend);
            var lookTarget = followTarget.position + heading * aimAhead + Vector3.up * aimHeight;
            var targetRotation = Quaternion.LookRotation(lookTarget - position, Vector3.up);
            var rotation = Quaternion.Slerp(transform.rotation, targetRotation, blend);
            transform.SetPositionAndRotation(position, rotation);
        }

        private void ApplyChaseView()
        {
            // Fixed to the shore side of the rider, looking out to sea — the
            // camera never orbits with the board. Following the rider's own
            // heading meant a paddle-around swung the shot through 180 degrees
            // and left the wave behind the lens exactly when it mattered; a
            // parked shore-side shot keeps the rider and the set they are
            // watching in the same frame no matter which way the board points.
            var desired = followTarget.position + Vector3.forward * ChaseDistance +
                          Vector3.up * ChaseHeight;
            var blend = FollowBlend(4f);
            var position = Vector3.Lerp(transform.position, desired, blend);
            var lookTarget = followTarget.position + Vector3.up * ChaseAimHeight +
                             Vector3.back * ChaseSeawardBias;
            var targetRotation = Quaternion.LookRotation(lookTarget - position, Vector3.up);
            var rotation = Quaternion.Slerp(transform.rotation, targetRotation, blend);
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
