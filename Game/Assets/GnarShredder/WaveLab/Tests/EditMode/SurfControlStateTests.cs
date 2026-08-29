using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class SurfControlStateTests
    {
        [Test]
        public void ReleasingPopTransitionsFromPoppingToStanding()
        {
            var state = SurfControlState.Paddling;

            state = state.Advance(paddleHeld: true, popHeld: true);
            state = state.Advance(paddleHeld: true, popHeld: false);

            Assert.That(state, Is.EqualTo(SurfControlState.Standing));
        }

        [Test]
        public void SprintCannotCreatePaddleThrustWithoutPaddleHeld()
        {
            var input = SurfInputState.Create(
                paddleHeld: false,
                sprintHeld: true,
                popHeld: false,
                trace: Vector2.zero);

            Assert.That(input.PaddleMultiplier, Is.EqualTo(0f));
        }

        [Test]
        public void TraceSteeringIsBoundedToAUnitRequest()
        {
            var input = SurfInputState.Create(
                paddleHeld: true,
                sprintHeld: false,
                popHeld: false,
                trace: new Vector2(8f, 6f));

            Assert.That(input.SteerRequest.x, Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(input.SteerRequest.y, Is.EqualTo(0.6f).Within(1e-5f));
        }

        [Test]
        public void TuningReplacesNonFiniteSteeringTorqueWithSafeValue()
        {
            var tuning = new SurfboardTuning(maximumSteerTorque: float.NaN).Validated();

            Assert.That(tuning.MaximumSteerTorque, Is.GreaterThan(0f));
            Assert.That(float.IsFinite(tuning.MaximumSteerTorque), Is.True);
        }
    }
}
