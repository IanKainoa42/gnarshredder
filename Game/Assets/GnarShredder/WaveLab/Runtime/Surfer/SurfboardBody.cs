using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Rigidbody surfboard floated by four buoyancy probes sampling the cached
    /// wave field. Consumes wave state only through <see cref="WaterQueryService"/>;
    /// never touches solver internals.
    /// </summary>
    public sealed class SurfboardBody : MonoBehaviour
    {
        // Stance blend units per second: the full offset arrives in about a third of a
        // second, matching the pop-up rather than landing in one physics step.
        private const float StanceBlendRate = 3f;

        // Probes sit on a keel line below the deck so the equilibrium submersion
        // (~0.10 m) leaves the deck visibly proud of the waterline.
        private static readonly Vector3[] ProbeOffsets =
        {
            new Vector3(0f, -0.15f, 0.8f),   // nose
            new Vector3(0f, -0.15f, -0.8f),  // tail
            new Vector3(-0.24f, -0.15f, 0f), // left rail
            new Vector3(0.24f, -0.15f, 0f)   // right rail
        };

        private Rigidbody _body;
        private WaterQueryService _query;
        private Material _ownedMaterial;
        private Mesh _ownedMesh;
        private float _steer;
        private float _paddle;
        private Vector2 _targetWeightShift;
        private Vector2 _currentWeightShift;
        private bool _sitting;
        private bool _sprint;
        private bool _standing;
        private float _pump;
        // The stance offset walks in rather than snapping. _standing flips on the pop-up,
        // and a 0.18 m step in the center of mass on that exact frame reads as a kick --
        // the same reason the weight shift itself is rate limited.
        private float _stanceBlend;

        public Rigidbody Body => _body;

        public WaveSample CenterSample { get; private set; }

        public float Speed => _body == null ? 0f : _body.linearVelocity.magnitude;

        public float SubmergedFraction { get; private set; }

        public float Steer => _steer;

        public float Paddle => _paddle;

        public Vector2 WeightShift => _currentWeightShift;

        /// <summary>Sprinting is a hard dig, not a multiplier on an existing
        /// stroke — it implies full effort on its own. Without this, sprint
        /// held without paddle scaled the thrust by a zero paddle and produced
        /// no force at all.</summary>
        public float PaddleEffort => Mathf.Max(_paddle, _sprint ? 1f : 0f);

        public bool Sitting => _sitting;

        public bool Sprinting => _sprint;

        /// <summary>The player is asking to be on their feet. Carried here
        /// rather than read off the input so the rider only ever reads the
        /// board, and it changes no force: it is the pose layer's business, and
        /// <see cref="RiderPoseSolver"/> still refuses it without a wave and
        /// speed underneath.</summary>
        public bool Standing => _standing;

        /// <summary>The pump stroke envelope, 0..1. Carried here so the rider
        /// crouches to the same stroke the board pushes with.</summary>
        public float Pump => _pump;

        public void Bind(WaterQueryService query)
        {
            _query = query;
        }

        public void AttachOwnedMaterial(Material material)
        {
            _ownedMaterial = material;
        }

        public void AttachOwnedMesh(Mesh mesh)
        {
            _ownedMesh = mesh;
        }

        public void OnDestroy()
        {
            if (_ownedMaterial != null)
            {
                Destroy(_ownedMaterial);
                _ownedMaterial = null;
            }
            if (_ownedMesh != null)
            {
                Destroy(_ownedMesh);
                _ownedMesh = null;
            }
        }

        public void SetSteer(float value)
        {
            _steer = Mathf.Clamp(value, -1f, 1f);
        }

        public void SetPaddle(float value)
        {
            _paddle = Mathf.Clamp01(value);
        }

        public void SetWeightShift(Vector2 value)
        {
            _targetWeightShift = new Vector2(
                Mathf.Clamp(value.x, -1f, 1f),
                Mathf.Clamp(value.y, -1f, 1f));
        }

        public void SetSitting(bool value)
        {
            _sitting = value;
        }

        public void SetSprint(bool value)
        {
            _sprint = value;
        }

        public void SetStanding(bool value)
        {
            _standing = value;
        }

        public void SetPump(float value)
        {
            _pump = Mathf.Clamp01(value);
        }

        /// <summary>
        /// Lifts the board out of wherever it ended up and sets it down again at
        /// a clean starting pose. Both velocities go with it: a teleport that
        /// keeps the momentum of a wipeout flings the board across the pool the
        /// instant it lands. Steering, weight and the pop-up are cleared too, so
        /// the rider arrives prone rather than mid-carve over flat water.
        /// </summary>
        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            if (_body != null)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
                _body.position = position;
                _body.rotation = rotation;
            }

            transform.SetPositionAndRotation(position, rotation);
            _steer = 0f;
            _paddle = 0f;
            _targetWeightShift = Vector2.zero;
            _currentWeightShift = Vector2.zero;
            _stanceBlend = 0f;
            _sitting = false;
            _sprint = false;
            _standing = false;
            _pump = 0f;
        }

        public void Awake()
        {
            // Without a collider PhysX falls back to a unit inertia tensor, and the
            // steer torque spins the board violently. Nothing else has colliders, so
            // this never generates contacts.
            if (GetComponent<Collider>() == null)
            {
                var shape = gameObject.AddComponent<BoxCollider>();
                shape.size = new Vector3(0.55f, 0.12f, 1.9f);
            }

            _body = GetComponent<Rigidbody>();
            if (_body == null)
            {
                _body = gameObject.AddComponent<Rigidbody>();
            }

            _body.mass = 70f;
            _body.linearDamping = 0.05f;
            _body.angularDamping = 2.2f;
            _body.maxAngularVelocity = 7.5f;
            // Rider weight sits low so inverted floating is never a stable state.
            _body.centerOfMass = new Vector3(0f, -0.25f, 0f);
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        /// <summary>True while a replay is placing the board each frame. The
        /// rigidbody goes kinematic so the water it is being replayed over
        /// cannot push it off the recorded line.</summary>
        public bool ReplayDriven { get; private set; }

        public void SetReplayDriven(bool value)
        {
            if (ReplayDriven == value)
            {
                return;
            }

            ReplayDriven = value;
            if (_body == null)
            {
                return;
            }

            if (value)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
                _body.isKinematic = true;
                _body.interpolation = RigidbodyInterpolation.None;
            }
            else
            {
                _body.isKinematic = false;
                _body.interpolation = RigidbodyInterpolation.Interpolate;
            }
        }

        /// <summary>Sets the board down on a recorded frame. Only meaningful
        /// while <see cref="ReplayDriven"/>.</summary>
        public void DriveTo(Vector3 position, Quaternion rotation)
        {
            if (_body != null)
            {
                _body.position = position;
                _body.rotation = rotation;
            }

            transform.SetPositionAndRotation(position, rotation);
        }

        public void FixedUpdate()
        {
            if (_query == null || _body == null)
            {
                return;
            }

            if (ReplayDriven)
            {
                // Keep the water sample honest for anyone reading it (the
                // lip measurement, the HUD), apply no forces.
                _query.TrySample(new Vector2(transform.position.x, transform.position.z), out var replayCenter);
                CenterSample = replayCenter;
                return;
            }

            // Read once per tick from the live registry rather than held in a
            // serialized field. The developer tuning panel writes there mid-ride,
            // and a copy taken at spawn would leave every slider inert until the
            // surfer was toggled off and on again.
            var tuning = ControlTuning.Board;

            _currentWeightShift = Vector2.MoveTowards(
                _currentWeightShift,
                _targetWeightShift,
                tuning.WeightShiftRate * Time.fixedDeltaTime);

            _stanceBlend = Mathf.MoveTowards(
                _stanceBlend, _standing ? 1f : 0f, StanceBlendRate * Time.fixedDeltaTime);

            _body.centerOfMass = SurfboardPhysics.ComputeCenterOfMass(
                _currentWeightShift, tuning, _stanceBlend, baseY: -0.25f);

            var submergedTotal = 0f;
            for (var index = 0; index < ProbeOffsets.Length; index++)
            {
                var world = transform.TransformPoint(ProbeOffsets[index]);
                _query.TrySample(new Vector2(world.x, world.z), out var sample);
                var probeVelocity = _body.GetPointVelocity(world);
                var force = SurfboardPhysics.BuoyancyForce(sample, world, probeVelocity, tuning);
                _body.AddForceAtPosition(force, world);
                submergedTotal += SurfboardPhysics.SubmergedFraction(sample, world, tuning);
            }

            SubmergedFraction = submergedTotal / ProbeOffsets.Length;
            _query.TrySample(new Vector2(transform.position.x, transform.position.z), out var center);
            CenterSample = center;

            var hydro = SurfboardPhysics.HydrodynamicForce(
                center,
                _body.linearVelocity,
                transform.forward,
                transform.up,
                _currentWeightShift,
                SubmergedFraction,
                tuning);
            _body.AddForce(hydro);
            var lift = SurfboardPhysics.PlaningLift(center, _body.linearVelocity, SubmergedFraction, tuning);
            _body.AddForceAtPosition(lift, transform.TransformPoint(new Vector3(0f, -0.15f, 0.20f)));

            if (SubmergedFraction > 0f)
            {
                // Align to wave surface normal rather than sky to let the board naturally glide into the wave face.
                var righting = SurfboardPhysics.ComputeRightingTorque(transform.up, center, tuning);
                _body.AddTorque(righting);

                var forward = new Vector3(transform.forward.x, 0f, transform.forward.z);
                forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
                if (_sitting)
                {
                    // Sitting: the legs hang as a sea anchor and a pivot paddle —
                    // no thrust, quick stop, big yaw authority for spinning to
                    // face an incoming set.
                    var horizontal = new Vector3(_body.linearVelocity.x, 0f, _body.linearVelocity.z);
                    _body.AddForce(-horizontal * tuning.SitDrag);
                    _body.AddTorque(Vector3.up * (_steer * tuning.SteerTorque * tuning.SitPivotBoost));
                }
                else
                {
                    var thrust = tuning.PaddleThrust * (_sprint ? tuning.SprintThrust : 1f);
                    _body.AddForce(forward * (PaddleEffort * thrust));

                    // Weight shifted back onto the tail frees the nose and dramatically boosts pivot authority
                    var tailPivotBoost = 1f + Mathf.Max(0f, -_currentWeightShift.y) * (tuning.TailPivotBoost - 1f);

                    // Rail pressure saturates. Past a few m/s a board does not
                    // keep gaining turn rate, it just holds a tighter line, so
                    // this reads as an effective speed that tops out at
                    // CarveSpeedReference instead of growing without bound.
                    // Linear growth gave ride speed roughly eight times the yaw
                    // authority of a standstill, so a light input snapped the
                    // board off its own velocity vector and the lateral grip
                    // then scrubbed the speed away — "very sharp and slows you
                    // down". The tail boost stays on the base torque only:
                    // pivoting on a weighted tail is a low-speed trick for
                    // spinning to face a set, and letting it multiply the carve
                    // term as well was most of that eightfold swing.
                    var speedAlong = Mathf.Abs(Vector3.Dot(_body.linearVelocity, forward));
                    var railSpeed = speedAlong * tuning.CarveSpeedReference /
                                    (speedAlong + tuning.CarveSpeedReference);
                    var steerAuthority = tuning.SteerTorque * tailPivotBoost +
                                         tuning.CarveSteer * railSpeed;
                    _body.AddTorque(Vector3.up * (_steer * steerAuthority));

                    // Roll into turn combines steering input and lateral rail weight shift
                    var rollInput = Mathf.Clamp(_steer + _currentWeightShift.x, -1f, 1f);
                    _body.AddTorque(forward * (-rollInput * steerAuthority * 0.55f));

                    // Fin directional stability and yaw rate damping prevents spin-outs
                    var finTorque = SurfboardPhysics.ComputeFinTorque(
                        transform.forward,
                        _body.linearVelocity,
                        _body.angularVelocity,
                        center,
                        SubmergedFraction,
                        tuning,
                        _body.centerOfMass.z);
                    _body.AddTorque(finTorque);

                    // Pumping is a standing move: prone, the rider has nothing
                    // to compress with.
                    if (_stanceBlend > 0.5f)
                    {
                        _body.AddForce(SurfboardPhysics.PumpForce(
                            _pump, center, _body.linearVelocity, transform.forward, _steer, SubmergedFraction));
                    }
                }
            }

            ContainWithinDomain();
        }

        // Outside the wave grid there is no water: without containment the board
        // free-falls off the edge of the world and never comes back.
        private void ContainWithinDomain()
        {
            var grid = _query.Grid;
            var margin = 1f;
            var min = grid.Origin + new Vector2(margin, margin);
            var max = grid.Origin + grid.Size - new Vector2(margin, margin);
            var position = _body.position;
            var clampedX = Mathf.Clamp(position.x, min.x, max.x);
            var clampedZ = Mathf.Clamp(position.z, min.y, max.y);
            if (Mathf.Approximately(clampedX, position.x) && Mathf.Approximately(clampedZ, position.z))
            {
                return;
            }

            var velocity = _body.linearVelocity;
            if (position.x < min.x && velocity.x < 0f || position.x > max.x && velocity.x > 0f)
            {
                velocity.x = 0f;
            }
            if (position.z < min.y && velocity.z < 0f || position.z > max.y && velocity.z > 0f)
            {
                velocity.z = 0f;
            }

            _body.position = new Vector3(clampedX, position.y, clampedZ);
            _body.linearVelocity = velocity;
        }
    }
}
