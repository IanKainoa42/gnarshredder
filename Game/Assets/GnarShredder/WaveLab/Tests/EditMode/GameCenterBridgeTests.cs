using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class GameCenterBridgeTests
    {
        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteKey("lb.best.ride");
            PlayerPrefs.DeleteKey("lb.best.barrel");
            PlayerPrefs.DeleteKey("lb.time.riding");
            PlayerPrefs.DeleteKey("lb.time.barreled");
        }

        [TearDown]
        public void TearDown()
        {
            GameCenterBridge.Store.Clear();
        }

        [Test]
        public void LeaderboardIdentifiers_AreCorrect()
        {
            Assert.That(GameCenterBridge.LeaderboardBestRide, Is.EqualTo("gnarshredder.best.ride"));
            Assert.That(GameCenterBridge.LeaderboardBestBarrel, Is.EqualTo("gnarshredder.best.barrel"));
            Assert.That(GameCenterBridge.LeaderboardTimeRiding, Is.EqualTo("gnarshredder.time.riding"));
            Assert.That(GameCenterBridge.LeaderboardTimeBarreled, Is.EqualTo("gnarshredder.time.barreled"));
        }

        [Test]
        public void GetLeaderboardIdentifier_MapsEnumToString()
        {
            Assert.That(GameCenterBridge.GetLeaderboardIdentifier(LeaderboardId.BestRide),
                Is.EqualTo("gnarshredder.best.ride"));
            Assert.That(GameCenterBridge.GetLeaderboardIdentifier(LeaderboardId.BestBarrel),
                Is.EqualTo("gnarshredder.best.barrel"));
            Assert.That(GameCenterBridge.GetLeaderboardIdentifier(LeaderboardId.TimeRiding),
                Is.EqualTo("gnarshredder.time.riding"));
            Assert.That(GameCenterBridge.GetLeaderboardIdentifier(LeaderboardId.TimeBarreled),
                Is.EqualTo("gnarshredder.time.barreled"));
        }

        [Test]
        public void Store_IsNotNull()
        {
            Assert.That(GameCenterBridge.Store, Is.Not.Null);
        }

        [Test]
        public void SubmitRideScores_UpdatesLocalStore()
        {
            var telemetry = new RideTelemetry
            {
                Duration = 10.5f,
                LongestTubeTime = 3.25f,
                TotalTubeTime = 5.0f
            };

            GameCenterBridge.SubmitRideScores(telemetry);

            Assert.That(GameCenterBridge.Store.BestRide.Hundredths, Is.EqualTo(1050));
            Assert.That(GameCenterBridge.Store.BestBarrel.Hundredths, Is.EqualTo(325));
            Assert.That(GameCenterBridge.Store.TimeRiding.Hundredths, Is.EqualTo(1050));
            Assert.That(GameCenterBridge.Store.TimeBarreled.Hundredths, Is.EqualTo(500));
        }

        [Test]
        public void SubmitRideScores_PeakOnlyImproves()
        {
            var firstRide = new RideTelemetry { Duration = 10.0f, LongestTubeTime = 3.0f, TotalTubeTime = 4.0f };
            var shorterRide = new RideTelemetry { Duration = 5.0f, LongestTubeTime = 1.0f, TotalTubeTime = 2.0f };

            GameCenterBridge.SubmitRideScores(firstRide);
            GameCenterBridge.SubmitRideScores(shorterRide);

            Assert.That(GameCenterBridge.Store.BestRide.Hundredths, Is.EqualTo(1000));
            Assert.That(GameCenterBridge.Store.BestBarrel.Hundredths, Is.EqualTo(300));
        }

        [Test]
        public void SubmitRideScores_CumulativeAlwaysAdds()
        {
            var ride1 = new RideTelemetry { Duration = 10.0f, TotalTubeTime = 2.0f };
            var ride2 = new RideTelemetry { Duration = 5.0f, TotalTubeTime = 1.0f };
            var ride3 = new RideTelemetry { Duration = 8.0f, TotalTubeTime = 3.0f };

            GameCenterBridge.SubmitRideScores(ride1);
            GameCenterBridge.SubmitRideScores(ride2);
            GameCenterBridge.SubmitRideScores(ride3);

            Assert.That(GameCenterBridge.Store.TimeRiding.Hundredths, Is.EqualTo(2300));
            Assert.That(GameCenterBridge.Store.TimeBarreled.Hundredths, Is.EqualTo(600));
        }

        [Test]
        public void SubmitRideScores_ZeroDuration_StillProcessesCumulative()
        {
            var zeroRide = new RideTelemetry { Duration = 0f, TotalTubeTime = 0f };
            GameCenterBridge.SubmitRideScores(zeroRide);

            Assert.That(GameCenterBridge.Store.TimeRiding.Hundredths, Is.EqualTo(0));
            Assert.That(GameCenterBridge.Store.TimeBarreled.Hundredths, Is.EqualTo(0));
        }
    }
}
