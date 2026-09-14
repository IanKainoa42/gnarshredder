using NUnit.Framework;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BoardCatalogTests
    {
        [Test]
        public void DefaultQuiverHasThrusterUnlockedAndOthersLocked()
        {
            var catalog = new BoardCatalog();
            catalog.ResetUnlocksForTesting();

            Assert.That(catalog.Boards.Count, Is.GreaterThanOrEqualTo(5));

            var thruster = catalog.Boards[0];
            Assert.That(thruster.Shape, Is.EqualTo(BoardShapeKind.Thruster));
            Assert.That(catalog.IsUnlocked(thruster), Is.True);
            Assert.That(catalog.ActiveBoard.Id, Is.EqualTo(thruster.Id));

            var fish = catalog.Boards[1];
            Assert.That(fish.Shape, Is.EqualTo(BoardShapeKind.RetroFish));
            Assert.That(catalog.IsUnlocked(fish), Is.False);
        }

        [Test]
        public void UnlockingBoardAllowsSelectionAndSwapsTuning()
        {
            var catalog = new BoardCatalog();
            catalog.ResetUnlocksForTesting();

            var fish = catalog.Boards[1];
            Assert.That(catalog.TrySelectBoard(fish.Id), Is.False);

            catalog.Unlock(fish.Id);
            Assert.That(catalog.IsUnlocked(fish), Is.True);

            var selected = catalog.TrySelectBoard(fish.Id);
            Assert.That(selected, Is.True);
            Assert.That(catalog.ActiveBoard.Id, Is.EqualTo(fish.Id));

            // Verify fish tuning reflects loose twin-fin attributes (lower lateral grip, higher buoyancy)
            var thrusterTuning = SurfboardTuning.Default;
            Assert.That(catalog.ActiveBoard.Tuning.BuoyancyStrength, Is.GreaterThan(thrusterTuning.BuoyancyStrength));
            Assert.That(catalog.ActiveBoard.Tuning.LateralGrip, Is.LessThan(thrusterTuning.LateralGrip));
        }
    }
}
