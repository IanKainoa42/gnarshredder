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

        // Forwarded to ControlTuning so the developer panel can move them
        // mid-ride. Still read through DeviceTilt because that is where every
        // call site and every test already looks; the shipped values live in
        // ControlTuning.DefaultTilt*. 1:1 sensitivity is a happy flat board.
        public static float Sensitivity => ControlTuning.TiltSensitivity;
        public static float DeadZone => ControlTuning.TiltDeadZone;
        public static float FilterRate => ControlTuning.TiltFilterRate;

        private float _restingPitch = DefaultRestingPitch;
        private Vector2 _filteredShift = Vector2.zero;

        public float RestingPitch
        {
            get => _restingPitch;
            set => _restingPitch = Mathf.Clamp(value, -0.95f, -0.1f);
        }

        public Vector2 FilteredShift => _filteredShift;

        /// <summary>
        /// Stores the hold angle as the neutral pitch. The orientation MUST be the
        /// same one <see cref="Step"/> will be given: the resting pitch is recorded
        /// on a screen axis whose sign flips between LandscapeLeft and
        /// LandscapeRight, so calibrating on one basis and stepping on the other
        /// leaves a permanent longitudinal offset of twice the hold angle.
        /// </summary>
        public void Calibrate(Vector3 rawAcceleration, ScreenOrientation orientation)
        {
            var screen = ScreenAcceleration(rawAcceleration, orientation);
            _restingPitch = Mathf.Clamp(screen.y, -0.95f, -0.1f);
            _filteredShift = Vector2.zero;
        }

        public void Calibrate(Vector3 rawAcceleration, DeviceOrientation orientation)
        {
            Calibrate(rawAcceleration, MapDeviceToScreenOrientation(orientation));
        }

        public void ResetFilter()
        {
            _filteredShift = Vector2.zero;
        }

        public void ResetCalibration()
        {
            _restingPitch = DefaultRestingPitch;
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
            var roll = ApplyDeadZone(screenAcceleration.x, DeadZone);
            var lateral = Mathf.Clamp(roll * Sensitivity, -1f, 1f);

            var pitchDelta = screenAcceleration.y - _restingPitch;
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
