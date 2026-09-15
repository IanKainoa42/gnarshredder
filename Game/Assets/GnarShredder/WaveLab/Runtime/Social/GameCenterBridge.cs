using System;
using UnityEngine;
using UnityEngine.SocialPlatforms;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Game Center leaderboards and achievements integration for iOS and macOS.
    /// Uses native Apple GameKit without requiring any external server infrastructure.
    /// </summary>
    public static class GameCenterBridge
    {
        // Legacy leaderboard IDs (deprecated, kept for reference)
        public const string LeaderboardLongestTube = "com.ianrichardson.gnarshredder.longest_tube";
        public const string LeaderboardWaveScore = "com.ianrichardson.gnarshredder.wave_score";
        public const string LeaderboardTopSpeed = "com.ianrichardson.gnarshredder.top_speed";
        public const string LeaderboardLongestRide = "com.ianrichardson.gnarshredder.longest_ride";

        // New approved leaderboard IDs (scores in hundredths of a second, higher is better)
        public const string LeaderboardBestRide = "gnarshredder.best.ride";
        public const string LeaderboardBestBarrel = "gnarshredder.best.barrel";
        public const string LeaderboardTimeRiding = "gnarshredder.time.riding";
        public const string LeaderboardTimeBarreled = "gnarshredder.time.barreled";

        public const string AchievementFirstTube = "com.ianrichardson.gnarshredder.first_tube";
        public const string AchievementDeepBarrel = "com.ianrichardson.gnarshredder.deep_barrel";
        public const string AchievementSpeedDemon = "com.ianrichardson.gnarshredder.speed_demon";
        public const string AchievementPerfectWave = "com.ianrichardson.gnarshredder.perfect_wave";

        private static LeaderboardStore _store;

        public static bool IsAuthenticated => Social.localUser != null && Social.localUser.authenticated;

        /// <summary>
        /// Local leaderboard store for offline play and peak tracking.
        /// </summary>
        public static LeaderboardStore Store => _store ??= new LeaderboardStore();

        /// <summary>
        /// Authenticates the local player with Game Center at launch.
        /// </summary>
        public static void AuthenticateLocalPlayer(Action<bool> onComplete = null)
        {
            try
            {
                Social.localUser.Authenticate(success =>
                {
                    if (success)
                    {
                        Debug.Log($"GameCenter authenticated as: {Social.localUser.userName} ({Social.localUser.id})");
                    }
                    else
                    {
                        Debug.Log("GameCenter authentication failed or was cancelled by user.");
                    }
                    onComplete?.Invoke(success);
                });
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"GameCenter authentication exception: {ex.Message}");
                onComplete?.Invoke(false);
            }
        }

        /// <summary>
        /// Submits completed wave telemetry to Apple Game Center leaderboards.
        /// </summary>
        public static void SubmitRideTelemetry(in RideTelemetry telemetry)
        {
            if (!IsAuthenticated)
            {
                return;
            }

            // Longest Tube (reported in centiseconds: 1.52s -> 152)
            if (telemetry.LongestTubeTime > 0.05f)
            {
                var tubeScore = (long)Math.Round(telemetry.LongestTubeTime * 100f);
                Social.ReportScore(tubeScore, LeaderboardLongestTube, success =>
                {
                    if (success) Debug.Log($"GameCenter: Reported tube score {tubeScore}");
                });
            }

            // Wave Score (reported as 0 to 1000: 8.75 -> 875)
            if (telemetry.WaveScore > 0f)
            {
                var gradeScore = (long)Math.Round(telemetry.WaveScore * 100f);
                Social.ReportScore(gradeScore, LeaderboardWaveScore, null);
            }

            // Top Speed (reported in cm/s for integer precision: 7.2 m/s -> 720)
            if (telemetry.TopSpeed > 0.1f)
            {
                var speedScore = (long)Math.Round(telemetry.TopSpeed * 100f);
                Social.ReportScore(speedScore, LeaderboardTopSpeed, null);
            }

            // Distance (reported in decimeters: 34.2m -> 342)
            if (telemetry.TotalDistance > 0.5f)
            {
                var distanceScore = (long)Math.Round(telemetry.TotalDistance * 10f);
                Social.ReportScore(distanceScore, LeaderboardLongestRide, null);
            }

            // Check Achievements
            EvaluateAchievements(telemetry);
        }

        private static void EvaluateAchievements(in RideTelemetry telemetry)
        {
            if (telemetry.LongestTubeTime >= 1.0f)
            {
                Social.ReportProgress(AchievementFirstTube, 100.0, null);
            }

            if (telemetry.LongestTubeTime >= 3.0f)
            {
                Social.ReportProgress(AchievementDeepBarrel, 100.0, null);
            }

            if (telemetry.TopSpeed >= 8.0f)
            {
                Social.ReportProgress(AchievementSpeedDemon, 100.0, null);
            }

            if (telemetry.WaveScore >= 9.0f)
            {
                Social.ReportProgress(AchievementPerfectWave, 100.0, null);
            }
        }

        /// <summary>
        /// Displays native Apple Game Center leaderboard overlay.
        /// </summary>
        public static void ShowLeaderboardUI()
        {
            if (IsAuthenticated)
            {
                Social.ShowLeaderboardUI();
            }
        }

        /// <summary>
        /// Submits completed ride scores to the four approved leaderboards.
        /// Peak boards only update if the new score beats the local best.
        /// Cumulative boards always accumulate and submit the new total.
        /// </summary>
        public static void SubmitRideScores(in RideTelemetry telemetry)
        {
            var rideDuration = LeaderboardScore.FromSeconds(telemetry.Duration);
            var barrelTime = LeaderboardScore.FromSeconds(telemetry.LongestTubeTime);
            var totalTubeTime = LeaderboardScore.FromSeconds(telemetry.TotalTubeTime);

            // Peak: Longest Ride (submit only if new personal best)
            if (Store.TryUpdatePeak(LeaderboardId.BestRide, rideDuration))
            {
                SubmitScore(LeaderboardBestRide, rideDuration.Hundredths);
            }

            // Peak: Longest Barrel (submit only if new personal best)
            if (Store.TryUpdatePeak(LeaderboardId.BestBarrel, barrelTime))
            {
                SubmitScore(LeaderboardBestBarrel, barrelTime.Hundredths);
            }

            // Cumulative: Most Wave Time (always accumulate)
            var totalRiding = Store.Accumulate(LeaderboardId.TimeRiding, rideDuration);
            SubmitScore(LeaderboardTimeRiding, totalRiding.Hundredths);

            // Cumulative: Most Barrel Time (always accumulate)
            var totalBarreled = Store.Accumulate(LeaderboardId.TimeBarreled, totalTubeTime);
            SubmitScore(LeaderboardTimeBarreled, totalBarreled.Hundredths);
        }

        /// <summary>
        /// Maps a LeaderboardId enum to its Game Center string identifier.
        /// </summary>
        public static string GetLeaderboardIdentifier(LeaderboardId id)
        {
            switch (id)
            {
                case LeaderboardId.BestRide: return LeaderboardBestRide;
                case LeaderboardId.BestBarrel: return LeaderboardBestBarrel;
                case LeaderboardId.TimeRiding: return LeaderboardTimeRiding;
                case LeaderboardId.TimeBarreled: return LeaderboardTimeBarreled;
                default: return string.Empty;
            }
        }

        private static void SubmitScore(string leaderboardId, long score)
        {
            if (!IsAuthenticated || score <= 0)
            {
                return;
            }

            try
            {
                Social.ReportScore(score, leaderboardId, success =>
                {
                    if (success)
                    {
                        Debug.Log($"GameCenter: Reported {leaderboardId} = {score}");
                    }
                    else
                    {
                        Debug.LogWarning($"GameCenter: Failed to report {leaderboardId} = {score}");
                    }
                });
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"GameCenter: Exception reporting {leaderboardId}: {ex.Message}");
            }
        }
    }
}

