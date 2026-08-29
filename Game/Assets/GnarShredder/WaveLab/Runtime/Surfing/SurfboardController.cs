using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class SurfboardController : MonoBehaviour
    {
        private static readonly Vector3[] HullOffsets =
        {
            new Vector3(0f, 0.06f, 0.75f), new Vector3(0f, 0.06f, -0.75f),
            new Vector3(-0.28f, 0.04f, 0f), new Vector3(0.28f, 0.04f, 0f), new Vector3(0f, -0.08f, -0.35f)
        };

        private readonly List<Vector2> _queryPositions = new List<Vector2>(5);
        private SurfboardTuning _tuning;
        private Rigidbody _body;
        private WaveLabController _waveLab;
        private BoardWaterSamples _samples;
        private SurfInputState _input;
        private bool _requestPending;
        private bool _buoyancyActive;
        private float _lastSurfaceHeight;

        public Rigidbody Body => _body;
        public SurfControlState State { get; private set; } = SurfControlState.Paddling;

        public void Setup(WaveLabController waveLab)
        {
            _waveLab = waveLab;
        }

        public void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _tuning = SurfboardTuning.Default.Validated();
            // Hold the board at the surface while the first asynchronous water
            // query is in flight; otherwise gravity drops it through the pool
            // before buoyancy has any samples to work with.
            _body.useGravity = false;
            _waveLab ??= FindFirstObjectByType<WaveLabController>();
        }

        public void SetControlInput(bool paddleHeld, bool sprintHeld, bool popHeld, Vector2 trace)
        {
            _input = SurfInputState.Create(paddleHeld, sprintHeld, popHeld, trace);
            State = State.Advance(_input.PaddleHeld, _input.PopHeld);
        }

        public void ResetTo(Vector3 position)
        {
            transform.SetPositionAndRotation(position, Quaternion.identity);
            _body.velocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.useGravity = false;
            _buoyancyActive = false;
            _lastSurfaceHeight = position.y - 0.1f;
            State = SurfControlState.Paddling;
            _requestPending = false;
        }

        private void FixedUpdate()
        {
            RequestSamples();
            if (!_samples.IsFresh(Time.time, _tuning.MaximumSampleAge))
            {
                var heldPosition = _body.position;
                heldPosition.y = Mathf.Max(heldPosition.y, _lastSurfaceHeight - 0.12f);
                _body.position = heldPosition;
                if (_body.velocity.y < 0f)
                {
                    _body.velocity = new Vector3(_body.velocity.x, 0f, _body.velocity.z);
                }
                return;
            }

            if (!_buoyancyActive)
            {
                _body.useGravity = true;
                _buoyancyActive = true;
            }

            var surfaceTotal = 0f;
            for (var index = 0; index < HullOffsets.Length; index++)
            {
                surfaceTotal += _samples[index].SurfaceHeight;
            }
            _lastSurfaceHeight = surfaceTotal / HullOffsets.Length;

            for (var index = 0; index < HullOffsets.Length; index++)
            {
                var point = transform.TransformPoint(HullOffsets[index]);
                var sample = _samples[index];
                var submersion = sample.SurfaceHeight - point.y;
                if (submersion <= 0f)
                {
                    continue;
                }

                var vertical = submersion * _tuning.Buoyancy - _body.GetPointVelocity(point).y * _tuning.VerticalDamping;
                _body.AddForceAtPosition(Vector3.up * Mathf.Clamp(vertical, -_tuning.Buoyancy, _tuning.Buoyancy), point);
                var waterVelocity = new Vector3(sample.HorizontalVelocity.x, 0f, sample.HorizontalVelocity.y);
                var carry = (waterVelocity - new Vector3(_body.velocity.x, 0f, _body.velocity.z)) * _tuning.CurrentCarry;
                _body.AddForceAtPosition(Vector3.ClampMagnitude(carry, _tuning.CurrentCarry * 4f), point);
            }

            if (State == SurfControlState.Paddling)
            {
                _body.AddForce(transform.forward * (_tuning.PaddleThrust * _input.PaddleMultiplier), ForceMode.Force);
            }
            else if (State == SurfControlState.Standing)
            {
                _body.AddTorque(Vector3.up * (_input.SteerRequest.x * _tuning.MaximumSteerTorque), ForceMode.Force);
                _body.AddTorque(transform.forward * (-_input.SteerRequest.x * _tuning.MaximumSteerTorque * 0.35f), ForceMode.Force);
            }
        }

        private void RequestSamples()
        {
            if (_requestPending || _waveLab == null)
            {
                return;
            }
            var query = _waveLab.CreateWaterQueryService();
            if (query == null)
            {
                return;
            }
            _queryPositions.Clear();
            for (var index = 0; index < HullOffsets.Length; index++)
            {
                var point = transform.TransformPoint(HullOffsets[index]);
                _queryPositions.Add(new Vector2(point.x, point.z));
            }
            _requestPending = true;
            query.RequestSamples(_queryPositions, samples =>
            {
                _requestPending = false;
                if (samples.Count == HullOffsets.Length)
                {
                    _samples = new BoardWaterSamples(samples, Time.time);
                }
            });
        }
    }
}
