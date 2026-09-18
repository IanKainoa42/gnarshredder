using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Demo brain that drives <see cref="SurfboardBody"/> through the
    /// wait/paddle/ride/recover loop using <see cref="AutoSurferLogic"/>.
    /// Deterministic: no randomness, senses the world only through wave samples.
    /// </summary>
    public sealed class AutoSurfer : MonoBehaviour
    {
        private const float SeawardProbeDistance = 4f;
        private const float SteerResponseDegrees = 45f;

        private SurfboardBody _board;
        private WaterQueryService _query;
        private float _faceSign;
        private float _directionDegrees;
        private Vector2 _start;

        public SurferPhase Phase { get; private set; }

        public void Bind(SurfboardBody board, WaterQueryService query, float faceSign, float directionDegrees = 0f)
        {
            _board = board;
            _query = query;
            _faceSign = faceSign;
            _directionDegrees = directionDegrees;
            _start = new Vector2(board.transform.position.x, board.transform.position.z);
        }

        public void FixedUpdate()
        {
            if (_board == null || _query == null)
            {
                return;
            }

            var position = _board.transform.position;
            var positionXZ = new Vector2(position.x, position.z);
            var shoreward = AutoSurferLogic.RotateHeading(Vector2.up, _directionDegrees);
            _query.TrySample(positionXZ - shoreward * SeawardProbeDistance, out var seaward);

            var decision = AutoSurferLogic.Decide(
                Phase, _board.CenterSample, seaward, _board.Speed, _faceSign,
                AutoSurferLogic.RotateHeading(positionXZ - _start, -_directionDegrees));
            decision.TargetHeading = AutoSurferLogic.RotateHeading(decision.TargetHeading, _directionDegrees);
            Phase = decision.Phase;

            _board.SetPaddle(decision.Paddle);

            var forward = new Vector3(_board.transform.forward.x, 0f, _board.transform.forward.z);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var target = new Vector3(decision.TargetHeading.x, 0f, decision.TargetHeading.y);
            var angle = Vector3.SignedAngle(forward, target, Vector3.up);
            var steer = Mathf.Clamp(angle / SteerResponseDegrees, -1f, 1f);
            _board.SetSteer(steer);

            var trimY = Phase == SurferPhase.Paddling ? 0.75f : (Phase == SurferPhase.Riding ? 0.35f : 0f);
            _board.SetWeightShift(new Vector2(steer * 0.85f, trimY));
        }
    }
}
