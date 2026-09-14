using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Drives playback of a recorded wave ride.
    /// Supports timeline scrubbing, variable slow-motion, and playback loop control.
    /// </summary>
    public sealed class WaveReplayPlayer
    {
        public bool IsPlaying { get; private set; }

        public float CurrentTime { get; private set; }

        public float PlaybackSpeed { get; set; } = 1.0f;

        public WaveReplayData ActiveReplay => _replay;

        public ReplayFrame CurrentFrame { get; private set; }

        public float NormalizedProgress =>
            _replay != null && _replay.Duration > 0.01f
                ? Mathf.Clamp01((CurrentTime - _replay.StartTime) / _replay.Duration)
                : 0f;

        private WaveReplayData _replay;

        public void LoadReplay(WaveReplayData replay)
        {
            _replay = replay;
            if (_replay != null && _replay.Frames.Count > 0)
            {
                CurrentTime = _replay.StartTime;
                CurrentFrame = _replay.Frames[0];
            }
            IsPlaying = false;
        }

        public void Play()
        {
            if (_replay != null && _replay.Frames.Count > 0)
            {
                IsPlaying = true;
            }
        }

        public void Pause()
        {
            IsPlaying = false;
        }

        public void SeekNormalized(float progress)
        {
            if (_replay == null || _replay.Duration <= 0.01f) return;

            CurrentTime = _replay.StartTime + Mathf.Clamp01(progress) * _replay.Duration;
            CurrentFrame = _replay.Sample(CurrentTime);
        }

        public void Step(float deltaTime)
        {
            if (!IsPlaying || _replay == null || _replay.Frames.Count == 0) return;

            CurrentTime += deltaTime * PlaybackSpeed;
            var endTime = _replay.StartTime + _replay.Duration;

            if (CurrentTime >= endTime)
            {
                CurrentTime = endTime;
                IsPlaying = false; // Finished playback
            }

            CurrentFrame = _replay.Sample(CurrentTime);
        }
    }
}
