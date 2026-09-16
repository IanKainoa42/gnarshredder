using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace GnarShredder.WaveLab
{
    public enum SurferControlMode
    {
        Auto = 0,
        Manual = 1
    }

    /// <summary>
    /// Keyboard and touch control for the surfboard. Any steering or pose
    /// input takes over from <see cref="AutoSurfer"/>; the HUD "Control"
    /// button hands back.
    ///
    /// Touch is two thumbs and nothing else — no stick, no buttons. The bottom
    /// of the screen is split into a left oar and a right oar, and every
    /// control falls out of how long a thumb stays down and which one went
    /// before it: alternate them to paddle, hold one to put that hand in the
    /// water and pivot, hold both to stop, push one up the screen to pop up,
    /// rest and you sit. <see cref="OarPaddle"/> owns those rules; this class
    /// turns fingers into presses, releases and swipes and draws the zones.
    /// The swipe is the one gesture that wants a position rather than a clock,
    /// so the distance is measured here and the paddle is only told it
    /// happened.
    ///
    /// Keyboard is the same scheme on keys: A/D or Left/Right steer, W/Up
    /// paddles, S/Down sits, E is a sprint stroke — a paddle and a sprint in
    /// one key, because the iOS-on-Mac build cannot deliver two keys held at
    /// once. Space stands, which only adds a key — releasing the paddle still
    /// pops you up.
    ///
    /// On mobile (<see cref="Application.isMobilePlatform"/>) the zones are
    /// drawn as an on-screen overlay and read directly from
    /// <see cref="Touchscreen"/> via <see cref="EnhancedTouchSupport"/>,
    /// tracking each finger by id rather than routing through legacy IMGUI
    /// buttons — IMGUI only synthesizes a single emulated mouse pointer from
    /// touch, so two thumbs would never both register, and two thumbs is the
    /// whole scheme. Layout is computed in <see cref="Update"/>, not at draw
    /// time, so the very first frames hit-test against real rectangles.
    /// </summary>
    public sealed class SurferInput : MonoBehaviour
    {
        private const float SeawardProbeDistance = 4f;

        /// <summary>Forward weight shift held while the paddle key is down, as
        /// a fraction of <c>SurfboardTuning.MaxLongitudinalShift</c>.</summary>
        public const float PaddleTrim = 0.25f;

        private SurfboardBody _board;
        private AutoSurfer _brain;
        private StickRider _rider;
        private WaterQueryService _query;

        private float _steer;
        private float _paddle;
        private Vector2 _weightShift;
        private bool _sprintOverride;
        private bool _sit;
        private bool _stand;
        private readonly DeviceTilt _tilt = new DeviceTilt();
        private bool _tiltEnabled = true;
        private bool _tiltLevelled;
        private bool _wasStanding;
        private bool _gyroStarted;
        private bool _gravityWasFromGyro;

        /// <summary>A lean held through the pop-up is steering, not the way the
        /// device is held, so the stand-up re-level is skipped past this much
        /// turn.</summary>
        private const float PopUpRelevelMaxLean = 0.25f;

        private readonly BoardPump _pump = new BoardPump();
        private float _pumpEnvelope;
        // Last time each steer key was seen held, for the keyboard pump: a key
        // pressed while the other side was held a moment ago is a rail change.
        private float _leftHeldAt = float.NegativeInfinity;
        private float _rightHeldAt = float.NegativeInfinity;
        private bool _leftWasHeld;
        private bool _rightWasHeld;
        private const float KeyPumpWindow = 0.6f;

        public bool TiltEnabled
        {
            get => _tiltEnabled;
            set => _tiltEnabled = value;
        }

        public DeviceTilt Tilt => _tilt;

        public BoardPump Pump => _pump;

        /// <summary>The gravity vector tilt reads, in screen space. The motion
        /// sensor's own estimate where there is one — a dip of the device lands
        /// in its user-acceleration half and never here, so pumping does not
        /// steer — and the raw accelerometer otherwise, or when the
        /// <see cref="ControlTuning.TiltUsesGravity"/> dial is off. Both come
        /// out of Unity's iOS player already rotated into screen space.</summary>
        public Vector3 MotionGravity => GravityIsFromGyro ? Input.gyro.gravity : Input.acceleration;

        /// <summary>Whether <see cref="MotionGravity"/> is the sensor's gravity
        /// estimate right now. CoreMotion takes a few frames to come up after
        /// it is enabled, so this can change under a running ride.</summary>
        public bool GravityIsFromGyro =>
            _gyroStarted && ControlTuning.TiltUsesGravity >= 0.5f && Input.gyro.gravity.sqrMagnitude > 0.5f;

        /// <summary>The orientation basis tilt is actually stepped on. Anything
        /// calibrating <see cref="Tilt"/> must use this, not Input.deviceOrientation:
        /// held at the ~37 degree play angle the device reports FaceUp, and the
        /// two bases disagree on the sign of the screen axes.</summary>
        public ScreenOrientation CurrentOrientation => ResolveCurrentOrientation();

        private readonly OarPaddle _oars = new OarPaddle();
        private Rect _guiSafe;
        private bool _guiSafeKnown;
        private readonly int[] _oarTouch = { -1, -1 };

        /// <summary>Per-side 0..1 press envelope for the stroke zones. Advanced
        /// in Update, never in OnGUI: IMGUI runs a layout pass and a repaint pass
        /// per frame, so stepping a timer there advances it twice and the fade
        /// stutters.</summary>
        private readonly float[] _zoneGlow = { 0f, 0f };

        // Where each claimed thumb landed, so the distance it has since
        // travelled up the screen can be measured. IMGUI coordinates, so up is
        // a *smaller* y and the rise is press-minus-now.
        private readonly float[] _oarPressY = { 0f, 0f };
        private readonly bool[] _oarSwiped = { false, false };
        private float _oarLabelTimer = 10f;

        // Every finger id seen last frame, and the set being filled this frame.
        // Two sets swapped rather than one rebuilt, so the per-frame scan
        // allocates nothing.
        private HashSet<int> _seenTouches = new HashSet<int>();
        private HashSet<int> _seenScratch = new HashSet<int>();

        private GUIStyle _labelStyle;
        private Texture2D _zoneTexture;
        private ScreenOrientation _lastKnownOrientation = ScreenOrientation.LandscapeLeft;

        private ScreenOrientation ResolveCurrentOrientation()
        {
            var screen = Screen.orientation;
            if (screen == ScreenOrientation.LandscapeLeft || screen == ScreenOrientation.LandscapeRight)
            {
                _lastKnownOrientation = screen;
                return screen;
            }

            var dev = Input.deviceOrientation;
            if (dev == DeviceOrientation.LandscapeLeft)
            {
                _lastKnownOrientation = ScreenOrientation.LandscapeLeft;
                return ScreenOrientation.LandscapeLeft;
            }
            if (dev == DeviceOrientation.LandscapeRight)
            {
                _lastKnownOrientation = ScreenOrientation.LandscapeRight;
                return ScreenOrientation.LandscapeRight;
            }

            // Fallback for flat/FaceUp: check notch position in safe area
            if (Screen.safeArea.x > 1f)
            {
                _lastKnownOrientation = ScreenOrientation.LandscapeLeft;
                return ScreenOrientation.LandscapeLeft;
            }
            if (Screen.width - (Screen.safeArea.x + Screen.safeArea.width) > 1f)
            {
                _lastKnownOrientation = ScreenOrientation.LandscapeRight;
                return ScreenOrientation.LandscapeRight;
            }

            return _lastKnownOrientation;
        }

        public SurferControlMode Mode { get; private set; }

        /// <summary>How far up from the safe-area bottom the oar band reaches,
        /// so the HUD can keep its own text clear of it.</summary>
        public float ControlBandHeight { get; private set; }

        public void Bind(SurfboardBody board, AutoSurfer brain)
        {
            _board = board;
            _brain = brain;
            _rider = board != null ? board.GetComponentInChildren<StickRider>() : null;
            _oarLabelTimer = 10f;
        }

        /// <summary>Optional: lets the assist see the wave astern so it can
        /// sprint for it. Absent (as in physics-only tests) the assist just
        /// never sees a set coming.</summary>
        public void BindWater(WaterQueryService query)
        {
            _query = query;
        }

        public void SetMode(SurferControlMode mode)
        {
            Mode = mode;
            if (_brain != null)
            {
                _brain.enabled = mode == SurferControlMode.Auto;
            }

            if (mode == SurferControlMode.Auto)
            {
                _steer = 0f;
                _paddle = 0f;
                _weightShift = Vector2.zero;
                _sprintOverride = false;
                _sit = false;
                _stand = false;
                _oarTouch[0] = -1;
                _oarTouch[1] = -1;
                // The stroke history has to go with the fingers, or coming back
                // to Manual resumes at a cadence from whenever the player last
                // let go and the board lurches on the first frame.
                _oars.Reset(Time.unscaledTime);
                _pump.Reset();
                _pumpEnvelope = 0f;
                // The auto brain overwrites steer/paddle every tick but never
                // touches sit/sprint/stand — clear them on the board or a hold
                // that was live at the handover survives it.
                if (_board != null)
                {
                    _board.SetWeightShift(Vector2.zero);
                    _board.SetSitting(false);
                    _board.SetSprint(false);
                    _board.SetStanding(false);
                    _board.SetPump(0f);
                }
            }
        }

        public void OnEnable()
        {
            if (WaveLabPlatform.HasTouch && !EnhancedTouchSupport.enabled)
            {
                EnhancedTouchSupport.Enable();
            }

            // Device motion is what separates gravity from a dip. Unity leaves
            // it off, and at its 30 Hz default a pump stroke is a handful of
            // samples, so it runs at the 60 Hz ceiling the iOS bridge allows.
            if (WaveLabPlatform.HasTouch && SystemInfo.supportsGyroscope)
            {
                Input.gyro.enabled = true;
                Input.gyro.updateInterval = 1f / 60f;
                _gyroStarted = true;
            }
        }

        public void OnDestroy()
        {
            if (_zoneTexture != null)
            {
                Destroy(_zoneTexture);
                _zoneTexture = null;
            }
        }

        public void Update()
        {
            RefreshLayout();
            _oarLabelTimer = Mathf.Max(0f, _oarLabelTimer - Time.deltaTime);

            var keyboard = Keyboard.current;
            var left = false;
            var right = false;
            var paddleKey = false;
            var sprint = false;
            var sitKey = false;
            var standKey = false;

            left = KeyHeld(keyboard, Key.LeftArrow, KeyCode.LeftArrow) || KeyHeld(keyboard, Key.A, KeyCode.A);
            right = KeyHeld(keyboard, Key.RightArrow, KeyCode.RightArrow) || KeyHeld(keyboard, Key.D, KeyCode.D);
            paddleKey = KeyHeld(keyboard, Key.UpArrow, KeyCode.UpArrow) || KeyHeld(keyboard, Key.W, KeyCode.W);
            // E is a whole hard stroke, not a modifier on W. Sprint is gated
            // on a stroke downstream (FixedUpdate), so as a modifier it needed
            // W and E held at once — and a pair of keys does not
            // survive on this platform. The iOS build is what
            // TestFlight installs on a Mac, and there keys arrive only as
            // UIKeyCommands: there is no key-up event at all, each key is
            // faked released 0.5 s after its last repeat, and the OS repeats
            // only the most recently pressed key. Pressing E therefore stops
            // W repeating and W expires underneath it. Shift is worse again:
            // bare modifiers register with an empty input string (which is
            // what macOS answers with the alert beep), and handleCommand:
            // overwrites the character code whenever a modifier flag is set,
            // so Shift+anything arrives as Shift alone. E paddling for itself
            // keeps the invariant that matters — sprint is still never
            // asserted without a stroke — without needing two keys.
            sprint = KeyHeld(keyboard, Key.E, KeyCode.E)
                || KeyHeld(keyboard, Key.LeftShift, KeyCode.LeftShift)
                || KeyHeld(keyboard, Key.RightShift, KeyCode.RightShift);
            paddleKey = paddleKey || sprint;
            sitKey = KeyHeld(keyboard, Key.S, KeyCode.S) || KeyHeld(keyboard, Key.DownArrow, KeyCode.DownArrow);
            standKey = KeyHeld(keyboard, Key.Space, KeyCode.Space);

            if (WaveLabPlatform.HasKeyboard)
            {
                KeyReadout = LiveKeys(keyboard);
            }

            if (_rider == null && _board != null)
            {
                _rider = _board.GetComponentInChildren<StickRider>();
            }

            var standing = _rider != null
                ? StickRider.StandsOnTheBoard(_rider.Pose)
                : (_board != null && _board.Speed > RiderPoseSolver.PopUpSpeed);

            // Steering while paddling is W+A, and a pair of keys does not
            // survive on the Mac build: keys arrive only as UIKeyCommands,
            // the OS repeats just the most recently pressed one, and there is
            // no key-up. The pair registers for an instant, then the older key
            // runs out its 0.5 s fake release and dies — and letting go of the
            // newer one does not revive it, because there is no event left to
            // revive it with. A stroke on one side is how a board is actually
            // turned in the water, so while prone A / D are whole strokes in
            // their own right. One key per manoeuvre, the same move that fixed
            // sprint. Standing is untouched: carving is already one key.
            if (!standing && (left || right))
            {
                paddleKey = true;
            }

            var keyboardSteer = (right ? 1f : 0f) - (left ? 1f : 0f);
            var paddle = paddleKey ? 1f : 0f;
            var oarSit = false;
            var touched = false;
            var oarSteer = 0f;
            var oarWeight = Vector2.zero;

            // Longitudinal weight shift on keyboard:
            // W / Up leans forward into the glide.
            // S / Down at speed leans back onto the tail for braking/tail-pivoting;
            // when stopped or slow (< 1.2 m/s), S / Down sits down.
            var boardSpeed = _board != null ? _board.Speed : 0f;
            var keyboardSit = false;
            var longitudinal = 0f;
            if (paddleKey)
            {
                // Paddling is a stroke, not a dive onto the nose. A full
                // forward shift moves the centre of mass the whole
                // MaxLongitudinalShift ahead, which pearls the board — and a
                // pearled board never reaches pop-up speed, so it also stops
                // the rider catching anything. A quarter shift keeps most of
                // the forward-drag relief that makes paddling feel like it
                // pulls, with the weight still over the middle of the deck.
                longitudinal = PaddleTrim;
            }
            else if (sitKey)
            {
                if (boardSpeed > 1.2f)
                {
                    longitudinal = -1f;
                }
                else
                {
                    keyboardSit = true;
                    longitudinal = -0.3f;
                }
            }

            if (WaveLabPlatform.HasTouch)
            {
                // Wall clock, not scaled time: a paddling rhythm is measured
                // against the player's arms, and the HUD's speed slider must
                // not retune the cadence thresholds under them.
                var touchNow = Time.unscaledTime;
                ReadTouch(touchNow);
                var oars = _oars.Step(
                    touchNow, Time.unscaledDeltaTime, boardSpeed);

                oarSteer = oars.Steer;
                paddle = Mathf.Max(paddle, oars.Paddle);
                sprint |= oars.Sprint;
                oarSit = oars.Sit;
                standKey |= oars.Stand;
                touched = oars.Engaged;
                oarWeight = oars.WeightShift;
            }

            var paddling = !standing || touched || paddle > 0f;

            var now = Time.unscaledTime;
            var dt = Time.unscaledDeltaTime;
            var onBoard = _rider == null || !_rider.Wiped;

            var tiltShift = Vector2.zero;
            var tilted = false;
            // The device is the board from the moment the rider is on it.
            // Prone and sitting, a lean steers — a paddler turns by dipping a
            // rail — but it does not move the rider's weight, and pitch is
            // ignored, so paddling never noses the board under. Standing, the
            // whole lean is weight on the rails and the nose or tail. Tilt Test
            // runs the same math through a wipeout, for reading the numbers off
            // a board going nowhere.
            if (_tiltEnabled && WaveLabPlatform.HasTouch && (onBoard || TiltTest))
            {
                var fromGyro = GravityIsFromGyro;
                var gravity = fromGyro ? Input.gyro.gravity : Input.acceleration;
                if (gravity.sqrMagnitude > 0.1f)
                {
                    var orientation = ResolveCurrentOrientation();

                    // A neutral taken from one source is wrong for the other:
                    // the raw accelerometer carries the hands' motion and the
                    // gravity estimate does not. The estimate comes online a
                    // few frames after the ride starts, and the dial can flip
                    // it mid-ride, so a change of source is a re-level.
                    if (fromGyro != _gravityWasFromGyro)
                    {
                        _tiltLevelled = false;
                        _gravityWasFromGyro = fromGyro;
                    }

                    // Level to however the device is held the moment the
                    // rider gets on, and again at the pop-up — unless the
                    // rider is leaning into a turn right then, because a lean
                    // baked into the neutral would straighten the board out
                    // under them and turn it the other way when they level.
                    // Retried until a quiet sample lands: only the raw
                    // accelerometer ever fails that, since the gravity
                    // estimate carries no flick of the wrist.
                    if (standing && !_wasStanding && Mathf.Abs(_tilt.FilteredShift.x) < PopUpRelevelMaxLean)
                    {
                        _tiltLevelled = false;
                    }

                    if (!_tiltLevelled)
                    {
                        _tiltLevelled = _tilt.Calibrate(gravity, orientation);
                    }

                    var shift = _tilt.Step(gravity, orientation, dt);
                    if (onBoard)
                    {
                        tiltShift = standing ? shift : new Vector2(shift.x, 0f);
                        tilted = standing && tiltShift.sqrMagnitude > 0.02f;
                    }

                    // Raw, mapped and output side by side. Raw is whatever the
                    // sensor hands Unity; scr is what the tilt math reads; out
                    // is after levelling and the dead zone. On iOS the player
                    // has already put the sample in screen space, so scr should
                    // match raw exactly -- if the two ever differ again, the
                    // old double rotation is back and pitch will read as roll.
                    // Lifting the far edge must move the second number.
                    var screen = DeviceTilt.ScreenAcceleration(gravity, orientation);
                    TiltReadout = string.Format(
                        "{12} raw({0:+0.00;-0.00; 0.00},{1:+0.00;-0.00; 0.00},{2:+0.00;-0.00; 0.00}) {3} scr({4:+0.00;-0.00; 0.00},{5:+0.00;-0.00; 0.00}) rest r{6:0.00} p{7:0.00} gain{8:0.00} out({9:+0.00;-0.00; 0.00},{10:+0.00;-0.00; 0.00}) {11} pump load{13:+0.00;-0.00; 0.00} env{14:0.00} n{15}",
                        gravity.x,
                        gravity.y,
                        gravity.z,
                        orientation,
                        screen.x,
                        screen.y,
                        _tilt.RestingRoll,
                        _tilt.RestingPitch,
                        _tilt.RestingGain,
                        shift.x,
                        shift.y,
                        !_tiltLevelled ? "NOT LEVELLED" : (!onBoard ? "test only" : (standing ? "live" : "steer only")),
                        fromGyro ? "grav" : "accel",
                        _pump.Load,
                        _pump.Envelope,
                        _pump.Strokes);
                }
                else
                {
                    TiltReadout = "accelerometer reads nothing";
                }
            }
            else
            {
                _tiltLevelled = false;
                _tilt.ResetFilter();
                TiltReadout = !_tiltEnabled
                    ? "tilt off"
                    : (WaveLabPlatform.HasTouch ? "wiped out, or switch Tilt Test on" : "no motion sensor here");
            }

            // Pumping. The dip is read whenever there is a sensor so the
            // readout moves on a still board, but it only drives the board
            // standing. The keyboard stroke is a rail change: a steer key
            // pressed while the other side was held a moment ago. One key at a
            // time, because the Mac build never holds two.
            var pumped = false;
            if (standing && !_wasStanding)
            {
                // The pop-up is a push off the deck. Whatever stroke that push
                // built while prone is dropped, and a new one waits for the
                // hands to let off first.
                _pump.Suppress();
            }

            if (_gyroStarted)
            {
                var load = BoardPump.LoadAlongGravity(Input.gyro.userAcceleration, Input.gyro.gravity);
                pumped = _pump.Step(load, dt) && standing;
            }
            else
            {
                _pump.Decay(dt);
            }

            if (standing)
            {
                if (right && !_rightWasHeld && now - _leftHeldAt <= KeyPumpWindow)
                {
                    pumped |= _pump.Kick(BoardPump.KeyStrokeStrength);
                }
                if (left && !_leftWasHeld && now - _rightHeldAt <= KeyPumpWindow)
                {
                    pumped |= _pump.Kick(BoardPump.KeyStrokeStrength);
                }
            }

            if (left) { _leftHeldAt = now; }
            if (right) { _rightHeldAt = now; }
            _leftWasHeld = left;
            _rightWasHeld = right;
            _wasStanding = standing;
            _pumpEnvelope = standing && onBoard ? _pump.Envelope : 0f;

            var steer = Mathf.Clamp(keyboardSteer + oarSteer + tiltShift.x, -1f, 1f);

            var tiltWeight = standing ? tiltShift : Vector2.zero;
            var weightX = Mathf.Clamp(keyboardSteer + (touched ? oarWeight.x : 0f) + tiltWeight.x, -1f, 1f);
            var weightY = Mathf.Clamp(longitudinal + (touched ? oarWeight.y : 0f) + tiltWeight.y, -1f, 1f);
            var weightShift = new Vector2(weightX, weightY);

            _steer = steer;
            _paddle = paddle;
            _weightShift = weightShift;
            _sprintOverride = sprint;
            _sit = keyboardSit || oarSit;
            _stand = standKey;

            AdvanceZoneGlow(Time.unscaledDeltaTime);

            if (Mode == SurferControlMode.Auto &&
                (left || right || paddleKey || sitKey || standKey || sprint || touched || tilted || pumped))
            {
                SetMode(SurferControlMode.Manual);
            }
        }

        // The Input System has no keyboard on iOS at all (its device table
        // says so), and the iOS build is what TestFlight installs on a Mac.
        // There the hardware keys arrive through the legacy Input Manager
        // only — UnityView+Keyboard.mm turns UIKeyCommands into
        // UnitySetKeyboardKeyState — so both sources are read. The project
        // keeps "Active Input Handling: Both" for exactly this reason.
        /// <summary>Which of the bound keys are arriving right now, for the
        /// HUD to show. Nothing else has ever confirmed that a hardware key
        /// reaches the game on the iOS-on-Mac build — the key table proves
        /// UIKit registers them, not that they get through — so this makes it
        /// something a player can read off the screen instead of guess.</summary>
        public string KeyReadout { get; private set; } = "-";

        /// <summary>Live accelerometer, levelled neutral and tilt output, for
        /// the Tilt Test readout. Filled every frame tilt math runs.</summary>
        public string TiltReadout { get; private set; } = "-";

        /// <summary>Keeps the tilt math running through a wipeout so it can be
        /// read and debugged on a board going nowhere. Diagnostic only — the
        /// result never reaches the board while the rider is off it.</summary>
        public bool TiltTest { get; set; }

        private static readonly (Key Key, KeyCode Legacy, string Label)[] ReadoutKeys =
        {
            (Key.W, KeyCode.W, "W"),
            (Key.A, KeyCode.A, "A"),
            (Key.S, KeyCode.S, "S"),
            (Key.D, KeyCode.D, "D"),
            (Key.E, KeyCode.E, "E"),
            (Key.Space, KeyCode.Space, "Spc"),
            (Key.UpArrow, KeyCode.UpArrow, "Up"),
            (Key.DownArrow, KeyCode.DownArrow, "Dn"),
            (Key.LeftArrow, KeyCode.LeftArrow, "Lf"),
            (Key.RightArrow, KeyCode.RightArrow, "Rt"),
            (Key.LeftShift, KeyCode.LeftShift, "Shift"),
        };

        private static string LiveKeys(Keyboard keyboard)
        {
            var held = new List<string>();
            foreach (var entry in ReadoutKeys)
            {
                if (KeyHeld(keyboard, entry.Key, entry.Legacy))
                {
                    held.Add(entry.Label);
                }
            }

            return held.Count == 0 ? "-" : string.Join(" ", held);
        }

        private static bool KeyHeld(Keyboard keyboard, Key key, KeyCode legacy)
        {
            if (keyboard != null && keyboard[key].isPressed)
            {
                return true;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(legacy);
#else
            return false;
#endif
        }

        public void FixedUpdate()
        {
            if (_board == null || Mode != SurferControlMode.Manual)
            {
                return;
            }

            var assist = SurfAssist.Decide(_sit, _paddle, _board.Speed, SeawardWaveHeight());

            _board.SetSteer(_steer);
            _board.SetPaddle(assist.Paddle);
            _board.SetWeightShift(_weightShift);
            // Sprint stays a modifier on a stroke rather than a throttle of its
            // own, on the cadence exactly as on Shift — asserted alone it would
            // self-propel the board across flat water and pop the rider up.
            _board.SetSprint(assist.Sprint || (_sprintOverride && _paddle > 0f));
            _board.SetSitting(_sit);
            _board.SetStanding(_stand && !_sit);
            _board.SetPump(_pumpEnvelope);
        }

        // A wave "behind you" is one shoreward-travelling swell probed seaward
        // of the board — the same probe the auto brain uses to decide it is
        // worth going for.
        private float SeawardWaveHeight()
        {
            if (_query == null)
            {
                return 0f;
            }

            var position = _board.transform.position;
            _query.TrySample(new Vector2(position.x, position.z - SeawardProbeDistance), out var seaward);
            return seaward.IsValid ? seaward.SurfaceHeight : 0f;
        }

        private void RefreshLayout()
        {
            var guiSafe = OarZones.GuiSafeArea(Screen.safeArea, Screen.height);

            // A rotation moves both zones out from under the thumbs holding
            // them, so whatever they were doing is no longer what the player
            // meant. Start clean rather than leave a phantom hold behind.
            if (_guiSafeKnown && guiSafe != _guiSafe)
            {
                _oarTouch[0] = -1;
                _oarTouch[1] = -1;
                _oars.Reset(Time.unscaledTime);
            }

            _guiSafe = guiSafe;
            _guiSafeKnown = true;
            ControlBandHeight = WaveLabPlatform.HasTouch
                ? OarZones.BandHeight(guiSafe) + OarZones.GestureClearance(guiSafe)
                : 0f;
        }

        // Reads every active finger directly rather than through GUI.Button so
        // both thumbs register on the same frame, and tracks each by touchId so
        // a thumb that slides keeps driving the oar it started on. A finger
        // that lifts stops appearing here, which is the release edge every one
        // of these gestures is timed against.
        private void ReadTouch(float now)
        {
            var touches = Touch.activeTouches;
            var leftAlive = false;
            var rightAlive = false;
            _seenScratch.Clear();

            for (var i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                var id = touch.touchId;
                var point = new Vector2(
                    touch.screenPosition.x, Screen.height - touch.screenPosition.y);

                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    // Deliberately not recorded as seen: the finger is gone, and
                    // if its id is ever recycled the next one must read as new.
                    ReleaseIfClaimed(id, now);
                    continue;
                }

                var fresh = !_seenTouches.Contains(id);
                _seenScratch.Add(id);

                if (id == _oarTouch[0]) { leftAlive = true; TrackSwipe(0, point.y, now); continue; }
                if (id == _oarTouch[1]) { rightAlive = true; TrackSwipe(1, point.y, now); continue; }

                // Only a fresh touch may claim an oar. A finger that came down
                // on the HUD and slid into the band must not start a stroke.
                //
                // Freshness is "this id was not on screen last frame" rather
                // than TouchPhase.Began: activeTouches reports a finger's
                // *latest* phase, so one that lands and moves within a single
                // frame is already Moved by the time it is read, and gating on
                // Began would leave the controls dead.
                if (!fresh || WaveLabHUD.PanelBlocks(point))
                {
                    continue;
                }

                var side = OarZones.Hit(_guiSafe, point);
                if (side == null)
                {
                    continue;
                }

                var index = (int)side.Value;
                // A second finger on an oar already held changes nothing: the
                // oar is in the water either way, and letting it re-press would
                // hand a resting thumb a free double tap.
                if (_oarTouch[index] >= 0)
                {
                    continue;
                }

                _oarTouch[index] = id;
                _oarPressY[index] = point.y;
                _oarSwiped[index] = false;
                if (index == 0) { leftAlive = true; } else { rightAlive = true; }
                _oars.Press(side.Value, now);
            }

            // Belt and braces: a lift that never reports an Ended phase (a
            // dropped frame, an interrupted gesture) would otherwise leave a
            // hand stuck in the water and the board pivoting for ever.
            if (!leftAlive) { ReleaseSide(OarSide.Left, now); }
            if (!rightAlive) { ReleaseSide(OarSide.Right, now); }

            (_seenTouches, _seenScratch) = (_seenScratch, _seenTouches);
        }

        // A claimed thumb pushed far enough up the screen is the pop-up. The
        // travel is measured from where the finger landed and fires once, so a
        // thumb that keeps sliding does not re-request it every frame; the flag
        // is cleared when that oar is claimed again.
        private void TrackSwipe(int index, float y, float now)
        {
            if (_oarSwiped[index] || _oarPressY[index] - y < OarZones.SwipeUpDistance(_guiSafe))
            {
                return;
            }

            _oarSwiped[index] = true;
            _oars.Swipe((OarSide)index, now);
        }

        private void ReleaseIfClaimed(int id, float now)
        {
            if (id == _oarTouch[0]) { ReleaseSide(OarSide.Left, now); }
            if (id == _oarTouch[1]) { ReleaseSide(OarSide.Right, now); }
        }

        private void ReleaseSide(OarSide side, float now)
        {
            var index = (int)side;
            if (_oarTouch[index] < 0)
            {
                return;
            }

            _oarTouch[index] = -1;
            _oars.Release(side, now);
        }

        /// <summary>
        /// Quick up, slow down. A stroke is a flick, so the acknowledgement has
        /// to land inside it; the decay is long on purpose, because what the
        /// zones are for once the scheme is learnt is a hint at the edge of
        /// vision, and a hint that snaps off reads as a flicker.
        /// </summary>
        private void AdvanceZoneGlow(float deltaTime)
        {
            const float RiseSeconds = 0.09f;
            const float FallSeconds = 0.55f;
            for (var i = 0; i < _zoneGlow.Length; i++)
            {
                var target = _oarTouch[i] >= 0 ? 1f : 0f;
                var seconds = target > _zoneGlow[i] ? RiseSeconds : FallSeconds;
                _zoneGlow[i] = Mathf.MoveTowards(_zoneGlow[i], target, deltaTime / seconds);
            }
        }

        public void OnGUI()
        {
            if (!WaveLabPlatform.HasTouch)
            {
                return;
            }

            EnsureTouchStyles();

            var previous = GUI.color;
            DrawZone(OarSide.Left, Localization.Key.TouchOarLeft);
            DrawZone(OarSide.Right, Localization.Key.TouchOarRight);
            GUI.color = previous;
        }

        // These are meant to be felt rather than read. A flat quarter-strength
        // wash was the old compromise and it sat on the wave the whole ride; at
        // rest the zones now sink almost out of sight and the press envelope
        // brings them back, so the panel answers the thumb instead of labelling
        // the screen. Alpha IS animated here, deliberately — the earlier note
        // said to leave it alone and scale the channels only, which is exactly
        // what made the resting state a permanent fixture. Brightness still
        // rides on top of the fade: with no OS press state the lift under the
        // thumb is the only confirmation the finger landed, so the held end of
        // the envelope has to stay obvious in daylight.
        private void DrawZone(OarSide side, Localization.Key label)
        {
            // Resting is a hint, not a control: a third of the wash was still
            // reading as UI over the wave. Held is untouched -- the stroke has
            // to be unmistakable the instant a thumb lands.
            const float RestAlpha = 0.22f;
            const float HeldAlpha = 1f;
            const float RestCaptionAlpha = 0.1f;
            const float HeldCaptionAlpha = 0.85f;

            var rect = OarZones.Zone(_guiSafe, side);
            // Ease the linear envelope so the zone swells in rather than ramping.
            var raw = _zoneGlow[(int)side];
            var glow = raw * raw * (3f - 2f * raw);
            var brightness = Mathf.Lerp(1f, 1.7f, glow);
            GUI.color = new Color(brightness, brightness, brightness, Mathf.Lerp(RestAlpha, HeldAlpha, glow));
            GUI.DrawTexture(rect, _zoneTexture);
            if (_oarLabelTimer > 0f)
            {
                var labelFade = Mathf.Clamp01(_oarLabelTimer / 3f);
                var captionAlpha = Mathf.Lerp(RestCaptionAlpha, HeldCaptionAlpha, glow) * labelFade;
                if (captionAlpha > 0.005f)
                {
                    GUI.color = new Color(1f, 1f, 1f, captionAlpha);
                    var caption = _labelStyle.fontSize * 1.6f;
                    GUI.Label(
                        new Rect(rect.x, rect.yMin + caption * 0.4f, rect.width, caption),
                        Localization.Get(label),
                        _labelStyle);
                }
            }
        }

        private void EnsureTouchStyles()
        {
            if (_labelStyle != null)
            {
                return;
            }

            // The HUD draws in raw device pixels — resolution scaling is off —
            // so a fixed point size is a smear on a 3x phone. Sized off DPI,
            // the caption is the same physical height everywhere.
            var dpi = Screen.dpi > 1f ? Screen.dpi : 160f;
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(Mathf.Max(15f, dpi * 0.1f)),
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };

            _zoneTexture = MakePanel(48, new Color(0.55f, 0.85f, 1f, 0.25f));
        }

        // A wash that dissolves at its own rim, baked into one small texture
        // and stretched. This used to draw a brighter border, which is what
        // made the two halves read as two controls -- but a rim is chrome, and
        // the zones are meant to be felt rather than looked at. The fade does
        // the same separating job without drawing a line on the water.
        private static Texture2D MakePanel(int size, Color color)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            // Only the outer quarter dissolves; the middle stays flat so the
            // zone still has a body to see when it lights up under a thumb.
            const float Feather = 0.25f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size;
                    var v = (y + 0.5f) / size;
                    var edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    var fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / Feather));
                    texture.SetPixel(x, y, new Color(color.r, color.g, color.b, color.a * fade));
                }
            }

            texture.Apply();
            return texture;
        }
    }
}
