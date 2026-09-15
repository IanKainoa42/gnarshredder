using System;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Pure value type representing a leaderboard score in hundredths of a second.
    /// Unit-testable without GameKit dependencies.
    /// </summary>
    public readonly struct LeaderboardScore : IEquatable<LeaderboardScore>, IComparable<LeaderboardScore>
    {
        /// <summary>Score value in hundredths of a second.</summary>
        public readonly long Hundredths;

        public LeaderboardScore(long hundredths)
        {
            Hundredths = Math.Max(0, hundredths);
        }

        /// <summary>Create a score from a time in seconds.</summary>
        public static LeaderboardScore FromSeconds(float seconds)
        {
            var hundredths = (long)Math.Round(seconds * 100.0);
            return new LeaderboardScore(hundredths);
        }

        /// <summary>Returns the score as seconds.</summary>
        public float ToSeconds() => Hundredths / 100f;

        /// <summary>Returns the better of two peak scores (higher wins).</summary>
        public static LeaderboardScore Peak(LeaderboardScore current, LeaderboardScore candidate)
        {
            return candidate.Hundredths > current.Hundredths ? candidate : current;
        }

        /// <summary>Accumulates a new score onto the existing total.</summary>
        public static LeaderboardScore Accumulate(LeaderboardScore total, LeaderboardScore addition)
        {
            return new LeaderboardScore(total.Hundredths + addition.Hundredths);
        }

        public static readonly LeaderboardScore Zero = new LeaderboardScore(0);

        public bool Equals(LeaderboardScore other) => Hundredths == other.Hundredths;
        public override bool Equals(object obj) => obj is LeaderboardScore other && Equals(other);
        public override int GetHashCode() => Hundredths.GetHashCode();
        public int CompareTo(LeaderboardScore other) => Hundredths.CompareTo(other.Hundredths);

        public static bool operator ==(LeaderboardScore a, LeaderboardScore b) => a.Hundredths == b.Hundredths;
        public static bool operator !=(LeaderboardScore a, LeaderboardScore b) => a.Hundredths != b.Hundredths;
        public static bool operator <(LeaderboardScore a, LeaderboardScore b) => a.Hundredths < b.Hundredths;
        public static bool operator >(LeaderboardScore a, LeaderboardScore b) => a.Hundredths > b.Hundredths;
        public static bool operator <=(LeaderboardScore a, LeaderboardScore b) => a.Hundredths <= b.Hundredths;
        public static bool operator >=(LeaderboardScore a, LeaderboardScore b) => a.Hundredths >= b.Hundredths;

        public override string ToString() => $"{ToSeconds():F2}s ({Hundredths} cs)";
    }
}
