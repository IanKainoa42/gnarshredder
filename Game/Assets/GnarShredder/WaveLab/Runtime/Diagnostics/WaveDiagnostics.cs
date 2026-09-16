using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Diagnostic display state. Deliberately draws nothing.
    ///
    /// This used to own a second <c>OnGUI</c> whose telemetry box was hard-coded
    /// to <c>Rect(16, 16, 270, 124)</c> — outside the safe area (under the
    /// Dynamic Island on every recent iPhone), outside the HUD's DPI scale, and
    /// on top of the tuning sheet, which <see cref="WaveLabHUD"/> had to push
    /// out of the way with a <c>GUI.depth</c> hack. The HUD renders the same
    /// numbers now, inside the safe area and inside its own scale, and reads
    /// <see cref="Visible"/> to decide whether the chip is on screen.
    /// </summary>
    public sealed class WaveDiagnostics : MonoBehaviour
    {
        [SerializeField] private bool visible = false;
        [SerializeField] private bool showGrid;
        [SerializeField] private bool showVelocity;
        [SerializeField] private bool showBreakers = true;
        [SerializeField] private bool showCrests = true;

        /// <summary>Whether the HUD shows its telemetry chip. Toggled from the
        /// Debug tab.</summary>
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
    }
}
