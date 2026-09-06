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
        private System.Func<Vector2, float> _surfaceSampler;
        private StickRider _rider;

        /// <summary>0 is the paddling shot, 1 the riding shot; eased between
        /// them over <see cref="SwingSeconds"/> whenever the pose changes.</summary>
        private float _standBlend;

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

        /// <summary>
        /// Water the shot has to see over. The camera only ever reads the
        /// surface — nothing here feeds back into the simulation.
        /// </summary>
        public void SetSurfaceSampler(System.Func<Vector2, float> sampler)
        {
            _surfaceSampler = sampler;
        }

        public void SetFollowTarget(Transform target)
        {
            followTarget = target;
            _rider = target == null ? null : target.GetComponentInChildren<StickRider>();
            _standBlend = 0f;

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
            // whenever a surfer exists. That camera has two shots and eases
            // between them on the pose: high over the paddler so no wave can
            // stand between eye and rider, then, once they are on their feet,
            // out in front looking back at them with the wave behind.
            if (followTarget != null)
            {
                switch (view)
                {
                    case ViewMode.Chase:
                    case ViewMode.FollowCrest:
                        ApplyPoseSwingView(4f);
                        return;
                    case ViewMode.Behind:
                        ApplyRiderView(BehindDistance, BehindHeight, BehindAimAhead, 0.9f, 4f, true);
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

        /// <summary>And how far above the deck. Low enough that the rider is
        /// a figure rather than a map pin, high enough to see over the lip.
        /// </summary>
        private const float ChaseHeight = 2.8f;

        /// <summary>How far past the rider the shot aims, measured down the
        /// nose. This is what puts the rider low in frame and the water they
        /// are about to be on in the rest of it.</summary>
        private const float ChaseAimAhead = 5f;

        /// <summary>Where the camera aims vertically. Chest height rather than
        /// the deck, so the look-down frames the figure.</summary>
        private const float ChaseAimHeight = 1f;

        /// <summary>How far above the water the sight line has to pass. Foam
        /// and chop ride a little above the sampled surface.</summary>
        private const float WaterClearance = 0.45f;

        /// <summary>Roughly where the rider's chest is above the deck — the
        /// point the shot actually needs to reach.</summary>
        private const float ChestHeight = 0.6f;

        /// <summary>Points tested between eye and rider. Enough to catch a
        /// single steep face without costing a sample per frame per metre.</summary>
        private const int ClearanceSamples = 10;

        /// <summary>Ceiling on the climb, so a solver spike can never fling the
        /// camera into orbit.</summary>
        private const float MaximumClimb = 8f;

        /// <summary>How far the eye tucks toward the rider when a face is too
        /// close to climb over. Zero is the shot the view asked for.</summary>
        private static readonly float[] TuckSteps = { 0f, 0.25f, 0.45f, 0.6f };

        /// <summary>Parks the camera behind the rider and looks past them down
        /// the line. <paramref name="headingLocked"/> picks which "behind" this
        /// is: true is board-behind, the driving-game shot — the camera orbits
        /// to stay off the tail whichever way the nose points, so you are always
        /// looking at what the board is looking at; false is world-behind, a
        /// fixed seaward shot that keeps the incoming set framed while the
        /// surfer turns inside it.</summary>
        /// <summary>How far seaward of the rider the shot watches for a set.
        /// A wave this far out has not started to lift the camera yet.</summary>
        public const float ApproachRange = 30f;

        /// <summary>Spacing of the samples along that line: fine enough that a
        /// 6.5 s swell, some 40 m crest to crest, cannot slip between them.</summary>
        private const float ApproachSpacing = 2.5f;

        /// <summary>Metres of camera rise per metre of approaching crest once
        /// it is right behind the rider. Over one so the rise reads as the
        /// wave coming — the tail lifting — not as a nudge.</summary>
        private const float RiseGain = 1.5f;

        /// <summary>The lift at which the aim has fully swung from down-the-line
        /// back onto the rider.</summary>
        private const float FullTiltLift = 1.5f;

        /// <summary>How much of the aim-ahead the tilt takes back. Not all of
        /// it: a little water past the nose keeps the sense of direction.</summary>
        private const float TiltAimPull = 0.8f;

        /// <summary>
        /// How much the wave coming up behind the rider should raise the shot:
        /// the highest crest on the seaward line, measured above the water the
        /// rider sits on, weighted by how close it is. A crest at the far end
        /// of <see cref="ApproachRange"/> counts for nothing; the same crest a
        /// board-length behind counts in full. Waves travel toward +Z, so
        /// seaward is world -Z regardless of which way the nose points.
        /// </summary>
        public static float ApproachingWaveLift(System.Func<Vector2, float> sampler, Vector3 rider)
        {
            if (sampler == null)
            {
                return 0f;
            }

            var riderSurface = sampler(new Vector2(rider.x, rider.z));
            var lift = 0f;
            for (var distance = ApproachSpacing; distance < ApproachRange; distance += ApproachSpacing)
            {
                var crest = sampler(new Vector2(rider.x, rider.z - distance)) - riderSurface;
                var closeness = 1f - distance / ApproachRange;
                lift = Mathf.Max(lift, crest * closeness);
            }

            return Mathf.Min(lift, MaximumClimb);
        }

        /// <summary>
        /// Moves the eye until the rider is actually visible. A wave standing
        /// between camera and surfer hides them completely — the "surfer
        /// disappears" report — so the shot climbs the face, and where the face
        /// is too close to climb, it tucks in nearer the rider instead of
        /// staring into a wall of water.
        /// </summary>
        private Vector3 ClearWater(Vector3 eye, Vector3 rider)
        {
            if (_surfaceSampler == null)
            {
                return eye;
            }

            var chest = rider + Vector3.up * ChestHeight;
            for (var attempt = 0; attempt < TuckSteps.Length; attempt++)
            {
                var candidate = Vector3.Lerp(eye, chest, TuckSteps[attempt]);
                var required = ClearanceHeight(candidate, chest);
                if (required <= candidate.y + MaximumClimb)
                {
                    candidate.y = Mathf.Max(candidate.y, required);
                    return candidate;
                }
            }

            var last = Vector3.Lerp(eye, chest, TuckSteps[TuckSteps.Length - 1]);
            last.y += MaximumClimb;
            return last;
        }

        /// <summary>
        /// The lowest this eye may sit and still see over every wave between it
        /// and the rider. Raising the eye by d lifts the sight line at fraction
        /// t by d * (1 - t), which is what the division below undoes.
        /// </summary>
        private float ClearanceHeight(Vector3 eye, Vector3 chest)
        {
            var required = _surfaceSampler(new Vector2(eye.x, eye.z)) + WaterClearance;
            for (var step = 1; step <= ClearanceSamples; step++)
            {
                // Stop short of the rider: the sight line pivots there, so a
                // deficit at t = 1 would demand an infinite climb.
                var t = step / (ClearanceSamples + 1f);
                var point = Vector3.Lerp(eye, chest, t);
                var surface = _surfaceSampler(new Vector2(point.x, point.z));
                var deficit = surface + WaterClearance - point.y;
                if (deficit > 0f)
                {
                    required = Mathf.Max(required, eye.y + deficit / (1f - t));
                }
            }

            return required;
        }

        /// <summary>Paddling shot: this far seaward of the rider, along the
        /// board, and this high. Steep enough that nothing on the water can
        /// stand between the eye and the surfer — the wave passes under the
        /// shot, not in front of it.</summary>
        private const float OverheadBack = 4.5f;
        private const float OverheadHeight = 11f;
        private const float OverheadAimAhead = 2f;

        /// <summary>Riding shot: this far ahead of the rider, shoreward and
        /// down the line, looking back at them with the wave behind. The wave
        /// is behind the surfer from here, so it cannot hide them.</summary>
        private const float RideAhead = 7f;
        private const float RideHeight = 2.4f;
        private const float RideAimHeight = 0.9f;
        private const float RideAimBehind = 2f;

        /// <summary>How long the swing from one shot to the other takes.</summary>
        private const float SwingSeconds = 1.2f;

        public static bool IsStanding(RiderPose pose) =>
            pose == RiderPose.PopUp || pose == RiderPose.Riding || pose == RiderPose.Carving;

        /// <summary>Which shot the follow camera is holding: 0 overhead, 1
        /// looking back at the wave, in between mid-swing.</summary>
        public float StandBlend => _standBlend;

        private Vector3 FlatHeading()
        {
            var forward = followTarget.forward;
            var flat = new Vector3(forward.x, 0f, forward.z);
            return flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
        }

        /// <summary>The two-shot follow camera. Prone or sitting, the eye
        /// hangs high over the tail looking down at the rider; the moment they
        /// stand it arcs over their head to the flat water ahead and turns
        /// round to watch them ride with the wave behind them.</summary>
        private void ApplyPoseSwingView(float responsiveness)
        {
            var standing = _rider != null && IsStanding(_rider.Pose);
            var step = Application.isPlaying && !_snapFollow ? Time.deltaTime / SwingSeconds : 1f;
            _standBlend = Mathf.MoveTowards(_standBlend, standing ? 1f : 0f, step);
            var swing = Mathf.SmoothStep(0f, 1f, _standBlend);

            var heading = FlatHeading();
            var rider = followTarget.position;
            var lift = ApproachingWaveLift(_surfaceSampler, rider);

            // The set still lifts the high shot in full: that rise is how a
            // paddler is told a wave is coming before it reaches them.
            var overhead = rider - heading * OverheadBack + Vector3.up * (OverheadHeight + lift * RiseGain);
            var overheadAim = rider + heading * OverheadAimAhead + Vector3.up * ChestHeight;

            // Ahead is shoreward first and along the board second: a rider
            // trimming along the wave still gets the camera on the flat side.
            var front = Vector3.forward + heading * 0.6f;
            front.y = 0f;
            front = front.sqrMagnitude > 1e-4f ? front.normalized : Vector3.forward;
            var ride = rider + front * RideAhead + Vector3.up * (RideHeight + lift * 0.5f);
            var rideAim = rider - front * RideAimBehind + Vector3.up * RideAimHeight;

            // A straight lerp of the two offsets passes over the rider's head
            // at mid-swing, which is the arc the shot wants.
            var desired = Vector3.Lerp(overhead, ride, swing);
            var aim = Vector3.Lerp(overheadAim, rideAim, swing);
            var blend = FollowBlend(responsiveness);
            var position = Vector3.Lerp(transform.position, desired, blend);
            position = ClearWater(position, rider);
            var targetRotation = Quaternion.LookRotation(aim - position, Vector3.up);
            var rotation = Quaternion.Slerp(transform.rotation, targetRotation, blend);
            transform.SetPositionAndRotation(position, rotation);
        }

        private void ApplyRiderView(
            float distance,
            float height,
            float aimAhead,
            float aimHeight,
            float responsiveness,
            bool headingLocked)
        {
            var heading = headingLocked ? FlatHeading() : Vector3.forward;

            // The set arriving behind the rider lifts the shot before it
            // arrives, and pulls the aim back onto the rider as it does, so
            // the eye is already above the crest when it gets here and the
            // surfer stays in frame while it passes under them.
            var lift = ApproachingWaveLift(_surfaceSampler, followTarget.position);
            var desired = followTarget.position - heading * distance + Vector3.up * (height + lift * RiseGain);
            var blend = FollowBlend(responsiveness);
            var position = Vector3.Lerp(transform.position, desired, blend);
            position = ClearWater(position, followTarget.position);
            var pull = Mathf.Clamp01(lift / FullTiltLift) * TiltAimPull;
            var lookTarget = followTarget.position + heading * (aimAhead * (1f - pull)) + Vector3.up * aimHeight;
            var targetRotation = Quaternion.LookRotation(lookTarget - position, Vector3.up);
            var rotation = Quaternion.Slerp(transform.rotation, targetRotation, blend);
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
