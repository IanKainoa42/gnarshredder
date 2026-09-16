using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Pure tilt math mapping physical device tilt (accelerometer/gravity) into
    /// surfboard weight shift.
    ///
    /// Natural 1:1 response ("happy flat board at one"):
    /// - At neutral holding angle, the board rides happy, flat, and stable.
    /// - Clean 1:1 sensitivity gives direct, predictable, and stable response
    ///   without requiring exaggerated wrist angles or extreme phone tilts.
    /// - Roll (left/right tilt) banks the board onto its rails for carving.
    /// - Pitch forward shifts weight into the glide down the wave face.
    /// - Pitch back shifts weight onto the tail and fins to brake or pivot.
    /// </summary>
    public sealed class DeviceTilt
    {
        public const float DefaultRestingPitch = -0.60f; // ~37° angle from horizontal

        // Gravity in the plane of the glass has magnitude sin(hold angle), and
        // roll and pitch both have to fit inside that circle. Held at the 37
        // degree default the whole stick is 0.60 long; held nearly flat in a
        // lap it is 0.2, and a hard bank then reads as a nudge. Dividing the
        // deltas by the length measured at calibration makes the response
        // relative to how the device is actually held, so full lean is full
        // lean at any hold angle. The floor stops a face-up calibration from
        // dividing by nothing and making the board twitch.
        public const float MinRestingGain = 0.25f;

        // A quiet sample reads one g and nothing else. During the pop-up swipe
        // the accelerometer also carries the flick of the wrist, and levelling
        // on that would bake the flick into the neutral for the whole ride.
        public const float QuasiStaticTolerance = 0.15f;

        // Forwarded to ControlTuning so the developer panel can move them
        // mid-ride. Still read through DeviceTilt because that is where every
        // call site and every test already looks; the shipped values live in
        // ControlTuning.DefaultTilt*. 1:1 sensitivity is a happy flat board.
        // True where the player has already put Input.acceleration in screen
        // space, so ScreenAcceleration must not turn it again. Editor builds
        // read the sensor unrotated, and the tilt tests run there, so the
        // rotation table below stays exercised.
#if UNITY_IOS && !UNITY_EDITOR
        public static readonly bool SensorIsScreenRelative = true;
#else
        public static readonly bool SensorIsScreenRelative = false;
#endif

        public static float Sensitivity => ControlTuning.TiltSensitivity;
        public static float DeadZone => ControlTuning.TiltDeadZone;
        public static float FilterRate => ControlTuning.TiltFilterRate;

        /// <summary>The roll, as a fraction of the in-plane gravity stick, that
        /// asks for a full turn. The stick reading for a lean of angle θ is
        /// sin θ, so full turn used to need the whole stick -- about 49 degrees
        /// of roll at the usual hold, far enough to trip autorotation -- and a
        /// comfortable 20 degree lean steered at under half. A fingerboard
        /// answers a flick of the wrist, not a heave of the forearm.</summary>
        public static float FullTurnLean =>
            Mathf.Sin(Mathf.Clamp(ControlTuning.TiltFullTurnDegrees, 5f, 89f) * Mathf.Deg2Rad);

        private float _restingPitch = DefaultRestingPitch;
        private float _restingRoll = 0f;
        private float _restingGain = -DefaultRestingPitch;
        private Vector2 _filteredShift = Vector2.zero;

        // Clamped to the physical range of a gravity axis, not to a plausible
        // play angle: the old -0.95..-0.1 window silently threw away every
        // reading flatter than about six degrees, leaving a forward bias that
        // levelling could never remove.
        public float RestingPitch
        {
            get => _restingPitch;
            set => _restingPitch = Mathf.Clamp(value, -1.05f, 1.05f);
        }

        public float RestingRoll => _restingRoll;

        public float RestingGain => _restingGain;

        public Vector2 FilteredShift => _filteredShift;

        /// <summary>
        /// Stores the whole hold posture — roll, pitch and the in-plane gravity
        /// length the two are measured against — as neutral, and reports whether
        /// the sample was quiet enough to trust. The orientation MUST be the
        /// same one <see cref="Step"/> will be given: the resting pitch is recorded
        /// on a screen axis whose sign flips between LandscapeLeft and
        /// LandscapeRight, so calibrating on one basis and stepping on the other
        /// leaves a permanent longitudinal offset of twice the hold angle.
        /// </summary>
        public bool Calibrate(Vector3 rawAcceleration, ScreenOrientation orientation)
        {
            if (Mathf.Abs(rawAcceleration.magnitude - 1f) > QuasiStaticTolerance)
            {
                return false;
            }

            var screen = ScreenAcceleration(rawAcceleration, orientation);
            _restingRoll = Mathf.Clamp(screen.x, -1.05f, 1.05f);
            _restingPitch = Mathf.Clamp(screen.y, -1.05f, 1.05f);
            _restingGain = Mathf.Clamp(
                Mathf.Sqrt(_restingRoll * _restingRoll + _restingPitch * _restingPitch),
                MinRestingGain,
                1f);
            _filteredShift = Vector2.zero;
            return true;
        }

        public bool Calibrate(Vector3 rawAcceleration, DeviceOrientation orientation)
        {
            return Calibrate(rawAcceleration, MapDeviceToScreenOrientation(orientation));
        }

        public void ResetFilter()
        {
            _filteredShift = Vector2.zero;
        }

        public void ResetCalibration()
        {
            _restingPitch = DefaultRestingPitch;
            _restingRoll = 0f;
            _restingGain = -DefaultRestingPitch;
            ResetFilter();
        }

        /// <summary>
        /// Converts raw device accelerometer readings into screen-space coordinates:
        /// - X: Screen right (+X) / Screen left (-X)
        /// - Y: Screen top (+Y) / Screen bottom (-Y)
        /// - Z: Screen normal (out of glass toward face)
        /// </summary>
        public static Vector3 ScreenAcceleration(Vector3 rawAcceleration, ScreenOrientation orientation)
        {
            // On iOS the rotation has already happened. Unity's player rotates
            // every sensor vector into screen space before managed code sees
            // it -- iPhone_Sensors.mm runs UnityReorientVector3 over the
            // accelerometer sample with exactly the table below (landscapeLeft
            // is {-y, x, z}, the same as this method's), and the flag that
            // gates it defaults on and is never turned off. Rotating a second
            // time here stacks two 90 degree turns, which is why lifting the
            // far edge -- a pitch -- came out as a lean to the side. The raw
            // vector IS the screen vector there; only the editor and desktop,
            // where nothing compensates, still need this table.
            if (SensorIsScreenRelative)
            {
                return rawAcceleration;
            }

            float sx, sy;
            switch (orientation)
            {
                case ScreenOrientation.LandscapeRight:
                    sx = rawAcceleration.y;
                    sy = -rawAcceleration.x;
                    break;
                case ScreenOrientation.Portrait:
                    sx = rawAcceleration.x;
                    sy = rawAcceleration.y;
                    break;
                case ScreenOrientation.PortraitUpsideDown:
                    sx = -rawAcceleration.x;
                    sy = -rawAcceleration.y;
                    break;
                case ScreenOrientation.LandscapeLeft:
                default:
                    sx = -rawAcceleration.y;
                    sy = rawAcceleration.x;
                    break;
            }

            return new Vector3(sx, sy, rawAcceleration.z);
        }

        public static Vector3 ScreenAcceleration(Vector3 rawAcceleration, DeviceOrientation orientation)
        {
            return ScreenAcceleration(rawAcceleration, MapDeviceToScreenOrientation(orientation));
        }

        public static ScreenOrientation MapDeviceToScreenOrientation(DeviceOrientation deviceOrientation)
        {
            switch (deviceOrientation)
            {
                case DeviceOrientation.LandscapeRight:
                    return ScreenOrientation.LandscapeRight;
                case DeviceOrientation.Portrait:
                    return ScreenOrientation.Portrait;
                case DeviceOrientation.PortraitUpsideDown:
                    return ScreenOrientation.PortraitUpsideDown;
                case DeviceOrientation.LandscapeLeft:
                default:
                    return ScreenOrientation.LandscapeLeft;
            }
        }

        /// <summary>
        /// Translates screen-space acceleration into a 2D weight shift.
        /// </summary>
        public Vector2 ComputeWeightShift(Vector3 screenAcceleration)
        {
            // Roll gets a neutral of its own. Reading it raw against an assumed
            // zero made any tilt in the way the player holds the device a
            // permanent rail lean *and* a permanent steer, with no way to
            // level it out: five degrees of hold roll already clears the dead
            // zone, and the board turns that way for the whole ride.
            var gain = Mathf.Max(_restingGain, MinRestingGain);

            // Roll is scaled up to the full-turn lean; pitch is not. A small
            // lean turning hard is the point, but the same gain on pitch would
            // put a nose-down wobble straight into a pearl.
            // The full-turn lean goes through the same dead zone as the lean
            // itself, so the dial's angle is the angle that reaches full turn.
            var rollDelta = (screenAcceleration.x - _restingRoll) / gain;
            var roll = ApplyDeadZone(rollDelta, DeadZone);
            var fullTurn = Mathf.Max(0.05f, ApplyDeadZone(FullTurnLean, DeadZone));
            var lateral = Mathf.Clamp(roll / fullTurn * Sensitivity, -1f, 1f);

            var pitchDelta = (screenAcceleration.y - _restingPitch) / gain;
            var pitch = ApplyDeadZone(pitchDelta, DeadZone);
            var longitudinal = Mathf.Clamp(pitch * Sensitivity, -1f, 1f);

            return new Vector2(lateral, longitudinal);
        }

        /// <summary>
        /// Steps the filter forward in time, removing high-frequency jitters while preserving immediate response.
        /// </summary>
        public Vector2 Step(Vector3 rawAcceleration, ScreenOrientation orientation, float deltaTime)
        {
            var screen = ScreenAcceleration(rawAcceleration, orientation);
            var target = ComputeWeightShift(screen);

            var blend = 1f - Mathf.Exp(-FilterRate * Mathf.Max(0.001f, deltaTime));
            _filteredShift = Vector2.Lerp(_filteredShift, target, blend);

            return _filteredShift;
        }

        public Vector2 Step(Vector3 rawAcceleration, DeviceOrientation orientation, float deltaTime)
        {
            return Step(rawAcceleration, MapDeviceToScreenOrientation(orientation), deltaTime);
        }

        public Vector2 Sample(Vector3 rawAcceleration, ScreenOrientation orientation)
        {
            var screen = ScreenAcceleration(rawAcceleration, orientation);
            return ComputeWeightShift(screen);
        }

        public Vector2 Sample(Vector3 rawAcceleration, DeviceOrientation orientation)
        {
            return Sample(rawAcceleration, MapDeviceToScreenOrientation(orientation));
        }

        private static float ApplyDeadZone(float value, float deadZone)
        {
            var abs = Mathf.Abs(value);
            if (abs <= deadZone)
            {
                return 0f;
            }

            return Mathf.Sign(value) * ((abs - deadZone) / (1f - deadZone));
        }
    }
}
