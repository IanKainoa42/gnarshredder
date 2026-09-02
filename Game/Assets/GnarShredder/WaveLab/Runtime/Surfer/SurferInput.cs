using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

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
    /// Surfing is a timing problem, not a button-mashing one, so the player
    /// only makes the decisions that have a right moment: which way to point,
    /// when to sit, and when to stop paddling. Stroke rate and the sprint for
    /// an approaching set are handled by <see cref="SurfAssist"/>. That leaves
    /// three touch controls — steer left, steer right, and one pose button
    /// (hold to sit, tap to release the paddle and let the pop-up happen).
    ///
    /// Keyboard keeps the full manual set for desk testing: A/D or Left/Right
    /// steer, S/Down sits, W/Up forces a paddle, Shift sprints, Space taps the
    /// paddle release.
    ///
    /// On mobile (<see cref="Application.isMobilePlatform"/>) controls are
    /// drawn as an on-screen overlay and read directly from
    /// <see cref="Touchscreen"/> via <see cref="EnhancedTouchSupport"/>,
    /// hit-testing every active finger against each control's Rect rather
    /// than routing through legacy IMGUI buttons — IMGUI only synthesizes a
    /// single emulated mouse pointer from touch, so steering and holding the
    /// pose button at once would never register both.
    /// </summary>
    public sealed class SurferInput : MonoBehaviour
    {
        private const float SeawardProbeDistance = 4f;

        private const float TouchMargin = 24f;
        private const float SteerWidth = 132f;
        private const float SteerHeight = 96f;
        private const float PoseWidth = 190f;
        private const float PoseHeight = 108f;
        // Clearance above the home indicator. A *hold* right on that edge is
        // exactly the gesture iOS steals for the app switcher, so the pose
        // button gets a second lift on top of the shared band.
        private const float GestureClearance = 22f;
        private const float PoseClearance = 12f;

        /// <summary>How far up from the safe-area bottom the controls reach, so
        /// the HUD can keep its own text clear of them.</summary>
        public const float BandHeight = GestureClearance + PoseHeight + PoseClearance;

        private SurfboardBody _board;
        private AutoSurfer _brain;
        private WaterQueryService _query;
        private float _steer;
        private float _paddleOverride;
        private bool _sprintOverride;
        private bool _sit;
        private PoseButtonState _poseState;
        private float _releaseUntil;

        private GUIStyle _touchButtonStyle;
        private Rect _leftRect;
        private Rect _rightRect;
        private Rect _poseRect;

        public SurferControlMode Mode { get; private set; }

        /// <summary>True while a tap is suppressing the paddle assist — the
        /// window in which the pop-up either lands or the wave rolls past.</summary>
        public bool PaddleReleased => Time.time < _releaseUntil;

        public void Bind(SurfboardBody board, AutoSurfer brain)
        {
            _board = board;
            _brain = brain;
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
                _paddleOverride = 0f;
                _sprintOverride = false;
                _sit = false;
                _poseState = default;
                _releaseUntil = 0f;
                // The auto brain overwrites steer/paddle every tick but never
                // touches sit/sprint — clear them on the board or they latch.
                if (_board != null)
                {
                    _board.SetSitting(false);
                    _board.SetSprint(false);
                }
            }
        }

        public void OnEnable()
        {
            if (Application.isMobilePlatform && !EnhancedTouchSupport.enabled)
            {
                EnhancedTouchSupport.Enable();
            }
        }

        public void Update()
        {
            var keyboard = Keyboard.current;
            var left = false;
            var right = false;
            var paddle = false;
            var sprint = false;
            var sit = false;
            var posePressed = false;
            var releaseTapped = false;

            if (keyboard != null)
            {
                left = keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed;
                right = keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed;
                paddle = keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed;
                sprint = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                sit = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;
                releaseTapped = keyboard.spaceKey.wasPressedThisFrame;
            }

            if (Application.isMobilePlatform)
            {
                ReadTouch(out var touchLeft, out var touchRight, out posePressed);
                left |= touchLeft;
                right |= touchRight;
            }

            var pose = PoseButton.Advance(ref _poseState, posePressed, Time.time);
            sit |= pose.Sitting;
            releaseTapped |= pose.Tapped;

            if (releaseTapped)
            {
                _releaseUntil = Time.time + PoseButton.ReleaseSeconds;
            }

            _steer = (right ? 1f : 0f) - (left ? 1f : 0f);
            _paddleOverride = paddle ? 1f : 0f;
            _sprintOverride = sprint;
            _sit = sit;

            if (Mode == SurferControlMode.Auto && (left || right || paddle || sit || posePressed || releaseTapped))
            {
                SetMode(SurferControlMode.Manual);
            }
        }

        public void FixedUpdate()
        {
            if (_board == null || Mode != SurferControlMode.Manual)
            {
                return;
            }

            var assist = SurfAssist.Decide(
                _sit, PaddleReleased, _board.Speed, MovingWithWave(),
                SeawardWaveHeight(), LocalWaveHeight());

            _board.SetSteer(_steer);
            _board.SetPaddle(Mathf.Max(assist.Paddle, _paddleOverride));
            _board.SetSprint(assist.Sprint || _sprintOverride);
            _board.SetSitting(_sit);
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

        // The water the board is actually sitting in. Speed alone can't stand
        // in for this — a sustained sprint tops out above the pop-up threshold
        // on its own, so without a wave underneath the assist would cut the
        // paddle and pop the rider up on flat water.
        private float LocalWaveHeight()
        {
            var sample = _board.CenterSample;
            return sample.IsValid ? sample.SurfaceHeight : 0f;
        }

        // Distinguishes being carried by the wave from being shoved sideways or
        // pushed back by whitewash: the board has to be making way *along* the
        // direction the local break is travelling.
        private bool MovingWithWave()
        {
            var body = _board.Body;
            if (body == null)
            {
                return false;
            }

            var flat = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            if (flat.magnitude <= 0.5f)
            {
                return false;
            }

            var sample = _board.CenterSample;
            var direction = sample.IsValid
                ? new Vector3(sample.BreakerDirection.x, 0f, sample.BreakerDirection.y)
                : Vector3.forward;
            if (direction.sqrMagnitude <= 1e-6f)
            {
                direction = Vector3.forward;
            }

            return Vector3.Dot(flat.normalized, direction.normalized) > 0.25f;
        }

        // Reads every active finger directly rather than through GUI.Button so
        // a steer-hold and a pose-hold register on the same frame. Rects are
        // laid out in OnGUI (screen space is only known there); this converts
        // each touch's bottom-left-origin position into that same top-left GUI
        // space before hit-testing. A finger that lifts simply stops appearing
        // here, which is the release edge PoseButton needs.
        private void ReadTouch(out bool left, out bool right, out bool pose)
        {
            left = false;
            right = false;
            pose = false;

            var touches = Touch.activeTouches;
            for (var i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                    touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                {
                    continue;
                }

                var screenPosition = touch.screenPosition;
                var guiPoint = new Vector2(screenPosition.x, Screen.height - screenPosition.y);

                if (_leftRect.Contains(guiPoint)) { left = true; }
                if (_rightRect.Contains(guiPoint)) { right = true; }
                if (_poseRect.Contains(guiPoint)) { pose = true; }
            }
        }

        public void OnGUI()
        {
            if (!Application.isMobilePlatform)
            {
                return;
            }

            EnsureTouchStyles();

            // Screen.safeArea has a bottom-left origin; GUI space is top-left.
            var safeArea = Screen.safeArea;
            var bandBottom = Screen.height - safeArea.yMin - GestureClearance;

            var steerY = bandBottom - SteerHeight;
            _leftRect = new Rect(safeArea.xMin + TouchMargin, steerY, SteerWidth, SteerHeight);
            _rightRect = new Rect(
                safeArea.xMax - TouchMargin - SteerWidth, steerY, SteerWidth, SteerHeight);
            _poseRect = new Rect(
                (safeArea.xMin + safeArea.xMax - PoseWidth) * 0.5f,
                bandBottom - PoseHeight - PoseClearance,
                PoseWidth,
                PoseHeight);

            var poseKey = _board != null && _board.Sitting
                ? Localization.Key.TouchPoseSitting
                : Localization.Key.TouchPose;

            // Visual only — GUI.Box never consumes touches, so the raw
            // Touchscreen read above is the sole source of truth for state.
            GUI.Box(_leftRect, "◀", _touchButtonStyle);
            GUI.Box(_rightRect, "▶", _touchButtonStyle);
            GUI.Box(_poseRect, Localization.Get(poseKey), _touchButtonStyle);
        }

        private void EnsureTouchStyles()
        {
            if (_touchButtonStyle != null)
            {
                return;
            }

            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, new Color(0.015f, 0.045f, 0.07f, 0.72f));
            texture.Apply();

            _touchButtonStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 18,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                normal =
                {
                    background = texture,
                    textColor = Color.white
                }
            };
        }
    }
}
