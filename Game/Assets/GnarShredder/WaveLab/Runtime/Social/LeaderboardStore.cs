using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Local persistent cache for leaderboard scores.
    /// Tracks peak (best) and cumulative (lifetime) scores.
    /// Scores sync to Game Center when signed in; offline play accumulates normally.
    /// </summary>
    public sealed class LeaderboardStore
    {
        private const string KeyBestRide = "lb.best.ride";
        private const string KeyBestBarrel = "lb.best.barrel";
        private const string KeyTimeRiding = "lb.time.riding";
        private const string KeyTimeBarreled = "lb.time.barreled";

        public LeaderboardScore BestRide { get; private set; }
        public LeaderboardScore BestBarrel { get; private set; }
        public LeaderboardScore TimeRiding { get; private set; }
        public LeaderboardScore TimeBarreled { get; private set; }

        public LeaderboardStore()
        {
            Load();
        }

        /// <summary>
        /// Updates a peak leaderboard (only if new score beats current).
        /// Returns true if the score was a new personal best.
        /// </summary>
        public bool TryUpdatePeak(LeaderboardId id, LeaderboardScore candidate)
        {
            switch (id)
            {
                case LeaderboardId.BestRide:
                    if (candidate > BestRide)
                    {
                        BestRide = candidate;
                        Save();
                        return true;
                    }
                    return false;

                case LeaderboardId.BestBarrel:
                    if (candidate > BestBarrel)
                    {
                        BestBarrel = candidate;
                        Save();
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }

        /// <summary>
        /// Updates a cumulative leaderboard (always accumulates).
        /// Returns the new total.
        /// </summary>
        public LeaderboardScore Accumulate(LeaderboardId id, LeaderboardScore addition)
        {
            switch (id)
            {
                case LeaderboardId.TimeRiding:
                    TimeRiding = LeaderboardScore.Accumulate(TimeRiding, addition);
                    Save();
                    return TimeRiding;

                case LeaderboardId.TimeBarreled:
                    TimeBarreled = LeaderboardScore.Accumulate(TimeBarreled, addition);
                    Save();
                    return TimeBarreled;

                default:
                    return LeaderboardScore.Zero;
            }
        }

        /// <summary>
        /// Gets the current score for a leaderboard.
        /// </summary>
        public LeaderboardScore GetScore(LeaderboardId id)
        {
            switch (id)
            {
                case LeaderboardId.BestRide: return BestRide;
                case LeaderboardId.BestBarrel: return BestBarrel;
                case LeaderboardId.TimeRiding: return TimeRiding;
                case LeaderboardId.TimeBarreled: return TimeBarreled;
                default: return LeaderboardScore.Zero;
            }
        }

        /// <summary>Clears all stored scores. Useful for testing.</summary>
        public void Clear()
        {
            BestRide = LeaderboardScore.Zero;
            BestBarrel = LeaderboardScore.Zero;
            TimeRiding = LeaderboardScore.Zero;
            TimeBarreled = LeaderboardScore.Zero;
            Save();
        }

        private void Load()
        {
            BestRide = new LeaderboardScore(PlayerPrefs.GetInt(KeyBestRide, 0));
            BestBarrel = new LeaderboardScore(PlayerPrefs.GetInt(KeyBestBarrel, 0));
            TimeRiding = new LeaderboardScore(PlayerPrefs.GetInt(KeyTimeRiding, 0));
            TimeBarreled = new LeaderboardScore(PlayerPrefs.GetInt(KeyTimeBarreled, 0));
        }

        private void Save()
        {
            PlayerPrefs.SetInt(KeyBestRide, (int)BestRide.Hundredths);
            PlayerPrefs.SetInt(KeyBestBarrel, (int)BestBarrel.Hundredths);
            PlayerPrefs.SetInt(KeyTimeRiding, (int)TimeRiding.Hundredths);
            PlayerPrefs.SetInt(KeyTimeBarreled, (int)TimeBarreled.Hundredths);
            PlayerPrefs.Save();
        }
    }
}
