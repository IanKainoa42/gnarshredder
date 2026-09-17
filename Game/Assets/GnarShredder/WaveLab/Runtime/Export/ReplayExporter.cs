using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Renders the trimmed replay offline at a fixed 30 fps into an H.264
    /// .mp4 and hands it to Photos and the share sheet.
    ///
    /// Each output frame seeks the player, lets the controller step the
    /// water to that tick (two ticks per frame, more after a rewind), and
    /// reads the camera's render target back. The camera renders to a
    /// texture rather than the screen so the DrawProcedural spray and lip
    /// are in the frame; the HUD blits that texture to the screen while the
    /// export runs so the user watches it happen.
    /// </summary>
    public sealed class ReplayExporter
    {
        public const int Fps = 30;
        public const int MaxLongSide = 1920;

        public bool IsRunning { get; private set; }

        /// <summary>0..1 through the frames, then holds at 1 while encoding
        /// finishes and Photos saves.</summary>
        public float Progress { get; private set; }

        /// <summary>What the export is doing, for the HUD.</summary>
        public string Stage { get; private set; } = string.Empty;

        /// <summary>The frame being encoded, drawn by the HUD while
        /// <see cref="IsRunning"/>.</summary>
        public RenderTexture ExportTexture { get; private set; }

        /// <summary>Set when the last run failed; cleared at the next start.</summary>
        public string LastError { get; private set; }

        /// <summary>Path of the last file written, whether or not Photos took it.</summary>
        public string LastOutputPath { get; private set; }

        public event Action<string> OnNotice;

        private bool _cancelRequested;
        private byte[] _frameBytes;

        public void Cancel()
        {
            if (IsRunning) _cancelRequested = true;
        }

        public IEnumerator Run(
            RideSessionManager session,
            WaveLabController controller,
            WaveReplayData replay,
            DirectorModeManager director,
            WaveReplayPlayer player)
        {
            if (IsRunning) yield break;
            IsRunning = true;
            _cancelRequested = false;
            LastError = null;
            Progress = 0f;
            Stage = Localization.Get(Localization.Key.ExportStageRendering);

            var camera = controller.CameraRig != null ? controller.CameraRig.Camera : null;
            if (camera == null || replay == null || !replay.IsValid)
            {
                Fail("no camera or replay");
                yield break;
            }

            if (!NativeVideoWriter.IsAvailable)
            {
                Fail(Localization.Get(Localization.Key.ExportUnavailable));
                yield break;
            }

            var width = Screen.width;
            var height = Screen.height;
            var longSide = Mathf.Max(width, height);
            if (longSide > MaxLongSide)
            {
                var scale = MaxLongSide / (float)longSide;
                width = Mathf.RoundToInt(width * scale);
                height = Mathf.RoundToInt(height * scale);
            }

            width &= ~1;
            height &= ~1;

            var path = Path.Combine(
                Application.temporaryCachePath,
                "gnarshredder-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".mp4");
            LastOutputPath = path;

            // Metal render targets read back top-down; AVFoundation expects
            // top-down too, so no flip. Verified on the simulator by pulling
            // the file.
            if (!NativeVideoWriter.Begin(path, width, height, Fps, false))
            {
                Fail(NativeVideoWriter.LastError);
                yield break;
            }

            ExportTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "ReplayExport",
                antiAliasing = 1
            };
            ExportTexture.Create();

            var previousTarget = camera.targetTexture;
            camera.targetTexture = ExportTexture;

            var inTime = replay.StartTime + director.TrimIn * replay.Duration;
            var outTime = replay.StartTime + director.TrimOut * replay.Duration;
            var frameCount = Mathf.Max(1, Mathf.CeilToInt((outTime - inTime) * Fps));
            var byteCount = width * height * 4;
            if (_frameBytes == null || _frameBytes.Length != byteCount) _frameBytes = new byte[byteCount];

            player.Pause();
            var failed = false;
            for (var i = 0; i < frameCount; i++)
            {
                if (_cancelRequested) break;

                var t = Mathf.Min(inTime + i / (float)Fps, outTime);
                var normalized = replay.Duration > 0.01f ? (t - replay.StartTime) / replay.Duration : 0f;
                player.SeekNormalized(normalized);
                session.PushTarget();

                // Let the water reach the tick; a rewind takes several frames.
                while (controller.ReplayCatchingUp && !_cancelRequested) yield return null;
                if (_cancelRequested) break;

                yield return new WaitForEndOfFrame();

                var request = AsyncGPUReadback.Request(ExportTexture, 0, TextureFormat.BGRA32);
                request.WaitForCompletion();
                if (request.hasError)
                {
                    LastError = "GPU readback failed at frame " + i;
                    failed = true;
                    break;
                }

                request.GetData<byte>().CopyTo(_frameBytes);
                if (!NativeVideoWriter.AppendFrame(_frameBytes, width, height, i))
                {
                    LastError = NativeVideoWriter.LastError;
                    failed = true;
                    break;
                }

                Progress = (i + 1) / (float)frameCount;
            }

            camera.targetTexture = previousTarget;
            player.SeekNormalized(director.TrimIn);
            session.PushTarget();

            if (_cancelRequested || failed)
            {
                NativeVideoWriter.Finish();
                yield return WaitForStatus(NativeVideoWriter.Status.Finished, 10f);
                TryDelete(path);
                if (failed) Fail(LastError);
                else Finish(Localization.Get(Localization.Key.ExportCancelled));
                yield break;
            }

            Stage = Localization.Get(Localization.Key.ExportStageEncoding);
            NativeVideoWriter.Finish();
            yield return WaitForStatus(NativeVideoWriter.Status.Finished, 60f);
            if (NativeVideoWriter.CurrentStatus != NativeVideoWriter.Status.Finished)
            {
                Fail(NativeVideoWriter.LastError.Length > 0 ? NativeVideoWriter.LastError : "encoder did not finish");
                yield break;
            }

            Stage = Localization.Get(Localization.Key.ExportStageSaving);
            NativeVideoWriter.SaveToPhotos(path);
            yield return WaitForStatus(NativeVideoWriter.Status.Saved, 30f);
            var saved = NativeVideoWriter.CurrentStatus == NativeVideoWriter.Status.Saved;

            // Photos denied or failed: the file is still good, so the share
            // sheet still opens and the notice says what happened.
            NativeVideoWriter.Share(path);
            if (saved) Finish(Localization.Get(Localization.Key.ExportSaved));
            else Fail(NativeVideoWriter.LastError.Length > 0 ? NativeVideoWriter.LastError : "Photos save failed");
        }

        private IEnumerator WaitForStatus(NativeVideoWriter.Status wanted, float timeoutSeconds)
        {
            var deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                var status = NativeVideoWriter.CurrentStatus;
                if (status == wanted || status == NativeVideoWriter.Status.Error) yield break;
                yield return null;
            }
        }

        private void Fail(string error)
        {
            LastError = string.IsNullOrEmpty(error) ? "unknown error" : error;
            Cleanup();
            OnNotice?.Invoke(Localization.Format(Localization.Key.ExportFailed, LastError));
        }

        private void Finish(string notice)
        {
            Cleanup();
            OnNotice?.Invoke(notice);
        }

        private void Cleanup()
        {
            IsRunning = false;
            Progress = 0f;
            Stage = string.Empty;
            if (ExportTexture != null)
            {
                ExportTexture.Release();
                UnityEngine.Object.Destroy(ExportTexture);
                ExportTexture = null;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
