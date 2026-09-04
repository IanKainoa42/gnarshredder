using NUnit.Framework;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BreakerClassifierTests
    {
        [Test]
        public void BreakerUsesHysteresisInsteadOfOneTickFlicker()
        {
            var classifier = new BreakerClassifier();
            var state = BreakerCellState.None;

            state = classifier.Advance(state, new BreakerInputs(0.82f, 0.42f, 1.05f), 1f / 60f);
            Assert.That(state.Phase, Is.EqualTo(BreakerPhase.Onset));

            state = classifier.Advance(state, new BreakerInputs(0.70f, 0.20f, 0.85f), 1f / 60f);
            Assert.That(state.Phase, Is.Not.EqualTo(BreakerPhase.None));
        }

        [Test]
        public void TwoStrongTicksPromoteOnsetToActive()
        {
            var classifier = new BreakerClassifier();
            var strong = new BreakerInputs(0.82f, 0.42f, 1.05f);

            var state = classifier.Advance(BreakerCellState.None, strong, 1f / 60f);
            state = classifier.Advance(state, strong, 1f / 60f);

            Assert.That(state.Phase, Is.EqualTo(BreakerPhase.Active));
            Assert.That(state.RollerEnergy, Is.GreaterThan(0f));
        }

        [Test]
        public void LifecycleAdvancesInOrderAndEventuallyClears()
        {
            var classifier = new BreakerClassifier();
            // Froude 0.6: a depth-averaged crest speed, half again over the
            // onset threshold. The kinematic 1.2 of the old fixture sat 0.8
            // above the threshold and pumped roller energy the bore then took
            // over three seconds to shed.
            var strong = new BreakerInputs(0.9f, 0.5f, 0.6f);
            var weak = new BreakerInputs(0.2f, 0.05f, 0.1f);
            var state = BreakerCellState.None;
            var highestPhase = BreakerPhase.None;

            for (var tick = 0; tick < 180; tick++)
            {
                state = classifier.Advance(state, tick < 40 ? strong : weak, 1f / 60f);
                if (state.Phase > highestPhase)
                {
                    highestPhase = state.Phase;
                }
            }

            Assert.That(highestPhase, Is.EqualTo(BreakerPhase.Dissipated));
            Assert.That(state.Phase, Is.EqualTo(BreakerPhase.None));
            Assert.That(state.RollerEnergy, Is.LessThan(0.02f));
        }

        [Test]
        public void BoreRollerEnergyUsesOnePointFiveSecondHalfLife()
        {
            var classifier = new BreakerClassifier();
            var initial = new BreakerCellState(BreakerPhase.Bore, 0f, 1f, 0, 0);
            var weak = new BreakerInputs(0.6f, 0.1f, 0.2f);
            var state = initial;

            for (var tick = 0; tick < 90; tick++)
            {
                state = classifier.Advance(state, weak, 1f / 60f);
            }

            Assert.That(state.RollerEnergy, Is.EqualTo(0.5f).Within(0.01f));
        }
    }
}
