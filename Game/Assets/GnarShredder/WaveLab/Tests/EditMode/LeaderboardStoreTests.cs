using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class LeaderboardStoreTests
    {
        private LeaderboardStore _store;

        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteKey("lb.best.ride");
            PlayerPrefs.DeleteKey("lb.best.barrel");
            PlayerPrefs.DeleteKey("lb.time.riding");
            PlayerPrefs.DeleteKey("lb.time.barreled");
            _store = new LeaderboardStore();
        }

        [TearDown]
        public void TearDown()
        {
            _store?.Clear();
        }

        [Test]
        public void InitialState_AllZero()
        {
            Assert.That(_store.BestRide.Hundredths, Is.EqualTo(0));
            Assert.That(_store.BestBarrel.Hundredths, Is.EqualTo(0));
            Assert.That(_store.TimeRiding.Hundredths, Is.EqualTo(0));
            Assert.That(_store.TimeBarreled.Hundredths, Is.EqualTo(0));
        }

        [Test]
        public void TryUpdatePeak_BestRide_AcceptsHigherScore()
        {
            var first = new LeaderboardScore(500);
            var better = new LeaderboardScore(600);

            var result1 = _store.TryUpdatePeak(LeaderboardId.BestRide, first);
            Assert.That(result1, Is.True);
            Assert.That(_store.BestRide.Hundredths, Is.EqualTo(500));

            var result2 = _store.TryUpdatePeak(LeaderboardId.BestRide, better);
            Assert.That(result2, Is.True);
            Assert.That(_store.BestRide.Hundredths, Is.EqualTo(600));
        }

        [Test]
        public void TryUpdatePeak_BestRide_RejectsLowerScore()
        {
            var first = new LeaderboardScore(500);
            var worse = new LeaderboardScore(400);

            _store.TryUpdatePeak(LeaderboardId.BestRide, first);
            var result = _store.TryUpdatePeak(LeaderboardId.BestRide, worse);

            Assert.That(result, Is.False);
            Assert.That(_store.BestRide.Hundredths, Is.EqualTo(500));
        }

        [Test]
        public void TryUpdatePeak_BestRide_RejectsEqualScore()
        {
            var first = new LeaderboardScore(500);
            var equal = new LeaderboardScore(500);

            _store.TryUpdatePeak(LeaderboardId.BestRide, first);
            var result = _store.TryUpdatePeak(LeaderboardId.BestRide, equal);

            Assert.That(result, Is.False);
        }

        [Test]
        public void TryUpdatePeak_BestBarrel_TracksIndependently()
        {
            var rideScore = new LeaderboardScore(1000);
            var barrelScore = new LeaderboardScore(500);

            _store.TryUpdatePeak(LeaderboardId.BestRide, rideScore);
            _store.TryUpdatePeak(LeaderboardId.BestBarrel, barrelScore);

            Assert.That(_store.BestRide.Hundredths, Is.EqualTo(1000));
            Assert.That(_store.BestBarrel.Hundredths, Is.EqualTo(500));
        }

        [Test]
        public void Accumulate_TimeRiding_AddsToTotal()
        {
            var ride1 = new LeaderboardScore(100);
            var ride2 = new LeaderboardScore(200);
            var ride3 = new LeaderboardScore(150);

            var total1 = _store.Accumulate(LeaderboardId.TimeRiding, ride1);
            Assert.That(total1.Hundredths, Is.EqualTo(100));

            var total2 = _store.Accumulate(LeaderboardId.TimeRiding, ride2);
            Assert.That(total2.Hundredths, Is.EqualTo(300));

            var total3 = _store.Accumulate(LeaderboardId.TimeRiding, ride3);
            Assert.That(total3.Hundredths, Is.EqualTo(450));

            Assert.That(_store.TimeRiding.Hundredths, Is.EqualTo(450));
        }

        [Test]
        public void Accumulate_TimeBarreled_TracksIndependently()
        {
            var riding = new LeaderboardScore(1000);
            var barreled = new LeaderboardScore(200);

            _store.Accumulate(LeaderboardId.TimeRiding, riding);
            _store.Accumulate(LeaderboardId.TimeBarreled, barreled);

            Assert.That(_store.TimeRiding.Hundredths, Is.EqualTo(1000));
            Assert.That(_store.TimeBarreled.Hundredths, Is.EqualTo(200));
        }

        [Test]
        public void GetScore_ReturnsCorrectValues()
        {
            _store.TryUpdatePeak(LeaderboardId.BestRide, new LeaderboardScore(100));
            _store.TryUpdatePeak(LeaderboardId.BestBarrel, new LeaderboardScore(200));
            _store.Accumulate(LeaderboardId.TimeRiding, new LeaderboardScore(300));
            _store.Accumulate(LeaderboardId.TimeBarreled, new LeaderboardScore(400));

            Assert.That(_store.GetScore(LeaderboardId.BestRide).Hundredths, Is.EqualTo(100));
            Assert.That(_store.GetScore(LeaderboardId.BestBarrel).Hundredths, Is.EqualTo(200));
            Assert.That(_store.GetScore(LeaderboardId.TimeRiding).Hundredths, Is.EqualTo(300));
            Assert.That(_store.GetScore(LeaderboardId.TimeBarreled).Hundredths, Is.EqualTo(400));
        }

        [Test]
        public void Clear_ResetsAllScores()
        {
            _store.TryUpdatePeak(LeaderboardId.BestRide, new LeaderboardScore(100));
            _store.Accumulate(LeaderboardId.TimeRiding, new LeaderboardScore(500));

            _store.Clear();

            Assert.That(_store.BestRide.Hundredths, Is.EqualTo(0));
            Assert.That(_store.TimeRiding.Hundredths, Is.EqualTo(0));
        }

        [Test]
        public void Persistence_SurvivesReload()
        {
            _store.TryUpdatePeak(LeaderboardId.BestRide, new LeaderboardScore(999));
            _store.Accumulate(LeaderboardId.TimeRiding, new LeaderboardScore(1234));

            var newStore = new LeaderboardStore();

            Assert.That(newStore.BestRide.Hundredths, Is.EqualTo(999));
            Assert.That(newStore.TimeRiding.Hundredths, Is.EqualTo(1234));
        }

        [Test]
        public void TryUpdatePeak_CumulativeId_ReturnsFalse()
        {
            var score = new LeaderboardScore(100);
            var result = _store.TryUpdatePeak(LeaderboardId.TimeRiding, score);

            Assert.That(result, Is.False);
            Assert.That(_store.TimeRiding.Hundredths, Is.EqualTo(0));
        }

        [Test]
        public void Accumulate_PeakId_ReturnsZero()
        {
            var score = new LeaderboardScore(100);
            var result = _store.Accumulate(LeaderboardId.BestRide, score);

            Assert.That(result.Hundredths, Is.EqualTo(0));
            Assert.That(_store.BestRide.Hundredths, Is.EqualTo(0));
        }
    }
}
