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
    /// Touch is a single thumbstick plus two buttons. Push the stick forward
    /// and you paddle; push it sideways and you lean; a diagonal does both,
    /// which is what paddling actually is. Pull it all the way back and you
    /// sit — held, exactly like holding S. The buttons are sprint and stand,
    /// both held rather than toggled, so every touch control means the same
    /// thing its key does.
    ///
    /// Ease off the stroke and <see cref="RiderPoseSolver"/> still stands the
    /// rider up on its own; the stand button is the second way, and the one
    /// that works without letting go of the paddle.
    ///
    /// Keyboard is the same scheme on keys and is deliberately unchanged: A/D
    /// or Left/Right steer, W/Up paddles, S/Down sits, Shift sprints. Space
    /// stands, which only adds a key — releasing the paddle still pops you up.
    ///
    /// The stick's placement, size and behaviour are the player's to set from
    /// the HUD's Experiments panel — see <see cref="ControlLayoutSettings"/>.
    /// Nothing here hard-codes a position, because no single one suits both a
    /// phone held upright and a tablet held sideways.
    ///
    /// On mobile (<see cref="Application.isMobilePlatform"/>) controls are
    /// drawn as an on-screen overlay and read directly from
    /// <see cref="Touchscreen"/> via <see cref="EnhancedTouchSupport"/>,
    /// tracking each finger by id rather than routing through legacy IMGUI
    /// buttons — IMGUI only synthesizes a single emulated mouse pointer from
    /// touch, so steering and holding a button at once would never register
    /// both. Layout is computed in <see cref="Update"/>, not at draw
    /// time, so the very first frames hit-test against real rectangles.
    /// </summary>
    public sealed class SurferInput : MonoBehaviour
    {
        private const float SeawardProbeDistance = 4f;

        /// <summary>Clearance above the home indicator. A *hold* right on that
        /// edge is exactly the gesture iOS steals for the app switcher, so no
        /// control may settle inside it.</summary>
        private const float GestureClearance = 22f;

        /// <summary>Slop around the ring in Fixed mode. A thumb landing just
        /// outside still counts — missing the stick is the failure this whole
        /// scheme exists to avoid.</summary>
        private const float FixedGrabSlack = 1.35f;

        private SurfboardBody _board;
        private AutoSurfer _brain;
        private WaterQueryService _query;

        private float _steer;
        private float _paddle;
        private bool _sprintOverride;
        private bool _sit;
        private bool _stand;

        private ControlLayout _layout;
        private bool _layoutPortrait;
        private bool _layoutLoaded;
        private Rect _guiSafe;
        private Vector2 _stickCentre;
        private Vector2 _stickThumb;
        private Vector2 _sprintCentre;
        private Vector2 _standCentre;
        private int _stickTouch = -1;
        private int _sprintTouch = -1;
        private int _standTouch = -1;
        private int _dragTouch = -1;
        private bool _draggingStick;

        // Every finger id seen last frame, and the set being filled this frame.
        // Two sets swapped rather than one rebuilt, so the per-frame scan
        // allocates nothing.
        private HashSet<int> _seenTouches = new HashSet<int>();
        private HashSet<int> _seenScratch = new HashSet<int>();

        private GUIStyle _labelStyle;
        private Texture2D _ringTexture;
        private Texture2D _thumbTexture;
        private Texture2D _buttonTexture;

        public SurferControlMode Mode { get; private set; }

        /// <summary>True while the player is dragging the controls around from
        /// the Experiments panel. The board takes no input in this state — you
        /// are placing the stick, not surfing with it.</summary>
        public bool LayoutEditing { get; set; }

        public StickMode StickMode => _layout.Mode;

        public float StickRadius => _layout.StickRadius;

        /// <summary>How far up from the safe-area bottom the controls reach, so
        /// the HUD can keep its own text clear of them. Depends on where the
        /// player put the controls, so it cannot be a constant.</summary>
        public float ControlBandHeight { get; private set; }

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
                _paddle = 0f;
                _sprintOverride = false;
                _sit = false;
                _stand = false;
                _stickTouch = -1;
                _sprintTouch = -1;
                _standTouch = -1;
                // The auto brain overwrites steer/paddle every tick but never
                // touches sit/sprint/stand — clear them on the board or a hold
                // that was live at the handover survives it.
                if (_board != null)
                {
                    _board.SetSitting(false);
                    _board.SetSprint(false);
                    _board.SetStanding(false);
                }
            }
        }

        public void SetStickMode(StickMode mode)
        {
            _layout.Mode = mode;
            _stickTouch = -1;
            PersistLayout();
        }

        public void SetStickRadius(float radius)
        {
            _layout.StickRadius = radius;
            _layout = ControlLayoutSettings.Sanitize(_layout, ShortEdge, Screen.dpi);
            PersistLayout();
        }

        public void ResetLayout()
        {
            ControlLayoutSettings.Clear();
            _layoutLoaded = false;
            _stickTouch = -1;
            _sprintTouch = -1;
            _standTouch = -1;
            _dragTouch = -1;
            RefreshLayout();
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
            RefreshLayout();

            var keyboard = Keyboard.current;
            var left = false;
            var right = false;
            var paddleKey = false;
            var sprint = false;
            var sitKey = false;
            var standKey = false;

            if (keyboard != null)
            {
                left = keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed;
                right = keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed;
                paddleKey = keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed;
                sprint = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                sitKey = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;
                standKey = keyboard.spaceKey.isPressed;
            }

            var steer = (right ? 1f : 0f) - (left ? 1f : 0f);
            var paddle = paddleKey ? 1f : 0f;
            var stickSit = false;
            var touched = false;

            if (Application.isMobilePlatform)
            {
                ReadTouch();
                if (!LayoutEditing && _stickTouch >= 0)
                {
                    var stick = VirtualStick.Resolve(_stickThumb - _stickCentre, _layout.StickRadius);
                    steer = Mathf.Clamp(steer + VirtualStick.Steer(stick), -1f, 1f);
                    paddle = Mathf.Max(paddle, VirtualStick.Paddle(stick));
                    stickSit = VirtualStick.Sit(stick);
                    touched = true;
                }

                sprint |= _sprintTouch >= 0;
                standKey |= _standTouch >= 0;
                touched |= _sprintTouch >= 0 || _standTouch >= 0;
            }

            // Placing controls is not surfing: hold the board steady so the
            // player can judge the layout against a stationary scene.
            if (LayoutEditing)
            {
                steer = 0f;
                paddle = 0f;
            }

            _steer = steer;
            _paddle = paddle;
            _sprintOverride = sprint;
            _sit = sitKey || stickSit;
            _stand = standKey;

            if (Mode == SurferControlMode.Auto &&
                (left || right || paddleKey || sitKey || standKey || sprint || touched))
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

            var assist = SurfAssist.Decide(_sit, _paddle, _board.Speed, SeawardWaveHeight());

            _board.SetSteer(_steer);
            _board.SetPaddle(assist.Paddle);
            // Sprint stays a modifier on a stroke rather than a throttle of its
            // own, on the button exactly as on Shift — held alone it would
            // self-propel the board across flat water and pop the rider up.
            _board.SetSprint(assist.Sprint || (_sprintOverride && _paddle > 0f));
            _board.SetSitting(_sit);
            _board.SetStanding(_stand && !_sit);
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

        private float ShortEdge => Mathf.Min(Screen.width, Screen.height);

        private float ButtonRadius => _layout.StickRadius * ControlLayoutSettings.ButtonRadiusFraction;

        private void RefreshLayout()
        {
            var portrait = Screen.height > Screen.width;
            _guiSafe = ControlLayoutSettings.GuiSafeArea(Screen.safeArea, Screen.height);

            if (!_layoutLoaded || portrait != _layoutPortrait)
            {
                _layoutPortrait = portrait;
                _layout = ControlLayoutSettings.Load(portrait, ShortEdge, Screen.dpi);
                _layoutLoaded = true;
                _stickTouch = -1;
                _dragTouch = -1;
            }

            var anchor = ControlLayoutSettings.ToGui(_layout.Stick, _guiSafe);
            // A floating stick keeps the centre it sprang up at for as long as
            // the thumb is down; everything else tracks the anchor.
            if (_layout.Mode == StickMode.Fixed || _stickTouch < 0)
            {
                _stickCentre = ClampToSafe(anchor, _layout.StickRadius);
                if (_stickTouch < 0)
                {
                    _stickThumb = _stickCentre;
                }
            }

            // The anchor is the lower button; stand stacks above it, so the
            // pair grows upward and the thumb's resting spot stays put.
            var buttonRadius = ButtonRadius;
            var buttons = ControlLayoutSettings.ToGui(_layout.Buttons, _guiSafe);
            _sprintCentre = ClampToSafe(buttons, buttonRadius);
            _standCentre = ClampToSafe(
                new Vector2(
                    _sprintCentre.x,
                    _sprintCentre.y - buttonRadius * ControlLayoutSettings.ButtonSpacingFraction),
                buttonRadius);

            var top = Mathf.Min(_stickCentre.y - _layout.StickRadius, _standCentre.y - buttonRadius);
            ControlBandHeight = Application.isMobilePlatform
                ? Mathf.Max(0f, _guiSafe.yMax - top)
                : 0f;
        }

        // Keeps a control fully on screen and off the home-indicator strip.
        private Vector2 ClampToSafe(Vector2 centre, float radius) => new Vector2(
            Mathf.Clamp(centre.x, _guiSafe.xMin + radius, Mathf.Max(_guiSafe.xMin + radius, _guiSafe.xMax - radius)),
            Mathf.Clamp(
                centre.y,
                _guiSafe.yMin + radius,
                Mathf.Max(_guiSafe.yMin + radius, _guiSafe.yMax - radius - GestureClearance)));

        private void PersistLayout()
        {
            _layout = ControlLayoutSettings.Sanitize(_layout, ShortEdge, Screen.dpi);
            ControlLayoutSettings.Save(_layoutPortrait, _layout);
        }

        // Reads every active finger directly rather than through GUI.Button so
        // a stick-hold and a button-hold register on the same frame, and tracks
        // each by touchId so a thumb that slides keeps driving the control it
        // started on. A finger that lifts simply stops appearing here, which is
        // the release edge both the stick and the held buttons need.
        private void ReadTouch()
        {
            var touches = Touch.activeTouches;
            var stickAlive = false;
            var sprintAlive = false;
            var standAlive = false;
            var dragAlive = false;
            var buttonRadius = ButtonRadius;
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
                    if (id == _dragTouch)
                    {
                        _dragTouch = -1;
                        PersistLayout();
                    }

                    continue;
                }

                var fresh = !_seenTouches.Contains(id);
                _seenScratch.Add(id);

                if (id == _dragTouch)
                {
                    dragAlive = true;
                    DragAnchor(point);
                    continue;
                }

                if (id == _stickTouch)
                {
                    stickAlive = true;
                    _stickThumb = point;
                    continue;
                }

                if (id == _sprintTouch)
                {
                    sprintAlive = true;
                    continue;
                }

                if (id == _standTouch)
                {
                    standAlive = true;
                    continue;
                }

                // Only a fresh touch may claim a control. A finger that came
                // down on the HUD and slid out must not grab the stick.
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

                if (LayoutEditing)
                {
                    if (Inside(point, _stickCentre, _layout.StickRadius))
                    {
                        _dragTouch = id;
                        _draggingStick = true;
                        dragAlive = true;
                    }
                    // Grabbing either button drags the pair: they are one
                    // cluster, and separate anchors would only be a way to
                    // strand one of them.
                    else if (Inside(point, _sprintCentre, buttonRadius) ||
                             Inside(point, _standCentre, buttonRadius))
                    {
                        _dragTouch = id;
                        _draggingStick = false;
                        dragAlive = true;
                    }

                    continue;
                }

                // Both buttons are holds, not toggles, so they claim the finger
                // and read as pressed for as long as it stays down — the same
                // thing Shift and Space do.
                if (Inside(point, _standCentre, buttonRadius))
                {
                    _standTouch = id;
                    standAlive = true;
                    continue;
                }

                if (Inside(point, _sprintCentre, buttonRadius))
                {
                    _sprintTouch = id;
                    sprintAlive = true;
                    continue;
                }

                if (ClaimsStick(point))
                {
                    _stickTouch = id;
                    stickAlive = true;
                    _stickCentre = _layout.Mode == StickMode.Floating
                        ? ClampToSafe(point, _layout.StickRadius)
                        : _stickCentre;
                    _stickThumb = point;
                }
            }

            // Belt and braces: a lift that never reports an Ended phase (a
            // dropped frame, an interrupted gesture) would otherwise leave the
            // stick jammed at full deflection.
            if (!stickAlive) { _stickTouch = -1; }
            if (!sprintAlive) { _sprintTouch = -1; }
            if (!standAlive) { _standTouch = -1; }
            if (!dragAlive && _dragTouch >= 0) { _dragTouch = -1; }

            (_seenTouches, _seenScratch) = (_seenScratch, _seenTouches);
        }

        private void DragAnchor(Vector2 point)
        {
            var normalized = ControlLayoutSettings.ToNormalized(point, _guiSafe);
            if (_draggingStick)
            {
                _layout.Stick = normalized;
            }
            else
            {
                _layout.Buttons = normalized;
            }
        }

        // Floating gives the thumb the whole half of the screen the stick lives
        // on; Fixed answers only near its own ring.
        private bool ClaimsStick(Vector2 point)
        {
            if (_layout.Mode == StickMode.Fixed)
            {
                return Inside(point, _stickCentre, _layout.StickRadius * FixedGrabSlack);
            }

            var middle = _guiSafe.center.x;
            return _layout.Stick.x <= 0.5f ? point.x <= middle : point.x >= middle;
        }

        private static bool Inside(Vector2 point, Vector2 centre, float radius) =>
            (point - centre).sqrMagnitude <= radius * radius;

        public void OnGUI()
        {
            if (!Application.isMobilePlatform)
            {
                return;
            }

            EnsureTouchStyles();

            var radius = _layout.StickRadius;
            var ringTint = LayoutEditing ? new Color(1f, 0.78f, 0.25f, 1f) : Color.white;
            var previous = GUI.color;

            GUI.color = ringTint;
            GUI.DrawTexture(Centred(_stickCentre, radius), _ringTexture);

            // The knob rides under the thumb, pinned inside the ring so a thumb
            // dragged off the edge still reads as full deflection.
            var offset = _stickThumb - _stickCentre;
            if (offset.magnitude > radius)
            {
                offset = offset.normalized * radius;
            }

            GUI.DrawTexture(Centred(_stickCentre + offset, radius * 0.42f), _thumbTexture);

            var buttonRadius = ButtonRadius;
            DrawButton(_standCentre, buttonRadius, _standTouch >= 0, Localization.Key.TouchStand, ringTint);
            DrawButton(_sprintCentre, buttonRadius, _sprintTouch >= 0, Localization.Key.TouchSprint, ringTint);
            GUI.color = previous;

            if (LayoutEditing)
            {
                GUI.Label(
                    new Rect(_guiSafe.xMin, _guiSafe.yMax - 26f, _guiSafe.width, 22f),
                    Localization.Get(Localization.Key.LayoutEditHint),
                    _labelStyle);
            }
        }

        private static Rect Centred(Vector2 centre, float radius) =>
            new Rect(centre.x - radius, centre.y - radius, radius * 2f, radius * 2f);

        // Held buttons need to look held: with no OS-level press state, the
        // brightening is the only feedback that the finger landed. Scale the
        // channels and leave alpha alone — multiplying the whole colour would
        // fade the disc rather than light it up.
        private void DrawButton(
            Vector2 centre, float radius, bool held, Localization.Key label, Color tint)
        {
            GUI.color = held
                ? new Color(tint.r * 1.6f, tint.g * 1.6f, tint.b * 1.6f, tint.a)
                : tint;
            GUI.DrawTexture(Centred(centre, radius), _buttonTexture);
            GUI.color = tint;
            GUI.Label(
                new Rect(centre.x - radius, centre.y - 10f, radius * 2f, 20f),
                Localization.Get(label),
                _labelStyle);
        }

        private void EnsureTouchStyles()
        {
            if (_labelStyle != null)
            {
                return;
            }

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };

            _ringTexture = MakeDisc(96, 0.82f, new Color(0.55f, 0.85f, 1f, 0.36f));
            _thumbTexture = MakeDisc(64, 0f, new Color(0.75f, 0.93f, 1f, 0.72f));
            _buttonTexture = MakeDisc(64, 0.74f, new Color(0.55f, 0.85f, 1f, 0.42f));
        }

        // A filled disc, or an annulus when innerFraction is above zero. IMGUI
        // has no circle primitive and a square control does not read as a
        // thumbstick, so the shape is baked into the texture's alpha.
        private static Texture2D MakeDisc(int size, float innerFraction, Color color)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var centre = (size - 1) * 0.5f;
            var outer = centre;
            var inner = outer * innerFraction;

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var distance = Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                    // One pixel of falloff on each edge keeps the rim from
                    // stair-stepping at the sizes a thumb sees up close.
                    var alpha = Mathf.Clamp01(outer - distance);
                    if (inner > 0f)
                    {
                        alpha = Mathf.Min(alpha, Mathf.Clamp01(distance - inner));
                    }

                    texture.SetPixel(x, y, new Color(color.r, color.g, color.b, color.a * alpha));
                }
            }

            texture.Apply();
            return texture;
        }
    }
}
