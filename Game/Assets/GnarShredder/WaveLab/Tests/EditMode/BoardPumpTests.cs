using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BoardPumpTests
    {
        private const float Frame = 1f / 60f;

        [SetUp]
        public void SetUp()
        {
            ControlTuning.ResetToDefaults();
        }

        [TearDown]
        public void TearDown()
        {
            ControlTuning.ResetToDefaults();
        }

        [Test]
        public void ADipFiresOneStroke()
        {
            var pump = new BoardPump();
            var fired = Run(pump, 0.4f, 0.15f) + Run(pump, 0f, 0.3f);

            Assert.That(fired, Is.EqualTo(1));
            Assert.That(pump.Strokes, Is.EqualTo(1));
        }

        // Holding the device heavy is one stroke, not a stroke every gap.
        [Test]
        public void HoldingTheDipDownIsStillOneStroke()
        {
            var pump = new BoardPump();
            Assert.That(Run(pump, 0.4f, 2f), Is.EqualTo(1));
        }

        [Test]
        public void RepeatedDipsFireRepeatedStrokes()
        {
            var pump = new BoardPump();
            var fired = 0;
            for (var i = 0; i < 3; i++)
            {
                fired += Run(pump, 0.4f, 0.15f);
                fired += Run(pump, -0.1f, 0.35f);
            }

            Assert.That(fired, Is.EqualTo(3));
        }

        // Shaking the device is at most one stroke per minimum gap.
        [Test]
        public void ShakingIsLimitedByTheMinimumGap()
        {
            var pump = new BoardPump();
            var fired = 0;
            var seconds = 1.2f;
            for (var t = 0f; t < seconds; t += Frame)
            {
                // A 12 Hz rattle, well past anything a pump could be.
                var load = Mathf.Sin(t * 2f * Mathf.PI * 12f) * 0.8f;
                if (pump.Step(load, Frame))
                {
                    fired++;
                }
            }

            Assert.That(fired, Is.LessThanOrEqualTo(Mathf.CeilToInt(seconds / ControlTuning.PumpMinInterval)));
        }

        // A sideways rock to steer is perpendicular to gravity and must not
        // pump; only load along gravity counts, whichever way it is signed.
        [Test]
        public void OnlyLoadAlongGravityCounts()
        {
            var gravity = new Vector3(-0.6f, 0f, -0.8f);
            var sideways = new Vector3(0f, 0.5f, 0f);
            var along = gravity * 0.3f;

            Assert.That(BoardPump.LoadAlongGravity(sideways, gravity), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(BoardPump.LoadAlongGravity(along, gravity), Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(BoardPump.LoadAlongGravity(-along, -gravity), Is.EqualTo(0.3f).Within(1e-4f),
                "flipping the sign convention of both halves must not flip the load");
            Assert.That(BoardPump.LoadAlongGravity(along, Vector3.zero), Is.EqualTo(0f));
        }

        [Test]
        public void ADeeperDipIsABiggerStroke()
        {
            var light = new BoardPump();
            Run(light, 0.18f, 0.15f);
            var deep = new BoardPump();
            Run(deep, 0.6f, 0.15f);

            Assert.That(deep.Envelope, Is.GreaterThan(light.Envelope));
            Assert.That(deep.Envelope, Is.LessThanOrEqualTo(1f));
        }

        [Test]
        public void TheStrokeRunsOutOverTheStrokeLength()
        {
            var pump = new BoardPump();
            Assert.That(pump.Kick(1f), Is.True);
            Assert.That(pump.Envelope, Is.EqualTo(1f));

            pump.Decay(ControlTuning.PumpStrokeSeconds * 0.5f);
            Assert.That(pump.Envelope, Is.EqualTo(0.5f).Within(1e-3f));

            pump.Decay(ControlTuning.PumpStrokeSeconds);
            Assert.That(pump.Envelope, Is.EqualTo(0f));
        }

        [Test]
        public void KeyStrokesHonourTheMinimumGap()
        {
            var pump = new BoardPump();
            Assert.That(pump.Kick(BoardPump.KeyStrokeStrength), Is.True);
            Assert.That(pump.Kick(BoardPump.KeyStrokeStrength), Is.False);

            pump.Decay(ControlTuning.PumpMinInterval);
            Assert.That(pump.Kick(BoardPump.KeyStrokeStrength), Is.True);
            Assert.That(pump.Strokes, Is.EqualTo(2));
        }

        // The pop-up press must not land as a pump: suppressing mid-press
        // drops the stroke and holds off a new one until the press lets go.
        [Test]
        public void SuppressHoldsOffUntilThePressLetsGo()
        {
            var pump = new BoardPump();
            Run(pump, 0.4f, 0.15f);
            Assert.That(pump.Envelope, Is.GreaterThan(0f));

            pump.Suppress();
            Assert.That(pump.Envelope, Is.EqualTo(0f));
            Assert.That(Run(pump, 0.4f, 1f), Is.EqualTo(0), "a press still held through the pop-up is not a stroke");

            Run(pump, 0f, 0.3f);
            Assert.That(Run(pump, 0.4f, 0.15f), Is.EqualTo(1), "the next real dip still pumps");
        }

        [Test]
        public void ResetClearsTheStroke()
        {
            var pump = new BoardPump();
            Run(pump, 0.4f, 0.15f);
            pump.Reset();

            Assert.That(pump.Envelope, Is.EqualTo(0f));
            Assert.That(pump.Load, Is.EqualTo(0f));
            Assert.That(pump.Kick(1f), Is.True, "a reset pump must not still be waiting out the gap");
        }

        private static int Run(BoardPump pump, float load, float seconds)
        {
            var fired = 0;
            for (var t = 0f; t < seconds; t += Frame)
            {
                if (pump.Step(load, Frame))
                {
                    fired++;
                }
            }

            return fired;
        }
    }
}
