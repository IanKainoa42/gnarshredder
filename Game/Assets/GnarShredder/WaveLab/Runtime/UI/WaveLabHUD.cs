using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// The whole on-screen surface: one dock that stays out of the way, and one
    /// sheet with tabs behind it.
    ///
    /// The previous HUD had three sheets — Menu, Experiments, Tuning — that all
    /// claimed the identical rect and were mutually exclusive, so reading
    /// telemetry while dragging a dial was impossible and every sheet was
    /// reached by remembering which button had been where. Telemetry lived in a
    /// second <c>OnGUI</c> at a fixed top-left rect that ignored the safe area
    /// and had to be layered out of the way with a GUI.depth hack. This is one
    /// shell: a tab strip pinned to the bottom edge of the sheet where a thumb
    /// is, a header that names where you are, and the telemetry inside it
    /// instead of underneath it.
    ///
    /// Row heights are never summed by hand. Each tab lays itself out through a
    /// <see cref="Flow"/> and reports the height it used; the scroll view uses
    /// last frame's figure. A stale height costs one frame of scroll range on
    /// rotation and self-corrects — the arithmetic it replaces silently
    /// overflowed portrait every time a row was added.
    /// </summary>
    public sealed class WaveLabHUD : MonoBehaviour
    {
        private static readonly string[] ApprovedControlNames =
        {
            "Preset", "Swell Height", "Swell Period", "Direction", "Tide", "Group Interval",
            "Speed", "Pause", "Step", "Reset", "Replay",
            "Surfer", "Control", "Stance", "Tilt",
            "View", "Neon Grid",
            "Telemetry", "Surfer Marker", "Copy Diagnostics",
            "Tuning"
        };

        public enum Tab
        {
            Wave,
            Ride,
            View,
            Debug,
            Tuning
        }

        private const int TabCount = 5;

        private static GUIStyle _panelStyle;
        private static GUIStyle _chipStyle;
        private static GUIStyle _buttonStyle;
        private static GUIStyle _activeStyle;
        private static GUIStyle _dockStyle;
        private static GUIStyle _dockActiveStyle;
        private static GUIStyle _dockPrimaryStyle;
        private static GUIStyle _dockSecondaryStyle;
        private static GUIStyle _dockPauseStyle;
        private static GUIStyle _labelStyle;
        private static GUIStyle _valueStyle;
        private static GUIStyle _headerStyle;
        private static GUIStyle _sliderStyle;
        private static GUIStyle _sliderThumbStyle;

        private const string PrefsCoachMarksDismissed = "wavelab.coach_marks_dismissed";
        private static bool _coachMarksDismissed;
        private static float _coachMarksTimer;

        // Static because SurferInput asks about the geometry from Update, and
        // there is exactly one HUD.
        private static bool _open;
        private static Tab _tab = Tab.Wave;
        private static readonly Vector2[] _scroll = new Vector2[TabCount];
        private static readonly float[] _contentHeight = new float[TabCount];

        /// <summary>The surfer bracket: off by default, switched on from Debug
        /// when a phone reports "no surfer".</summary>
        private static bool _surferMarker;

        // On by default: the tilt level answers "is the board even hearing me",
        // and a diagnostic nobody knows to switch on answers nothing.
        private static bool _tiltLevel = true;
        private static bool _tiltTest;

        /// <summary>Mirror of <see cref="WaveDiagnostics.Visible"/> so
        /// <see cref="PanelBlocks"/> — which runs from Update with no controller
        /// in hand — knows whether the telemetry chip is on screen and therefore
        /// whether the dock is one row tall or two. Only ever written while the
        /// sheet is closed or by the sheet itself, so the one frame it can lag
        /// is a frame the sheet is blocking everything anyway.</summary>
        private static bool _chipVisible = false;

        /// <summary>Which tuning group the dial list is filtered to, or empty
        /// for all of them. Forty-four dials in one flat scroll is a list you
        /// hunt through; nine chips is a list you pick from.</summary>
        private static string _tuningGroup = string.Empty;

        /// <summary>What the last Copy or Reset did, shown briefly so the button
        /// has an answer. A clipboard write is otherwise completely silent and
        /// reads as a dead control.</summary>
        private static string _notice = string.Empty;

        private static float _noticeUntil;

        /// <summary>Rolling display-frame cost for the Debug graph. Fixed ring,
        /// written on repaint only, so the trace is one sample per drawn frame
        /// rather than one per IMGUI event.</summary>
        private static readonly float[] _frameTrace = new float[64];

        private static int _frameTraceHead;

        private static bool Touch => WaveLabPlatform.HasTouch;

        /// <summary>Height of anything a finger presses. One constant: every
        /// button, tab and chip is the same target, so nothing is accidentally
        /// smaller than a fingertip.</summary>
        public static float TapFor(bool touch) => touch ? 52f : 40f;

        private static float Tap => TapFor(Touch);

        private static float ChipHeightFor(bool touch) => touch ? 62f : 52f;

        private static float TabStrip => Touch ? 58f : 44f;

        private static float Header => Touch ? 48f : 40f;

        private const float Gap = 8f;

        /// <summary>One dial: readout, slider, and the gap under it.</summary>
        private static float DialRow => Touch ? 76f : 52f;

        private static float HeaderRow => Touch ? 36f : 26f;

        public IReadOnlyList<string> ControlNames => ApprovedControlNames;

        /// <summary>Which tab the sheet is on. Exposed so a test can drive the
        /// sheet without reaching through reflection.</summary>
        public static Tab ActiveTab
        {
            get => _tab;
            set => _tab = value;
        }

        public static bool MenuOpen
        {
            get => _open;
            set => _open = value;
        }

        /// <summary>Where the sheet sits. Derived on demand rather than cached
        /// from the last draw: <see cref="SurferInput"/> asks in Update, which
        /// runs before OnGUI, so a cached rect is a frame stale — and on the
        /// frame the device rotates that stale rect is on the wrong side of the
        /// screen entirely.</summary>
        public static float MenuScale(float dpi, bool touch) => touch ? Mathf.Clamp(dpi / 160f, 1f, 3.5f) : 1f;

        private static float UiScale => MenuScale(Screen.dpi, WaveLabPlatform.HasTouch);

        /// <summary>The sheet, in safe-area-relative GUI space.
        ///
        /// Anchored to the top of the safe area on every device and orientation:
        /// the bottom of a touch screen is the paddle band, so a sheet that grew
        /// downwards would open on top of the controls, and a dock that lived
        /// down there would eat oar strokes. In portrait it stops at 72% of the
        /// safe height so the wave stays visible behind it — a handset is tall
        /// enough that a full-height sheet is all sheet and no ocean.</summary>
        public static Rect SafeMenuPanel(Rect safeArea, float screenHeight, float scale)
        {
            var safe = new Rect(safeArea.x / scale, (screenHeight - safeArea.yMax) / scale,
                safeArea.width / scale, safeArea.height / scale);
            // Proportional first, then clamped: one fixed width either wastes
            // most of an iPad or crushes a handset. The floor keeps a phone
            // sheet readable, the ceiling stops an iPad sheet becoming a wall,
            // and the final Min is what guarantees it stays inside the safe
            // area on the narrowest screen the app runs on.
            var width = Mathf.Min(Mathf.Clamp(safe.width * 0.42f, 380f, 560f), safe.width - 24f);
            var portrait = safe.height > safe.width;
            var height = portrait
                ? Mathf.Min(safe.height - 24f, safe.height * 0.72f)
                : safe.height - 24f;
            return new Rect(safe.xMax - width - 12f, safe.y + 12f, width, height);
        }

        private static Rect Sheet() => SafeMenuPanel(Screen.safeArea, Screen.height, UiScale);

        /// <summary>The two buttons that stay on screen when the sheet is shut,
        /// in the sheet's own top corner so opening it grows the panel out from
        /// under the thumb rather than somewhere else. Pure, and public, because
        /// the closed HUD is what <see cref="PanelBlocks"/> reports to the
        /// paddle controls — a dock the block does not cover eats oar strokes,
        /// and that failure is invisible until it is in a hand.</summary>
        public static Rect DockIn(Rect sheet, bool touch)
        {
            var width = Mathf.Min(248f, sheet.width);
            return new Rect(sheet.xMax - width, sheet.y, width, TapFor(touch));
        }

        /// <summary>The telemetry readout under the dock.</summary>
        public static Rect ChipIn(Rect dock, bool touch) =>
            new Rect(dock.x, dock.yMax + Gap, dock.width, ChipHeightFor(touch));

        /// <summary>Everything the closed HUD occupies, so a finger landing on
        /// it is not also a paddle stroke.</summary>
        public static Rect ClosedHudBlock(Rect sheet, bool touch, bool chipVisible)
        {
            var dock = DockIn(sheet, touch);
            if (!chipVisible)
            {
                return dock;
            }

            var chip = ChipIn(dock, touch);
            return new Rect(dock.x, dock.y, dock.width, chip.yMax - dock.y);
        }

        private static Rect Dock() => DockIn(Sheet(), Touch);

        private static Rect Chip() => ChipIn(Dock(), Touch);

        private static Rect DockBlock() => ClosedHudBlock(Sheet(), Touch, _chipVisible);

        /// <summary>True where a finger belongs to the HUD rather than to the
        /// touch controls. IMGUI consumes clicks for its own widgets, but the
        /// controls read the raw touch stream and would otherwise take a slider
        /// drag for a paddle stroke.</summary>
        public static bool PanelBlocks(Vector2 guiPoint) =>
            (RideSessionManager.Instance != null && RideSessionManager.Instance.IsEditing)
            || (_open ? Sheet() : DockBlock()).Contains(guiPoint / UiScale);

        /// <summary>The pan-to-scroll gesture, kept free of <see cref="Event"/>
        /// so it can be exercised directly: a synthetic mouse-down event reads
        /// back as <c>EventType.Ignore</c> outside a live OnGUI pass, so a test
        /// driving <see cref="DragScroll"/> would silently exercise nothing.
        /// <see cref="DragScroll"/> is the thin adapter over this.</summary>
        public struct DragScrollGesture
        {
            /// <summary>Vertical travel, in points, before a press becomes a
            /// scroll. Below it the finger still belongs to a slider.</summary>
            public const float Threshold = 8f;

            private Vector2 _start;
            private bool _pressed;
            private bool _dragging;

            public bool Dragging => _dragging;

            public void Down(Vector2 position, Rect viewport)
            {
                if (!viewport.Contains(position)) return;
                _start = position;
                _pressed = true;
                _dragging = false;
            }

            /// <summary>Returns true when the drag was claimed for scrolling —
            /// the caller then has to consume the event so no slider sees it.</summary>
            public bool Drag(Vector2 position, Vector2 delta, Rect viewport, ref Vector2 scroll, float contentHeight)
            {
                if (!_pressed) return false;
                var travel = position - _start;
                if (!_dragging && Mathf.Abs(travel.y) > Threshold && Mathf.Abs(travel.y) > Mathf.Abs(travel.x))
                    _dragging = true;
                if (!_dragging) return false;
                scroll.y = Mathf.Clamp(scroll.y - delta.y, 0f, Mathf.Max(0f, contentHeight - viewport.height));
                return true;
            }

            /// <summary>Returns true when a scroll was in progress.</summary>
            public bool Up()
            {
                var was = _dragging;
                _pressed = false;
                _dragging = false;
                return was;
            }
        }

        private DragScrollGesture _gesture;

        // A slider commits on MouseDown, well before the gesture above has seen
        // enough travel to know the finger was headed down the list instead.
        // A menu on a phone is scrolled by dragging over whatever happens to sit
        // under the thumb, and on the tuning tab that is almost always a dial --
        // so the press that starts a scroll also yanks that dial to wherever it
        // landed. Remember the value the press interrupted, and put it back the
        // moment the press turns out to have been a scroll.
        private static float _pressedDialValue;
        private static System.Action<float> _pressedDialRestore;

        private static void ArmDialRevert(float value, System.Action<float> setter)
        {
            _pressedDialValue = value;
            _pressedDialRestore = setter;
        }

        private static void RevertPressedDial()
        {
            var restore = _pressedDialRestore;
            _pressedDialRestore = null;
            restore?.Invoke(_pressedDialValue);
        }

        private static void ForgetPressedDial()
        {
            _pressedDialRestore = null;
        }

        // IMGUI scroll views support a wheel, but do not pan their content on a
        // finger drag. Claim vertical drags while leaving horizontal sliders alone.
        private void DragScroll(Event e, Rect viewport, ref Vector2 scroll, float contentHeight)
        {
            switch (e.type)
            {
                case EventType.MouseDown:
                    _gesture.Down(e.mousePosition, viewport);
                    break;
                case EventType.MouseDrag:
                    if (_gesture.Drag(e.mousePosition, e.delta, viewport, ref scroll, contentHeight))
                    {
                        RevertPressedDial();
                        GUIUtility.hotControl = 0;
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    ForgetPressedDial();
                    if (_gesture.Up())
                    {
                        GUIUtility.hotControl = 0;
                        e.Use();
                    }
                    break;
            }
        }

        /// <summary>A running y position and a width. Every row is asked for
        /// rather than computed, and the total is whatever the cursor reached —
        /// which is the whole point: there is no sum to forget to update.</summary>
        private sealed class Flow
        {
            public float Y;
            public float Width;

            public Rect Row(float height)
            {
                var rect = new Rect(0f, Y, Width, height);
                Y += height + Gap;
                return rect;
            }

            public Rect Tight(float height)
            {
                var rect = new Rect(0f, Y, Width, height);
                Y += height;
                return rect;
            }

            public void Space(float height) => Y += height;
        }

        private static Rect Cell(Rect row, int index, int count)
        {
            var width = (row.width - Gap * (count - 1)) / count;
            return new Rect(row.x + (width + Gap) * index, row.y, width, row.height);
        }

        private static bool Press(Rect rect, string text, bool active = false) =>
            GUI.Button(rect, text, active ? _activeStyle : _buttonStyle);

        /// <summary>The closed dock sits on the wave, not on a panel, so
        /// its buttons carry no border and no hard edge: the fill fades out
        /// into the water the way the oar zones do. Chrome on top of the
        /// ride is the thing being removed here.</summary>
        private static bool DockPress(Rect rect, string text, bool active = false) =>
            GUI.Button(rect, text, active ? _dockActiveStyle : _dockStyle);

        /// <summary>Sheet state is static so the layout helpers stay callable
        /// without an instance, which means it also outlives a scene load. A
        /// second load would otherwise inherit whatever tab and scroll offset
        /// the first one was left on — invisible in the app, and a source of
        /// "passes only on the second run" in the PlayMode suite.</summary>
        private void OnEnable()
        {
            _open = false;
            _tab = Tab.Wave;
            _tuningGroup = string.Empty;
            _notice = string.Empty;
            _noticeUntil = 0f;
            _chipVisible = false;
            _coachMarksDismissed = PlayerPrefs.GetInt(PrefsCoachMarksDismissed, 0) == 1;
            _coachMarksTimer = 0f;
            for (var i = 0; i < TabCount; i++)
            {
                _scroll[i] = Vector2.zero;
                _contentHeight[i] = 0f;
            }
        }

        public void OnGUI()
        {
            var controller = GetComponent<WaveLabController>();
            if (controller == null)
            {
                return;
            }

            EnsureStyles();
            _chipVisible = controller.Diagnostics != null && controller.Diagnostics.Visible;

            if (Event.current.type == EventType.Repaint && controller.Metrics != null)
            {
                _frameTrace[_frameTraceHead] = controller.Metrics.SmoothedDisplayMilliseconds;
                _frameTraceHead = (_frameTraceHead + 1) % _frameTrace.Length;
            }

            var session = RideSessionManager.Instance;
            if (session != null && !ReferenceEquals(_hookedExporter, session.Exporter))
            {
                // Export outcomes land in the same notice strip as everything
                // else; hooked here because Awake order across components on
                // one object is not defined.
                if (_hookedExporter != null) _hookedExporter.OnNotice -= Notify;
                _hookedExporter = session.Exporter;
                _hookedExporter.OnNotice += Notify;
            }

            if (session != null && session.IsEditing)
            {
                _open = false;
                DrawEditMode(controller, session);
                return;
            }

            var previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * UiScale);
            if (_open)
            {
                DrawSheet(controller);
            }
            else
            {
                DrawDock(controller);
            }

            GUI.matrix = previousMatrix;
            if (!_open)
            {
                DrawOverlay(controller);
            }
        }

        // ---------------------------------------------------------------- dock

        private void DrawDock(WaveLabController controller)
        {
            var dock = Dock();
            var hasSurfer = controller.Surfer != null;
            var pauseWidth = Mathf.Min(dock.height, 46f);
            var pauseRect = new Rect(dock.xMax - pauseWidth, dock.y, pauseWidth, dock.height);

            var session = RideSessionManager.Instance;
            var hasReplay = session != null && session.HasReplay;
            var replayWidth = hasReplay ? 72f : 0f;
            var replayGap = hasReplay ? Gap : 0f;

            if (hasSurfer)
            {
                var menuWidth = 64f;
                var menuRect = new Rect(dock.x, dock.y, menuWidth, dock.height);
                var replayRect = new Rect(menuRect.xMax + Gap, dock.y, replayWidth, dock.height);
                var paddleX = menuRect.xMax + Gap + replayWidth + replayGap;
                var paddleWidth = Mathf.Max(0f, pauseRect.x - Gap - paddleX);
                var paddleRect = new Rect(paddleX, dock.y, paddleWidth, dock.height);

                if (GUI.Button(menuRect, Localization.Get(Localization.Key.ButtonMenu), _dockSecondaryStyle))
                {
                    _open = true;
                }

                if (hasReplay && GUI.Button(replayRect, Localization.Get(Localization.Key.ButtonEditReplay), _dockSecondaryStyle))
                {
                    session.EnterEdit();
                }

                if (GUI.Button(paddleRect, Localization.Get(Localization.Key.ButtonPaddleOut), _dockPrimaryStyle))
                {
                    controller.PaddleOut();
                }
            }
            else
            {
                var menuWidth = Mathf.Max(0f, dock.width - pauseWidth - Gap - replayWidth - replayGap);
                var menuRect = new Rect(dock.x, dock.y, menuWidth, dock.height);
                if (GUI.Button(menuRect, Localization.Get(Localization.Key.ButtonMenu), _dockSecondaryStyle))
                {
                    _open = true;
                }

                var replayRect = new Rect(menuRect.xMax + Gap, dock.y, replayWidth, dock.height);
                if (hasReplay && GUI.Button(replayRect, Localization.Get(Localization.Key.ButtonEditReplay), _dockSecondaryStyle))
                {
                    session.EnterEdit();
                }
            }

            var pauseIcon = controller.IsPaused ? "▶" : "❚❚";
            var pauseStyle = controller.IsPaused ? _dockActiveStyle : _dockPauseStyle;
            if (GUI.Button(pauseRect, pauseIcon, pauseStyle))
            {
                controller.TogglePause();
            }

            if (!_chipVisible || controller.Metrics == null)
            {
                return;
            }

            // Telemetry used to be a second OnGUI at a hard-coded top-left rect
            // that knew nothing about the safe area — under the Dynamic Island
            // on every recent iPhone. It is part of the HUD now, so it lands
            // inside the safe area and inside the UI scale like everything else.
            var chip = Chip();
            var metrics = controller.Metrics;
            GUI.Box(chip, GUIContent.none, _chipStyle);
            var fps = metrics.SmoothedDisplayMilliseconds > 0.01f ? 1000f / metrics.SmoothedDisplayMilliseconds : 0f;
            GUI.Label(new Rect(chip.x + 10f, chip.y + 6f, chip.width - 20f, 22f),
                Localization.Format(Localization.Key.ChipFrame,
                    fps.ToString("0"), metrics.SmoothedDisplayMilliseconds.ToString("0.0")),
                _valueStyle);
            var fault = metrics.Fault.HasFault ? metrics.Fault.Code.ToString() : null;
            GUI.Label(new Rect(chip.x + 10f, chip.y + 28f, chip.width - 20f, 22f),
                fault != null
                    ? Localization.Format(Localization.Key.ChipFault, fault)
                    : Localization.Format(Localization.Key.ChipSim,
                        metrics.SmoothedFrameTimeMilliseconds.ToString("0.0"), metrics.TicksThisFrame.ToString()),
                _valueStyle);
        }

        // --------------------------------------------------------------- sheet

        private void DrawSheet(WaveLabController controller)
        {
            var panel = Sheet();
            GUI.Box(panel, GUIContent.none, _panelStyle);

            var x = panel.x + 14f;
            var inner = panel.width - 28f;

            var header = new Rect(x, panel.y + 10f, inner, Header);
            GUI.Label(new Rect(header.x, header.y, header.width - 120f - Gap, header.height),
                Localization.Get(TabTitle(_tab)), _headerStyle);
            if (Press(new Rect(header.xMax - 120f, header.y, 120f, header.height),
                    Localization.Get(Localization.Key.ButtonClose)))
            {
                _open = false;
                // Only on the way out. A slider drag is hundreds of frames and
                // the disk flush is the expensive half of PlayerPrefs.
                ControlTuning.Save();
            }

            var strip = new Rect(x, panel.yMax - 12f - TabStrip, inner, TabStrip);
            DrawTabs(strip);

            var noticeLive = Time.unscaledTime < _noticeUntil && _notice.Length > 0;
            var noticeHeight = noticeLive ? 24f : 0f;
            if (noticeLive)
            {
                GUI.Label(new Rect(x, strip.y - noticeHeight - 4f, inner, 22f), _notice, _valueStyle);
            }

            var bodyTop = header.yMax + 10f;
            var bodyBottom = strip.y - noticeHeight - 10f;
            var viewport = new Rect(x, bodyTop, inner, Mathf.Max(1f, bodyBottom - bodyTop));

            switch (_tab)
            {
                case Tab.Wave:
                    Body(viewport, cursor => DrawWaveTab(controller, cursor));
                    break;
                case Tab.Ride:
                    Body(viewport, cursor => DrawRideTab(controller, cursor));
                    break;
                case Tab.View:
                    Body(viewport, cursor => DrawViewTab(controller, cursor));
                    break;
                case Tab.Debug:
                    Body(viewport, cursor => DrawDebugTab(controller, cursor));
                    break;
                case Tab.Tuning:
                    DrawTuningTab(viewport);
                    break;
            }
        }

        private static Localization.Key TabTitle(Tab tab) => tab switch
        {
            Tab.Wave => Localization.Key.TabWaveTitle,
            Tab.Ride => Localization.Key.TabRideTitle,
            Tab.View => Localization.Key.TabViewTitle,
            Tab.Debug => Localization.Key.TabDebugTitle,
            _ => Localization.Key.TuningTitle
        };

        private static Localization.Key TabLabel(Tab tab) => tab switch
        {
            Tab.Wave => Localization.Key.TabWave,
            Tab.Ride => Localization.Key.TabRide,
            Tab.View => Localization.Key.TabView,
            Tab.Debug => Localization.Key.TabDebug,
            _ => Localization.Key.TabTuning
        };

        // The strip is pinned to the bottom edge of the sheet rather than the
        // top: on a handset held one-handed the top of a full-height sheet is
        // out of thumb range, and switching tabs is the single most repeated
        // action in the whole UI.
        private static void DrawTabs(Rect strip)
        {
            for (var i = 0; i < TabCount; i++)
            {
                var tab = (Tab)i;
                if (Press(Cell(strip, i, TabCount), Localization.Get(TabLabel(tab)), _tab == tab))
                {
                    _tab = tab;
                }
            }
        }

        private void Body(Rect viewport, System.Action<Flow> draw)
        {
            var index = (int)_tab;
            var width = viewport.width - 22f;
            var height = Mathf.Max(_contentHeight[index], viewport.height);
            DragScroll(Event.current, viewport, ref _scroll[index], height);
            _scroll[index] = GUI.BeginScrollView(viewport, _scroll[index], new Rect(0f, 0f, width, height));
            var cursor = new Flow { Y = 0f, Width = width };
            draw(cursor);
            _contentHeight[index] = cursor.Y;
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------ wave tab

        private void DrawWaveTab(WaveLabController controller, Flow cursor)
        {
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.PresetSectionLabel), _headerStyle);

            // Four presets fit one row on a landscape sheet and crush to
            // unreadable on a portrait handset, so the narrow case gets two rows
            // rather than four labels nobody can read.
            if (cursor.Width < 380f)
            {
                var top = cursor.Row(Tap);
                DrawPreset(controller, Cell(top, 0, 2), BathymetryPresetKind.Reef, Localization.Key.PresetReef);
                DrawPreset(controller, Cell(top, 1, 2), BathymetryPresetKind.RightPoint, Localization.Key.PresetRightPoint);
                var bottom = cursor.Row(Tap);
                DrawPreset(controller, Cell(bottom, 0, 2), BathymetryPresetKind.LeftPoint, Localization.Key.PresetLeftPoint);
                DrawPreset(controller, Cell(bottom, 1, 2), BathymetryPresetKind.BeachBreak, Localization.Key.PresetBeach);
            }
            else
            {
                var row = cursor.Row(Tap);
                DrawPreset(controller, Cell(row, 0, 4), BathymetryPresetKind.Reef, Localization.Key.PresetReef);
                DrawPreset(controller, Cell(row, 1, 4), BathymetryPresetKind.RightPoint, Localization.Key.PresetRightPoint);
                DrawPreset(controller, Cell(row, 2, 4), BathymetryPresetKind.LeftPoint, Localization.Key.PresetLeftPoint);
                DrawPreset(controller, Cell(row, 3, 4), BathymetryPresetKind.BeachBreak, Localization.Key.PresetBeach);
            }

            DrawPreset(controller, cursor.Row(Tap), BathymetryPresetKind.Teahupoo, Localization.Key.PresetTeahupoo);
            DrawPreset(controller, cursor.Row(Tap), BathymetryPresetKind.Mavericks, Localization.Key.PresetMavericks);
            DrawPreset(controller, cursor.Row(Tap), BathymetryPresetKind.Nazare, Localization.Key.PresetNazare);
            if (BathymetryGenerator.IsLocationPreset(controller.Preset))
            {
                GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.IdealizedLocationDescription), _headerStyle);
            }
            if (controller.Preset == BathymetryPresetKind.Teahupoo)
            {
                GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.TeahupooDescription), _headerStyle);
            }

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.SwellSectionLabel), _headerStyle);
            Slider(cursor, Localization.Key.SliderSwellHeight, controller.SwellHeight,
                WaveSimulationSettings.MinimumSwellHeight, WaveSimulationSettings.MaximumSwellHeight,
                controller.SetSwellHeight, "0.00 m");
            Slider(cursor, Localization.Key.SliderSwellPeriod, controller.SwellPeriod,
                WaveSimulationSettings.MinimumSwellPeriod, WaveSimulationSettings.MaximumSwellPeriod,
                controller.SetSwellPeriod, "0.0 s");
            Slider(cursor, Localization.Key.SliderDirection, controller.DirectionDegrees,
                WaveSimulationSettings.MinimumDirectionDegrees, WaveSimulationSettings.MaximumDirectionDegrees,
                controller.SetDirection, "0°");
            Slider(cursor, Localization.Key.SliderTide, controller.Tide,
                WaveSimulationSettings.MinimumTide, WaveSimulationSettings.MaximumTide,
                controller.SetTide, "0.00 m");
            Slider(cursor, Localization.Key.SliderGroupInterval, controller.GroupInterval,
                WaveSimulationSettings.MinimumGroupInterval, WaveSimulationSettings.MaximumGroupInterval,
                controller.SetGroupInterval, "0.0 s");

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.ClockSectionLabel), _headerStyle);
            SliderRaw(cursor, Localization.Format(Localization.Key.SpeedLabel, controller.Speed.ToString("0.00")),
                controller.Speed, 0f, 4f, controller.SetSpeed);

            var transport = cursor.Row(Tap);
            var pauseKey = controller.IsPaused ? Localization.Key.ButtonResume : Localization.Key.ButtonPause;
            if (Press(Cell(transport, 0, 2), Localization.Get(pauseKey), controller.IsPaused))
            {
                controller.TogglePause();
            }
            if (Press(Cell(transport, 1, 2), Localization.Get(Localization.Key.ButtonStep)))
            {
                controller.StepOnce();
            }

            var run = cursor.Row(Tap);
            if (Press(Cell(run, 0, 2), Localization.Get(Localization.Key.ButtonReset)))
            {
                controller.ResetSimulation();
            }
            if (Press(Cell(run, 1, 2), Localization.Get(Localization.Key.ButtonReplay)))
            {
                controller.Replay();
            }
        }

        // ------------------------------------------------------------ ride tab

        private void DrawRideTab(WaveLabController controller, Flow cursor)
        {
            var surferInput = controller.Surfer == null ? null : controller.Surfer.GetComponent<SurferInput>();

            var row = cursor.Row(Tap);
            var surferKey = controller.SurferEnabled ? Localization.Key.ButtonSurferOn : Localization.Key.ButtonSurferOff;
            if (Press(Cell(row, 0, 2), Localization.Get(surferKey), controller.SurferEnabled))
            {
                controller.SetSurferEnabled(!controller.SurferEnabled);
            }
            // Drawn only when there is something to drive. The old panel showed
            // this button whether or not a SurferInput existed and swallowed the
            // press when it did not, which is a button that reads as broken.
            if (surferInput != null)
            {
                var manual = surferInput.Mode == SurferControlMode.Manual;
                var controlKey = manual ? Localization.Key.ButtonControlManual : Localization.Key.ButtonControlAuto;
                if (Press(Cell(row, 1, 2), Localization.Get(controlKey), manual))
                {
                    surferInput.SetMode(manual ? SurferControlMode.Auto : SurferControlMode.Manual);
                }
            }
            else
            {
                GUI.Label(Cell(row, 1, 2), Localization.Get(Localization.Key.RideNoSurfer), _labelStyle);
            }

            var stanceRow = cursor.Row(Tap);
            if (Press(stanceRow, Localization.Get(controller.GoofyStance
                    ? Localization.Key.ButtonStanceGoofy
                    : Localization.Key.ButtonStanceRegular)))
            {
                controller.SetGoofyStance(!controller.GoofyStance);
            }

            if (Touch && surferInput != null)
            {
                var tiltRow = cursor.Row(Tap);
                var tiltKey = surferInput.TiltEnabled ? Localization.Key.ButtonTiltOn : Localization.Key.ButtonTiltOff;
                if (Press(Cell(tiltRow, 0, 2), Localization.Get(tiltKey), surferInput.TiltEnabled))
                {
                    surferInput.TiltEnabled = !surferInput.TiltEnabled;
                    if (surferInput.TiltEnabled)
                    {
                        surferInput.Tilt.Calibrate(surferInput.MotionGravity, surferInput.CurrentOrientation);
                    }
                }
                // Calibration used to ride along with the toggle and nowhere
                // else, so re-levelling meant switching tilt off and on again
                // while the wave ran away.
                if (Press(Cell(tiltRow, 1, 2), Localization.Get(Localization.Key.ButtonTiltCalibrate)))
                {
                    var levelled = surferInput.Tilt.Calibrate(surferInput.MotionGravity, surferInput.CurrentOrientation);
                    Notify(Localization.Get(levelled
                        ? Localization.Key.TiltCalibrated
                        : Localization.Key.TiltCalibrateHoldStill));
                }

                var levelRow = cursor.Row(Tap);
                var levelKey = _tiltLevel
                    ? Localization.Key.ButtonTiltLevelOn
                    : Localization.Key.ButtonTiltLevelOff;
                if (Press(levelRow, Localization.Get(levelKey), _tiltLevel))
                {
                    _tiltLevel = !_tiltLevel;
                }

                // Tilt stops at a wipeout, so looking at it mid-tumble needs
                // this. It keeps the math running and prints the gravity
                // vector, the levelled neutral, the output and the pump load
                // next to each other.
                var testRow = cursor.Row(Tap);
                var testKey = _tiltTest
                    ? Localization.Key.ButtonTiltTestOn
                    : Localization.Key.ButtonTiltTestOff;
                if (Press(testRow, Localization.Get(testKey), _tiltTest))
                {
                    _tiltTest = !_tiltTest;
                    surferInput.TiltTest = _tiltTest;
                    if (_tiltTest)
                    {
                        surferInput.Tilt.Calibrate(surferInput.MotionGravity, surferInput.CurrentOrientation);
                    }
                }
            }

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.ExperimentsTitle), _headerStyle);
            var body = Localization.Get(Touch ? Localization.Key.ExperimentsTouch : Localization.Key.ExperimentsDesktop);
            var height = _labelStyle.CalcHeight(new GUIContent(body), cursor.Width);
            GUI.Label(cursor.Row(height), body, _labelStyle);
        }

        // ------------------------------------------------------------ view tab

        // Every camera used to hide behind one button that cycled blindly: nine
        // presses to get back to the one you wanted, and no way to see where you
        // were in the chain. They are a list now.
        private void DrawViewTab(WaveLabController controller, Flow cursor)
        {
            var rig = controller.CameraRig;
            if (rig == null)
            {
                GUI.Label(cursor.Row(48f), Localization.Get(Localization.Key.ViewNoRig), _labelStyle);
            }
            else
            {
                foreach (WaveLabCamera.ViewMode mode in System.Enum.GetValues(typeof(WaveLabCamera.ViewMode)))
                {
                    if (Press(cursor.Row(Tap), Localization.GetViewName(mode), rig.View == mode))
                    {
                        controller.SetView(mode);
                    }
                }
            }

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.LookSectionLabel), _headerStyle);
            if (Press(cursor.Row(Tap),
                    Localization.Get(controller.NeonGrid ? Localization.Key.ButtonNeonOn : Localization.Key.ButtonNeonOff),
                    controller.NeonGrid))
            {
                controller.SetNeonGrid(!controller.NeonGrid);
            }
        }

        // ----------------------------------------------------------- debug tab

        private void DrawDebugTab(WaveLabController controller, Flow cursor)
        {
            var metrics = controller.Metrics;
            var diagnostics = controller.Diagnostics;

            var row = cursor.Row(Tap);
            if (diagnostics != null && Press(Cell(row, 0, 2),
                    Localization.Get(_chipVisible ? Localization.Key.ButtonTelemetryOn : Localization.Key.ButtonTelemetryOff),
                    _chipVisible))
            {
                diagnostics.Visible = !diagnostics.Visible;
                _chipVisible = diagnostics.Visible;
            }
            if (Press(Cell(row, 1, 2),
                    Localization.Get(_surferMarker ? Localization.Key.ButtonSurferMarkerOn : Localization.Key.ButtonSurferMarkerOff),
                    _surferMarker))
            {
                _surferMarker = !_surferMarker;
            }

            if (metrics == null)
            {
                GUI.Label(cursor.Row(24f), Localization.Get(Localization.Key.DebugNoMetrics), _labelStyle);
                return;
            }

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.ClockSectionLabel), _headerStyle);
            Readout(cursor, Localization.Key.DebugTick, metrics.PublicTick.ToString());
            Readout(cursor, Localization.Key.DebugSubsteps, metrics.SubstepCount.ToString());
            Readout(cursor, Localization.Key.DebugTicksPerFrame, metrics.TicksThisFrame.ToString());
            // Computed every frame since the clock was written and never shown
            // anywhere until now: the fraction of a tick the renderer is
            // interpolating over, which is the first number to look at when the
            // wave stutters but the frame time is flat.
            Readout(cursor, Localization.Key.DebugRemainder, metrics.ClockRemainder.ToString("0.000"));

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.CostSectionLabel), _headerStyle);
            Readout(cursor, Localization.Key.DebugSolverMs, metrics.SmoothedFrameTimeMilliseconds.ToString("0.00"));
            Readout(cursor, Localization.Key.DebugFrameMs, metrics.SmoothedDisplayMilliseconds.ToString("0.00"));
            var fps = metrics.SmoothedDisplayMilliseconds > 0.01f ? 1000f / metrics.SmoothedDisplayMilliseconds : 0f;
            Readout(cursor, Localization.Key.DebugFps, fps.ToString("0.0"));
            DrawFrameGraph(cursor.Row(Touch ? 84f : 64f));

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.HealthSectionLabel), _headerStyle);
            Readout(cursor, Localization.Key.DebugFault,
                metrics.Fault.HasFault ? metrics.Fault.Code.ToString() : Localization.Get(Localization.Key.DebugNone));
            // The conservation ledger's answer. It gated the milestone and was
            // computed on every tick, but the only way to read it was a debugger.
            Readout(cursor, Localization.Key.DebugVolumeError, (metrics.VolumeError * 100f).ToString("0.000") + " %");

            cursor.Space(6f);
            GUI.Label(cursor.Tight(HeaderRow), Localization.Get(Localization.Key.DeviceSectionLabel), _headerStyle);
            var safe = Screen.safeArea;
            Readout(cursor, Localization.Key.DebugScreen, Screen.width + " x " + Screen.height);
            Readout(cursor, Localization.Key.DebugSafeArea,
                safe.x.ToString("0") + ", " + safe.y.ToString("0") + ", " +
                safe.width.ToString("0") + " x " + safe.height.ToString("0"));
            Readout(cursor, Localization.Key.DebugScale,
                Screen.dpi.ToString("0") + " dpi / " + UiScale.ToString("0.00") + "x");

            if (Press(cursor.Row(Tap), Localization.Get(Localization.Key.ButtonCopyDiagnostics)))
            {
                GUIUtility.systemCopyBuffer = Describe(controller);
                Notify(Localization.Get(Localization.Key.DiagnosticsCopied));
            }
        }

        private static void Readout(Flow cursor, Localization.Key key, string value)
        {
            var row = cursor.Tight(Touch ? 26f : 22f);
            GUI.Label(new Rect(row.x, row.y, row.width * 0.55f, row.height), Localization.Get(key), _labelStyle);
            GUI.Label(new Rect(row.x + row.width * 0.55f, row.y, row.width * 0.45f, row.height), value, _valueStyle);
        }

        // A number that reads 8 ms is not the same as a number that averaged 8
        // and spiked to 40 twice a second, and the spike is what a rider feels.
        private static void DrawFrameGraph(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, _chipStyle);
            var peak = 16.7f;
            for (var i = 0; i < _frameTrace.Length; i++)
            {
                peak = Mathf.Max(peak, _frameTrace[i]);
            }

            var inner = new Rect(rect.x + 6f, rect.y + 6f, rect.width - 12f, rect.height - 12f);
            var barWidth = inner.width / _frameTrace.Length;
            var previous = GUI.color;
            for (var i = 0; i < _frameTrace.Length; i++)
            {
                var sample = _frameTrace[(_frameTraceHead + i) % _frameTrace.Length];
                if (sample <= 0f)
                {
                    continue;
                }

                var height = Mathf.Clamp01(sample / peak) * inner.height;
                GUI.color = sample > 33.4f
                    ? new Color(1f, 0.35f, 0.25f, 0.9f)
                    : sample > 16.7f
                        ? new Color(1f, 0.8f, 0.25f, 0.9f)
                        : new Color(0.3f, 0.9f, 0.7f, 0.9f);
                GUI.DrawTexture(
                    new Rect(inner.x + barWidth * i, inner.yMax - height, Mathf.Max(1f, barWidth - 1f), height),
                    Texture2D.whiteTexture);
            }

            GUI.color = previous;
            GUI.Label(new Rect(inner.x, inner.y, inner.width, 20f),
                Localization.Format(Localization.Key.DebugGraphPeak, peak.ToString("0.0")), _valueStyle);
        }

        // ASCII only and one fact per line: this leaves the device through a
        // clipboard and lands in a bug report, so it has to survive both.
        private static string Describe(WaveLabController controller)
        {
            var metrics = controller.Metrics;
            var rig = controller.CameraRig;
            var builder = new StringBuilder();
            builder.Append("GnarShredder Wave Lab diagnostics\n");
            builder.Append("device: ").Append(SystemInfo.deviceModel).Append('\n');
            builder.Append("os: ").Append(SystemInfo.operatingSystem).Append('\n');
            builder.Append("gpu: ").Append(SystemInfo.graphicsDeviceName).Append('\n');
            builder.Append("screen: ").Append(Screen.width).Append('x').Append(Screen.height)
                .Append(" dpi ").Append(Screen.dpi.ToString("0")).Append('\n');
            var safe = Screen.safeArea;
            builder.Append("safe: ").Append(safe.x.ToString("0")).Append(',').Append(safe.y.ToString("0"))
                .Append(' ').Append(safe.width.ToString("0")).Append('x').Append(safe.height.ToString("0")).Append('\n');
            builder.Append("preset: ").Append(controller.Preset).Append('\n');
            builder.Append("view: ").Append(rig == null ? "none" : rig.View.ToString()).Append('\n');
            builder.Append("swell: ").Append(controller.SwellHeight.ToString("0.00")).Append(" m / ")
                .Append(controller.SwellPeriod.ToString("0.0")).Append(" s / ")
                .Append(controller.DirectionDegrees.ToString("0")).Append(" deg\n");
            builder.Append("tide: ").Append(controller.Tide.ToString("0.00")).Append(" m\n");
            builder.Append("group: ").Append(controller.GroupInterval.ToString("0.0")).Append(" s\n");
            builder.Append("speed: ").Append(controller.Speed.ToString("0.00")).Append("x paused ")
                .Append(controller.IsPaused).Append('\n');
            if (metrics != null)
            {
                builder.Append("tick: ").Append(metrics.PublicTick).Append(" substeps ").Append(metrics.SubstepCount)
                    .Append(" ticks/frame ").Append(metrics.TicksThisFrame).Append('\n');
                builder.Append("remainder: ").Append(metrics.ClockRemainder.ToString("0.000")).Append('\n');
                builder.Append("solver ms: ").Append(metrics.SmoothedFrameTimeMilliseconds.ToString("0.00"))
                    .Append(" frame ms ").Append(metrics.SmoothedDisplayMilliseconds.ToString("0.00")).Append('\n');
                builder.Append("volume error: ").Append((metrics.VolumeError * 100f).ToString("0.000")).Append(" %\n");
                builder.Append("fault: ").Append(metrics.Fault.HasFault ? metrics.Fault.Code.ToString() : "none").Append('\n');
            }

            builder.Append('\n').Append(ControlTuning.Describe());
            return builder.ToString();
        }

        // ---------------------------------------------------------- tuning tab

        // Every dial the board and rider answer input with, on live sliders.
        // It writes straight into ControlTuning while the wave is running, and
        // Copy is the half that makes it a workflow rather than a toy — a tuned
        // feel is only worth having if the numbers can leave the phone.
        private void DrawTuningTab(Rect viewport)
        {
            var footer = new Rect(viewport.x, viewport.yMax - Tap, viewport.width, Tap);
            var changed = ControlTuning.ChangedCount;
            if (Press(Cell(footer, 0, 2), Localization.Get(Localization.Key.ButtonTuningReset)))
            {
                ControlTuning.ResetToDefaults();
                ControlTuning.Forget();
                Notify(Localization.Get(Localization.Key.TuningStock));
            }
            if (Press(Cell(footer, 1, 2), Localization.Get(Localization.Key.ButtonTuningCopy)))
            {
                GUIUtility.systemCopyBuffer = ControlTuning.Describe();
                Notify(Localization.Format(Localization.Key.TuningCopied, changed == 1 ? "1 dial" : changed + " dials"));
            }

            var status = new Rect(viewport.x, footer.y - 24f, viewport.width, 22f);
            GUI.Label(status,
                changed > 0
                    ? Localization.Format(Localization.Key.TuningChanged, changed == 1 ? "1 dial" : changed + " dials")
                    : Localization.Get(Localization.Key.TuningStock),
                _valueStyle);

            var groups = ControlTuning.Groups;
            var chipHeight = Touch ? 44f : 34f;
            var perRow = Mathf.Max(1, Mathf.FloorToInt(viewport.width / 130f));
            var chipRows = Mathf.CeilToInt((groups.Count + 1f) / perRow);
            var filter = new Rect(viewport.x, viewport.y, viewport.width, chipRows * (chipHeight + Gap));
            DrawGroupChips(filter, groups, perRow, chipHeight);

            var body = new Rect(viewport.x, filter.yMax, viewport.width,
                Mathf.Max(1f, status.y - 8f - filter.yMax));
            var index = (int)Tab.Tuning;
            var width = body.width - 22f;
            var height = Mathf.Max(_contentHeight[index], body.height);
            DragScroll(Event.current, body, ref _scroll[index], height);
            _scroll[index] = GUI.BeginScrollView(body, _scroll[index], new Rect(0f, 0f, width, height));

            var cursor = new Flow { Y = 0f, Width = width };
            var group = string.Empty;
            foreach (var dial in ControlTuning.Dials)
            {
                if (_tuningGroup.Length > 0 && dial.Group != _tuningGroup)
                {
                    continue;
                }

                if (dial.Group != group)
                {
                    group = dial.Group;
                    GUI.Label(cursor.Tight(HeaderRow), group.ToUpperInvariant(), _headerStyle);
                }

                DrawDial(cursor, dial);
            }

            _contentHeight[index] = cursor.Y;
            GUI.EndScrollView();
        }

        private static void DrawGroupChips(Rect area, IReadOnlyList<string> groups, int perRow, float chipHeight)
        {
            for (var i = 0; i <= groups.Count; i++)
            {
                var rowIndex = i / perRow;
                var columnIndex = i % perRow;
                var row = new Rect(area.x, area.y + rowIndex * (chipHeight + Gap), area.width, chipHeight);
                var cell = Cell(row, columnIndex, perRow);
                var name = i == 0 ? Localization.Get(Localization.Key.TuningAllGroups) : groups[i - 1];
                var value = i == 0 ? string.Empty : groups[i - 1];
                if (Press(cell, name, _tuningGroup == value))
                {
                    _tuningGroup = value;
                    _scroll[(int)Tab.Tuning] = Vector2.zero;
                    _contentHeight[(int)Tab.Tuning] = 0f;
                }
            }
        }

        // A dial that has been moved gets its own Reset. Reaching a single
        // changed value used to mean resetting all forty-four and starting over.
        private static void DrawDial(Flow cursor, ControlTuning.Dial dial)
        {
            var value = dial.Get();
            var isDefault = dial.IsDefault;
            var label = cursor.Tight(22f);
            var resetWidth = isDefault ? 0f : 76f;
            GUI.Label(new Rect(label.x, label.y, label.width - resetWidth, label.height),
                dial.Label + "  " + value.ToString(dial.Format), isDefault ? _labelStyle : _valueStyle);
            if (!isDefault && GUI.Button(new Rect(label.xMax - resetWidth, label.y - 2f, resetWidth, 26f),
                    Localization.Get(Localization.Key.ButtonDialReset), _buttonStyle))
            {
                dial.Set(dial.Default);
            }

            var sliderHeight = Touch ? 44f : 22f;
            var slider = new Rect(0f, cursor.Y + 2f, cursor.Width, sliderHeight);
            SliderTrack(slider, value, dial.Minimum, dial.Maximum, dial.Set);

            cursor.Space(DialRow - 22f);
        }

        // -------------------------------------------------------------- shared

        private static void Slider(
            Flow cursor, Localization.Key labelKey, float value, float minimum, float maximum,
            System.Action<float> setter, string format)
        {
            SliderRaw(cursor, Localization.Format(labelKey, value.ToString(format)), value, minimum, maximum, setter);
        }

        private static void SliderRaw(
            Flow cursor, string label, float value, float minimum, float maximum, System.Action<float> setter)
        {
            GUI.Label(cursor.Tight(22f), label, _labelStyle);
            var sliderHeight = Touch ? 40f : 22f;
            SliderTrack(new Rect(0f, cursor.Y + 2f, cursor.Width, sliderHeight),
                value, minimum, maximum, setter);

            cursor.Space(DialRow - 22f);
        }

        /// <summary>
        /// Draws one slider and arms the scroll-revert on the press. The rect and
        /// the event share the scroll view's local space, so the hit test here is
        /// the same one IMGUI is about to make inside the slider.
        /// </summary>
        private static void SliderTrack(
            Rect track, float value, float minimum, float maximum, System.Action<float> setter)
        {
            var e = Event.current;
            if (e != null && e.type == EventType.MouseDown && track.Contains(e.mousePosition))
            {
                ArmDialRevert(value, setter);
            }

            var next = GUI.HorizontalSlider(track, value, minimum, maximum, _sliderStyle, _sliderThumbStyle);
            if (Mathf.Abs(next - value) > 0.0001f)
            {
                setter(next);
            }
        }

        private static void DrawPreset(WaveLabController controller, Rect rect, BathymetryPresetKind value, Localization.Key labelKey)
        {
            if (Press(rect, Localization.Get(labelKey), controller.Preset == value))
            {
                controller.SetPreset(value);
            }
        }

        private static void Notify(string text)
        {
            _notice = text;
            // Unscaled: the sim can be paused while tuning, and a notice that
            // never expires because time is stopped is a notice that lies.
            _noticeUntil = Time.unscaledTime + 3f;
        }

        // ---------------------------------------------------------- edit mode

        private static ReplayExporter _hookedExporter;

        /// <summary>The edit bar sits along the bottom of the safe area: two
        /// rows, scrubber over transport. The dock lives at the top so the
        /// paddle band stays free; in edit mode there is no paddling, and the
        /// thumb is already at the bottom of the phone.</summary>
        private static Rect EditBar()
        {
            var scale = UiScale;
            var safe = Screen.safeArea;
            var height = Tap * 2f + Gap * 3f;
            var width = Mathf.Min(safe.width / scale - Gap * 2f, 900f);
            var x = (safe.x + safe.width * 0.5f) / scale - width * 0.5f;
            var bottom = (Screen.height - safe.yMin) / scale - Gap;
            return new Rect(x, bottom - height, width, height);
        }

        private void DrawEditMode(WaveLabController controller, RideSessionManager session)
        {
            var exporter = session.Exporter;
            if (exporter.IsRunning && exporter.ExportTexture != null)
            {
                // The camera is rendering to the export target, not the
                // screen; show the user the frame being written.
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), exporter.ExportTexture, ScaleMode.ScaleToFit, false);
            }

            var previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * UiScale);

            var bar = EditBar();
            GUI.Box(bar, GUIContent.none, _panelStyle);
            var row1 = new Rect(bar.x + Gap, bar.y + Gap, bar.width - Gap * 2f, Tap);
            var row2 = new Rect(row1.x, row1.yMax + Gap, row1.width, Tap);

            if (exporter.IsRunning)
            {
                DrawExportProgress(session, row1, row2);
            }
            else
            {
                DrawScrubber(controller, session, row1);
                DrawEditControls(session, row2);
            }

            if (Time.unscaledTime < _noticeUntil && _notice.Length > 0)
            {
                GUI.Label(new Rect(bar.x, bar.y - 26f, bar.width, 22f), _notice, _valueStyle);
            }
            else if (controller.ReplayCatchingUp)
            {
                GUI.Label(new Rect(bar.x, bar.y - 26f, bar.width, 22f), Localization.Get(Localization.Key.Rewinding), _valueStyle);
            }

            GUI.matrix = previousMatrix;
        }

        private static void DrawScrubber(WaveLabController controller, RideSessionManager session, Rect row)
        {
            var director = session.Director;
            var player = session.Player;
            var track = new Rect(row.x + 10f, row.y, row.width - 20f, row.height);

            // The kept span, drawn under the slider so the thumb reads
            // against it; a cut is a tick mark.
            var span = new Rect(
                track.x + track.width * director.TrimIn,
                track.y + track.height * 0.38f,
                track.width * (director.TrimOut - director.TrimIn),
                track.height * 0.24f);
            GUI.Box(span, GUIContent.none, _activeStyle);
            for (var i = 0; i < director.Cuts.Count; i++)
            {
                var x = track.x + track.width * director.Cuts[i].NormalizedTime;
                GUI.Box(new Rect(x - 2f, track.y + 4f, 4f, track.height - 8f), GUIContent.none, _chipStyle);
            }

            var value = player.NormalizedProgress;
            var next = GUI.HorizontalSlider(track, value, 0f, 1f, _sliderStyle, _sliderThumbStyle);
            if (Mathf.Abs(next - value) > 0.0005f)
            {
                session.Seek(next);
            }
        }

        private static void DrawEditControls(RideSessionManager session, Rect row)
        {
            var director = session.Director;
            var player = session.Player;
            var hasCuts = director.Cuts.Count > 0;
            var count = hasCuts ? 8 : 7;
            var index = 0;

            if (Press(Cell(row, index++, count), Localization.Get(Localization.Key.EditDone)))
            {
                session.ExitEdit();
                return;
            }

            var playIcon = player.IsPlaying ? Localization.Key.EditPause : Localization.Key.EditPlay;
            if (Press(Cell(row, index++, count), Localization.Get(playIcon)))
            {
                session.TogglePlay();
            }

            if (Press(Cell(row, index++, count), Localization.Get(Localization.Key.EditHalfSpeed), session.HalfSpeed))
            {
                session.SetHalfSpeed(!session.HalfSpeed);
            }

            if (Press(Cell(row, index++, count), Localization.Get(Localization.Key.EditIn)))
            {
                session.MarkIn();
            }

            if (Press(Cell(row, index++, count), Localization.Get(Localization.Key.EditOut)))
            {
                session.MarkOut();
            }

            var camCell = Cell(row, index++, count);
            var camName = Localization.GetViewName(session.CurrentCamera);
            var camLabel = camCell.width > 120f ? Localization.Format(Localization.Key.EditCamera, camName) : camName;
            if (Press(camCell, camLabel))
            {
                session.CutToNextCamera();
            }

            if (hasCuts && Press(Cell(row, index++, count), Localization.Get(Localization.Key.EditClearCuts)))
            {
                session.ClearCuts();
            }

            if (Press(Cell(row, index, count), Localization.Get(Localization.Key.EditExport), true))
            {
                session.Export();
            }
        }

        private static void DrawExportProgress(RideSessionManager session, Rect row1, Rect row2)
        {
            var exporter = session.Exporter;
            var track = new Rect(row1.x + 10f, row1.y + row1.height * 0.3f, row1.width - 20f, row1.height * 0.4f);
            GUI.Box(track, GUIContent.none, _chipStyle);
            GUI.Box(new Rect(track.x, track.y, track.width * Mathf.Clamp01(exporter.Progress), track.height), GUIContent.none, _activeStyle);
            GUI.Label(new Rect(row1.x, row1.y - 4f, row1.width, 22f),
                Localization.Format(Localization.Key.ExportProgress, exporter.Stage, Mathf.RoundToInt(exporter.Progress * 100f)),
                _valueStyle);

            if (Press(Cell(row2, 1, 3), Localization.Get(Localization.Key.EditCancel)))
            {
                exporter.Cancel();
            }
        }

        // ------------------------------------------------------------- overlay

        /// <summary>What stays on screen when the sheet is shut: the surf hint,
        /// the stand cue, the balance bar and the debugging bracket.</summary>
        private void DrawOverlay(WaveLabController controller)
        {
            var surferInput = controller.Surfer == null ? null : controller.Surfer.GetComponent<SurferInput>();
            if (controller.SurferEnabled)
            {
                var band = surferInput != null ? surferInput.ControlBandHeight : 0f;
                var hintY = WaveLabPlatform.HasTouch
                    ? Screen.height - Screen.safeArea.yMin - band - 28f
                    : Screen.height - 34f;

                DrawSpeedChip(controller);
                DrawGoalTargetChrome(controller);
                DrawCoachMarks(surferInput, hintY);

                DrawStandCue(controller, hintY);
                DrawBalance(controller, hintY);
                DrawTiltLevel(controller, surferInput, hintY);
                DrawKeyReadout(surferInput, hintY);
                DrawTiltProbe(surferInput, hintY);
            }

            DrawSurferMarker(controller);
        }

        private void DrawSpeedChip(WaveLabController controller)
        {
            if (controller.Surfer == null)
            {
                return;
            }

            var scale = Screen.dpi > 1f ? Screen.dpi / 160f : 1f;
            var safeTop = Screen.height - Screen.safeArea.yMax;
            var safeLeft = Screen.safeArea.xMin;
            var chipWidth = 120f * scale;
            var chipHeight = 32f * scale;
            var chipRect = new Rect(safeLeft + 12f * scale, safeTop + 12f * scale, chipWidth, chipHeight);

            GUI.Box(chipRect, GUIContent.none, _chipStyle);

            var speed = controller.Surfer.Speed;
            var style = new GUIStyle(_valueStyle)
            {
                fontSize = Mathf.RoundToInt(Mathf.Max(13f, 14f * scale)),
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            GUI.Label(chipRect, $"SPEED  {speed:0.0} m/s", style);
        }

        private void DrawGoalTargetChrome(WaveLabController controller)
        {
            if (controller.Surfer == null)
            {
                return;
            }

            var scale = Screen.dpi > 1f ? Screen.dpi / 160f : 1f;
            var safeTop = Screen.height - Screen.safeArea.yMax;
            var width = Mathf.Min(270f * scale, Screen.width * 0.44f);
            var height = 34f * scale;
            var rect = new Rect((Screen.width - width) * 0.5f, safeTop + 12f * scale, width, height);

            GUI.Box(rect, GUIContent.none, _chipStyle);

            var rider = controller.Rider;
            var speed = controller.Surfer.Speed;
            var popUpSpeed = RiderPoseSolver.PopUpSpeed;

            string goalText;
            Color goalColor;
            float progress = 0f;

            if (rider != null && StickRider.StandsOnTheBoard(rider.Pose))
            {
                goalText = "RIDING WAVE";
                goalColor = new Color(0.3f, 1f, 0.7f, 1f);
                progress = 1f;
            }
            else if (rider != null && rider.RideReady)
            {
                goalText = WaveLabPlatform.HasKeyboard ? "READY TO STAND  [SPACE]" : "▲  SWIPE UP TO STAND";
                goalColor = new Color(0.2f, 1f, 0.65f, 1f);
                progress = 1f;
            }
            else
            {
                SurferRig.SpawnPose(controller.Preset, controller.Grid, out var spawnPos, out _);
                var shorewardDelta = controller.Surfer.transform.position.z - spawnPos.z;
                if (shorewardDelta > 4f)
                {
                    var dist = Mathf.RoundToInt(shorewardDelta);
                    goalText = $"PADDLE OUT  ·  {dist}m TO LINEUP";
                    goalColor = new Color(0.55f, 0.85f, 1f, 1f);
                    progress = Mathf.Clamp01(1f - shorewardDelta / 45f);
                }
                else
                {
                    goalText = $"CATCH WAVE  ·  {speed:0.0} / {popUpSpeed:0.0} m/s";
                    goalColor = speed >= popUpSpeed * 0.8f
                        ? new Color(0.3f, 0.95f, 0.8f, 1f)
                        : new Color(0.8f, 0.92f, 1f, 0.95f);
                    progress = Mathf.Clamp01(speed / popUpSpeed);
                }
            }

            var textStyle = new GUIStyle(_valueStyle)
            {
                fontSize = Mathf.RoundToInt(Mathf.Max(12f, 13f * scale)),
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                normal = { textColor = goalColor }
            };

            var textRect = new Rect(rect.x + 6f, rect.y + 2f, rect.width - 12f, rect.height - 9f);
            GUI.Label(textRect, goalText, textStyle);

            var barHeight = Mathf.Max(2f, 3f * scale);
            var barBackground = new Rect(rect.x + 8f, rect.yMax - barHeight - 3f, rect.width - 16f, barHeight);
            var previousColor = GUI.color;
            GUI.color = new Color(0.1f, 0.2f, 0.3f, 0.6f);
            GUI.DrawTexture(barBackground, Texture2D.whiteTexture);
            GUI.color = goalColor;
            GUI.DrawTexture(new Rect(barBackground.x, barBackground.y, barBackground.width * progress, barHeight), Texture2D.whiteTexture);
            GUI.color = previousColor;
        }

        private void DrawCoachMarks(SurferInput surferInput, float hintY)
        {
            if (_coachMarksDismissed || PlayerPrefs.GetInt(PrefsCoachMarksDismissed, 0) == 1)
            {
                return;
            }

            _coachMarksTimer += Time.deltaTime;
            if (_coachMarksTimer > 10f || (surferInput != null && surferInput.GetComponent<SurfboardBody>() != null && surferInput.GetComponent<SurfboardBody>().Speed > 1.2f))
            {
                DismissCoachMarks();
                return;
            }

            var scale = Screen.dpi > 1f ? Screen.dpi / 160f : 1f;
            var text = WaveLabPlatform.HasKeyboard
                ? "W/↑ paddle & glide   ·   A/D carve   ·   S/↓ brake   ·   Space stand"
                : "Alternate thumbs to paddle   ·   Hold one to carve   ·   Swipe UP to stand";

            var cardWidth = Mathf.Min(Screen.width - 24f, 520f * scale);
            var cardHeight = 34f * scale;
            var cardRect = new Rect((Screen.width - cardWidth) * 0.5f, hintY - 6f, cardWidth, cardHeight);

            GUI.Box(cardRect, GUIContent.none, _chipStyle);

            var labelRect = new Rect(cardRect.x + 10f, cardRect.y, cardRect.width - 36f * scale, cardRect.height);
            var style = new GUIStyle(_labelStyle)
            {
                fontSize = Mathf.RoundToInt(Mathf.Max(11f, 13f * scale)),
                alignment = TextAnchor.MiddleLeft
            };
            GUI.Label(labelRect, text, style);

            var closeRect = new Rect(cardRect.xMax - 28f * scale, cardRect.y + 4f, 22f * scale, cardRect.height - 8f);
            if (GUI.Button(closeRect, "✕", _buttonStyle))
            {
                DismissCoachMarks();
            }
        }

        private static void DismissCoachMarks()
        {
            _coachMarksDismissed = true;
            PlayerPrefs.SetInt(PrefsCoachMarksDismissed, 1);
            PlayerPrefs.Save();
        }

        // "There is no surfer" has been reported on phones whose log swore the
        // rider was in frame and unoccluded. The bracket sits on the screen
        // pixel the camera maps the rider to, so a bare bracket says "drawn
        // nowhere" and a bracket behind a control says "drawn under the pads".
        // Deliberately hollow: a filled box would hide the very thing it marks.
        private void DrawSurferMarker(WaveLabController controller)
        {
            if (!_surferMarker || controller.Surfer == null || !controller.TryGetSurferViewport(out var viewport))
            {
                return;
            }

            var riderRenderer = controller.Rider == null ? null : controller.Rider.GetComponentInChildren<MeshRenderer>();
            var shader = WaveLabController.DescribeShader(riderRenderer);
            var scale = Screen.dpi > 1f ? Screen.dpi / 160f : 1f;
            var previous = GUI.color;
            GUI.color = new Color(1f, 0.9f, 0.2f, 0.9f);

            if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
            {
                GUI.Label(
                    new Rect(12f, Screen.height * 0.5f, Screen.width - 24f, 26f),
                    $"SURFER OFF SCREEN view=({viewport.x:0.00}, {viewport.y:0.00}, {viewport.z:0.0} m) {shader}",
                    _labelStyle);
                GUI.color = previous;
                return;
            }

            var centreX = viewport.x * Screen.width;
            var centreY = (1f - viewport.y) * Screen.height;
            var half = 36f * scale;
            var thickness = Mathf.Max(2f, 2f * scale);
            var texture = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(centreX - half, centreY - half, half * 2f, thickness), texture);
            GUI.DrawTexture(new Rect(centreX - half, centreY + half - thickness, half * 2f, thickness), texture);
            GUI.DrawTexture(new Rect(centreX - half, centreY - half, thickness, half * 2f), texture);
            GUI.DrawTexture(new Rect(centreX + half - thickness, centreY - half, thickness, half * 2f), texture);
            GUI.Label(
                new Rect(centreX - 220f * scale, centreY - half - 28f * scale, 440f * scale, 26f * scale),
                $"SURFER {viewport.z:0.0} m · {shader}",
                _labelStyle);
            GUI.color = previous;
        }

        // Composure is the only thing between a bad line and swimming, and an
        // invisible meter reads as the game deciding at random. The bar appears
        // the moment it starts to drain and disappears once it is full again,
        // so a clean ride costs no screen.
        private void DrawBalance(WaveLabController controller, float hintY)
        {
            var rider = controller.Rider;
            if (rider == null || rider.Balance >= 1f && !rider.Wiped)
            {
                return;
            }

            var scale = Screen.dpi > 1f ? Screen.dpi / 160f : 1f;
            var height = Mathf.Max(6f, 6f * scale);
            var bar = new Rect(12f, hintY - 26f - height, Mathf.Min(220f * scale, Screen.width - 24f), height);
            var previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = Color.Lerp(
                new Color(1f, 0.18f, 0.12f, 0.95f), new Color(0.2f, 1f, 0.62f, 0.9f), rider.Balance);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * rider.Balance, bar.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        // "Tilt does nothing" and "tilt is way too much" are the same report
        // from outside the code: the input is invisible, so the only thing the
        // player can do is guess at their wrist. This is the instrument for it.
        // The bubble is the filtered shift the board is actually being handed,
        // the cross is level, and the frame is full deflection — inside the
        // dead zone the bubble simply sits on the cross, because that is
        // exactly what the board is getting. Standing only: tilt does not
        // reach the board while the rider is prone, and a live needle on an
        // input nothing is reading is worse than no needle.
        // Keyboard on the Mac build is the iOS build's keyboard: UIKeyCommands
        // with no key-up, a 0.5 s fake release and repeats only on the most
        // recent key. Whether a given key gets through at all has never been
        // observed, only inferred from the key table UIKit registers — so the
        // live set is printed above the hint line. Nothing lights = the keys
        // are not reaching the game; one lights at a time = the platform
        // cannot hold two.
        private void DrawKeyReadout(SurferInput surferInput, float hintY)
        {
            if (surferInput == null || !WaveLabPlatform.HasKeyboard)
            {
                return;
            }

            GUI.Label(
                new Rect(12f, hintY - 20f, Screen.width - 24f, 20f),
                "keys  " + surferInput.KeyReadout,
                _labelStyle);
        }

        // Tilt Test prints the whole chain on one line: what the accelerometer
        // says, what was stored as level, and what came out the far end. A
        // number that never moves and a number that moves the wrong way are
        // different defects and the bubble alone cannot tell them apart.
        private void DrawTiltProbe(SurferInput surferInput, float hintY)
        {
            if (surferInput == null)
            {
                return;
            }

            surferInput.TiltTest = _tiltTest;
            if (!_tiltTest)
            {
                return;
            }

            GUI.Label(
                new Rect(12f, hintY - 40f, Screen.width - 24f, 20f),
                "tilt  " + surferInput.TiltReadout,
                _labelStyle);
        }

        private void DrawTiltLevel(WaveLabController controller, SurferInput surferInput, float hintY)
        {
            if (!_tiltLevel || surferInput == null || !surferInput.TiltEnabled)
            {
                return;
            }

            // Tilt steers from the moment the rider is on the board, so the
            // level shows then too; only a wipeout takes it away.
            var rider = controller.Rider;
            if (!_tiltTest && (rider == null || rider.Wiped))
            {
                return;
            }

            var shift = surferInput.Tilt.FilteredShift;
            var scale = Screen.dpi > 1f ? Screen.dpi / 160f : 1f;
            var size = Mathf.Min(96f * scale, Screen.width * 0.3f);
            var rightInset = Mathf.Max(12f, Screen.width - Screen.safeArea.xMax + 12f);
            // The readout sits under the box and its height is DPI scaled, so the gap
            // above the hint line has to scale with it or the label lands on the hint.
            var readoutHeight = 22f * scale;
            var box = new Rect(
                Screen.width - rightInset - size, hintY - 10f - readoutHeight - size, size, size);

            var previous = GUI.color;
            var texture = Texture2D.whiteTexture;
            var thickness = Mathf.Max(1f, scale);

            GUI.color = new Color(0f, 0f, 0f, 0.4f);
            GUI.DrawTexture(box, texture);

            GUI.color = new Color(1f, 1f, 1f, 0.35f);
            StrokeRect(box, thickness);
            var midX = box.x + box.width * 0.5f;
            var midY = box.y + box.height * 0.5f;
            var arm = box.width * 0.16f;
            GUI.DrawTexture(new Rect(midX - arm, midY - thickness * 0.5f, arm * 2f, thickness), texture);
            GUI.DrawTexture(new Rect(midX - thickness * 0.5f, midY - arm, thickness, arm * 2f), texture);

            // Positive shift.y is weight toward the nose, which on screen is up.
            var bubble = Mathf.Max(7f, 7f * scale);
            var half = box.width * 0.5f - bubble;
            var lean = Mathf.Clamp01(Mathf.Max(Mathf.Abs(shift.x), Mathf.Abs(shift.y)));
            GUI.color = Color.Lerp(
                new Color(0.2f, 1f, 0.62f, 0.95f), new Color(1f, 0.5f, 0.1f, 0.95f), lean);
            GUI.DrawTexture(
                new Rect(
                    midX + Mathf.Clamp(shift.x, -1f, 1f) * half - bubble,
                    midY - Mathf.Clamp(shift.y, -1f, 1f) * half - bubble,
                    bubble * 2f,
                    bubble * 2f),
                texture);

            GUI.color = previous;
            GUI.Label(
                new Rect(box.x - 60f * scale, box.yMax + 2f, box.width + 60f * scale, readoutHeight),
                Localization.Format(
                    Localization.Key.TiltLevelReadout,
                    shift.x.ToString("+0.00;-0.00; 0.00"),
                    shift.y.ToString("+0.00;-0.00; 0.00"),
                    // How much gravity the hold angle leaves lying in the plane of the glass.
                    // A low number means a flat hold, and a flat hold has little left to spend
                    // on a lean no matter how far the device is rolled.
                    surferInput != null ? surferInput.Tilt.RestingGain.ToString("0.00") : "--"),
                _labelStyle);
        }

        private static void StrokeRect(Rect rect, float thickness)
        {
            var texture = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), texture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), texture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), texture);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), texture);
        }

        // The pop-up gesture is required to leave the deck, but it is not
        // sufficient: the pose solver still wants a wave under the board and
        // riding speed on top of it, so on flat water a perfect swipe does
        // nothing and the player has no way to tell that from a control that is
        // broken. This is the difference — it appears exactly when the swipe
        // would be accepted, and only while the rider is still down.
        private void DrawStandCue(WaveLabController controller, float hintY)
        {
            var rider = controller.Rider;
            if (rider == null || !rider.RideReady ||
                rider.Pose != RiderPose.Prone && rider.Pose != RiderPose.Sitting)
            {
                return;
            }

            GUI.Label(
                new Rect(12f, hintY - 30f, Screen.width - 24f, 26f),
                Localization.Get(Localization.Key.StandCue),
                _labelStyle);
        }

        // Chase is entered by turning the surfer on, not by cycling. Kept for
        // the keyboard shortcut and for callers outside the HUD; the View tab
        // selects a mode outright rather than walking this chain.
        public static WaveLabCamera.ViewMode NextView(WaveLabCamera.ViewMode mode) => mode switch
        {
            WaveLabCamera.ViewMode.FollowCrest => WaveLabCamera.ViewMode.Behind,
            WaveLabCamera.ViewMode.Behind => WaveLabCamera.ViewMode.Shoulder,
            WaveLabCamera.ViewMode.Shoulder => WaveLabCamera.ViewMode.TailCam,
            WaveLabCamera.ViewMode.TailCam => WaveLabCamera.ViewMode.NoseCam,
            WaveLabCamera.ViewMode.NoseCam => WaveLabCamera.ViewMode.Wide,
            WaveLabCamera.ViewMode.Wide => WaveLabCamera.ViewMode.Chase,
            WaveLabCamera.ViewMode.Chase => WaveLabCamera.ViewMode.Overview,
            WaveLabCamera.ViewMode.Overview => WaveLabCamera.ViewMode.Shoreline,
            WaveLabCamera.ViewMode.Shoreline => WaveLabCamera.ViewMode.Side,
            WaveLabCamera.ViewMode.Side => WaveLabCamera.ViewMode.Overhead,
            WaveLabCamera.ViewMode.Overhead => WaveLabCamera.ViewMode.FollowCrest,
            _ => WaveLabCamera.ViewMode.FollowCrest
        };

        // -------------------------------------------------------------- styles

        private void EnsureStyles()
        {
            if (_panelStyle != null)
            {
                return;
            }

            var isTouch = WaveLabPlatform.HasTouch;
            var thumbSize = isTouch ? 44f : 24f;
            var trackHeight = isTouch ? 12f : 6f;

            _panelStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = MakeTexture(new Color(0.015f, 0.045f, 0.07f, 0.94f)) },
                padding = new RectOffset(14, 14, 14, 14)
            };
            _chipStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = MakeTexture(new Color(0.02f, 0.06f, 0.1f, 0.88f)) },
                padding = new RectOffset(8, 8, 6, 6)
            };
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = isTouch ? 18 : 17,
                fixedHeight = 0f,
                wordWrap = true
            };
            // Selection has to be visible without reading the label: on the View
            // and Tuning tabs the whole point is knowing which of nine things
            // you are on.
            _activeStyle = new GUIStyle(_buttonStyle)
            {
                normal = { background = MakeTexture(new Color(0.1f, 0.42f, 0.62f, 0.98f)), textColor = Color.white },
                hover = { background = MakeTexture(new Color(0.13f, 0.5f, 0.72f, 0.98f)), textColor = Color.white },
                active = { background = MakeTexture(new Color(0.16f, 0.58f, 0.82f, 0.98f)), textColor = Color.white },
                fontStyle = FontStyle.Bold
            };
            // Borderless and feathered: a zero border stops IMGUI nine-slicing
            // the skin's framed background in, and the fade texture carries the
            // fill out to nothing at the rim, so the dock reads as a lit patch
            // of water rather than a control panel bolted over the wave.
            var dockFill = MakeFadeTexture(64, new Color(0.05f, 0.16f, 0.24f, 0.72f));
            var dockLit = MakeFadeTexture(64, new Color(0.1f, 0.42f, 0.62f, 0.85f));
            _dockStyle = new GUIStyle(_buttonStyle)
            {
                border = new RectOffset(0, 0, 0, 0),
                normal = { background = dockFill, textColor = new Color(0.85f, 0.95f, 1f, 0.95f) },
                hover = { background = dockLit, textColor = Color.white },
                active = { background = dockLit, textColor = Color.white },
                focused = { background = dockFill, textColor = new Color(0.85f, 0.95f, 1f, 0.95f) }
            };
            _dockActiveStyle = new GUIStyle(_dockStyle)
            {
                normal = { background = dockLit, textColor = Color.white },
                hover = { background = dockLit, textColor = Color.white },
                active = { background = dockLit, textColor = Color.white },
                fontStyle = FontStyle.Bold
            };

            var dockSecondaryFill = MakeFadeTexture(64, new Color(0.03f, 0.10f, 0.16f, 0.58f));
            var dockSecondaryLit = MakeFadeTexture(64, new Color(0.06f, 0.18f, 0.28f, 0.75f));
            _dockSecondaryStyle = new GUIStyle(_dockStyle)
            {
                normal = { background = dockSecondaryFill, textColor = new Color(0.72f, 0.84f, 0.92f, 0.85f) },
                hover = { background = dockSecondaryLit, textColor = Color.white },
                active = { background = dockSecondaryLit, textColor = Color.white },
                fontStyle = FontStyle.Normal
            };

            var dockPrimaryFill = MakeFadeTexture(64, new Color(0.12f, 0.48f, 0.75f, 0.92f));
            var dockPrimaryLit = MakeFadeTexture(64, new Color(0.18f, 0.60f, 0.88f, 0.98f));
            _dockPrimaryStyle = new GUIStyle(_dockStyle)
            {
                normal = { background = dockPrimaryFill, textColor = Color.white },
                hover = { background = dockPrimaryLit, textColor = Color.white },
                active = { background = dockPrimaryLit, textColor = Color.white },
                fontStyle = FontStyle.Bold
            };

            _dockPauseStyle = new GUIStyle(_dockStyle)
            {
                fontSize = isTouch ? 20 : 18,
                alignment = TextAnchor.MiddleCenter
            };
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = isTouch ? 17 : 16,
                wordWrap = true,
                normal = { textColor = new Color(0.82f, 0.9f, 0.96f, 1f) }
            };
            _valueStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = isTouch ? 17 : 16,
                wordWrap = false,
                normal = { textColor = new Color(0.55f, 0.95f, 1f, 1f) }
            };
            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = isTouch ? 18 : 16,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.35f, 0.85f, 1f, 1f) }
            };

            var thumbTex = MakeThumbTexture(32, new Color(0.95f, 0.98f, 1f, 1f), new Color(0.2f, 0.65f, 0.95f, 1f));
            var trackTex = MakeTrackTexture(4, 4, new Color(0.12f, 0.22f, 0.32f, 0.95f));

            _sliderStyle = new GUIStyle(GUI.skin.horizontalSlider)
            {
                normal = { background = trackTex },
                fixedHeight = trackHeight,
                margin = new RectOffset(0, 0, (int)((thumbSize - trackHeight) * 0.5f), 0)
            };

            _sliderThumbStyle = new GUIStyle(GUI.skin.horizontalSliderThumb)
            {
                normal = { background = thumbTex },
                fixedWidth = thumbSize,
                fixedHeight = thumbSize
            };
        }

        private static Texture2D MakeTexture(Color color)
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        /// <summary>A square fill whose alpha falls to nothing at the rim.
        /// Stretched across a button it gives a soft-edged wash with no outline
        /// to draw the eye -- the opposite of the skin's framed background.</summary>
        private static Texture2D MakeFadeTexture(int size, Color color)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            // The plateau keeps the middle at full strength so the label stays
            // readable; only the outer fifth dissolves.
            const float Feather = 0.2f;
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

        private static Texture2D MakeThumbTexture(int size, Color fill, Color border)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var r = size * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = x - r + 0.5f;
                    var dy = y - r + 0.5f;
                    var dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist > r)
                    {
                        texture.SetPixel(x, y, Color.clear);
                    }
                    else if (dist > r - 2.5f)
                    {
                        texture.SetPixel(x, y, border);
                    }
                    else
                    {
                        texture.SetPixel(x, y, fill);
                    }
                }
            }

            texture.Apply();
            return texture;
        }

        private static Texture2D MakeTrackTexture(int width, int height, Color fill)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    texture.SetPixel(x, y, fill);
                }
            }

            texture.Apply();
            return texture;
        }
    }
}
