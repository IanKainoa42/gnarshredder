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
    /// TestResults for human visual review of the ride.
    /// Two shapes, because they frame the rider differently and "I can't see
    /// the surfer" has never once been reproducible from the other one: the
    /// handset's 2.17 aspect through the widened mobile lens, and a desktop
    /// window's aspect through the scene's own lens (ApplyFraming is a no-op
    /// off mobile, so a Mac keeps whatever the scene serialized).
    /// </summary>
    public sealed class SurferRideCaptureTests
    {
        // iPhone 15 Pro landscape, halved: same 2.17 aspect the phone renders.
        private const int HandsetWidth = 1278;
        private const int HandsetHeight = 590;

        // Ian's Mac window, halved: 2.44 aspect, wider than any handset.
        private const int DesktopWidth = 1280;
        private const int DesktopHeight = 525;

        [UnityTest]
        [Explicit("visual capture utility, run via -testFilter")]
        [Timeout(300000)]
        public IEnumerator CaptureAutoSurfRideFrames() =>
            Capture("RideFrames", HandsetWidth, HandsetHeight, useMobileLens: true);

        [UnityTest]
        [Explicit("visual capture utility, run via -testFilter")]
        [Timeout(300000)]
        public IEnumerator CaptureAutoSurfRideFramesOnDesktop() =>
            Capture("RideFramesDesktop", DesktopWidth, DesktopHeight, useMobileLens: false);

        private static IEnumerator Capture(string folder, int width, int height, bool useMobileLens)
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            root.SetSurferEnabled(true);
            Assert.That(root.Surfer, Is.Not.Null, "surfer failed to spawn");
            var camera = root.CameraRig.Camera;
            var brain = root.Surfer.GetComponent<AutoSurfer>();
            var rider = root.Surfer.GetComponentInChildren<StickRider>();

            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../TestResults", folder));
            Directory.CreateDirectory(directory);

            var aspect = (float)width / height;
            var renderTexture = new RenderTexture(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            for (var frame = 0; frame < 24; frame++)
            {
                var elapsed = 0f;
                while (elapsed < 2f)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                // The phone's lens, not the editor window's: ApplyFraming only
                // widens on a handset, so force the same value here. Off mobile
                // it leaves the camera alone, which is the point of that pass.
                if (useMobileLens)
                {
                    camera.fieldOfView = WaveLabCamera.FramingFov(WaveLabCamera.MobileVerticalFov, aspect);
                }

                camera.aspect = aspect;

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
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                RenderTexture.active = previousActive;
                camera.ResetAspect();
                File.WriteAllBytes(Path.Combine(directory, $"frame{frame:00}.png"), texture.EncodeToPNG());

                var position = root.Surfer.transform.position;
                var screen = camera.WorldToScreenPoint(position);
                // Where the deck sits relative to the water is the whole of the
                // "where is my surfboard" report: a board riding under the drawn
                // surface is invisible however brightly it is shaded.
                var deck = root.Surfer.transform.TransformPoint(new Vector3(0f, SurferRig.DeckCentreHeight, 0f));
                var surface = root.SampleSurfaceHeight(new Vector2(deck.x, deck.z));
                var deckScreen = camera.WorldToScreenPoint(deck);
                Debug.Log(
                    $"RideCapture[{folder}] frame{frame:00} phase={brain.Phase} pose={rider.Pose} " +
                    $"speed={root.Surfer.Speed:0.00} pos=({position.x:0.0},{position.y:0.0},{position.z:0.0}) " +
                    $"screen=({screen.x:0},{screen.y:0},{screen.z:0.0}) fov={camera.fieldOfView:0.0} " +
                    $"cam=({camera.transform.position.x:0.0},{camera.transform.position.y:0.0},{camera.transform.position.z:0.0}) " +
                    $"deckY={deck.y:0.00} waterY={surface:0.00} clear={deck.y - surface:0.00} " +
                    $"sub={root.Surfer.SubmergedFraction:0.00} " +
                    $"deckPx=({deckScreen.x:0},{deckScreen.y:0})");
            }

            Object.Destroy(renderTexture);
            Object.Destroy(texture);
        }
    }
}
