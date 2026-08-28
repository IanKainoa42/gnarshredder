using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaveMaker
    {
        private readonly WaveSimulationSettings _settings;
        private readonly float _depth;
        private readonly float _waveNumber;
        private readonly float _omega;
        private readonly float _alongshoreWaveNumber;
        private readonly float _boundaryDirectionScale;
        private readonly float _seedPhase;

        public WaveMaker(WaveSimulationSettings settings, float offshoreDepth, int seed)
        {
            if (offshoreDepth <= 0f || float.IsNaN(offshoreDepth) || float.IsInfinity(offshoreDepth))
            {
                throw new ArgumentOutOfRangeException(nameof(offshoreDepth));
            }

            _settings = settings.Validated();
            _depth = offshoreDepth;
            _waveNumber = DispersionRelation.SolveWaveNumber(_settings.SwellPeriod, offshoreDepth);
            _omega = 2f * Mathf.PI / _settings.SwellPeriod;

            var directionRadians = _settings.DirectionDegrees * Mathf.Deg2Rad;
            _alongshoreWaveNumber = _waveNumber * Mathf.Sin(directionRadians);
            _boundaryDirectionScale = Mathf.Cos(directionRadians);
            _seedPhase = PhaseForSeed(seed);
        }

        public float DirectionDegrees => _settings.DirectionDegrees;

        public WaveBoundarySample Sample(float alongshore, double time)
        {
            if (float.IsNaN(alongshore) || float.IsInfinity(alongshore))
            {
                throw new ArgumentOutOfRangeException(nameof(alongshore));
            }

            if (double.IsNaN(time) || double.IsInfinity(time))
            {
                throw new ArgumentOutOfRangeException(nameof(time));
            }

            var envelope = EnvelopeAt(time);
            var phase = _alongshoreWaveNumber * alongshore - _omega * (float)time + _seedPhase;
            var phaseCosine = Mathf.Cos(phase);
            var amplitude = 0.5f * _settings.SwellHeight * envelope;
            var elevation = amplitude * phaseCosine;

            var kd = _waveNumber * _depth;
            var coth = 1f / (float)Math.Tanh(kd);
            var normalVelocity = amplitude * _omega * coth * _boundaryDirectionScale * phaseCosine;

            return new WaveBoundarySample(elevation, normalVelocity, envelope, phase);
        }

        public float EnvelopeAt(double time)
        {
            if (double.IsNaN(time) || double.IsInfinity(time))
            {
                throw new ArgumentOutOfRangeException(nameof(time));
            }

            var interval = _settings.GroupInterval;
            var localTime = time % interval;
            if (localTime < 0d)
            {
                localTime += interval;
            }

            var rampDuration = Math.Min(_settings.SwellPeriod, interval * 0.5f);
            if (localTime < rampDuration)
            {
                return RaisedCosine((float)(localTime / rampDuration));
            }

            var rampDownStart = interval - rampDuration;
            if (localTime > rampDownStart)
            {
                return RaisedCosine((float)((interval - localTime) / rampDuration));
            }

            return 1f;
        }

        private static float RaisedCosine(float normalizedTime)
        {
            return 0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(normalizedTime));
        }

        private static float PhaseForSeed(int seed)
        {
            unchecked
            {
                var hash = (uint)seed;
                hash ^= hash >> 16;
                hash *= 0x7feb352dU;
                hash ^= hash >> 15;
                hash *= 0x846ca68bU;
                hash ^= hash >> 16;
                return (hash & 0x00ffffffU) / 16777216f * 2f * Mathf.PI;
            }
        }
    }
}
