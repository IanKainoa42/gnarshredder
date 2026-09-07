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
            "Experiments"
        };

        private GUIStyle _panelStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _labelStyle;

        // Static because SurferInput asks about it from Update, and there is
        // exactly one HUD.
        private static bool _experimentsOpen;

        /// <summary>The settings panel is a menu: closed, all that is on
        /// screen is the button that opens it, so the wave has the frame.</summary>
        private static bool _menuOpen;

        /// <summary>The surfer bracket lives behind Experiments: off by
        /// default, switched on there when a phone reports "no surfer".</summary>
        private static bool _surferMarker;

        public IReadOnlyList<string> ControlNames => ApprovedControlNames;

        private static bool Portrait => Screen.height > Screen.width;

        /// <summary>Where the settings panel sits. Derived on demand rather
        /// than cached from the last draw: <see cref="SurferInput"/> asks in
        /// Update, which runs before OnGUI, so a cached rect is a frame stale —
        /// and on the frame the device rotates that stale rect is on the wrong
        /// side of the screen entirely.</summary>
        private static Rect MainPanel()
        {
            var width = Mathf.Min(370f, Screen.width - 24f);
            var height = Portrait ? Mathf.Min(652f, Screen.height * 0.48f) : 682f;
            // Both orientations anchor to the top: the bottom band belongs to
            // the touch controls (see SurferInput), and in portrait the panel
            // used to sit right on top of them.
            return Portrait
                ? new Rect(12f, 12f, width, height)
                : new Rect(Screen.width - width - 12f, 12f, width, height);
        }

        private static Rect ExperimentsPanel()
        {
            if (!_experimentsOpen)
            {
                return Rect.zero;
            }

            var width = Mathf.Min(340f, Screen.width - 24f);
            var height = WaveLabPlatform.HasKeyboard ? 322f : 442f;
            // Opens opposite the main panel so it never covers the sliders.
            return Portrait
                ? new Rect(12f, Mathf.Min(MainPanel().yMax + 12f, Screen.height - height - 12f), width, height)
                : new Rect(12f, 12f, width, height);
        }

        /// <summary>True where a finger belongs to the HUD rather than to the
        /// touch controls. IMGUI consumes clicks for its own widgets, but the
        /// controls read the raw touch stream and would otherwise take a slider
        /// drag for a paddle stroke.</summary>
        public static bool PanelBlocks(Vector2 guiPoint) =>
            (_menuOpen ? MainPanel() : MenuButton()).Contains(guiPoint) || ExperimentsPanel().Contains(guiPoint);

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
            if (!_menuOpen)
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

            DrawOverlay(controller);
        }

        private void DrawMenu(WaveLabController controller)
        {
            var portrait = Portrait;
            var panel = MainPanel();
            GUI.Box(panel, GUIContent.none, _panelStyle);

            var x = panel.x + 14f;
            var y = panel.y + 12f;
            var width = panel.width - 28f;
            GUI.Label(new Rect(x, y, width - 128f, 28f), Localization.Get(Localization.Key.HeaderTitle), _labelStyle);
            if (GUI.Button(new Rect(x + width - 120f, y - 4f, 120f, 36f), Localization.Get(Localization.Key.ButtonClose), _buttonStyle))
            {
                _menuOpen = false;
            }
            y += 34f;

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

            if (portrait)
            {
                y = panel.y + panel.height - 224f;
            }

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
            var speed = GUI.HorizontalSlider(new Rect(x, y + 26f, width, 22f), controller.Speed, 0f, 4f);
            if (Mathf.Abs(speed - controller.Speed) > 0.001f)
            {
                controller.SetSpeed(speed);
            }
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

            DrawExperiments(controller);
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

            var x = panel.x + 14f;
            var y = panel.y + 12f;
            var inner = panel.width - 28f;
            GUI.Label(new Rect(x, y, inner, 24f), Localization.Get(Localization.Key.ExperimentsTitle), _labelStyle);
            y += 30f;

            var body = WaveLabPlatform.HasKeyboard
                ? Localization.Key.ExperimentsDesktop
                : Localization.Key.ExperimentsTouch;
            GUI.Label(new Rect(x, y, inner, panel.yMax - 228f - y), Localization.Get(body), _labelStyle);

            if (GUI.Button(
                    new Rect(x, panel.yMax - 228f, inner, 48f),
                    Localization.Get(controller.NeonGrid ? Localization.Key.ButtonNeonOn : Localization.Key.ButtonNeonOff),
                    _buttonStyle))
            {
                controller.SetNeonGrid(!controller.NeonGrid);
            }

            if (GUI.Button(
                    new Rect(x, panel.yMax - 172f, inner, 48f),
                    Localization.Get(controller.GoofyStance
                        ? Localization.Key.ButtonStanceGoofy
                        : Localization.Key.ButtonStanceRegular),
                    _buttonStyle))
            {
                controller.SetGoofyStance(!controller.GoofyStance);
            }

            if (GUI.Button(
                    new Rect(x, panel.yMax - 116f, inner, 48f),
                    Localization.Get(_surferMarker ? Localization.Key.ButtonSurferMarkerOn : Localization.Key.ButtonSurferMarkerOff),
                    _buttonStyle))
            {
                _surferMarker = !_surferMarker;
            }

            if (GUI.Button(
                    new Rect(x, panel.yMax - 60f, inner, 48f),
                    Localization.Get(Localization.Key.ButtonClose),
                    _buttonStyle))
            {
                _experimentsOpen = false;
            }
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
            var x = Screen.width > Screen.height
                ? Screen.width - Mathf.Min(370f, Screen.width - 24f) - 12f + 14f
                : 26f;
            GUI.Label(new Rect(x, y, width, 20f), Localization.Format(labelKey, value.ToString(format)), GUI.skin.label);
            var next = GUI.HorizontalSlider(new Rect(x, y + 24f, width, 22f), value, minimum, maximum);
            if (Mathf.Abs(next - value) > 0.0001f)
            {
                setter(next);
            }
            return y + 52f;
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
            if (GUI.Button(rect, Localization.Get(labelKey), GUI.skin.button))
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

            _panelStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = MakeTexture(new Color(0.015f, 0.045f, 0.07f, 0.92f)) },
                padding = new RectOffset(12, 12, 12, 12)
            };
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 17,
                fixedHeight = 48f
            };
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                normal = { textColor = Color.white }
            };
        }

        private static Texture2D MakeTexture(Color color)
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
