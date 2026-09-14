using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Evaluates and scores an individual wave ride in real time.
    /// Follows professional surf judging criteria (speed, power, flow, barrel commitment)
    /// while remaining fully deterministic and serverless.
    /// </summary>
    public sealed class RideScorer
    {
        public bool IsActive { get; private set; }

        public RideTelemetry CurrentTelemetry => _telemetry;

        public event Action<RideTelemetry> OnRideCompleted;

        private RideTelemetry _telemetry;
        private float _currentContiguousTube;
        private float _lastSteerSign;
        private float _turnCooldown;
        private float _stallTimer;

        private const float MinTakeoffSpeed = 1.2f;
        private const float StallSpeedThreshold = 1.0f;
        private const float StallSecondsToExit = 1.6f;
        private const float TurnSteerThreshold = 0.45f;
        private const float MinTimeBetweenTurns = 0.5f;

        public void Reset()
        {
            IsActive = false;
            _telemetry = RideTelemetry.Empty;
            _currentContiguousTube = 0f;
            _lastSteerSign = 0f;
            _turnCooldown = 0f;
            _stallTimer = 0f;
        }

        /// <summary>
        /// Steps the scoring state machine by one simulation tick.
        /// </summary>
        public void Step(
            float deltaTime,
            float simTime,
            Vector3 boardPosition,
            Vector3 boardVelocity,
            float boardSteer,
            RiderPose pose,
            bool isWiped,
            bool inTube,
            bool inPocket)
        {
            var speed = boardVelocity.magnitude;
            var isStanding = StickRider.StandsOnTheBoard(pose);

            // 1. Check for Ride Takeoff
            if (!IsActive)
            {
                if (isStanding && !isWiped && speed >= MinTakeoffSpeed)
                {
                    BeginRide(simTime, boardPosition);
                }
                return;
            }

            // 2. Active Ride Tracking
            _telemetry.Duration = Mathf.Max(0f, simTime - _telemetry.StartTime);
            _telemetry.EndTime = simTime;

            var horizontalSpeed = new Vector2(boardVelocity.x, boardVelocity.z).magnitude;
            _telemetry.TotalDistance += horizontalSpeed * deltaTime;
            _telemetry.TopSpeed = Mathf.Max(_telemetry.TopSpeed, speed);

            // Barrel / Tube Tracking
            if (inTube && !isWiped)
            {
                _currentContiguousTube += deltaTime;
                _telemetry.TotalTubeTime += deltaTime;
                _telemetry.LongestTubeTime = Mathf.Max(_telemetry.LongestTubeTime, _currentContiguousTube);
            }
            else
            {
                _currentContiguousTube = 0f;
            }

            // Critical Pocket Tracking
            if (inPocket && !isWiped)
            {
                _telemetry.PocketTime += deltaTime;
            }

            // Turn Detection & G-Force
            _turnCooldown = Mathf.Max(0f, _turnCooldown - deltaTime);
            var steerMagnitude = Mathf.Abs(boardSteer);
            if (steerMagnitude > TurnSteerThreshold && _turnCooldown <= 0f)
            {
                var steerSign = Mathf.Sign(boardSteer);
                if (!Mathf.Approximately(steerSign, _lastSteerSign))
                {
                    _telemetry.TurnCount++;
                    _lastSteerSign = steerSign;
                    _turnCooldown = MinTimeBetweenTurns;
                }
            }

            // Estimate lateral acceleration (centripetal Gs): a = v * yaw_rate
            var lateralG = (horizontalSpeed * steerMagnitude * 2.5f) / 9.81f;
            _telemetry.PeakCarveGForce = Mathf.Max(_telemetry.PeakCarveGForce, lateralG);

            // 3. Check for Ride Termination
            if (isWiped)
            {
                EndRide(cleanExit: false);
                return;
            }

            // Surfer stopped riding / stalled out into flat water
            if (speed < StallSpeedThreshold || !isStanding)
            {
                _stallTimer += deltaTime;
                if (_stallTimer >= StallSecondsToExit)
                {
                    EndRide(cleanExit: true);
                }
            }
            else
            {
                _stallTimer = 0f;
            }
        }

        private void BeginRide(float simTime, Vector3 position)
        {
            IsActive = true;
            _telemetry = RideTelemetry.Empty;
            _telemetry.StartTime = simTime;
            _telemetry.EndTime = simTime;
            _currentContiguousTube = 0f;
            _lastSteerSign = 0f;
            _turnCooldown = 0.4f;
            _stallTimer = 0f;
        }

        private void EndRide(bool cleanExit)
        {
            if (!IsActive) return;

            IsActive = false;
            _telemetry.CompletedClean = cleanExit;
            _telemetry.WaveScore = CalculateWaveScore(ref _telemetry);

            OnRideCompleted?.Invoke(_telemetry);
        }

        /// <summary>
        /// WSL-style algorithmic wave evaluation scaled between 0.00 and 10.00.
        /// </summary>
        public static float CalculateWaveScore(ref RideTelemetry telemetry)
        {
            if (telemetry.Duration < 0.5f)
            {
                return 0f;
            }

            // Baseline score for standing up and making the drop
            var score = 1.5f;

            // 1. Tube Riding (Highest scoring maneuver in surfing)
            // Up to 4.5 points for deep tube time
            var tubePoints = Mathf.Min(telemetry.LongestTubeTime * 1.8f, 4.5f);
            score += tubePoints;

            // 2. Critical Pocket Proximity (Commitment to the steepest part of the face)
            // Up to 2.0 points
            var pocketPoints = Mathf.Min(telemetry.PocketTime * 0.35f, 2.0f);
            score += pocketPoints;

            // 3. Turns & Power (Carving, cutbacks, and rail engagement)
            // Up to 2.5 points
            var turnPoints = Mathf.Min(telemetry.TurnCount * 0.5f, 2.0f);
            var gForceBonus = Mathf.Min(telemetry.PeakCarveGForce * 0.3f, 0.5f);
            score += (turnPoints + gForceBonus);

            // 4. Down the Line Speed & Distance
            var distanceBonus = Mathf.Min(telemetry.TotalDistance * 0.02f, 0.8f);
            score += distanceBonus;

            // Cap raw score before exit penalty
            score = Mathf.Clamp(score, 0f, 10f);

            // Wipeout Penalty: In professional surfing, incomplete rides are severely penalized
            if (!telemetry.CompletedClean)
            {
                // A great barrel before falling still retains partial credit, but capped at 4.5
                score = Mathf.Min(score * 0.5f, 4.5f);
            }

            return (float)Math.Round(score, 2);
        }
    }
}
