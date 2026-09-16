using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Turns a dip of the device into pump strokes. The device is the board:
    /// press it down into the hands and let it come back, and the rider
    /// compresses into the face the way a surfer loads the bottom of an S-turn.
    ///
    /// The signal is load along gravity, not raw motion. The motion sensor
    /// splits what it feels into gravity and what the hands add; the added
    /// part projected onto gravity is how much heavier (positive) or lighter
    /// (negative) the device feels, whichever way it is held and whatever sign
    /// convention the platform reports in, because both halves share it. A
    /// sideways shove is perpendicular to gravity and does not count, so
    /// rocking to steer does not fire strokes on its own.
    ///
    /// A stroke fires when the load climbs through the threshold, and cannot
    /// fire again until the load has come back down and the minimum gap has
    /// passed, so holding the device heavy is one stroke and shaking it is at
    /// most a few. What a stroke is worth on the water is
    /// <see cref="SurfboardPhysics.PumpForce"/>'s business: nothing on flat
    /// water, nothing past the wave's own speed.
    /// </summary>
    public sealed class BoardPump
    {
        /// <summary>Low-pass on the load, per second. Sensor noise sits well
        /// above a pump's one to two strokes a second.</summary>
        public const float LoadFilterRate = 25f;

        /// <summary>The load has to fall back under this fraction of the
        /// threshold before another stroke can fire.</summary>
        public const float RearmFraction = 0.35f;

        /// <summary>What an alternating A / D stroke is worth, where there is no
        /// dip to measure.</summary>
        public const float KeyStrokeStrength = 0.8f;

        private float _filteredLoad;
        private float _envelope;
        private float _sinceStroke = float.MaxValue;
        private bool _armed = true;
        private bool _inStroke;

        /// <summary>0..1, jumps on a stroke and runs down over
        /// <see cref="ControlTuning.PumpStrokeSeconds"/>. This is what the board
        /// pushes with and what the rider crouches to.</summary>
        public float Envelope => _envelope;

        /// <summary>Filtered load along gravity, in g.</summary>
        public float Load => _filteredLoad;

        public int Strokes { get; private set; }

        /// <summary>Extra load along gravity, in g: positive when the device
        /// feels heavier than at rest, negative when lighter.</summary>
        public static float LoadAlongGravity(Vector3 userAcceleration, Vector3 gravity)
        {
            if (gravity.sqrMagnitude < 1e-4f)
            {
                return 0f;
            }

            return Vector3.Dot(userAcceleration, gravity.normalized);
        }

        /// <summary>How strong a stroke is at a given load: half at the
        /// threshold, full at three times it.</summary>
        public static float StrengthAt(float load)
        {
            var threshold = Mathf.Max(0.01f, ControlTuning.PumpThreshold);
            return Mathf.Clamp01(0.5f + 0.25f * (load - threshold) / threshold);
        }

        /// <summary>Advances the detector by one sample. Returns true on the
        /// frame a stroke fires.</summary>
        public bool Step(float load, float deltaTime)
        {
            var dt = Mathf.Max(0f, deltaTime);
            Decay(dt);

            var blend = 1f - Mathf.Exp(-LoadFilterRate * dt);
            _filteredLoad = Mathf.Lerp(_filteredLoad, load, blend);

            var threshold = Mathf.Max(0.01f, ControlTuning.PumpThreshold);
            var rearm = threshold * RearmFraction;

            if (_inStroke)
            {
                if (_filteredLoad > rearm)
                {
                    // The stroke keeps building while the device is still
                    // being pressed, so a deeper dip is a bigger stroke.
                    _envelope = Mathf.Max(_envelope, StrengthAt(_filteredLoad));
                    return false;
                }

                _inStroke = false;
            }

            if (!_armed && _filteredLoad <= rearm)
            {
                _armed = true;
            }

            if (_armed && _filteredLoad > threshold && _sinceStroke >= ControlTuning.PumpMinInterval)
            {
                Fire(StrengthAt(_filteredLoad));
                _inStroke = true;
                _armed = false;
                return true;
            }

            return false;
        }

        /// <summary>A stroke from somewhere other than the sensor — alternating
        /// steer keys on a keyboard. Honours the same minimum gap.</summary>
        public bool Kick(float strength)
        {
            if (_sinceStroke < ControlTuning.PumpMinInterval)
            {
                return false;
            }

            Fire(Mathf.Clamp01(strength));
            return true;
        }

        /// <summary>Runs the envelope down without reading a sample, for frames
        /// where there is no sensor at all.</summary>
        public void Decay(float deltaTime)
        {
            var dt = Mathf.Max(0f, deltaTime);
            if (_sinceStroke < float.MaxValue)
            {
                _sinceStroke += dt;
            }

            var seconds = Mathf.Max(0.01f, ControlTuning.PumpStrokeSeconds);
            _envelope = Mathf.MoveTowards(_envelope, 0f, dt / seconds);
        }

        /// <summary>Drops whatever stroke is building and refuses a new one
        /// until the load has come back down. For the pop-up: pressing up off
        /// the deck is a push of the hands, and it must not arrive on the
        /// board as a pump the moment the rider is standing.</summary>
        public void Suppress()
        {
            _envelope = 0f;
            _inStroke = false;
            _armed = _filteredLoad <= Mathf.Max(0.01f, ControlTuning.PumpThreshold) * RearmFraction;
        }

        public void Reset()
        {
            _filteredLoad = 0f;
            _envelope = 0f;
            _sinceStroke = float.MaxValue;
            _armed = true;
            _inStroke = false;
        }

        private void Fire(float strength)
        {
            _envelope = Mathf.Max(_envelope, strength);
            _sinceStroke = 0f;
            Strokes++;
        }
    }
}
