using NUnit.Framework;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class LeaderboardScoreTests
    {
        [Test]
        public void FromSeconds_ConvertsToHundredths()
        {
            var score = LeaderboardScore.FromSeconds(1.52f);
            Assert.That(score.Hundredths, Is.EqualTo(152));
        }

        [Test]
        public void FromSeconds_RoundsCorrectly()
        {
            var score = LeaderboardScore.FromSeconds(1.525f);
            Assert.That(score.Hundredths, Is.EqualTo(152).Or.EqualTo(153));
        }

        [Test]
        public void ToSeconds_ConvertsBackCorrectly()
        {
            var score = new LeaderboardScore(152);
            Assert.That(score.ToSeconds(), Is.EqualTo(1.52f));
        }

        [Test]
        public void Negative_ClampedToZero()
        {
            var score = new LeaderboardScore(-100);
            Assert.That(score.Hundredths, Is.EqualTo(0));
        }

        [Test]
        public void Zero_IsZeroHundredths()
        {
            Assert.That(LeaderboardScore.Zero.Hundredths, Is.EqualTo(0));
        }

        [Test]
        public void Peak_ReturnsHigherScore()
        {
            var current = new LeaderboardScore(100);
            var betterCandidate = new LeaderboardScore(150);
            var worseCandidate = new LeaderboardScore(50);

            var result1 = LeaderboardScore.Peak(current, betterCandidate);
            Assert.That(result1.Hundredths, Is.EqualTo(150));

            var result2 = LeaderboardScore.Peak(current, worseCandidate);
            Assert.That(result2.Hundredths, Is.EqualTo(100));
        }

        [Test]
        public void Peak_ReturnsCurrentWhenEqual()
        {
            var current = new LeaderboardScore(100);
            var equal = new LeaderboardScore(100);

            var result = LeaderboardScore.Peak(current, equal);
            Assert.That(result.Hundredths, Is.EqualTo(100));
        }

        [Test]
        public void Accumulate_AddsBothScores()
        {
            var total = new LeaderboardScore(500);
            var addition = new LeaderboardScore(123);

            var result = LeaderboardScore.Accumulate(total, addition);
            Assert.That(result.Hundredths, Is.EqualTo(623));
        }

        [Test]
        public void Accumulate_FromZero()
        {
            var total = LeaderboardScore.Zero;
            var addition = new LeaderboardScore(100);

            var result = LeaderboardScore.Accumulate(total, addition);
            Assert.That(result.Hundredths, Is.EqualTo(100));
        }

        [Test]
        public void Comparison_Operators()
        {
            var a = new LeaderboardScore(100);
            var b = new LeaderboardScore(200);
            var c = new LeaderboardScore(100);

            Assert.That(a < b, Is.True);
            Assert.That(b > a, Is.True);
            Assert.That(a <= c, Is.True);
            Assert.That(a >= c, Is.True);
            Assert.That(a == c, Is.True);
            Assert.That(a != b, Is.True);
        }

        [Test]
        public void Equality_ValueBased()
        {
            var a = new LeaderboardScore(152);
            var b = new LeaderboardScore(152);

            Assert.That(a.Equals(b), Is.True);
            Assert.That(a.Equals((object)b), Is.True);
            Assert.That(a.GetHashCode(), Is.EqualTo(b.GetHashCode()));
        }

        [Test]
        public void CompareTo_OrdersCorrectly()
        {
            var low = new LeaderboardScore(100);
            var high = new LeaderboardScore(200);
            var equal = new LeaderboardScore(100);

            Assert.That(low.CompareTo(high), Is.LessThan(0));
            Assert.That(high.CompareTo(low), Is.GreaterThan(0));
            Assert.That(low.CompareTo(equal), Is.EqualTo(0));
        }

        [Test]
        public void ToString_FormatsCorrectly()
        {
            var score = new LeaderboardScore(152);
            var str = score.ToString();

            Assert.That(str, Does.Contain("1.52"));
            Assert.That(str, Does.Contain("152"));
        }
    }
}
