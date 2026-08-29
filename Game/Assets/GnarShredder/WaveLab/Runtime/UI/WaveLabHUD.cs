using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaveLabHUD : MonoBehaviour
    {
        private static readonly string[] ApprovedControlNames =
        {
            "Preset", "Swell Height", "Swell Period", "Direction", "Tide",
            "Group Interval", "Pause", "Step", "Speed", "Reset", "Replay", "Paddle", "Sprint", "Pop to Feet"
        };

        private GUIStyle _panelStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _labelStyle;
        private Vector2 _traceOrigin;
        private bool _tracing;

        public IReadOnlyList<string> ControlNames => ApprovedControlNames;

        public void OnGUI()
        {
            var controller = GetComponent<WaveLabController>();
            if (controller == null)
            {
                return;
            }

            EnsureStyles();
            var portrait = Screen.height > Screen.width;
            var panelWidth = Mathf.Min(370f, Screen.width - 24f);
            var panelHeight = portrait ? Mathf.Min(540f, Screen.height * 0.4f) : 570f;
            var panel = portrait
                ? new Rect(12f, Screen.height - panelHeight - 12f, panelWidth, panelHeight)
                : new Rect(Screen.width - panelWidth - 12f, 12f, panelWidth, panelHeight);
            GUI.Box(panel, GUIContent.none, _panelStyle);

            var x = panel.x + 14f;
            var y = panel.y + 12f;
            var width = panel.width - 28f;
            GUI.Label(new Rect(x, y, width, 28f), "GNARSHREDDER  /  WAVE LAB", _labelStyle);
            y += 34f;

            GUI.Label(new Rect(x, y, width, 20f), "PRESET", _labelStyle);
            y += 24f;
            var buttonWidth = (width - 12f) / 3f;
            DrawPresetButton(controller, new Rect(x, y, buttonWidth, 48f), BathymetryPresetKind.BeachBreak, "Beach");
            DrawPresetButton(controller, new Rect(x + buttonWidth + 6f, y, buttonWidth, 48f), BathymetryPresetKind.RightPoint, "Right Point");
            DrawPresetButton(controller, new Rect(x + (buttonWidth + 6f) * 2f, y, buttonWidth, 48f), BathymetryPresetKind.LeftPoint, "Left Point");
            y += 56f;

            y = DrawSlider(controller, "Swell Height", controller.SwellHeight, WaveSimulationSettings.MinimumSwellHeight, WaveSimulationSettings.MaximumSwellHeight, y, width, controller.SetSwellHeight, "0.00 m");
            y = DrawSlider(controller, "Swell Period", controller.SwellPeriod, WaveSimulationSettings.MinimumSwellPeriod, WaveSimulationSettings.MaximumSwellPeriod, y, width, controller.SetSwellPeriod, "0.0 s");
            y = DrawSlider(controller, "Direction", controller.DirectionDegrees, WaveSimulationSettings.MinimumDirectionDegrees, WaveSimulationSettings.MaximumDirectionDegrees, y, width, controller.SetDirection, "0°");
            y = DrawSlider(controller, "Tide", controller.Tide, WaveSimulationSettings.MinimumTide, WaveSimulationSettings.MaximumTide, y, width, controller.SetTide, "0.00 m");
            y = DrawSlider(controller, "Group Interval", controller.GroupInterval, WaveSimulationSettings.MinimumGroupInterval, WaveSimulationSettings.MaximumGroupInterval, y, width, controller.SetGroupInterval, "0.0 s");

            if (portrait)
            {
                y = panel.y + panel.height - 112f;
            }

            var half = (width - 8f) / 2f;
            if (GUI.Button(new Rect(x, y, half, 48f), controller.IsPaused ? "Resume" : "Pause", _buttonStyle))
            {
                controller.TogglePause();
            }
            if (GUI.Button(new Rect(x + half + 8f, y, half, 48f), "Step", _buttonStyle))
            {
                controller.StepOnce();
            }
            y += 56f;
            if (GUI.Button(new Rect(x, y, half, 48f), "Reset", _buttonStyle))
            {
                controller.ResetSimulation();
            }
            if (GUI.Button(new Rect(x + half + 8f, y, half, 48f), "Replay", _buttonStyle))
            {
                controller.Replay();
            }
            y += 56f;
            GUI.Label(new Rect(x, y, width, 20f), $"Speed  {controller.Speed:0.00}x", _labelStyle);
            var speed = GUI.HorizontalSlider(new Rect(x, y + 26f, width, 22f), controller.Speed, 0f, 4f);
            if (Mathf.Abs(speed - controller.Speed) > 0.001f)
            {
                controller.SetSpeed(speed);
            }

            DrawSurfControls(controller);
        }

        private void DrawSurfControls(WaveLabController controller)
        {
            var board = controller.Surfboard;
            if (board == null)
            {
                return;
            }

            var y = Screen.height - 76f;
            var paddleRect = new Rect(12f, y, 112f, 56f);
            var sprintRect = new Rect(132f, y, 112f, 56f);
            var popRect = new Rect(252f, y, 136f, 56f);
            // Event.current is available for both mouse and iPad touch in the
            // IMGUI pass and avoids calling the legacy Input API when the
            // project is configured for the new Input System.
            var currentEvent = Event.current;
            var mouse = currentEvent == null
                ? Vector2.zero
                : new Vector2(currentEvent.mousePosition.x, currentEvent.mousePosition.y);
            var holding = currentEvent != null &&
                          (currentEvent.type == EventType.MouseDown ||
                           currentEvent.type == EventType.MouseDrag ||
                           currentEvent.type == EventType.TouchDown ||
                           currentEvent.type == EventType.TouchMove);
            var paddle = holding && paddleRect.Contains(mouse);
            var sprint = holding && sprintRect.Contains(mouse);
            var pop = holding && popRect.Contains(mouse);
            GUI.Box(paddleRect, "Paddle", _buttonStyle);
            GUI.Box(sprintRect, "Sprint", _buttonStyle);
            GUI.Box(popRect, "Pop to Feet", _buttonStyle);

            var trace = Vector2.zero;
            if (holding && !paddle && !sprint && !pop)
            {
                if (!_tracing)
                {
                    _traceOrigin = mouse;
                    _tracing = true;
                }
                trace = (mouse - _traceOrigin) / 80f;
            }
            else if (!holding)
            {
                _tracing = false;
            }
            board.SetControlInput(paddle, sprint, pop, trace);
        }

        private static float DrawSlider(
            WaveLabController controller,
            string label,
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
            GUI.Label(new Rect(x, y, width, 20f), $"{label}  {value.ToString(format)}", GUI.skin.label);
            var next = GUI.HorizontalSlider(new Rect(x, y + 24f, width, 22f), value, minimum, maximum);
            if (Mathf.Abs(next - value) > 0.0001f)
            {
                setter(next);
            }
            return y + 52f;
        }

        private static void DrawPresetButton(WaveLabController controller, Rect rect, BathymetryPresetKind value, string label)
        {
            if (GUI.Button(rect, label, GUI.skin.button))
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
