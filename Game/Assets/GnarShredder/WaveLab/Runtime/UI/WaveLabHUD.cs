using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaveLabHUD : MonoBehaviour
    {
        private static readonly string[] ApprovedControlNames =
        {
            "Preset", "Swell Height", "Swell Period", "Direction", "Tide",
            "Group Interval", "Pause", "Step", "Speed", "Reset", "Replay", "Surfer", "Control", "View",
            "Experiments", "Tuning"
        };

        private static GUIStyle _panelStyle;
        private static GUIStyle _buttonStyle;
        private static GUIStyle _labelStyle;
        private static GUIStyle _headerStyle;
        private static GUIStyle _sliderStyle;
        private static GUIStyle _sliderThumbStyle;

        // Static because SurferInput asks about it from Update, and there is
        // exactly one HUD.
        private static bool _experimentsOpen;

        /// <summary>The settings panel is a menu: closed, all that is on
        /// screen is the button that opens it, so the wave has the frame.</summary>
        private static bool _menuOpen;

        /// <summary>The surfer bracket lives behind Experiments: off by
        /// default, switched on there when a phone reports "no surfer".</summary>
        private static bool _surferMarker;

        /// <summary>The control tuning sheet. Mutually exclusive with
        /// Experiments rather than stacked on it — on a landscape handset both
        /// open at once is two panels fighting for the same corner.</summary>
        private static bool _tuningOpen;

        private static Vector2 _tuningScroll;

        /// <summary>What the last Copy or Reset did, shown briefly so the
        /// button has an answer. A clipboard write is otherwise completely
        /// silent and reads as a dead control.</summary>
        private static string _tuningNotice = string.Empty;

        private static float _tuningNoticeUntil;

        /// <summary>Row pitch shared by every stacked button and by the sizing
        /// that has to leave room for them.</summary>
        private const float ButtonRow = 56f;

        /// <summary>One dial: its readout, its slider, and the gap under it.
        /// Expanded on touch devices so sliders and values are easy to grab.</summary>
        private static float DialRow => WaveLabPlatform.HasTouch ? 76f : 52f;

        private static float HeaderRow => WaveLabPlatform.HasTouch ? 36f : 26f;

        public IReadOnlyList<string> ControlNames => ApprovedControlNames;

        /// <summary>Where the settings panel sits. Derived on demand rather
        /// than cached from the last draw: <see cref="SurferInput"/> asks in
        /// Update, which runs before OnGUI, so a cached rect is a frame stale —
        /// and on the frame the device rotates that stale rect is on the wrong
        /// side of the screen entirely.</summary>
        public static float MenuScale(float dpi, bool touch) => touch ? Mathf.Clamp(dpi / 160f, 1f, 3.5f) : 1f;
        private static float UiScale => MenuScale(Screen.dpi, WaveLabPlatform.HasTouch);

        public static Rect SafeMenuPanel(Rect safeArea, float screenHeight, float scale)
        {
            var safe = new Rect(safeArea.x / scale, (screenHeight - safeArea.yMax) / scale,
                safeArea.width / scale, safeArea.height / scale);
            var width = Mathf.Min(420f, safe.width - 24f);
            return new Rect(safe.xMax - width - 12f, safe.y + 12f, width, safe.height - 24f);
        }

        private static Rect MainPanel() => SafeMenuPanel(Screen.safeArea, Screen.height, UiScale);
        private static Rect ExperimentsPanel() => _experimentsOpen ? MainPanel() : Rect.zero;
        private static Rect TuningPanel() => _tuningOpen ? MainPanel() : Rect.zero;
        private const int ExperimentsButtons = 5;
        private static Vector2 _menuScroll;
        private static Vector2 _experimentsScroll;
        private Vector2 _scrollStart;
        private bool _scrollPressed;
        private bool _scrollDragging;

        // IMGUI scroll views support a wheel, but do not pan their content on a
        // finger drag. Claim vertical drags while leaving horizontal sliders alone.
        private void DragScroll(Rect viewport, ref Vector2 scroll, float contentHeight)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && viewport.Contains(e.mousePosition))
            {
                _scrollStart = e.mousePosition;
                _scrollPressed = true;
                _scrollDragging = false;
            }
            if (e.rawType == EventType.MouseDrag && _scrollPressed)
            {
                var travel = e.mousePosition - _scrollStart;
                if (!_scrollDragging && Mathf.Abs(travel.y) > 8f && Mathf.Abs(travel.y) > Mathf.Abs(travel.x))
                    _scrollDragging = true;
                if (_scrollDragging)
                {
                    scroll.y = Mathf.Clamp(scroll.y - e.delta.y, 0f, Mathf.Max(0f, contentHeight - viewport.height));
                    GUIUtility.hotControl = 0;
                    e.Use();
                }
            }
            if (e.rawType == EventType.MouseUp)
            {
                if (_scrollDragging) { GUIUtility.hotControl = 0; e.Use(); }
                _scrollPressed = _scrollDragging = false;
            }
        }

        /// <summary>True where a finger belongs to the HUD rather than to the
        /// touch controls. IMGUI consumes clicks for its own widgets, but the
        /// controls read the raw touch stream and would otherwise take a slider
        /// drag for a paddle stroke.</summary>
        public static bool PanelBlocks(Vector2 guiPoint) =>
            (_menuOpen || _experimentsOpen || _tuningOpen ? MainPanel() : MenuButton()).Contains(guiPoint / UiScale);

        /// <summary>The one control that stays on screen when the menu is
        /// closed. Sits in the panel's own corner so opening it grows the
        /// panel out from under the thumb rather than somewhere else.</summary>
        private static Rect MenuButton()
        {
            var panel = MainPanel();
            return new Rect(panel.x, panel.y, 120f, 48f);
        }

        public void OnGUI()
        {
            var controller = GetComponent<WaveLabController>();
            if (controller == null)
            {
                return;
            }

            EnsureStyles();

            // Lower depth draws in front. WaveDiagnostics has its own OnGUI and
            // its telemetry block owns the same top-left corner as the tuning
            // sheet, so without this the readout sits on top of the first two
            // rows of dials — over a panel the developer is dragging. Claimed
            // only while that sheet is open, so nothing else re-layers.
            GUI.depth = _menuOpen || _experimentsOpen || _tuningOpen ? -10 : 0;

            var previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * UiScale);
            if (_tuningOpen) DrawTuning();
            else if (_experimentsOpen) DrawExperiments(controller);
            else if (!_menuOpen)
            {
                if (GUI.Button(MenuButton(), Localization.Get(Localization.Key.ButtonMenu), _buttonStyle))
                {
                    _menuOpen = true;
                }
            }
            else
            {
                DrawMenu(controller);
            }

            GUI.matrix = previousMatrix;
            if (!_menuOpen && !_experimentsOpen && !_tuningOpen) DrawOverlay(controller);
        }

        private void DrawMenu(WaveLabController controller)
        {
            var panel = MainPanel();
            GUI.Box(panel, GUIContent.none, _panelStyle);

            var x = panel.x + 14f;
            var y = panel.y + 12f;
            var width = panel.width - 28f;
            GUI.Label(new Rect(x, y, width - 128f, 44f), Localization.Get(Localization.Key.HeaderTitle), _labelStyle);
            if (GUI.Button(new Rect(x + width - 120f, y - 4f, 120f, 48f), Localization.Get(Localization.Key.ButtonClose), _buttonStyle))
            {
                _menuOpen = false;
            }
            var viewport = new Rect(x, panel.y + 64f, width, Mathf.Max(1f, panel.height - 76f));
            var content = new Rect(0f, 0f, width - 22f, 24f + 56f + 5f * DialRow + 4f * ButtonRow + DialRow);
            DragScroll(viewport, ref _menuScroll, content.height);
            _menuScroll = GUI.BeginScrollView(viewport, _menuScroll, content);
            x = 0f;
            y = 0f;
            width = content.width;

            GUI.Label(new Rect(x, y, width, 20f), Localization.Get(Localization.Key.PresetSectionLabel), _labelStyle);
            y += 24f;
            var buttonWidth = (width - 18f) / 4f;
            DrawPresetButton(controller, new Rect(x, y, buttonWidth, 48f), BathymetryPresetKind.Reef, Localization.Key.PresetReef);
            DrawPresetButton(controller, new Rect(x + buttonWidth + 6f, y, buttonWidth, 48f), BathymetryPresetKind.RightPoint, Localization.Key.PresetRightPoint);
            DrawPresetButton(controller, new Rect(x + (buttonWidth + 6f) * 2f, y, buttonWidth, 48f), BathymetryPresetKind.LeftPoint, Localization.Key.PresetLeftPoint);
            DrawPresetButton(controller, new Rect(x + (buttonWidth + 6f) * 3f, y, buttonWidth, 48f), BathymetryPresetKind.BeachBreak, Localization.Key.PresetBeach);
            y += 56f;

            y = DrawSlider(controller, Localization.Key.SliderSwellHeight, controller.SwellHeight, WaveSimulationSettings.MinimumSwellHeight, WaveSimulationSettings.MaximumSwellHeight, y, width, controller.SetSwellHeight, "0.00 m");
            y = DrawSlider(controller, Localization.Key.SliderSwellPeriod, controller.SwellPeriod, WaveSimulationSettings.MinimumSwellPeriod, WaveSimulationSettings.MaximumSwellPeriod, y, width, controller.SetSwellPeriod, "0.0 s");
            y = DrawSlider(controller, Localization.Key.SliderDirection, controller.DirectionDegrees, WaveSimulationSettings.MinimumDirectionDegrees, WaveSimulationSettings.MaximumDirectionDegrees, y, width, controller.SetDirection, "0°");
            y = DrawSlider(controller, Localization.Key.SliderTide, controller.Tide, WaveSimulationSettings.MinimumTide, WaveSimulationSettings.MaximumTide, y, width, controller.SetTide, "0.00 m");
            y = DrawSlider(controller, Localization.Key.SliderGroupInterval, controller.GroupInterval, WaveSimulationSettings.MinimumGroupInterval, WaveSimulationSettings.MaximumGroupInterval, y, width, controller.SetGroupInterval, "0.0 s");

            var half = (width - 8f) / 2f;
            var pauseKey = controller.IsPaused ? Localization.Key.ButtonResume : Localization.Key.ButtonPause;
            if (GUI.Button(new Rect(x, y, half, 48f), Localization.Get(pauseKey), _buttonStyle))
            {
                controller.TogglePause();
            }
            if (GUI.Button(new Rect(x + half + 8f, y, half, 48f), Localization.Get(Localization.Key.ButtonStep), _buttonStyle))
            {
                controller.StepOnce();
            }
            y += 56f;
            if (GUI.Button(new Rect(x, y, half, 48f), Localization.Get(Localization.Key.ButtonReset), _buttonStyle))
            {
                controller.ResetSimulation();
            }
            if (GUI.Button(new Rect(x + half + 8f, y, half, 48f), Localization.Get(Localization.Key.ButtonReplay), _buttonStyle))
            {
                controller.Replay();
            }
            y += 56f;
            var surferKey = controller.SurferEnabled ? Localization.Key.ButtonSurferOn : Localization.Key.ButtonSurferOff;
            if (GUI.Button(new Rect(x, y, half, 48f), Localization.Get(surferKey), _buttonStyle))
            {
                controller.SetSurferEnabled(!controller.SurferEnabled);
            }
            var surferInput = controller.Surfer == null ? null : controller.Surfer.GetComponent<SurferInput>();
            var controlKey = surferInput != null && surferInput.Mode == SurferControlMode.Manual
                ? Localization.Key.ButtonControlManual
                : Localization.Key.ButtonControlAuto;
            if (GUI.Button(new Rect(x + half + 8f, y, half, 48f), Localization.Get(controlKey), _buttonStyle) && surferInput != null)
            {
                surferInput.SetMode(surferInput.Mode == SurferControlMode.Manual
                    ? SurferControlMode.Auto
                    : SurferControlMode.Manual);
            }
            y += 56f;
            var rig = controller.CameraRig;
            var viewLabel = rig == null
                ? Localization.Get(Localization.Key.ViewLabelNone)
                : Localization.Format(Localization.Key.ViewLabel, Localization.GetViewName(rig.View));
            // View shares its row with Experiments rather than taking one of
            // its own — the panel is already sized to the shortest screen the
            // app runs on, and another full row overflows it in portrait.
            if (GUI.Button(new Rect(x, y, half, 48f), viewLabel, _buttonStyle) && rig != null)
            {
                controller.SetView(NextView(rig.View));
            }
            if (GUI.Button(
                    new Rect(x + half + 8f, y, half, 48f),
                    Localization.Get(WaveLabPlatform.HasKeyboard ? Localization.Key.ButtonControls : Localization.Key.ButtonExperiments),
                    _buttonStyle))
            {
                _experimentsOpen = !_experimentsOpen;
            }
            y += 56f;
            GUI.Label(new Rect(x, y, width, 20f), Localization.Format(Localization.Key.SpeedLabel, controller.Speed.ToString("0.00")), _labelStyle);
            var speed = GUI.HorizontalSlider(new Rect(x, y + 26f, width, 44f), controller.Speed, 0f, 4f, _sliderStyle, _sliderThumbStyle);
            if (Mathf.Abs(speed - controller.Speed) > 0.001f)
            {
                controller.SetSpeed(speed);
            }
            GUI.EndScrollView();
        }

        /// <summary>What stays on screen whether or not the menu is open: the
        /// surf hint, the stand cue, the Experiments sheet and the debugging
        /// bracket.</summary>
        private void DrawOverlay(WaveLabController controller)
        {
            var surferInput = controller.Surfer == null ? null : controller.Surfer.GetComponent<SurferInput>();
            if (controller.SurferEnabled)
            {
                var modeKey = surferInput != null && surferInput.Mode == SurferControlMode.Manual
                    ? Localization.Key.SurfModeManual
                    : Localization.Key.SurfModeAuto;
                var boardSpeed = controller.Surfer == null ? 0f : controller.Surfer.Speed;
                var hintKey = WaveLabPlatform.HasKeyboard ? Localization.Key.SurfHint : Localization.Key.SurfHintTouch;
                // On mobile the bottom of the screen is the control band, so
                // the hint sits above it rather than underneath the controls.
                // The band depends on where the player dragged them, so it is
                // asked for rather than assumed.
                var band = surferInput != null ? surferInput.ControlBandHeight : 0f;
                var hintY = WaveLabPlatform.HasTouch
                    ? Screen.height - Screen.safeArea.yMin - band - 28f
                    : Screen.height - 34f;
                GUI.Label(
                    new Rect(12f, hintY, Screen.width - 24f, 24f),
                    Localization.Format(hintKey, Localization.Get(modeKey), boardSpeed.ToString("0.0")),
                    _labelStyle);

                DrawStandCue(controller, hintY);
                DrawBalance(controller, hintY);
            }

            DrawSurferMarker(controller);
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

        // Nothing here is configurable any more: the oar zones are half the
        // screen each and have nothing to place or resize. What is left is the
        // one thing a control scheme this unusual actually needs, which is an
        // explanation of itself.
        private void DrawExperiments(WaveLabController controller)
        {
            if (!_experimentsOpen)
            {
                return;
            }

            var panel = ExperimentsPanel();
            GUI.Box(panel, GUIContent.none, _panelStyle);

            var inner = panel.width - 50f;
            var viewport = new Rect(panel.x + 14f, panel.y + 12f, panel.width - 28f, panel.height - 24f);
            var content = new Rect(0f, 0f, inner, 42f + 176f + ExperimentsButtons * ButtonRow);
            DragScroll(viewport, ref _experimentsScroll, content.height);
            _experimentsScroll = GUI.BeginScrollView(viewport, _experimentsScroll, content);
            var x = 0f;
            GUI.Label(new Rect(x, 0f, inner, 30f), Localization.Get(Localization.Key.ExperimentsTitle), _labelStyle);
            var body = WaveLabPlatform.HasKeyboard ? Localization.Key.ExperimentsDesktop : Localization.Key.ExperimentsTouch;
            GUI.Label(new Rect(x, 42f, inner, 176f), Localization.Get(body), _labelStyle);
            var row = 218f;
            if (GUI.Button(
                    new Rect(x, row, inner, 48f),
                    Localization.Get(controller.NeonGrid ? Localization.Key.ButtonNeonOn : Localization.Key.ButtonNeonOff),
                    _buttonStyle))
            {
                controller.SetNeonGrid(!controller.NeonGrid);
            }
            row += ButtonRow;

            if (GUI.Button(
                    new Rect(x, row, inner, 48f),
                    Localization.Get(controller.GoofyStance
                        ? Localization.Key.ButtonStanceGoofy
                        : Localization.Key.ButtonStanceRegular),
                    _buttonStyle))
            {
                controller.SetGoofyStance(!controller.GoofyStance);
            }
            row += ButtonRow;

            var surferInput = controller.Surfer == null ? null : controller.Surfer.GetComponent<SurferInput>();
            if (WaveLabPlatform.HasTouch && surferInput != null)
            {
                var tiltKey = surferInput.TiltEnabled ? Localization.Key.ButtonTiltOn : Localization.Key.ButtonTiltOff;
                if (GUI.Button(new Rect(x, row, inner, 48f), Localization.Get(tiltKey), _buttonStyle))
                {
                    surferInput.TiltEnabled = !surferInput.TiltEnabled;
                    if (surferInput.TiltEnabled)
                    {
                        surferInput.Tilt.Calibrate(Input.acceleration, surferInput.CurrentOrientation);
                    }
                }
            }
            else if (GUI.Button(
                         new Rect(x, row, inner, 48f),
                         Localization.Get(_surferMarker ? Localization.Key.ButtonSurferMarkerOn : Localization.Key.ButtonSurferMarkerOff),
                         _buttonStyle))
            {
                _surferMarker = !_surferMarker;
            }
            row += ButtonRow;

            if (GUI.Button(
                    new Rect(x, row, inner, 48f),
                    Localization.Get(Localization.Key.ButtonTuning),
                    _buttonStyle))
            {
                // Exclusive: two sheets in one corner on a handset is one sheet
                // the player cannot reach the buttons of.
                _experimentsOpen = false;
                _tuningOpen = true;
            }
            row += ButtonRow;

            if (GUI.Button(
                    new Rect(x, row, inner, 48f),
                    Localization.Get(Localization.Key.ButtonClose),
                    _buttonStyle))
            {
                _experimentsOpen = false;
            }
            GUI.EndScrollView();
        }

        // Every dial the board and rider answer input with, on live sliders.
        // The panel is a developer instrument: it is reached from Experiments,
        // it writes straight into ControlTuning while the wave is running, and
        // Copy is the half that makes it a workflow rather than a toy — a tuned
        // feel is only worth having if the numbers can leave the phone.
        private void DrawTuning()
        {
            if (!_tuningOpen)
            {
                return;
            }

            var panel = TuningPanel();
            GUI.Box(panel, GUIContent.none, _panelStyle);

            var x = panel.x + 14f;
            var inner = panel.width - 28f;
            var isTouch = WaveLabPlatform.HasTouch;
            GUI.Label(new Rect(x, panel.y + 12f, inner - 128f, 26f), Localization.Get(Localization.Key.TuningTitle), _labelStyle);
            if (GUI.Button(new Rect(x + inner - 120f, panel.y + 8f, 120f, isTouch ? 44f : 36f), Localization.Get(Localization.Key.ButtonClose), _buttonStyle))
            {
                _tuningOpen = false;
                // Only on the way out. A slider drag is hundreds of frames and
                // the disk flush is the expensive half of PlayerPrefs.
                ControlTuning.Save();
            }

            // Footer first: Reset and Copy are pinned to the bottom edge and the
            // scroll view takes what is left, so no length of dial list can push
            // them off a short screen.
            var changed = ControlTuning.ChangedCount;
            var footer = panel.yMax - 12f - 48f;
            var half = (inner - 8f) / 2f;
            if (GUI.Button(new Rect(x, footer, half, 48f), Localization.Get(Localization.Key.ButtonTuningReset), _buttonStyle))
            {
                ControlTuning.ResetToDefaults();
                ControlTuning.Forget();
                Notify(Localization.Get(Localization.Key.TuningStock));
            }
            if (GUI.Button(new Rect(x + half + 8f, footer, half, 48f), Localization.Get(Localization.Key.ButtonTuningCopy), _buttonStyle))
            {
                var text = ControlTuning.Describe();
                GUIUtility.systemCopyBuffer = text;
                Notify(Localization.Format(
                    Localization.Key.TuningCopied,
                    changed == 1 ? "1 dial" : changed + " dials"));
            }

            var status = Time.unscaledTime < _tuningNoticeUntil && _tuningNotice.Length > 0
                ? _tuningNotice
                : changed > 0
                    ? Localization.Format(Localization.Key.TuningChanged, changed == 1 ? "1 dial" : changed + " dials")
                    : Localization.Get(Localization.Key.TuningStock);
            GUI.Label(new Rect(x, footer - 24f, inner, 22f), status, _labelStyle);

            var topOffset = isTouch ? 56f : 46f;
            var viewport = new Rect(x, panel.y + topOffset, inner, Mathf.Max(0f, footer - 26f - (panel.y + topOffset)));
            var content = new Rect(0f, 0f, inner - 22f, ContentHeight());
            DragScroll(viewport, ref _tuningScroll, content.height);
            _tuningScroll = GUI.BeginScrollView(viewport, _tuningScroll, content);

            var y = 0f;
            var group = string.Empty;
            var rowHeight = DialRow;
            var headerHeight = HeaderRow;
            var sliderHeight = isTouch ? 44f : 22f;

            foreach (var dial in ControlTuning.Dials)
            {
                if (dial.Group != group)
                {
                    group = dial.Group;
                    GUI.Label(new Rect(0f, y, content.width, 24f), group.ToUpperInvariant(), _headerStyle ?? _labelStyle);
                    y += headerHeight;
                }

                var value = dial.Get();
                GUI.Label(
                    new Rect(0f, y, content.width, 22f),
                    dial.Label + "  " + value.ToString(dial.Format),
                    _labelStyle);
                var next = _sliderStyle != null && _sliderThumbStyle != null
                    ? GUI.HorizontalSlider(new Rect(0f, y + 24f, content.width, sliderHeight), value, dial.Minimum, dial.Maximum, _sliderStyle, _sliderThumbStyle)
                    : GUI.HorizontalSlider(new Rect(0f, y + 24f, content.width, sliderHeight), value, dial.Minimum, dial.Maximum);
                if (Mathf.Abs(next - value) > 0.0001f)
                {
                    dial.Set(next);
                }

                y += rowHeight;
            }

            GUI.EndScrollView();
        }

        private static float ContentHeight()
        {
            var height = ControlTuning.Groups.Count * HeaderRow;
            return height + ControlTuning.Dials.Count * DialRow;
        }

        private static void Notify(string text)
        {
            _tuningNotice = text;
            // Unscaled: the sim can be paused while tuning, and a notice that
            // never expires because time is stopped is a notice that lies.
            _tuningNoticeUntil = Time.unscaledTime + 3f;
        }

        private static float DrawSlider(
            WaveLabController controller,
            Localization.Key labelKey,
            float value,
            float minimum,
            float maximum,
            float y,
            float width,
            System.Action<float> setter,
            string format)
        {
            var isTouch = WaveLabPlatform.HasTouch;
            var sliderHeight = isTouch ? 36f : 22f;
            var x = 0f;
            GUI.Label(new Rect(x, y, width, 20f), Localization.Format(labelKey, value.ToString(format)), _labelStyle ?? GUI.skin.label);
            var next = _sliderStyle != null && _sliderThumbStyle != null
                ? GUI.HorizontalSlider(new Rect(x, y + 22f, width, sliderHeight), value, minimum, maximum, _sliderStyle, _sliderThumbStyle)
                : GUI.HorizontalSlider(new Rect(x, y + 22f, width, sliderHeight), value, minimum, maximum);
            if (Mathf.Abs(next - value) > 0.0001f)
            {
                setter(next);
            }
            return y + DialRow;
        }

        // Chase is entered by turning the surfer on, not by cycling.
        // Every member of ViewMode has to appear here: a mode missing from the
        // chain is one the player can never select. Chase sat in the enum,
        // named and implemented, but no arm pointed at it and Overhead fell
        // through the default straight back to FollowCrest — so "Chase Surfer"
        // was unreachable from the button that is supposed to reach it.
        public static WaveLabCamera.ViewMode NextView(WaveLabCamera.ViewMode mode) => mode switch
        {
            WaveLabCamera.ViewMode.FollowCrest => WaveLabCamera.ViewMode.Behind,
            WaveLabCamera.ViewMode.Behind => WaveLabCamera.ViewMode.Shoulder,
            WaveLabCamera.ViewMode.Shoulder => WaveLabCamera.ViewMode.Wide,
            WaveLabCamera.ViewMode.Wide => WaveLabCamera.ViewMode.Chase,
            WaveLabCamera.ViewMode.Chase => WaveLabCamera.ViewMode.Overview,
            WaveLabCamera.ViewMode.Overview => WaveLabCamera.ViewMode.Shoreline,
            WaveLabCamera.ViewMode.Shoreline => WaveLabCamera.ViewMode.Side,
            WaveLabCamera.ViewMode.Side => WaveLabCamera.ViewMode.Overhead,
            WaveLabCamera.ViewMode.Overhead => WaveLabCamera.ViewMode.FollowCrest,
            _ => WaveLabCamera.ViewMode.FollowCrest
        };

        private static void DrawPresetButton(WaveLabController controller, Rect rect, BathymetryPresetKind value, Localization.Key labelKey)
        {
            if (GUI.Button(rect, Localization.Get(labelKey), _buttonStyle))
            {
                controller.SetPreset(value);
            }
        }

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
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = isTouch ? 18 : 17,
                fixedHeight = 0f,
                wordWrap = true
            };
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = isTouch ? 17 : 16,
                wordWrap = true,
                normal = { textColor = Color.white }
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
