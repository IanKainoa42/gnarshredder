using UnityEngine;
using UnityEngine.Rendering;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Procedural capsule stick figure standing on the board. Purely visual:
    /// selects a pose from board speed/steer via <see cref="RiderPoseSolver"/>
    /// and blends joints toward it. Applies no forces.
    /// </summary>
    public sealed class StickRider : MonoBehaviour
    {
        private const float BlendRate = 14f;

        /// <summary>How long the board has to run with the wave before a
        /// pop-up is accepted. Short on purpose — this is a sanity check that
        /// the wave has the board, not a waiting period, and every tenth of a
        /// second here is felt as swipe lag.</summary>
        private const float RideConfirmSeconds = 0.25f;

        /// <summary>The confirm timer bleeds down at this multiple of real time
        /// instead of snapping to zero. A single frame where the velocity dot
        /// dips — spray, a lull between rollers, a nudge off the face — used to
        /// throw away the whole confirmation and restart it, which is what put
        /// a dead window under the swipe.</summary>
        private const float RideDecayRate = 2f;

        /// <summary>How long a stand request stays live after the player lets
        /// go. The request is a tap, not a hold — pressing it a beat early, as
        /// the wave is still gathering under the board, is how a real take-off
        /// is timed, and without a buffer that press lands on a tick where the
        /// speed or wave check has not passed yet and is silently thrown away.
        /// The player reads that as a broken button.</summary>
        private static float StandBufferSeconds => ControlTuning.StandBufferSeconds;

        /// <summary>How much of the wipeout stress a rider still folded in the
        /// crouch takes. A deep crouch is the most stable stance there is, so
        /// holding it for <see cref="RiderPoseSolver.CrouchSeconds"/> must not
        /// hand the extra time straight back as a fall.</summary>
        private const float CrouchStressRelief = 0.35f;

        /// <summary>Leg segment lengths. The knee hangs a thigh below the hip
        /// and the foot a shin below the knee, so these set how far the feet
        /// fall from the pelvis at a given fold.</summary>
        public const float ThighLength = 0.42f;

        public const float ShinLength = 0.4f;

        /// <summary>Arm segment length and where the shoulders sit on the
        /// chest. <see cref="BuildFigure"/> and the reach test read the same
        /// three numbers, so an arm pose authored against one cannot drift
        /// from the rig the other builds.</summary>
        public const float ArmLength = 0.55f;

        public const float ShoulderHalfWidth = 0.2f;

        public const float ShoulderHeight = 0.45f;

        public const float HipHalfWidth = 0.11f;

        /// <summary>Where the hand lands, in chest space, for an arm carrying
        /// this local euler. Chest +x is the rider's right, so a left hand
        /// with a positive x has swung across the body.</summary>
        public static Vector3 HandOffset(Vector3 armEuler, bool left)
        {
            var shoulder = new Vector3(left ? -ShoulderHalfWidth : ShoulderHalfWidth, ShoulderHeight, 0f);
            return shoulder + Quaternion.Euler(armEuler) * (Vector3.down * ArmLength);
        }

        /// <summary>Where the knee and the foot land, in pelvis space, for a
        /// leg carrying these local eulers. The shin hangs off the thigh, so
        /// its euler is read in the thigh's frame exactly as the rig nests the
        /// two transforms; a foot computed any other way would agree with the
        /// pose table but not with what is on screen.</summary>
        public static void LegOffsets(Vector3 thighEuler, Vector3 shinEuler, bool left, out Vector3 knee, out Vector3 foot)
        {
            var hip = new Vector3(left ? -HipHalfWidth : HipHalfWidth, 0f, 0f);
            var thigh = Quaternion.Euler(left ? thighEuler : Reflected(thighEuler));
            knee = hip + thigh * (Vector3.down * ThighLength);
            var shin = thigh * Quaternion.Euler(left ? shinEuler : Reflected(shinEuler));
            foot = knee + shin * (Vector3.down * ShinLength);
        }

        /// <summary>How hard the water slows a tumbling body, per second.</summary>
        private const float TumbleDrag = 1.8f;

        /// <summary>Gravity on a body that is mostly in the water rather than
        /// falling through air.</summary>
        private const float TumbleGravity = 0.5f;

        /// <summary>How deep the wash holds the rider's root below the surface.</summary>
        private const float WashDepth = 0.35f;

        /// <summary>How much of the throw a lip hit aims shoreward, on top of
        /// the shove off the rail. The rail decides which way a rider falls; the
        /// lip decides how far in front of the wave they land.</summary>
        private const float LipShoveShare = 0.8f;

        /// <summary>Standing height used when the rig has not been built yet —
        /// thigh plus shin plus chest plus head, near enough.</summary>
        private const float StandingHeight = 1.5f;

        /// <summary>Half the head, so the body segment ends at the crown rather
        /// than the neck joint.</summary>
        private const float HeadTopOffset = 0.12f;

        private SurfboardBody _board;
        private WaterQueryService _water;
        private BarrelLipRenderer _lip;
        private Material _material;
        private float _rideTimer;

        // Where on the board the rider belongs. Captured once, restored exactly
        // on remount — lerping back toward zero would quietly undo the foot
        // plant the pose solve depends on.
        private Transform _mount;
        private Vector3 _mountPosition;
        private Quaternion _mountRotation;

        private float _standRequest;
        private float _standSeconds;
        private float _wipeoutTimer;
        private float _standGrace;
        private Vector3 _tumbleVelocity;
        private Vector3 _tumbleSpin;

        private Transform _pelvis;
        private Transform _chest;
        private Transform _head;
        private Transform _armLeft;
        private Transform _armRight;
        private Transform _thighLeft;
        private Transform _shinLeft;
        private Transform _thighRight;
        private Transform _shinRight;

        public RiderPose Pose { get; private set; }

        /// <summary>Composure left, 1 down to 0. At zero the rider comes off.
        /// Read by the HUD so a near miss is visible rather than mysterious.</summary>
        public float Balance { get; private set; } = 1f;

        /// <summary>What the board is asking of the rider right now, in units of
        /// what they can hold indefinitely. Above 1 the meter is draining.</summary>
        public float Stress { get; private set; }

        /// <summary>The rider is off the board and in the wash. Consumers must
        /// read this rather than inferring it from <see cref="Pose"/> — a pose
        /// frozen mid-tumble still reports as standing, and the camera would
        /// hold the riding shot on somebody being rag-dolled.</summary>
        public bool Wiped => _wipeoutTimer > 0f;

        /// <summary>How hard the lip is landing on the rider's body this frame.
        /// Zero clear of the curl, about <see
        /// cref="WipeoutSolver.KnockdownSeverity"/> when it has them. Read by
        /// the HUD, and the reason a wipeout under the lip is violent rather
        /// than the same polite spill as running the nose under.</summary>
        public float LipSeverity { get; private set; }

        /// <summary>Fraction of the rider's body the falling water covered on
        /// the last measured hit. Diagnostic.</summary>
        public float LipBodyFraction { get; private set; }

        /// <summary>Whether a pop-up would actually be accepted right now: the
        /// board is running with a wave and carrying enough speed for
        /// <see cref="RiderPoseSolver"/> to stand the rider up. The gesture
        /// only opens the gate — on flat water the perfect swipe does nothing —
        /// so the HUD reads this to say when the gate is open rather than
        /// leaving the player pushing at a wall.</summary>
        public bool RideReady { get; private set; }

        public void Bind(SurfboardBody board)
        {
            _board = board;
        }

        /// <summary>The wash needs a surface to hold the body at, and the rider
        /// leaves the board's hierarchy while it has them.</summary>
        public void BindWater(WaterQueryService water)
        {
            _water = water;
        }

        /// <summary>The overturning lip, so the rider can be hit by it. The
        /// heightfield cannot fold over itself, so this geometry is the only
        /// description of water hanging above the rider's head — see
        /// <see cref="LipImpact"/>. Optional: without it the rider simply never
        /// takes a lip hit.</summary>
        public void BindLip(BarrelLipRenderer lip)
        {
            _lip = lip;
        }

        public void Awake()
        {
            _mount = transform.parent;
            _mountPosition = transform.localPosition;
            _mountRotation = transform.localRotation;
            BuildFigure();
        }

        /// <summary>True while a replay dictates the pose. The pose solver,
        /// the balance meter and the lip all stand down: what happened to this
        /// rider already happened, and the recording says when they fell.</summary>
        public bool ReplayDriven { get; private set; }

        private RiderPose _replayPose = RiderPose.Prone;
        private bool _replayWiped;

        public void SetReplayDriven(bool value)
        {
            if (ReplayDriven == value)
            {
                return;
            }

            ReplayDriven = value;
            _replayPose = RiderPose.Prone;
            _replayWiped = false;
            // Both directions start from the mount: a live tumble must not
            // carry into the replay, and a replayed one must not carry out.
            Remount();
        }

        public void SetReplayFrame(RiderPose pose, bool wiped)
        {
            _replayPose = pose;
            _replayWiped = wiped;
        }

        public void Update()
        {
            if (ReplayDriven)
            {
                UpdateReplay();
                return;
            }

            if (_wipeoutTimer > 0f)
            {
                Tumble(Time.deltaTime);
                return;
            }

            if (_board != null)
            {
                var velocity = _board.Body != null ? _board.Body.linearVelocity : Vector3.zero;
                var flat = new Vector3(velocity.x, 0f, velocity.z);
                var sample = _board.CenterSample;
                var waveDirection = sample.IsValid
                    ? new Vector3(sample.BreakerDirection.x, 0f, sample.BreakerDirection.y)
                    : Vector3.forward;
                // Being mowed backward by whitewash while paddling out counts as
                // "moving with the wave" — the board-forward dot keeps the rider
                // prone unless the board is actually running nose-first.
                var boardForward = _board.transform.forward;
                var forwardFlat = new Vector3(boardForward.x, 0f, boardForward.z);
                var movingWithWave = flat.magnitude > 0.5f &&
                                     Vector3.Dot(flat.normalized, waveDirection.normalized) > 0.25f &&
                                     Vector3.Dot(flat, forwardFlat) > 0f;
                _rideTimer = movingWithWave
                    ? Mathf.Min(_rideTimer + Time.deltaTime, RideConfirmSeconds)
                    : Mathf.Max(0f, _rideTimer - Time.deltaTime * RideDecayRate);
                RideReady = _rideTimer >= RideConfirmSeconds &&
                            _board.Speed >= RiderPoseSolver.PopUpSpeed;
                // Two separate memories, deliberately not merged. The stand
                // request is the player committing to the wave and is required
                // to leave the deck, but it can never stand a rider on flat
                // water — the solver still wants the wave and the speed.
                // "Already up" is last tick's pose and is what lets the solver
                // switch to its ride-it-out threshold; merging them would let
                // the button cheat past the wave check.
                _standRequest = _board.Standing
                    ? StandBufferSeconds
                    : Mathf.Max(0f, _standRequest - Time.deltaTime);
                var alreadyStanding = StandsOnTheBoard(Pose);
                _standSeconds = alreadyStanding ? _standSeconds + Time.deltaTime : 0f;
                Pose = RiderPoseSolver.Select(
                    _board.Speed,
                    _board.Steer,
                    _rideTimer >= RideConfirmSeconds,
                    _board.Sitting,
                    _standRequest > 0f,
                    alreadyStanding,
                    _standSeconds);

                // The request is spent the moment it lands, so one press is one
                // take-off: a rider knocked prone mid-buffer has to ask again.
                if (StandsOnTheBoard(Pose))
                {
                    _standRequest = 0f;
                }

                // A fall in progress outlives the pose that started it. A bore
                // running the board down drops the pose to prone the moment it
                // bites, so gating on this tick's pose alone would let the very
                // thing that beats a rider hand their meter straight back.
                _standGrace = WipeoutSolver.StepGrace(
                    _standGrace, StandsOnTheBoard(Pose), Time.deltaTime);
                var footed = StandsOnTheBoard(Pose) || _standGrace > 0f;

                Stress = footed
                    ? WipeoutSolver.Stress(
                        _board.transform.up,
                        _board.CenterSample.IsValid ? _board.CenterSample.SurfaceNormal : Vector3.up,
                        _board.SubmergedFraction,
                        _board.CenterSample.IsValid ? _board.CenterSample.RollerEnergy : 0f,
                        _board.Steer,
                        _board.Speed)
                    : 0f;
                if (Pose == RiderPose.PopUp)
                {
                    Stress *= CrouchStressRelief;
                }
                Balance = WipeoutSolver.Step(Balance, Stress, Time.deltaTime);

                // The lip is measured after the crouch discount and kept out of
                // the stress budget on purpose. That budget's square-law drain
                // exists so no spike can throw a rider, and several tonnes of
                // water landing on somebody's chest is exactly the spike that
                // has to — a crouch is the most stable stance there is against a
                // rail, and no help at all against the ceiling coming down.
                var hit = MeasureLipHit();
                LipSeverity = footed ? hit.Severity : 0f;
                LipBodyFraction = footed ? hit.BodyFraction : 0f;
                if (footed && WipeoutSolver.Knockdown(LipSeverity))
                {
                    BeginWipeout(WipeoutSolver.Impact(LipSeverity), hit.Push);
                    return;
                }

                if (footed)
                {
                    Balance = WipeoutSolver.StepLipHit(Balance, LipSeverity, Time.deltaTime);
                }

                if (Balance <= 0f && footed)
                {
                    var impact = Mathf.Max(WipeoutSolver.BaseImpact, WipeoutSolver.Impact(LipSeverity));
                    BeginWipeout(impact, hit.Push);
                    return;
                }

                // Clipped but still aboard: the stance breaks and they ride it
                // out of a crouch. Restarting the crouch dwell rather than
                // writing the pose is what makes it stick — the solver re-derives
                // the pose every frame and would stand them straight back up.
                if (footed && WipeoutSolver.Staggers(LipSeverity) && StandsOnTheBoard(Pose))
                {
                    _standSeconds = 0f;
                    Pose = RiderPose.PopUp;
                }
            }

            ApplyPose(Pose, 1f - Mathf.Exp(-BlendRate * Time.deltaTime));
        }

        private void UpdateReplay()
        {
            if (_replayWiped)
            {
                if (_wipeoutTimer <= 0f)
                {
                    BeginWipeout(WipeoutSolver.BaseImpact, Vector3.zero);
                }

                // The recording, not the timer, says when they are back on
                // the board — keep the tumble alive until the frames change.
                _wipeoutTimer = Mathf.Max(_wipeoutTimer, 1f);
                Tumble(Time.deltaTime);
                return;
            }

            if (_wipeoutTimer > 0f)
            {
                Remount();
            }

            Pose = _replayPose;
            ApplyPose(Pose, 1f - Mathf.Exp(-BlendRate * Time.deltaTime));
        }

        /// <summary>Poses that have the rider's weight on their feet — the only
        /// ones there is anything to fall off.</summary>
        public static bool StandsOnTheBoard(RiderPose pose)
        {
            return pose == RiderPose.PopUp || pose == RiderPose.Riding || pose == RiderPose.Carving;
        }

        /// <summary>What the drawn lip is doing to this rider's body. Measured
        /// against the real rig — the feet on the deck and the top of the head —
        /// so a crouched rider genuinely presents less of themselves to it.</summary>
        private LipHit MeasureLipHit()
        {
            if (_lip == null || _board == null)
            {
                return default;
            }

            var position = transform.position;
            if (!_lip.TryDrawnColumn(position, out var column, out var crest))
            {
                return default;
            }

            // Both sides are taken as drawn, in world space. The rider root
            // carries SurferRig.VisualLift and the lip mesh does not, so this
            // comparison is the one the player is looking at — do not "correct"
            // the lift out of it without also displacing the lip.
            var bottom = position.y;
            var scale = transform.lossyScale.y;
            var top = _head != null ? _head.position.y + HeadTopOffset * scale : bottom + StandingHeight * scale;
            var sample = _board.CenterSample;
            var velocity = _board.Body != null ? _board.Body.linearVelocity : Vector3.zero;
            return LipImpact.Measure(
                column, crest, position, bottom, top, velocity, Celerity(sample));
        }

        /// <summary>How fast the wave is running where the board is. The crest
        /// sheet knows when it is alive; otherwise shallow-water speed from the
        /// total depth, which is the same measure the lip renderer is led by.</summary>
        private static float Celerity(WaveSample sample)
        {
            if (!sample.IsValid)
            {
                return 0f;
            }

            if (sample.HasCrestSheet)
            {
                var crest = new Vector2(sample.CrestVelocity.x, sample.CrestVelocity.z);
                if (crest.sqrMagnitude > 1e-4f)
                {
                    return crest.magnitude;
                }
            }

            return Mathf.Sqrt(9.81f * Mathf.Max(0.05f, sample.Depth + sample.SurfaceHeight));
        }

        /// <summary>Puts the rider in the water. <paramref name="impact"/> is how
        /// hard they were hit, 0 to 1: it sets how far they are thrown, how fast
        /// they tumble and how long the wash keeps them, so a clip is a stumble
        /// and a barrel to the chest is a beating. <paramref name="push"/> is the
        /// direction the water was travelling, zero for a fall that was nobody's
        /// fault but the rider's.</summary>
        private void BeginWipeout(float impact, Vector3 push)
        {
            impact = Mathf.Clamp01(impact);
            _wipeoutTimer = WipeoutSolver.RecoveryFor(impact);

            // The deck's normal is where the rider's weight is not: a board
            // rolled onto its right rail throws them off to the left.
            var lean = Vector3.ProjectOnPlane(_board.transform.up, Vector3.up);
            var away = lean.sqrMagnitude > 1e-3f ? -lean.normalized : _board.transform.forward;
            var velocity = _board.Body != null ? _board.Body.linearVelocity : Vector3.zero;
            var shove = Vector3.ProjectOnPlane(push, Vector3.up);
            shove = shove.sqrMagnitude > 1e-6f ? shove.normalized : Vector3.zero;
            var throwSpeed = WipeoutSolver.ThrowFor(impact);
            var thrown = away * throwSpeed + shove * (throwSpeed * LipShoveShare);
            _tumbleVelocity = velocity + thrown + Vector3.up * WipeoutSolver.LiftFor(impact);
            // Tumble about an axis across whichever way they were actually
            // thrown, so a rider driven shoreward by the lip goes over the falls
            // rather than cartwheeling off the rail they were not on.
            var axis = thrown.sqrMagnitude > 1e-6f ? thrown.normalized : away;
            _tumbleSpin = Vector3.Cross(Vector3.up, axis).normalized * WipeoutSolver.SpinFor(impact);

            // The board is deliberately not touched: standing is the input
            // layer's flag and writing it here would be overwritten next frame
            // anyway. What actually costs the rider their feet is the ride
            // timer, which Remount clears — they have to make the wave carry
            // them again before they can stand.
            transform.SetParent(_mount != null ? _mount.parent : null, worldPositionStays: true);
        }

        private void Tumble(float deltaTime)
        {
            if (_board == null || _mount == null)
            {
                // The board was despawned while the rider was detached from it,
                // so nothing is going to collect this object but us.
                Destroy(gameObject);
                return;
            }

            _wipeoutTimer -= deltaTime;
            _tumbleVelocity += Physics.gravity * (deltaTime * TumbleGravity);
            _tumbleVelocity -= _tumbleVelocity * Mathf.Min(1f, TumbleDrag * deltaTime);

            var position = transform.position + _tumbleVelocity * deltaTime;
            if (_water != null &&
                _water.TrySample(new Vector2(position.x, position.z), out var sample) && sample.IsValid)
            {
                var floor = sample.SurfaceHeight - WashDepth;
                if (position.y < floor)
                {
                    position.y = floor;
                    _tumbleVelocity.y = Mathf.Max(_tumbleVelocity.y, 0f);
                }
            }

            transform.position = position;
            transform.rotation = Quaternion.Euler(_tumbleSpin * deltaTime) * transform.rotation;
            ApplyPose(RiderPose.Prone, 1f - Mathf.Exp(-BlendRate * 0.5f * deltaTime));

            if (_wipeoutTimer <= 0f)
            {
                Remount();
            }
        }

        private void Remount()
        {
            _wipeoutTimer = 0f;
            _standGrace = 0f;
            Balance = 1f;
            Stress = 0f;
            LipSeverity = 0f;
            LipBodyFraction = 0f;
            Pose = RiderPose.Prone;
            _rideTimer = 0f;
            _standRequest = 0f;
            _standSeconds = 0f;
            transform.SetParent(_mount, worldPositionStays: false);
            transform.localPosition = _mountPosition;
            transform.localRotation = _mountRotation;
            // Detached with worldPositionStays the root's scale was baked into
            // the local one; back under the scaled root it would compound.
            transform.localScale = Vector3.one;
            ApplyPose(RiderPose.Prone, 1f);
        }

        public void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
        }

        private void BuildFigure()
        {
            _material = CreateMaterial(new Color(0.92f, 0.22f, 0.15f));

            _pelvis = new GameObject("Pelvis").transform;
            _pelvis.SetParent(transform, false);

            _chest = Limb("Chest", _pelvis, Vector3.zero, 0.5f, 0.16f, up: true);
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            Destroy(head.GetComponent<Collider>());
            head.GetComponent<MeshRenderer>().sharedMaterial = _material;
            _head = head.transform;
            _head.SetParent(_chest, false);
            _head.localPosition = new Vector3(0f, 0.62f, 0f);
            // Longer front to back than side to side. A sphere is the same
            // shape from every angle, so the neck could turn all it liked and
            // nothing on screen would move; this is the least geometry that
            // makes the gaze readable.
            _head.localScale = new Vector3(0.2f, 0.23f, 0.26f);

            _armLeft = Limb("Arm L", _chest, new Vector3(-ShoulderHalfWidth, ShoulderHeight, 0f), ArmLength, 0.09f, up: false);
            _armRight = Limb("Arm R", _chest, new Vector3(ShoulderHalfWidth, ShoulderHeight, 0f), ArmLength, 0.09f, up: false);
            _thighLeft = Limb("Thigh L", _pelvis, new Vector3(-HipHalfWidth, 0f, 0f), ThighLength, 0.11f, up: false);
            _shinLeft = Limb("Shin L", _thighLeft, new Vector3(0f, -ThighLength, 0f), ShinLength, 0.09f, up: false);
            _thighRight = Limb("Thigh R", _pelvis, new Vector3(HipHalfWidth, 0f, 0f), ThighLength, 0.11f, up: false);
            _shinRight = Limb("Shin R", _thighRight, new Vector3(0f, -ThighLength, 0f), ShinLength, 0.09f, up: false);

            ApplyPose(RiderPose.Prone, 1f);
        }

        private Transform Limb(string name, Transform parent, Vector3 localPosition, float length, float thickness, bool up)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = localPosition;

            var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = name + " Visual";
            Destroy(visual.GetComponent<Collider>());
            visual.GetComponent<MeshRenderer>().sharedMaterial = _material;
            visual.transform.SetParent(joint, false);
            var half = length * 0.5f;
            visual.transform.localPosition = new Vector3(0f, up ? half : -half, 0f);
            visual.transform.localScale = new Vector3(thickness, half, thickness);
            return joint;
        }

        private void ApplyPose(RiderPose pose, float blend)
        {
            GetPoseTargets(
                pose,
                Stance,
                out var pelvisPosition,
                out var pelvisEuler,
                out var armLeftEuler,
                out var armRightEuler,
                out var thighEuler,
                out var shinEuler);
            var chestEuler = Vector3.zero;

            if (_board != null)
            {
                ApplyWeightShift(
                    pose,
                    _board.WeightShift,
                    ControlTuning.Board.StanceOffset,
                    ref pelvisPosition,
                    ref pelvisEuler,
                    ref chestEuler,
                    ref armLeftEuler,
                    ref armRightEuler,
                    ref thighEuler,
                    ref shinEuler);
                ApplyPump(pose, _board.Pump, ref pelvisPosition, ref thighEuler, ref shinEuler);
            }

            // Feet last: the pose's pelvis height and the weight shift are both
            // authored by eye, and either can push the soles through the deck.
            // Standing the pelvis on top of its own leg fold is the only thing
            // that keeps them on the board.
            pelvisPosition.y = GroundedPelvisHeight(
                pose, pelvisPosition.y, pelvisEuler.x, thighEuler.x, shinEuler.x);

            _pelvis.localPosition = Vector3.Lerp(_pelvis.localPosition, pelvisPosition, blend);
            BlendJoint(_pelvis, pelvisEuler, blend);
            BlendJoint(_chest, chestEuler, blend);
            BlendRotation(_head, HeadRotation(pelvisEuler, chestEuler), blend);
            BlendJoint(_armLeft, armLeftEuler, blend);
            BlendJoint(_armRight, armRightEuler, blend);
            // The right leg is the left leg reflected across the board, which is
            // what hangs the sitting straddle one leg down each rail. The shin
            // takes the same reflection as the thigh: it carries no yaw or roll
            // in any pose authored so far, but a pose that gave it one would
            // otherwise splay a single knee and read as a broken joint.
            BlendJoint(_thighLeft, thighEuler, blend);
            BlendJoint(_thighRight, Reflected(thighEuler), blend);
            BlendJoint(_shinLeft, shinEuler, blend);
            BlendJoint(_shinRight, Reflected(shinEuler), blend);
        }

        /// <summary>Folds the board's weight shift into an authored pose.
        ///
        /// Static and public because the stance symmetry lives in this
        /// arithmetic rather than in the rig: a goofy rider under a given lean
        /// has to come out as the exact mirror of a regular rider under the
        /// opposite lean, and the test that pins that has to drive the same
        /// numbers the rig does. It holds here even though the offsets land on
        /// an already-mirrored pose, because every lateral term is odd in the
        /// shift and the two arms carry equal and opposite ones — flip the
        /// lean, flip the offset, and the reflection puts it back.</summary>
        public static void ApplyWeightShift(
            RiderPose pose,
            Vector2 shift,
            float stanceOffset,
            ref Vector3 pelvisPosition,
            ref Vector3 pelvisEuler,
            ref Vector3 chestEuler,
            ref Vector3 armLeftEuler,
            ref Vector3 armRightEuler,
            ref Vector3 thighEuler,
            ref Vector3 shinEuler)
        {
            // Longitudinal weight shift: lean forward into glide or back onto tail
            pelvisPosition.z += shift.y * 0.16f;
            pelvisPosition.y += shift.y > 0f ? -shift.y * 0.04f : 0f;
            // Lateral weight shift: bank hips and twist torso into the carve
            pelvisPosition.x += shift.x * 0.16f;
            pelvisEuler.z += -shift.x * 24f;
            pelvisEuler.y += -shift.x * 18f;

            if (!StandsOnTheBoard(pose))
            {
                return;
            }

            // Stand where a surfer stands: behind the middle of the board, back
            // foot over the fins. Prone and seated poses are already laid out
            // along the deck, so this is a standing-only move and it has to
            // match the physics stance in SurfboardPhysics.ComputeCenterOfMass
            // or the drawn rider and the mass he swings end up in two places.
            pelvisPosition.z += stanceOffset;

            // Athletic crouch into carves: lower hips and flex knees
            var carveAmount = Mathf.Abs(shift.x);
            pelvisPosition.y -= carveAmount * 0.07f;
            thighEuler.x -= carveAmount * 14f;
            shinEuler.x += carveAmount * 18f;

            // Hip and shoulder separation. A surfer's chest leads the hips into
            // a turn and stays open toward the wave instead of travelling with
            // the pelvis; a spine welded straight is the clearest tell that a
            // figure is being carried by the board rather than riding it.
            chestEuler.y += -shift.x * 20f;
            chestEuler.z += shift.x * 8f;

            // Counterbalance arms: inside arm reaches toward water/face, outside arm swings across
            var lateral = shift.x;
            armLeftEuler.x += lateral * 22f;
            armLeftEuler.z += -lateral * 26f;
            armLeftEuler.y += lateral * 16f;

            armRightEuler.x += -lateral * 22f;
            armRightEuler.z += -lateral * 26f;
            armRightEuler.y += lateral * 16f;

            // Pumping longitudinal drive: reach arms forward in trim, flare on stall
            armLeftEuler.x += shift.y * 14f;
            armRightEuler.x += shift.y * 14f;
        }

        /// <summary>Sinks the rider into a pump stroke. The stroke's envelope
        /// jumps when the device is pressed down and runs out over the stroke
        /// length, so the knees fold on the press and the rider rises back out
        /// of it as the board is driven down the face — load, then unweight.
        /// Standing only: prone and seated poses have no legs under them.
        /// Pitch-only on the legs, so the grounding pass after it still sees a
        /// chain it can stand on the deck.</summary>
        public static void ApplyPump(
            RiderPose pose,
            float pump,
            ref Vector3 pelvisPosition,
            ref Vector3 thighEuler,
            ref Vector3 shinEuler)
        {
            if (!StandsOnTheBoard(pose) || pump <= 0f)
            {
                return;
            }

            var compress = Mathf.Clamp01(pump);
            pelvisPosition.y -= compress * 0.12f;
            thighEuler.x -= compress * 22f;
            shinEuler.x += compress * 30f;
        }

        /// <summary>An euler reflected across the board's long axis: the pitch
        /// survives, the yaw and the roll flip. It is the whole of what a goofy
        /// stance is, and the same reflection is what hangs the right leg down
        /// the opposite rail from the left.</summary>
        public static Vector3 Reflected(Vector3 euler) => new Vector3(euler.x, -euler.y, -euler.z);

        /// <summary>How much of the torso's rotation the neck takes back.</summary>
        public const float HeadFreedom = 0.7f;

        /// <summary>The head's local rotation: a partial inverse of everything
        /// the spine below it is doing. The head is the one part of a surfer
        /// that does not travel with the body — it levels out of the paddling
        /// arch instead of driving into the deck, and once the stance yaw
        /// appears it swings from facing across the board to looking down the
        /// line. Welded to the chest it reads as a mannequin the board is
        /// carrying.
        ///
        /// A partial inverse rather than a negated euler, because the negation
        /// is only the inverse for one axis at a time. Both forms mirror the
        /// same way, so the goofy rider looks down his own line.</summary>
        public static Quaternion HeadRotation(Vector3 pelvisEuler, Vector3 chestEuler)
        {
            var spine = Quaternion.Euler(pelvisEuler) * Quaternion.Euler(chestEuler);
            return Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(spine), HeadFreedom);
        }

        /// <summary>How far below the pelvis the sole ends up, in rider-root
        /// metres. Unity composes euler angles as Ry.Rx.Rz, and Ry leaves the
        /// y component of a vector alone, so a limb chain carrying only pitch
        /// collapses to the summed pitches — which is why the pelvis yaw of the
        /// surf stance drops out of this entirely. Roll does not collapse, but
        /// the only roll here is the carve lean at 14 degrees, worth under two
        /// centimetres of lift: it can never push a foot down.</summary>
        public static float FootDrop(float pelvisPitch, float thighPitch, float shinPitch)
        {
            var thigh = (pelvisPitch + thighPitch) * Mathf.Deg2Rad;
            var shin = thigh + shinPitch * Mathf.Deg2Rad;
            return ThighLength * Mathf.Cos(thigh) + ShinLength * Mathf.Cos(shin);
        }

        /// <summary>The pelvis height that keeps this pose's soles on the deck.
        /// Never lowers a pose — the authored height wins wherever it already
        /// clears — so the silhouette the art asked for survives everywhere it
        /// was reachable in the first place.</summary>
        public static float GroundedPelvisHeight(
            RiderPose pose, float authoredHeight, float pelvisPitch, float thighPitch, float shinPitch)
        {
            return PlantsItsFeet(pose)
                ? Mathf.Max(authoredHeight, SurferRig.DeckTopAboveRider + FootDrop(pelvisPitch, thighPitch, shinPitch))
                : authoredHeight;
        }

        /// <summary>Whether the pose puts both soles on the deck. Sitting is the
        /// exception on purpose: the legs straddle the rails and hang in the
        /// water, and its thigh yaw/roll break the pitch-only collapse
        /// <see cref="FootDrop"/> relies on.</summary>
        public static bool PlantsItsFeet(RiderPose pose) => pose != RiderPose.Sitting;

        private static void BlendJoint(Transform joint, Vector3 targetEuler, float blend)
        {
            joint.localRotation = Quaternion.Slerp(joint.localRotation, Quaternion.Euler(targetEuler), blend);
        }

        private static void BlendRotation(Transform joint, Quaternion target, float blend)
        {
            joint.localRotation = Quaternion.Slerp(joint.localRotation, target, blend);
        }

        /// <summary>Which foot goes forward. Only mirrors the authored pose —
        /// the weight shift the board feeds in below stays in board space,
        /// because banking left is banking left whichever way the rider
        /// stands.</summary>
        public RiderStance Stance { get; set; } = RiderStance.Regular;

        /// <summary>The authored targets reflected across the board's long
        /// axis for a goofy-footer. A reflection negates the y and z of every
        /// euler and swaps the limbs it maps onto each other; the thighs and
        /// shins are left alone because the rig already builds the right thigh
        /// as the mirror of the left, so the pair is its own reflection. The
        /// pitch components survive untouched, which is what keeps
        /// <see cref="GroundedPelvisHeight"/> giving the same answer in either
        /// stance.</summary>
        public static void GetPoseTargets(
            RiderPose pose,
            RiderStance stance,
            out Vector3 pelvisPosition,
            out Vector3 pelvisEuler,
            out Vector3 armLeftEuler,
            out Vector3 armRightEuler,
            out Vector3 thighEuler,
            out Vector3 shinEuler)
        {
            GetPoseTargets(
                pose, out pelvisPosition, out pelvisEuler,
                out armLeftEuler, out armRightEuler, out thighEuler, out shinEuler);
            if (stance != RiderStance.Goofy)
            {
                return;
            }

            pelvisPosition.x = -pelvisPosition.x;
            pelvisEuler = new Vector3(pelvisEuler.x, -pelvisEuler.y, -pelvisEuler.z);
            var left = new Vector3(armRightEuler.x, -armRightEuler.y, -armRightEuler.z);
            var right = new Vector3(armLeftEuler.x, -armLeftEuler.y, -armLeftEuler.z);
            armLeftEuler = left;
            armRightEuler = right;
        }

        /// <summary>Authored joint targets per pose. Public so the foot-on-deck
        /// test drives the same numbers the rig does.
        ///
        /// Two signs in here read backwards and were both wrong until measured
        /// rather than eyeballed. The pelvis yaw is positive for a regular
        /// footer: it swings the rider's left hip toward the nose, which is
        /// what "left foot forward" means, and puts his back to the left rail.
        /// The arm roll opens an arm away from the body when it is negative on
        /// the left and positive on the right; authored the other way round,
        /// as all five poses were, both hands swing across the chest and past
        /// the opposite hip. <see cref="HandOffset"/> is the way to check.</summary>
        public static void GetPoseTargets(
            RiderPose pose,
            out Vector3 pelvisPosition,
            out Vector3 pelvisEuler,
            out Vector3 armLeftEuler,
            out Vector3 armRightEuler,
            out Vector3 thighEuler,
            out Vector3 shinEuler)
        {
            switch (pose)
            {
                case RiderPose.PopUp:
                    // The compressed crouch, hands down to the rails. The knee
                    // fold is what makes this read, not the authored height:
                    // GroundedPelvisHeight lifts every standing pose to keep
                    // its soles on the deck, so the authored y is slack and the
                    // summed pitches set where the pelvis actually lands. At a
                    // 85 degree knee the crouch sat at 0.63 against carving's
                    // 0.77 — fourteen centimetres, which read as "hard to see".
                    // Folding to 112 drops it to 0.49, twice the separation.
                    pelvisPosition = new Vector3(0f, 0.30f, 0f);
                    pelvisEuler = new Vector3(34f, 70f, 0f);
                    armLeftEuler = new Vector3(72f, 0f, -28f);
                    armRightEuler = new Vector3(72f, 0f, 28f);
                    thighEuler = new Vector3(-95f, 0f, 0f);
                    shinEuler = new Vector3(112f, 0f, 0f);
                    break;
                case RiderPose.Riding:
                    pelvisPosition = new Vector3(0f, 0.62f, 0f);
                    pelvisEuler = new Vector3(8f, 70f, 0f);
                    armLeftEuler = new Vector3(0f, 0f, -62f);
                    armRightEuler = new Vector3(0f, 0f, 62f);
                    thighEuler = new Vector3(-28f, 0f, 0f);
                    shinEuler = new Vector3(34f, 0f, 0f);
                    break;
                case RiderPose.Carving:
                    pelvisPosition = new Vector3(0f, 0.5f, 0f);
                    pelvisEuler = new Vector3(18f, 70f, 0f);
                    armLeftEuler = new Vector3(-15f, 0f, -78f);
                    armRightEuler = new Vector3(15f, 0f, 78f);
                    thighEuler = new Vector3(-44f, 0f, 0f);
                    shinEuler = new Vector3(52f, 0f, 0f);
                    break;
                case RiderPose.Sitting:
                    // Astride the board, torso upright facing the nose, legs
                    // dangling one off each rail — the pivot-and-wait stance.
                    // The seat height is the deck, not a guess: sitting is the
                    // one pose GroundedPelvisHeight leaves alone, so nothing
                    // downstream corrects it. At the authored 0.4 the hip rode
                    // 0.37 m over the deck — near three times the prone hip —
                    // and once the legs stopped splaying backwards and started
                    // hanging, that gap read as a rider levitating over his own
                    // board. A straddled hip sits about where a prone one does.
                    pelvisPosition = new Vector3(0f, 0.17f, -0.15f);
                    pelvisEuler = new Vector3(5f, 0f, 0f);
                    armLeftEuler = new Vector3(10f, 0f, -28f);
                    armRightEuler = new Vector3(10f, 0f, 28f);
                    // Rolled out over the rails, not across them. A positive
                    // roll on the left thigh swings that knee toward +x, which
                    // is the board's right — authored that way, the straddle
                    // came out with the legs crossed and each shin hanging down
                    // the wrong rail. The thigh barely pitches back: the legs
                    // hang, and the knee bend is what trails the shins into the
                    // water rather than sticking them off the tail.
                    thighEuler = new Vector3(10f, 0f, -40f);
                    shinEuler = new Vector3(15f, 0f, 40f);
                    break;
                default: // Prone — paddling flat on the deck, head toward the nose.
                    pelvisPosition = new Vector3(0f, 0.16f, -0.25f);
                    pelvisEuler = new Vector3(82f, 0f, 0f);
                    armLeftEuler = new Vector3(-40f, 0f, -75f);
                    armRightEuler = new Vector3(-40f, 0f, 75f);
                    thighEuler = new Vector3(-4f, 0f, 0f);
                    shinEuler = new Vector3(6f, 0f, 0f);
                    break;
            }
        }

        public static Material CreateMaterial(Color color) => CreateMaterial(color, 0f);

        /// <summary>
        /// <paramref name="emission"/> is what makes a surface survive the neon
        /// look. Water, lip and sparks are all unlit there, so the only light
        /// the board ever gets is the blacklight key — a violet lamp on a
        /// yellow deck, which is very nearly black, and is why the board reads
        /// as missing rather than dark. Emission bypasses the light entirely,
        /// so the board carries its own colour under the blacklight and is
        /// simply washed out by the sun in daylight.
        /// </summary>
        public static Material CreateMaterial(Color color, float emission)
        {
            // Shader.Find and the pipeline's defaultMaterial return null in player
            // builds; the shipped Resources asset is the only reliable source.
            var baseMaterial = Resources.Load<Material>("SurferSolid");
            Material material;
            if (baseMaterial != null)
            {
                material = new Material(baseMaterial);
            }
            else
            {
                var pipeline = GraphicsSettings.currentRenderPipeline;
                var shader = pipeline != null && pipeline.defaultMaterial != null
                    ? pipeline.defaultMaterial.shader
                    : Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    shader = Shader.Find("Hidden/InternalErrorShader");
                }
                material = new Material(shader);
            }

            material.SetColor("_BaseColor", color);
            if (emission > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                material.SetColor("_EmissionColor", color * emission);
            }

            return material;
        }
    }
}
