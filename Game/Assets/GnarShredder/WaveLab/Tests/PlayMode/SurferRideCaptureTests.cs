using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Not part of the regression suite ([Explicit]): loads the real Wave Lab
    /// scene, turns the surfer on, and saves chase-cam frames to
    /// TestResults/RideFrames for human visual review of the ride.
    /// Framed at a handset's aspect and lens so what lands here is what a
    /// phone shows, not what a desktop window would.
    /// </summary>
    public sealed class SurferRideCaptureTests
    {
        // iPhone 15 Pro landscape, halved: same 2.17 aspect the phone renders.
        private const int Width = 1278;
        private const int Height = 590;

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
            var rider = root.Surfer.GetComponentInChildren<StickRider>();

            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../TestResults/RideFrames"));
            Directory.CreateDirectory(directory);

            var renderTexture = new RenderTexture(Width, Height, 24);
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            for (var frame = 0; frame < 24; frame++)
            {
                var elapsed = 0f;
                while (elapsed < 2f)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                // The phone's lens, not the editor window's: ApplyFraming only
                // widens on a handset, so force the same value here.
                camera.fieldOfView = WaveLabCamera.FramingFov(
                    WaveLabCamera.MobileVerticalFov, (float)Width / Height);
                camera.aspect = (float)Width / Height;

                // SubmitRenderRequest, not camera.Render(): under URP a direct
                // Render() skips main-light setup, so lit objects come back as
                // near-black silhouettes and the frame lies about the shading.
                var request = new RenderPipeline.StandardRequest { destination = renderTexture };
                Assert.That(
                    RenderPipeline.SupportsRenderRequest(camera, request), Is.True,
                    "active pipeline cannot service a standard render request");
                RenderPipeline.SubmitRenderRequest(camera, request);

                var previousActive = RenderTexture.active;
                RenderTexture.active = renderTexture;
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                texture.Apply();
                RenderTexture.active = previousActive;
                camera.ResetAspect();
                File.WriteAllBytes(Path.Combine(directory, $"frame{frame:00}.png"), texture.EncodeToPNG());

                var position = root.Surfer.transform.position;
                var screen = camera.WorldToScreenPoint(position);
                Debug.Log(
                    $"RideCapture frame{frame:00} phase={brain.Phase} pose={rider.Pose} " +
                    $"speed={root.Surfer.Speed:0.00} pos=({position.x:0.0},{position.y:0.0},{position.z:0.0}) " +
                    $"screen=({screen.x:0},{screen.y:0},{screen.z:0.0}) fov={camera.fieldOfView:0.0} " +
                    $"cam=({camera.transform.position.x:0.0},{camera.transform.position.y:0.0},{camera.transform.position.z:0.0})");
            }

            Object.Destroy(renderTexture);
            Object.Destroy(texture);
        }
    }
}
