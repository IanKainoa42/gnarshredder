using System;
using System.IO;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Saves player frames to disk when WAVELAB_SHOT_DIR is set, and does
    /// nothing otherwise.
    /// This exists because the built player's window cannot be screenshotted
    /// from outside it - Unity marks it non-shareable - so "the surfer does
    /// not appear" was reported five times with no way to see what the player
    /// actually drew. The editor never reproduced it; the first captured
    /// player frame showed the cause in one look.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaveLabFrameCapture : MonoBehaviour
    {
        public const string DirectoryVariable = "WAVELAB_SHOT_DIR";

        /// <summary>Every frame up to this one is worth having: the opening
        /// frames are where the camera is still finding the rider.</summary>
        private const int DenseFrames = 4;

        private const int Interval = 120;
        private const int LastFrame = 960;

        private string _directory;

        public static WaveLabFrameCapture AttachIfRequested(GameObject host)
        {
            var directory = Environment.GetEnvironmentVariable(DirectoryVariable);
            if (string.IsNullOrEmpty(directory) || host == null)
            {
                return null;
            }

            var capture = host.AddComponent<WaveLabFrameCapture>();
            capture._directory = directory;
            return capture;
        }

        public void LateUpdate()
        {
            var frame = Time.frameCount;
            if (frame > LastFrame)
            {
                enabled = false;
                return;
            }

            if (frame > DenseFrames && frame % Interval != 0)
            {
                return;
            }

            // On a phone CaptureScreenshot roots a relative path in the app's
            // Documents itself, but CreateDirectory does not — so the folder
            // is made there by hand and the relative path handed on as-is.
            // Pull the frames back with devicectl copy from
            // --domain-type appDataContainer --source Documents/<dir>.
            var writeDirectory = Application.isMobilePlatform && !Path.IsPathRooted(_directory)
                ? Path.Combine(Application.persistentDataPath, _directory)
                : _directory;
            Directory.CreateDirectory(writeDirectory);
            ScreenCapture.CaptureScreenshot(Path.Combine(_directory, $"player{frame:0000}.png"));
        }
    }
}
