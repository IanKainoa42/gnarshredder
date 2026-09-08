using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// The registry is static mutable state, which is the price of a panel that
    /// can move a dial while the wave is running. Every test here restores the
    /// defaults in TearDown: without it a threshold left at a test value leaks
    /// into whatever pose or physics fixture NUnit runs next, and the failure
    /// lands somewhere with no connection to this file.
    /// </summary>
    public sealed class ControlTuningTests
    {
        [TearDown]
        public void Restore()
        {
            ControlTuning.ResetToDefaults();
            // The prefs round-trip test writes the real player prefs of whoever
            // runs the suite. Leaving a key behind would hand the next launch of
            // the editor a tuning nobody chose.
            ControlTuning.Forget();
        }

        private static void SetByKey(string key, float value)
        {
            foreach (var dial in ControlTuning.Dials)
            {
                if (dial.Key != key)
                {
                    continue;
                }

                dial.Set(value);
                return;
            }

            Assert.Fail($"no dial registered under {key}");
        }

        [Test]
        public void EveryDialRoundTripsThroughItsOwnGetterAndSetter()
        {
            foreach (var dial in ControlTuning.Dials)
            {
                // Off-default in a direction the range certainly allows, so the
                // check cannot pass by writing the value that was already there.
                var probe = Mathf.Lerp(dial.Minimum, dial.Maximum, 0.37f);
                dial.Set(probe);
                Assert.That(dial.Get(), Is.EqualTo(probe).Within(1e-4f), $"{dial.Key} did not take its own write");
            }
        }

        [Test]
        public void KeysAreUniqueBecauseTheyNameThePlayerPrefsEntry()
        {
            var seen = new HashSet<string>();
            foreach (var dial in ControlTuning.Dials)
            {
                Assert.That(seen.Add(dial.Key), Is.True, $"duplicate dial key {dial.Key}");
            }
        }

        [Test]
        public void EveryDefaultSitsInsideItsOwnSliderRange()
        {
            // A default outside the range is a dial the player can never put
            // back, since the slider cannot reach the value Reset restores.
            foreach (var dial in ControlTuning.Dials)
            {
                Assert.That(dial.Default, Is.GreaterThanOrEqualTo(dial.Minimum), $"{dial.Key} default is under its floor");
                Assert.That(dial.Default, Is.LessThanOrEqualTo(dial.Maximum), $"{dial.Key} default is over its ceiling");
                Assert.That(dial.Minimum, Is.LessThan(dial.Maximum), $"{dial.Key} has an empty range");
            }
        }

        [Test]
        public void EverythingReadsAsDefaultUntilSomethingMoves()
        {
            Assert.That(ControlTuning.ChangedCount, Is.Zero);
            foreach (var dial in ControlTuning.Dials)
            {
                Assert.That(dial.IsDefault, Is.True, $"{dial.Key} does not report its own default");
            }
        }

        [Test]
        public void ResetPutsEveryDialBack()
        {
            foreach (var dial in ControlTuning.Dials)
            {
                dial.Set(Mathf.Lerp(dial.Minimum, dial.Maximum, 0.81f));
            }

            Assert.That(ControlTuning.ChangedCount, Is.EqualTo(ControlTuning.Dials.Count));
            ControlTuning.ResetToDefaults();
            Assert.That(ControlTuning.ChangedCount, Is.Zero);
        }

        [Test]
        public void TheBoardDialsReachTheStructThePhysicsActuallyReads()
        {
            // The board group writes into a struct field, not a property. A
            // property returning a copy would swallow every one of these
            // setters silently, which is the failure this locks down.
            SetByKey("steerTorque", 200f);
            Assert.That(ControlTuning.Board.SteerTorque, Is.EqualTo(200f).Within(1e-4f));

            SetByKey("paddleThrust", 120f);
            Assert.That(ControlTuning.Board.PaddleThrust, Is.EqualTo(120f).Within(1e-4f));
        }

        [Test]
        public void ThePoseAndGestureDialsReachTheirOldConstantNames()
        {
            // Those constants became forwarding properties. Every call site and
            // every other test still reads them by their original names, so the
            // forwarding is the thing that has to hold.
            SetByKey("popUpSpeed", 4.2f);
            Assert.That(RiderPoseSolver.PopUpSpeed, Is.EqualTo(4.2f).Within(1e-4f));
            Assert.That(SurfAssist.ReleaseSpeed, Is.EqualTo(4.2f).Within(1e-4f),
                "SurfAssist releases at the pop-up speed and has to follow it");

            SetByKey("dropSpeed", 0.8f);
            Assert.That(RiderPoseSolver.DropSpeed, Is.EqualTo(0.8f).Within(1e-4f));

            SetByKey("crouchSeconds", 1.1f);
            Assert.That(RiderPoseSolver.CrouchSeconds, Is.EqualTo(1.1f).Within(1e-4f));

            SetByKey("tiltSensitivity", 2f);
            Assert.That(DeviceTilt.Sensitivity, Is.EqualTo(2f).Within(1e-4f));

            SetByKey("oarSteerRate", 12f);
            Assert.That(OarPaddle.SteerRatePerSecond, Is.EqualTo(12f).Within(1e-4f));

            SetByKey("oarHold", 0.5f);
            Assert.That(OarPaddle.HoldSeconds, Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void TheWaveLipDialsReachBarrelLipBuilder()
        {
            SetByKey("lipThrow", 0.85f);
            Assert.That(BarrelLipBuilder.ThrowFraction, Is.EqualTo(0.85f).Within(1e-4f));

            SetByKey("lipMaxAspect", 3.0f);
            Assert.That(BarrelLipBuilder.MaxAspect, Is.EqualTo(3.0f).Within(1e-4f));

            SetByKey("lipMinAspect", 1.2f);
            Assert.That(BarrelLipBuilder.MinAspect, Is.EqualTo(1.2f).Within(1e-4f));

            SetByKey("lipHeight", 0.65f);
            Assert.That(BarrelLipBuilder.RadiusPerFace, Is.EqualTo(0.65f).Within(1e-4f));

            SetByKey("lipCurlAngle", 290f);
            Assert.That(BarrelLipBuilder.MaxSweepDegrees, Is.EqualTo(290f).Within(1e-4f));
            Assert.That(BarrelLipBuilder.MaxSweep, Is.EqualTo(290f * Mathf.Deg2Rad).Within(1e-4f));

            SetByKey("lipRunLength", 14f);
            Assert.That(BarrelLipBuilder.RunTaperEnd, Is.EqualTo(14f).Within(1e-4f));
        }

        [Test]
        public void MovingADialActuallyChangesWhatThePoseSolverDecides()
        {
            // The point of the whole panel: a number moved here has to land in
            // behaviour. At the shipped threshold this speed stands nobody up.
            const float speed = 2.0f;
            Assert.That(
                RiderPoseSolver.Select(speed, 0f, true, standing: true),
                Is.EqualTo(RiderPose.Prone));

            SetByKey("popUpSpeed", 1.5f);
            Assert.That(
                RiderPoseSolver.Select(speed, 0f, true, standing: true),
                Is.Not.EqualTo(RiderPose.Prone),
                "lowering the pop-up speed did not reach the solver");
        }

        [Test]
        public void DescribeReportsOnlyWhatMovedAndSaysWhatItWas()
        {
            Assert.That(ControlTuning.Describe(), Does.Contain("default"),
                "an untouched set has to say so rather than print nothing");

            SetByKey("steerTorque", 210f);
            var text = ControlTuning.Describe();
            Assert.That(text, Does.Contain("steerTorque"));
            Assert.That(text, Does.Contain("210"));
            Assert.That(text, Does.Contain("115"), "the line has to carry the value it replaced");
            Assert.That(text, Does.Not.Contain("paddleThrust"),
                "an unchanged dial in the export buries the ones that matter");
        }

        [Test]
        public void SavingStoresOnlyWhatMovedSoShippedDefaultsStayLive()
        {
            // A dial at its default is an absent key, not a stored copy of the
            // shipped number. Otherwise one Save pins every default a player
            // never touched, and a value I retune in a later build never
            // reaches them.
            SetByKey("steerTorque", 210f);
            ControlTuning.Save();
            Assert.That(PlayerPrefs.HasKey("wavelab.control.steerTorque"), Is.True);
            Assert.That(PlayerPrefs.HasKey("wavelab.control.paddleThrust"), Is.False,
                "an untouched dial was written to disk");

            ControlTuning.Load();
            Assert.That(ControlTuning.Board.SteerTorque, Is.EqualTo(210f).Within(1e-4f));

            // Reset All: back to stock, and durable without waiting for Close.
            ControlTuning.ResetToDefaults();
            ControlTuning.Forget();
            Assert.That(PlayerPrefs.HasKey("wavelab.control.steerTorque"), Is.False);

            ControlTuning.Load();
            Assert.That(ControlTuning.ChangedCount, Is.Zero);
        }

        [Test]
        public void TheClipboardExportIsPlainAscii()
        {
            // systemCopyBuffer reaches the macOS pasteboard in a single-byte
            // encoding: an em dash in here arrives as one stray 0xD1 and the
            // pasted report opens with a mojibake character.
            SetByKey("steerTorque", 293f);
            foreach (var character in ControlTuning.Describe())
            {
                Assert.That((int)character, Is.LessThan(128),
                    $"non-ASCII character '{character}' will not survive the clipboard");
            }
        }

        [Test]
        public void EveryDialBelongsToAGroupThePanelWillDraw()
        {
            var groups = ControlTuning.Groups;
            Assert.That(groups, Is.Not.Empty);
            foreach (var dial in ControlTuning.Dials)
            {
                Assert.That(dial.Group, Is.Not.Null.And.Not.Empty, $"{dial.Key} has no group");
                Assert.That(groups, Does.Contain(dial.Group));
                Assert.That(dial.Label, Is.Not.Null.And.Not.Empty, $"{dial.Key} has no label");
            }

            // Grouped dials are contiguous: the panel prints a heading only when
            // the group changes, so a stray dial away from its fellows draws the
            // same heading twice and reads as a duplicate section.
            var seen = new List<string>();
            var current = string.Empty;
            foreach (var dial in ControlTuning.Dials)
            {
                if (dial.Group == current)
                {
                    continue;
                }

                current = dial.Group;
                Assert.That(seen, Does.Not.Contain(current), $"group {current} is split across the list");
                seen.Add(current);
            }
        }
    }
}
