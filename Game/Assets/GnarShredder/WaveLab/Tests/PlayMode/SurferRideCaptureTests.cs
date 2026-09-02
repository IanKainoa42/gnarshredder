using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Not part of the regression suite ([Explicit]): loads the real Wave Lab
    /// scene, turns the surfer on, and saves chase-cam frames to
    /// TestResults/RideFrames for human visual review of the ride.
    /// </summary>
    public sealed class SurferRideCaptureTests
    {
        [UnityTest]
        [Explicit("visual capture utility, run via -testFilter")]
        [Timeout(300000)]
        public IEnumerator CaptureAutoSurfRideFrames()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            root.SetSurferEnabled(true);
            Assert.That(root.Surfer, Is.Not.Null, "surfer failed to spawn");
            var camera = root.CameraRig.Camera;
            var brain = root.Surfer.GetComponent<AutoSurfer>();

            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../TestResults/RideFrames"));
            Directory.CreateDirectory(directory);

            var renderTexture = new RenderTexture(1280, 720, 24);
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            for (var frame = 0; frame < 24; frame++)
            {
                var elapsed = 0f;
                while (elapsed < 2f)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                var previous = camera.targetTexture;
                camera.targetTexture = renderTexture;
                camera.Render();
                RenderTexture.active = renderTexture;
                texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                texture.Apply();
                camera.targetTexture = previous;
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(directory, $"frame{frame:00}.png"), texture.EncodeToPNG());

                var position = root.Surfer.transform.position;
                Debug.Log($"RideCapture frame{frame:00} phase={brain.Phase} speed={root.Surfer.Speed:0.00} pos=({position.x:0.0},{position.y:0.0},{position.z:0.0})");
            }

            Object.Destroy(renderTexture);
            Object.Destroy(texture);
        }
    }
}
