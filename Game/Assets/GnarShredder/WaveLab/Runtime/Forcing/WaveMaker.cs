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
        private readonly bool _continuous;
        private readonly float _secondOrderElevationPerAmplitudeSquared;
        private readonly float _secondOrderVelocityPerAmplitudeSquared;

        /// <param name="continuous">Ramp up once over a period and then hold
        /// full amplitude for the rest of the run instead of cycling wave
        /// groups — the regular-wave paddle of a laboratory flume, used by the
        /// flume regression gate whose scaled basins need minutes of steady
        /// waves. The app never sets this.</param>
        public WaveMaker(WaveSimulationSettings settings, float offshoreDepth, int seed, bool continuous = false)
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
            _continuous = continuous;

            // Stokes second-order bound harmonic (Dean & Dalrymple 4.42) at
            // full envelope. A paddle that drives only the fundamental releases
            // a free second harmonic of the same size as the bound one the
            // wave train wants; the two beat over 2*pi/(2k - k_2omega) and the
            // crest/trough asymmetry and even the wave height swing along the
            // basin (crest 1.33a, trough 0.93a and H +14% at 0.8 wavelengths
            // in a 5 m flat basin, grid-converged). Driving eta and the
            // depth-averaged velocity with their bound harmonic keeps the train
            // permanent. Capped at half the fundamental: past that Stokes
            // theory is invalid and the cap only keeps extreme inputs sane.
            // The velocity is capped by the same fraction as the elevation.
            // Left at its Stokes value (~1/(kd)^4) it drove 11 m/s of bound
            // velocity on a 3 m/s wave at 5 m / 20 s, and that one paddle row
            // set the solver's substep count for the whole basin.
            var kd = _waveNumber * _depth;
            var sinh = (float)Math.Sinh(kd);
            var cosh = (float)Math.Cosh(kd);
            var amplitude = 0.5f * _settings.SwellHeight;
            var transfer = 0.25f * _waveNumber * cosh * (2f + (float)Math.Cosh(2d * kd)) / (sinh * sinh * sinh);
            var uncapped = transfer * amplitude * amplitude;
            SecondOrderAmplitude = Mathf.Min(uncapped, 0.5f * amplitude);
            var capFraction = uncapped > 1e-12f ? SecondOrderAmplitude / uncapped : 1f;
            // Depth average of the second-order potential's velocity plus the
            // part of the linear profile that the crest lifts above z = 0.
            var coth = cosh / sinh;
            var potentialTerm = 0.75f * _omega * _waveNumber * (float)Math.Sinh(2d * kd) / (2f * kd * sinh * sinh * sinh * sinh);
            var liftTerm = 0.5f * _omega / _depth * (coth - 1f / kd);
            _secondOrderVelocityPerAmplitudeSquared = (potentialTerm + liftTerm) * capFraction;
            _secondOrderElevationPerAmplitudeSquared = SecondOrderAmplitude / (amplitude * amplitude);
        }

        /// <summary>Amplitude of the bound second harmonic the paddle drives at
        /// full envelope, so the crest sits this much above half the swell
        /// height and the trough the same amount shallower.</summary>
        public float SecondOrderAmplitude { get; }

        /// <summary>True when the paddle holds a steady regular train instead
        /// of cycling groups.</summary>
        public bool Continuous => _continuous;

        public float DirectionDegrees => _settings.DirectionDegrees;

        /// <summary>Still depth over phase speed at the paddle, k d / omega: the
        /// factor that turns a normal velocity into the surface elevation of a
        /// progressive linear wave, so the solver can split the boundary cell's
        /// state into incident and outgoing parts.</summary>
        public float DepthOverPhaseSpeed => _waveNumber * _depth / _omega;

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
            var phase = PhaseAt(alongshore, time);
            var elevation = ElevationAt(phase, envelope);
            var normalVelocity = NormalVelocityAt(phase, envelope);
            // The dispersion solve needs the incident acceleration on the
            // paddle row; a central difference keeps the ramp in it.
            const double accelerationStep = 1e-3;
            var normalAcceleration = (float)(
                (NormalVelocityAt(PhaseAt(alongshore, time + accelerationStep), EnvelopeAt(time + accelerationStep)) -
                 NormalVelocityAt(PhaseAt(alongshore, time - accelerationStep), EnvelopeAt(time - accelerationStep))) /
                (2d * accelerationStep));

            return new WaveBoundarySample(elevation, normalVelocity, envelope, phase, normalAcceleration);
        }

        private float PhaseAt(float alongshore, double time)
        {
            return _alongshoreWaveNumber * alongshore - _omega * (float)time + _seedPhase;
        }

        private float ElevationAt(float phase, float envelope)
        {
            var amplitude = 0.5f * _settings.SwellHeight * envelope;
            return amplitude * Mathf.Cos(phase) +
                   _secondOrderElevationPerAmplitudeSquared * amplitude * amplitude * Mathf.Cos(2f * phase);
        }

        private float NormalVelocityAt(float phase, float envelope)
        {
            var phaseCosine = Mathf.Cos(phase);
            var doublePhaseCosine = Mathf.Cos(2f * phase);
            var amplitude = 0.5f * _settings.SwellHeight * envelope;
            var amplitudeSquared = amplitude * amplitude;

            // The solver's velocity is depth-averaged, so the paddle must hand
            // it the depth-averaged Airy velocity a*omega/(k*d), not the surface
            // particle speed a*omega*coth(k*d). Both agree as k*d -> 0, but at
            // the basin's k*d of about one the surface value runs a third high
            // and the inconsistent (eta, u) pair radiated a wave 15-25% taller
            // than the requested swell. The bound harmonic rides on it with the
            // matching second-order depth-averaged velocity; a stray mean flow
            // (Stokes transport) is left out - the basin sets its own.
            var kd = _waveNumber * _depth;
            var depthAveraged = 1f / Mathf.Max(kd, 1e-4f);
            return (amplitude * _omega * depthAveraged * phaseCosine +
                    _secondOrderVelocityPerAmplitudeSquared * amplitudeSquared * doublePhaseCosine) *
                   _boundaryDirectionScale;
        }

        public float EnvelopeAt(double time)
        {
            if (double.IsNaN(time) || double.IsInfinity(time))
            {
                throw new ArgumentOutOfRangeException(nameof(time));
            }

            if (_continuous)
            {
                return time < _settings.SwellPeriod
                    ? RaisedCosine((float)(time / _settings.SwellPeriod))
                    : 1f;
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
