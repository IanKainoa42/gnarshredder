using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaveDiagnostics : MonoBehaviour
    {
        [SerializeField] private bool visible = true;
        [SerializeField] private bool showGrid;
        [SerializeField] private bool showVelocity;
        [SerializeField] private bool showBreakers = true;
        [SerializeField] private bool showCrests = true;

        public bool Visible
        {
            get => visible;
            set => visible = value;
        }

        public bool ShowGrid
        {
            get => showGrid;
            set => showGrid = value;
        }

        public bool ShowVelocity
        {
            get => showVelocity;
            set => showVelocity = value;
        }

        public bool ShowBreakers
        {
            get => showBreakers;
            set => showBreakers = value;
        }

        public bool ShowCrests
        {
            get => showCrests;
            set => showCrests = value;
        }

        public string[] ToggleNames => new[] { "Grid", "Velocity", "Breakers", "Crests" };

        public void OnGUI()
        {
            if (!visible)
            {
                return;
            }

            var controller = GetComponent<WaveLabController>();
            if (controller == null || controller.Metrics == null)
            {
                return;
            }

            var metrics = controller.Metrics;
            var fault = metrics.Fault.HasFault ? metrics.Fault.Code.ToString() : "none";
            var rect = new Rect(16f, 16f, 270f, 124f);
            GUI.color = new Color(0.02f, 0.06f, 0.1f, 0.88f);
            GUI.Box(rect, GUIContent.none);
            GUI.color = Color.white;
            GUI.Label(new Rect(rect.x + 12f, rect.y + 8f, rect.width - 24f, 22f), "WAVE TELEMETRY");
            GUI.Label(new Rect(rect.x + 12f, rect.y + 34f, rect.width - 24f, 20f),
                $"Tick {metrics.PublicTick}  ·  substeps {metrics.SubstepCount}");
            GUI.Label(new Rect(rect.x + 12f, rect.y + 56f, rect.width - 24f, 20f),
                $"Solver {metrics.SmoothedFrameTimeMilliseconds:0.0} ms  ·  {metrics.TicksThisFrame} tick/frame  ·  frame {metrics.SmoothedDisplayMilliseconds:0.0} ms");
            GUI.Label(new Rect(rect.x + 12f, rect.y + 78f, rect.width - 24f, 20f),
                $"Solver fault: {fault}");
            GUI.Label(new Rect(rect.x + 12f, rect.y + 100f, rect.width - 24f, 20f),
                $"Overlay: {(showBreakers ? "breaker fronts" : "off")}");
        }
    }
}
