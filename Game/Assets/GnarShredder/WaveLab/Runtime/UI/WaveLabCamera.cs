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
            Shoulder,
            // Append only: the scene serializes the view as its integer.
            TailCam,
            NoseCam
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

        /// <summary>Time left on the ride shot after the rider stops standing.
        /// A ride that dips under the drop speed for a few frames must not
        /// fling the shot back over their head and return.</summary>
        private float _rideHold;

        /// <summary>Time-filtered approach lift and rider height. Both of
        /// their raw sources arrive in steps, and a step in either is a yank
        /// in the shot.</summary>
        private float _lift;
        private float _riderHeight;
        private bool _hasRiderHeight;

        /// <summary>0 is the paddling shot, 1 the riding shot; eased between
        /// them over <see cref="SwingSeconds"/> whenever the pose changes.</summary>
        private float _standBlend;

        public Camera Camera => targetCamera;

        public ViewMode View => view;

        public void Bind(Camera camera)
        {
            targetCamera = camera;
        }

        /// <summary>WAVELAB_CREST_VIEW=1: keep Follow Wave parked in the pocket
        /// looking back into the curl even once a surfer exists, to check the
        /// barrel from inside without riding it.</summary>
        private static readonly bool CrestViewForced =
            System.Environment.GetEnvironmentVariable("WAVELAB_CREST_VIEW") == "1";

        public void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponent<Camera>();
            }
            var envView = System.Environment.GetEnvironmentVariable("WAVELAB_VIEW");
            if (!string.IsNullOrEmpty(envView) && System.Enum.TryParse(envView, true, out ViewMode parsedView)
                && System.Enum.IsDefined(typeof(ViewMode), parsedView))
            {
                view = parsedView;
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
            _rideHold = 0f;
            _lift = 0f;
            _hasRiderHeight = false;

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

        /// <summary>True when the shot has to land this frame rather than ease
        /// into place: outside play mode, and on the frame a target changes.
        /// Every filter below collapses on it, so the geometry EditMode tests
        /// assert is the exact desired pose, not a converged one.</summary>
        private bool Instant => !Application.isPlaying || _snapFollow;

        /// <summary>Climbing over a face that stands between the eye and the
        /// rider has to land now — that is the "surfer disappears" fix — but
        /// settling back down afterwards is the move the shot used to slam
        /// through, and slamming is the jank. So a rise is filtered hard and a
        /// fall is filtered gently, and the two are independent of the
        /// horizontal, which just tracks.</summary>
        private const float RiseResponsiveness = 12f;
        private const float FallResponsiveness = 2.2f;

        /// <summary>Eases the eye toward a pose that already clears the water.
        /// Clearance is folded into the desired pose before this, never bolted
        /// onto the result: a correction applied after the filter is a
        /// correction nothing damps, and the next frame then filters from the
        /// corrected position, which is what made the shot pump.</summary>
        private Vector3 Glide(Vector3 desired, float responsiveness)
        {
            if (Instant)
            {
                return desired;
            }

            var current = transform.position;
            var flat = FollowBlend(responsiveness);
            var vertical = FollowBlend(desired.y > current.y ? RiseResponsiveness : FallResponsiveness);
            return new Vector3(
                Mathf.Lerp(current.x, desired.x, flat),
                Mathf.Lerp(current.y, desired.y, vertical),
                Mathf.Lerp(current.z, desired.z, flat));
        }

        private Quaternion Turn(Vector3 lookDirection, float responsiveness)
        {
            if (lookDirection.sqrMagnitude < 1e-6f)
            {
                return transform.rotation;
            }

            var target = Quaternion.LookRotation(lookDirection, Vector3.up);
            return Instant ? target : Quaternion.Slerp(transform.rotation, target, FollowBlend(responsiveness));
        }

        /// <summary>How fast the framing height follows the deck.</summary>
        private const float RiderHeightResponsiveness = 6f;

        /// <summary>What the shot is about. Normally the board, because the
        /// rider is bolted to it and its transform is the steadier of the two.
        /// A rider being tumbled is not on it any more, and the board keeps
        /// planing on without them — following it there would leave the camera
        /// watching an empty deck while the fall, which is the whole point of
        /// the shot, happens off-frame. Only the position moves across: the
        /// heading stays the board's, because a tumbling rider is spinning.</summary>
        private Vector3 AnchorPosition()
        {
            return _rider != null && _rider.Wiped ? _rider.transform.position : followTarget.position;
        }

        /// <summary>The board floats on a wave field that only refreshes when a
        /// GPU readback lands, so its height arrives in steps. Framing off the
        /// raw value puts every one of those steps in the shot; the eye and the
        /// aim both ride this filtered height instead. Only the height is
        /// filtered — lagging the rider horizontally would drag the shot behind
        /// the ride.</summary>
        private Vector3 SteadyRider()
        {
            var raw = AnchorPosition();
            if (Instant || !_hasRiderHeight)
            {
                _riderHeight = raw.y;
                _hasRiderHeight = true;
            }
            else
            {
                _riderHeight = Mathf.Lerp(_riderHeight, raw.y, FollowBlend(RiderHeightResponsiveness));
            }

            return new Vector3(raw.x, _riderHeight, raw.z);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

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
            if (followTarget != null && !CrestViewForced)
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
                    case ViewMode.TailCam:
                        ApplyCloseShot(view == ViewMode.TailCam ? 8f : 6f);
                        return;
                    case ViewMode.NoseCam:
                        ApplyNoseShot();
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

        /// <summary>The rider is drawn at <see cref="SurferRig.Scale"/>, so
        /// every offset measured from them shrinks by the same factor: the
        /// shots close in and the figure keeps its share of the frame. Wave
        /// distances (the front-of-wave standoff, water clearance, the
        /// approaching-set lookahead) are not rider distances and stay 1:1.
        /// The static shot functions stay life-size so a shot authored in
        /// metres still reads in metres; the scale is applied once, here.</summary>
        private static (Vector3 Eye, Vector3 Aim) ToRiderScale(Vector3 rider, (Vector3 Eye, Vector3 Aim) shot)
        {
            return (
                rider + (shot.Eye - rider) * SurferRig.Scale,
                rider + (shot.Aim - rider) * SurferRig.Scale);
        }

        /// <summary>Points tested between eye and rider. Enough to catch a
        /// single steep face without costing a sample per frame per metre.</summary>
        private const int ClearanceSamples = 10;

        /// <summary>Ceiling on the climb, so a solver spike can never fling the
        /// camera into orbit.</summary>
        private const float MaximumClimb = 8f;

        /// <summary>How far the eye may tuck toward the rider when a face is
        /// too close to climb over, and how much excess climb reaches that
        /// limit. This used to be a ladder of fixed steps: crossing one moved
        /// the eye a quarter of the way to the rider in a single frame, which
        /// the shot has to travel through rather than jump.</summary>
        private const float MaximumTuck = 0.6f;
        private const float TuckSpan = 6f;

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

            // Off the grid the sampler answers negative infinity. Differencing
            // two of those is NaN, and Mathf.Min(NaN, cap) returns the *cap* —
            // the shot read "there is no water here" as an eight-metre wave and
            // leapt twelve metres. Non-finite samples carry no crest; skip them.
            var riderSurface = sampler(new Vector2(rider.x, rider.z));
            if (!IsFinite(riderSurface))
            {
                return 0f;
            }

            var lift = 0f;
            for (var distance = ApproachSpacing; distance < ApproachRange; distance += ApproachSpacing)
            {
                var surface = sampler(new Vector2(rider.x, rider.z - distance));
                if (!IsFinite(surface))
                {
                    continue;
                }

                var closeness = 1f - distance / ApproachRange;
                lift = Mathf.Max(lift, (surface - riderSurface) * closeness);
            }

            return Mathf.Min(lift, MaximumClimb);
        }

        /// <summary>How fast the shot answers a wave arriving behind the
        /// rider, and how slowly it comes back down once it has passed. The
        /// raw lift is the tallest of twelve probes two and a half metres
        /// apart, so its peak hops from one probe to the next as the crest
        /// travels — a step the filter turns back into a rise.</summary>
        private const float LiftRiseResponsiveness = 8f;
        private const float LiftFallResponsiveness = 3f;

        private float SmoothedLift(Vector3 rider)
        {
            var target = ApproachingWaveLift(_surfaceSampler, rider);
            _lift = Instant ? target : Mathf.Lerp(
                _lift,
                target,
                FollowBlend(target > _lift ? LiftRiseResponsiveness : LiftFallResponsiveness));
            return _lift;
        }

        /// <summary>
        /// Moves the eye until the rider is actually visible. A wave standing
        /// between camera and surfer hides them completely — the "surfer
        /// disappears" report — so the shot climbs the face, and where the face
        /// is too close to climb, it tucks in nearer the rider instead of
        /// staring into a wall of water.
        /// </summary>
        /// <param name="rider">The rider's *raw* position, not the filtered
        /// framing height. On a fast drop the filtered height lags above the
        /// real deck, and clearing a sight line to a chest that is higher than
        /// the real one is exactly how the surfer goes behind the face at the
        /// steepest moment.</param>
        private Vector3 ClearWater(Vector3 eye, Vector3 rider)
        {
            if (_surfaceSampler == null)
            {
                return eye;
            }

            var chest = rider + Vector3.up * (ChestHeight * SurferRig.Scale);
            var excess = ClearanceHeight(eye, chest) - (eye.y + MaximumClimb);
            var candidate = Vector3.Lerp(eye, chest, Mathf.Clamp01(excess / TuckSpan) * MaximumTuck);
            var required = ClearanceHeight(candidate, chest);
            candidate.y = Mathf.Max(candidate.y, Mathf.Min(required, candidate.y + MaximumClimb));
            return candidate;
        }

        /// <summary>
        /// The lowest this eye may sit and still see over every wave between it
        /// and the rider. Raising the eye by d lifts the sight line at fraction
        /// t by d * (1 - t), which is what the division below undoes.
        /// </summary>
        private float ClearanceHeight(Vector3 eye, Vector3 chest)
        {
            var here = _surfaceSampler(new Vector2(eye.x, eye.z));
            var required = IsFinite(here) ? here + WaterClearance : float.NegativeInfinity;
            for (var step = 1; step <= ClearanceSamples; step++)
            {
                // Stop short of the rider: the sight line pivots there, so a
                // deficit at t = 1 would demand an infinite climb.
                var t = step / (ClearanceSamples + 1f);
                var point = Vector3.Lerp(eye, chest, t);
                var surface = _surfaceSampler(new Vector2(point.x, point.z));
                if (!IsFinite(surface))
                {
                    continue;
                }

                var deficit = surface + WaterClearance - point.y;
                if (deficit > 0f)
                {
                    required = Mathf.Max(required, eye.y + deficit / (1f - t));
                }
            }

            return required;
        }

        /// <summary>Paddling shot: this far SHOREWARD of the rider, and this
        /// high. Shoreward in world terms, not along the board: offsetting
        /// along the board's heading flips the shot every time the rider spins
        /// to take off, so the eye swaps sides of the wave mid-paddle. Held on
        /// the shore side, the incoming set is always beyond the rider in
        /// frame, and the shot never has to cross the wave to become the
        /// riding shot. The old shot sat 11 m up and 4.5 m out because it had
        /// to clear a wave standing between the eye and the rider; from the
        /// shore side that wave is beyond the surfer and never occludes, and
        /// 68 degrees down is a plan view you cannot read an approaching swell
        /// from — which is most of "I don't know why none of them came up".
        /// Further out and lower puts the eye at swell height, so a set
        /// standing up reads as a set standing up.</summary>
        private const float OverheadShoreward = 8f;
        private const float OverheadHeight = 6f;
        private const float OverheadAimAhead = 0.5f;
        private const float OverheadAimHeight = -0.6f;

        /// <summary>Riding shot: this far ahead of the rider, shoreward and
        /// down the line, looking back at them with the wave behind. This is
        /// the shot from the front of the wave — out on the flat water the
        /// rider is driving toward, looking back up the face. Far enough out
        /// and high enough that the face reads as a face and not as the water
        /// immediately under the board.</summary>
        private const float RideAhead = 9f;
        private const float RideHeight = 3.2f;
        private const float RideAimHeight = 0.9f;
        private const float RideAimBehind = 2f;

        /// <summary>How long the swing from one shot to the other takes.
        /// Asymmetric on purpose: standing up is the moment the shot has to be
        /// in front of you, so it goes there briskly, and it leaves slowly.
        /// </summary>
        private const float SwingUpSeconds = 0.7f;
        private const float SwingDownSeconds = 2.2f;

        /// <summary>How long the ride shot is held after the rider stops
        /// standing. The pose is re-derived from board speed every frame, and a
        /// ride that bogs under the drop speed for a moment used to swing the
        /// camera on a ten-metre arc back over the rider's head and then all
        /// the way out again — the yank, and the reason a ride was spent
        /// watching from behind the wave.</summary>
        private const float RideHoldSeconds = 1.5f;

        /// <summary>The riding shot: where the eye sits and what it aims at
        /// for a rider at this position, on this heading, with a set of this
        /// size behind them. Shoreward first and along the board second, so a
        /// rider trimming down the line still gets the camera out on the flat
        /// water in front of the wave rather than inside the pocket — the
        /// whole point of the shot is that the face, and the rider on it, are
        /// what you are looking at.</summary>
        /// <summary>Paddling shot. Shoreward-dominant and only shaded by the
        /// board, exactly as <see cref="RideShot"/> is: a pure chase offset
        /// swaps the eye to the ocean side the moment the rider turns to take
        /// off, so the camera crosses the wave in the same second the wave
        /// arrives. Blending +Z with a minority of the heading keeps the world
        /// turning under a carve without ever letting the shot end up seaward
        /// of the surfer, and holds the swell in frame beyond them.</summary>
        public static (Vector3 Eye, Vector3 Aim) PaddleShot(Vector3 rider, Vector3 heading, float lift)
        {
            var front = ShoreFront(heading);
            return (
                rider + front * OverheadShoreward +
                    Vector3.up * (OverheadHeight + lift * RiseGain),
                // Aimed seaward past them, tilted so the craft sits safely
                // above the lower-third oar dead zones with the set in frame.
                rider - front * OverheadAimAhead + Vector3.up * OverheadAimHeight);
        }

        /// <summary>Shoreward, shaded by where the board points. The heading
        /// weight is deliberately under 1 so the sum can never turn seaward.</summary>
        private static Vector3 ShoreFront(Vector3 heading)
        {
            var front = Vector3.forward + heading * HeadingShade;
            front.y = 0f;
            return front.sqrMagnitude > 1e-4f ? front.normalized : Vector3.forward;
        }

        /// <summary>How much of the board's heading colours the shoreward
        /// shots.</summary>
        private const float HeadingShade = 0.6f;

        public static (Vector3 Eye, Vector3 Aim) RideShot(Vector3 rider, Vector3 heading, float lift)
        {
            var front = ShoreFront(heading);
            return (
                rider + front * RideAhead + Vector3.up * (RideHeight + lift * 0.5f),
                rider - front * RideAimBehind + Vector3.up * RideAimHeight);
        }

        public static bool IsStanding(RiderPose pose) => StickRider.StandsOnTheBoard(pose);

        /// <summary>Which shot the follow camera is holding: 0 overhead, 1
        /// looking back at the wave, in between mid-swing.</summary>
        public float StandBlend => _standBlend;

        private Vector3 FlatHeading()
        {
            var forward = followTarget.forward;
            var flat = new Vector3(forward.x, 0f, forward.z);
            return flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
        }

        /// <summary>How far downwave of the rider the eye is held once they are
        /// up. Waves run toward +Z, so the face is the +Z side and anything
        /// upwave of the rider is the back of their own wave.</summary>
        public const float FrontStandoff = 3.5f;

        /// <summary>How far into the swing the floor reaches full standoff.
        /// A fifth: the stand-up arc is 0.7 s out of a shot 4.5 m seaward, and
        /// a floor that only binds at the end of it spends the whole
        /// transition — the part actually being watched — behind the crest.
        /// </summary>
        private const float SwingFloorReach = 0.2f;

        /// <summary>
        /// Keeps the riding eye on the face side of the wave. The shot itself
        /// already aims downwave, but three separate paths walk it back over
        /// the crest: the high paddling shot it swings out of sits upwave by
        /// definition, the glide lags a fast ride, and a pose that flickers in
        /// and out of standing parks the swing half way between the two. All
        /// three land the eye behind the wave, so the guarantee is a floor on
        /// how far downwave it may sit rather than a fourth shot.
        /// </summary>
        /// <param name="swing">0 leaves the eye exactly where it was, so the
        /// paddling and spectator shots are untouched; the floor only arrives
        /// with the ride. It is faded in from the eye's own position rather
        /// than from the rider's, because a floor scaled straight off the
        /// standoff still sits at the rider's own z at swing 0 — which would
        /// shove the paddling shot downwave the moment it was asked.</param>
        public static Vector3 FrontOfTheWave(Vector3 eye, Vector3 rider, float swing)
        {
            // Ramped, not lerped straight off the swing. The swing itself is a
            // 0.7 s arc out of a shot 4.5 m seaward, so a floor that only
            // reaches full standoff at swing 1 sits behind the rider for the
            // whole transition — which is the part of the ride Ian is watching
            // when he stands up. Full standoff by a fifth of the swing keeps
            // the paddling shot untouched at exactly zero and still binds
            // before the eye has crossed the crest.
            // Mathf.SmoothStep(a, b, t) interpolates BETWEEN a and b — it is not
            // the shader smoothstep that maps two edges onto 0..1 — so the ramp
            // is written as an explicit remap.
            var ramp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(swing / SwingFloorReach));
            var floor = Mathf.Lerp(eye.z, rider.z + FrontStandoff, ramp);
            eye.z = Mathf.Max(eye.z, floor);
            return eye;
        }

        /// <summary>The two-shot follow camera. Prone or sitting, the eye
        /// hangs high over the tail looking down at the rider; the moment they
        /// stand it arcs over their head to the flat water ahead and turns
        /// round to watch them ride with the wave behind them.</summary>
        private void ApplyPoseSwingView(float responsiveness)
        {
            // Wiped is checked separately and not folded into the pose: the
            // rider keeps whatever pose they fell in while they tumble, so
            // asking the pose alone would hold the riding shot on a rag doll.
            var standing = _rider != null && !_rider.Wiped && IsStanding(_rider.Pose);
            if (Instant)
            {
                _rideHold = standing ? RideHoldSeconds : 0f;
                _standBlend = standing ? 1f : 0f;
            }
            else
            {
                _rideHold = standing ? RideHoldSeconds : Mathf.Max(0f, _rideHold - Time.deltaTime);
                var riding = standing || _rideHold > 0f;
                _standBlend = Mathf.MoveTowards(
                    _standBlend,
                    riding ? 1f : 0f,
                    Time.deltaTime / (riding ? SwingUpSeconds : SwingDownSeconds));
            }

            var swing = Mathf.SmoothStep(0f, 1f, _standBlend);

            var heading = FlatHeading();
            var rider = SteadyRider();
            var lift = SmoothedLift(rider);

            // The set still lifts the high shot in full: that rise is how a
            // paddler is told a wave is coming before it reaches them.
            var (overhead, overheadAim) = ToRiderScale(rider, PaddleShot(rider, heading, lift));

            var (ride, rideAim) = ToRiderScale(rider, RideShot(rider, heading, lift));

            // A straight lerp of the two offsets passes over the rider's head
            // at mid-swing, which is the arc the shot wants.
            var blended = FrontOfTheWave(Vector3.Lerp(overhead, ride, swing), rider, swing);
            var desired = ClearWater(blended, AnchorPosition());
            var aim = Vector3.Lerp(overheadAim, rideAim, swing);
            // Clamped again after the glide: the desired shot being legal only
            // means the eye is heading for the front side, not that it is there
            // yet, and the lag on a 7 m/s ride is the whole of the transient
            // the "camera is behind the wave" report is describing.
            var position = FrontOfTheWave(Glide(desired, responsiveness), rider, swing);
            transform.SetPositionAndRotation(position, Turn(aim - position, responsiveness));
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
            var rider = SteadyRider();
            var lift = SmoothedLift(rider);
            var pull = Mathf.Clamp01(lift / FullTiltLift) * TiltAimPull;
            var (eye, lookTarget) = ToRiderScale(rider, (
                rider - heading * distance + Vector3.up * (height + lift * RiseGain),
                rider + heading * (aimAhead * (1f - pull)) + Vector3.up * aimHeight));
            var desired = ClearWater(eye, AnchorPosition());
            var position = Glide(desired, responsiveness);
            transform.SetPositionAndRotation(position, Turn(lookTarget - position, responsiveness));
        }

        /// <summary>Over the shoulder that faces the beach: going right that is
        /// the left shoulder, going left the right. The eye is in front of the
        /// wave looking down the line, with the face beyond the rider. The old
        /// shot sat behind the rider along the board, which on a peeling wave is
        /// right where the lip lands.</summary>
        private const float ShoulderBack = 1.8f;
        private const float ShoulderOut = 2.6f;
        private const float ShoulderHeight = 2.2f;
        private const float ShoulderAimAhead = 5f;

        /// <summary>How far past the rider, toward the wave, the shoulder shot
        /// aims: onto the face they are riding rather than the flat water inside
        /// them. It also keeps the rider in frame from this close.</summary>
        private const float ShoulderAimIntoFace = 2f;
        private const float ShoulderAimHeight = 0.5f;

        /// <summary>GoPro on the tail: tight and low, looking past the legs at
        /// the line ahead. No set lift — a mount does not rise.</summary>
        private const float TailBack = 1.6f;
        private const float TailHeight = 1.5f;
        private const float TailAimAhead = 6f;

        /// <summary>Leading the rider: far out along the line the board is
        /// driving, on that line rather than off to the beach side, looking
        /// straight back so the rider and the whole wave behind them — barrel
        /// included — share the frame. Close enough to still read the rider.
        /// </summary>
        private const float NoseLead = 12f;
        private const float NoseHeight = 3f;
        private const float NoseAimBehind = 3f;
        private const float NoseAimHeight = 1.2f;

        /// <summary>Least distance shoreward of the rider the nose shot may sit,
        /// so riding straight along the wave still keeps it in front.</summary>
        private const float NoseShoreFloor = 1f;

        /// <summary>A 12 m lever turns every carve into metres of eye travel,
        /// so the eye glides like Wide while the look keeps the rider framed.
        /// </summary>
        private const float NoseResponsiveness = 2.5f;
        private const float NoseTurnResponsiveness = 6f;

        /// <summary>How much of the board's shoreward heading comes out of the
        /// beach side. Under 1 so the side never vanishes: riding straight at
        /// the beach there is no beach-side shoulder, and the shot eases onto
        /// plain +Z instead of flipping from one shoulder to the other.</summary>
        private const float BeachSideSquaring = 0.8f;

        /// <summary>Flat direction off the rider's beach-side shoulder: +Z with
        /// most of its share along the board removed. Its z is at least 0.2
        /// before normalizing, at any heading.</summary>
        public static Vector3 BeachSide(Vector3 heading)
        {
            var side = Vector3.forward - heading * (heading.z * BeachSideSquaring);
            side.y = 0f;
            return side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.forward;
        }

        public static (Vector3 Eye, Vector3 Aim) ShoulderShot(Vector3 rider, Vector3 heading, float lift)
        {
            var side = BeachSide(heading);
            return (
                rider - heading * ShoulderBack + side * ShoulderOut +
                    Vector3.up * (ShoulderHeight + lift * 0.5f),
                rider + heading * ShoulderAimAhead - side * ShoulderAimIntoFace +
                    Vector3.up * ShoulderAimHeight);
        }

        public static (Vector3 Eye, Vector3 Aim) TailShot(Vector3 rider, Vector3 heading)
        {
            return (
                rider - heading * TailBack + Vector3.up * TailHeight,
                rider + heading * TailAimAhead);
        }

        /// <summary>Where the nose shot leads: the board's heading with its
        /// seaward share traded for shoreward. Unchanged down the line or
        /// toward the beach; a board climbing the face leads partly shoreward,
        /// and one pointed straight out to sea leads straight at the beach —
        /// continuously, so a nose swinging through seaward never flips the
        /// eye from one side of the rider to the other.</summary>
        public static Vector3 NoseLeadDirection(Vector3 heading)
        {
            var lead = new Vector3(heading.x, 0f, Mathf.Max(heading.z, 0f));
            lead += Vector3.forward * (1f - lead.magnitude);
            return lead.sqrMagnitude > 1e-6f ? lead.normalized : Vector3.forward;
        }

        public static (Vector3 Eye, Vector3 Aim) NoseShot(Vector3 rider, Vector3 heading, float lift)
        {
            var lead = NoseLeadDirection(heading);
            var eye = rider + lead * NoseLead + Vector3.up * (NoseHeight + lift * 0.5f);
            eye.z = Mathf.Max(eye.z, rider.z + NoseShoreFloor);
            // Aimed back along the lead, through the rider, so they sit in the
            // middle with the wave they are riding stacked up behind them.
            return (eye, rider - lead * NoseAimBehind + Vector3.up * NoseAimHeight);
        }

        /// <summary>The two close shots: Over Shoulder and Tail Cam. Both
        /// board-locked, both cleared over the water like the others.</summary>
        private void ApplyCloseShot(float responsiveness)
        {
            var heading = FlatHeading();
            var rider = SteadyRider();
            var lift = SmoothedLift(rider);
            var (eye, aim) = ToRiderScale(rider, view == ViewMode.TailCam
                ? TailShot(rider, heading)
                : ShoulderShot(rider, heading, lift));
            var position = Glide(ClearWater(eye, AnchorPosition()), responsiveness);
            transform.SetPositionAndRotation(position, Turn(aim - position, responsiveness));
        }

        private void ApplyNoseShot()
        {
            var rider = SteadyRider();
            var (eye, aim) = ToRiderScale(rider, NoseShot(rider, FlatHeading(), SmoothedLift(rider)));
            var position = Glide(ClearWater(eye, AnchorPosition()), NoseResponsiveness);
            // Floored again after the glide: a slow eye on a fast ride lags
            // toward the rider's own z.
            position.z = Mathf.Max(position.z, rider.z + NoseShoreFloor * SurferRig.Scale);
            transform.SetPositionAndRotation(position, Turn(aim - position, NoseTurnResponsiveness));
        }
    }
}
