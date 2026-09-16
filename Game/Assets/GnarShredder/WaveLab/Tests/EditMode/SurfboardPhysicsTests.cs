using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class SurfboardPhysicsTests
    {
        private static readonly SurfboardTuning Tuning = SurfboardTuning.Default;

        [Test]
        public void ProbeAboveSurfaceGetsNoForce()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            var force = SurfboardPhysics.BuoyancyForce(sample, new Vector3(0f, 0.5f, 0f), Vector3.zero, Tuning);
            Assert.That(force, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void InvalidSampleGetsNoForce()
        {
            Assert.That(
                SurfboardPhysics.BuoyancyForce(WaveSample.Invalid, new Vector3(0f, -5f, 0f), Vector3.zero, Tuning),
                Is.EqualTo(Vector3.zero));
            Assert.That(
                SurfboardPhysics.HydrodynamicForce(WaveSample.Invalid, Vector3.zero, Vector3.forward, 1f, Tuning),
                Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void SubmergedProbeIsPushedUpAndScalesWithDepth()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            var shallow = SurfboardPhysics.BuoyancyForce(sample, new Vector3(0f, -0.1f, 0f), Vector3.zero, Tuning);
            var deep = SurfboardPhysics.BuoyancyForce(sample, new Vector3(0f, -0.3f, 0f), Vector3.zero, Tuning);
            var beyondCap = SurfboardPhysics.BuoyancyForce(sample, new Vector3(0f, -3f, 0f), Vector3.zero, Tuning);

            Assert.That(shallow.y, Is.GreaterThan(0f));
            Assert.That(deep.y, Is.GreaterThan(shallow.y));
            Assert.That(beyondCap.y, Is.EqualTo(Tuning.BuoyancyStrength).Within(1e-3f));
        }

        [Test]
        public void SlopedFacePushesTheBoardDownhill()
        {
            var sample = new WaveSample(
                true, 0.5f, new Vector3(-0.3f, 1f, 0f).normalized, Vector2.zero, 0f, Vector3.zero, 2f,
                Vector3.up, BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);
            var force = SurfboardPhysics.BuoyancyForce(sample, new Vector3(0f, 0.2f, 0f), Vector3.zero, Tuning);

            Assert.That(force.y, Is.GreaterThan(0f));
            Assert.That(force.x, Is.LessThan(0f), "surface rising toward +X must push the board toward -X (downhill)");
        }

        [Test]
        public void RisingProbeIsDamped()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            var still = SurfboardPhysics.BuoyancyForce(sample, new Vector3(0f, -0.2f, 0f), Vector3.zero, Tuning);
            var rising = SurfboardPhysics.BuoyancyForce(sample, new Vector3(0f, -0.2f, 0f), new Vector3(0f, 1f, 0f), Tuning);
            Assert.That(rising.y, Is.LessThan(still.y));
        }

        [Test]
        public void LateralSlipResistsMoreThanForwardGlide()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            var forwardGlide = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(0f, 0f, 3f), Vector3.forward, 1f, Tuning);
            var lateralSlip = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(3f, 0f, 0f), Vector3.forward, 1f, Tuning);

            Assert.That(lateralSlip.magnitude, Is.GreaterThan(forwardGlide.magnitude * 3f));
            Assert.That(lateralSlip.x, Is.LessThan(0f), "grip must oppose the sideways slip");
        }

        [Test]
        public void RailGripStiffensWithBoardSpeed()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            // Same lateral slip, but the fast board is also running along its
            // own axis — carve grip must resist the slip harder.
            var drifting = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(2f, 0f, 0f), Vector3.forward, 1f, Tuning);
            var carving = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(2f, 0f, 4f), Vector3.forward, 1f, Tuning);

            Assert.That(Mathf.Abs(carving.x), Is.GreaterThan(Mathf.Abs(drifting.x)),
                "along-board speed must add rail grip so turns carve instead of skidding");
        }

        [Test]
        public void BrokenWaterPushesAlongBreakerDirection()
        {
            var sample = new WaveSample(
                true, 0.4f, Vector3.up, Vector2.zero, 0f, Vector3.zero, 1f, Vector3.up,
                BreakerPhase.Bore, new Vector2(1f, 0f), 1f, false, Vector3.zero);
            var force = SurfboardPhysics.HydrodynamicForce(sample, Vector3.zero, Vector3.forward, 1f, Tuning);
            Assert.That(force.x, Is.GreaterThan(0f));
        }

        [Test]
        public void PlaningLiftGrowsWithSpeedSquaredAndCaps()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            Assert.That(SurfboardPhysics.PlaningLift(sample, Vector3.zero, 1f, Tuning), Is.EqualTo(Vector3.zero));
            Assert.That(SurfboardPhysics.PlaningLift(sample, new Vector3(0f, 0f, 2f), 0f, Tuning), Is.EqualTo(Vector3.zero), "dry board gets no lift");

            var slow = SurfboardPhysics.PlaningLift(sample, new Vector3(0f, 0f, 2f), 1f, Tuning).y;
            var fast = SurfboardPhysics.PlaningLift(sample, new Vector3(0f, 0f, 4f), 1f, Tuning).y;
            Assert.That(fast, Is.EqualTo(slow * 4f).Within(1e-3f));

            var extreme = SurfboardPhysics.PlaningLift(sample, new Vector3(0f, 0f, 40f), 1f, Tuning).y;
            Assert.That(extreme, Is.LessThanOrEqualTo(450f), "lift must stay below body weight");
        }

        [Test]
        public void TerminalPaddleSpeedMatchesAStrongSurfer()
        {
            var terminal = Tuning.PaddleThrust / Tuning.ForwardDrag;
            Assert.That(terminal, Is.InRange(1.4f, 2.3f),
                "flat-water paddle terminal speed must sit in a strong surfer's sprint range (m/s)");
        }

        [Test]
        public void CalmUnbrokenWaterExertsNoHorizontalForceOnStillBoard()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            var force = SurfboardPhysics.HydrodynamicForce(sample, Vector3.zero, Vector3.forward, 1f, Tuning);
            Assert.That(force.magnitude, Is.LessThan(1e-4f));
        }

        [Test]
        public void ComputeCenterOfMassDisplacesWithWeightShift()
        {
            var neutral = SurfboardPhysics.ComputeCenterOfMass(Vector2.zero, Tuning, stanceBlend: 1f);
            Assert.That(neutral.x, Is.EqualTo(0f));
            Assert.That(neutral.z, Is.EqualTo(Tuning.StanceOffset).Within(1e-5f));
            Assert.That(neutral.y, Is.EqualTo(-0.25f));

            var forwardGlide = SurfboardPhysics.ComputeCenterOfMass(new Vector2(0f, 1f), Tuning, stanceBlend: 1f);
            Assert.That(forwardGlide.z - neutral.z, Is.GreaterThan(0.05f), "forward weight shift must move CoM toward nose");

            var tailBrake = SurfboardPhysics.ComputeCenterOfMass(new Vector2(0f, -1f), Tuning, stanceBlend: 1f);
            Assert.That(tailBrake.z - neutral.z, Is.LessThan(-0.05f), "backward weight shift must move CoM toward tail");

            var rightRail = SurfboardPhysics.ComputeCenterOfMass(new Vector2(1f, 0f), Tuning, stanceBlend: 1f);
            Assert.That(rightRail.x, Is.GreaterThan(0.04f), "right weight shift must move CoM toward right rail");
        }

        [Test]
        public void StandingRiderStandsBehindTheMiddleOfTheBoard()
        {
            // The reported defect: the surfer popped up dead centre, so the tail
            // had nothing holding it and broke loose on every turn.
            var standing = SurfboardPhysics.ComputeCenterOfMass(Vector2.zero, Tuning, stanceBlend: 1f);
            Assert.That(standing.z, Is.LessThan(-0.05f), "a standing surfer's weight belongs aft of board centre");

            // Paddling is prone along the deck, so the stance offset must not follow him down.
            var midPopUp = SurfboardPhysics.ComputeCenterOfMass(Vector2.zero, Tuning, stanceBlend: 0.5f);
            Assert.That(midPopUp.z, Is.EqualTo(Tuning.StanceOffset * 0.5f).Within(1e-5f),
                "the stance walks in with the pop-up instead of stepping in one frame");

            var prone = SurfboardPhysics.ComputeCenterOfMass(Vector2.zero, Tuning, stanceBlend: 0f);
            Assert.That(prone.z, Is.EqualTo(0f).Within(1e-5f), "a prone paddler stays centred");
        }

        [Test]
        public void StandingBackPressesTheFinsIntoTheWater()
        {
            // Fin authority has to answer to where the rider stands, or the stance
            // dial would only move the drawing. Same heading error, same flow: the
            // only difference is the pivot the fins work against.
            var sample = MakeSample(0f);
            var velocity = new Vector3(0f, 0f, 4f);
            var yawed = new Vector3(0.30f, 0f, 0.95f).normalized;

            var centred = SurfboardPhysics.ComputeFinTorque(
                yawed, velocity, Vector3.zero, sample, 1f, Tuning, centerOfMassZ: 0f);
            var aft = SurfboardPhysics.ComputeFinTorque(
                yawed, velocity, Vector3.zero, sample, 1f, Tuning, centerOfMassZ: Tuning.StanceOffset);
            var forward = SurfboardPhysics.ComputeFinTorque(
                yawed, velocity, Vector3.zero, sample, 1f, Tuning, centerOfMassZ: 0.18f);

            Assert.That(Mathf.Abs(centred.y), Is.GreaterThan(1e-4f), "the fixture must produce a restoring torque to compare");
            Assert.That(Mathf.Abs(aft.y), Is.GreaterThan(Mathf.Abs(centred.y)),
                "standing back over the fins must buy more directional hold");
            Assert.That(Mathf.Abs(forward.y), Is.LessThan(Mathf.Abs(centred.y)),
                "standing forward must give the tail less to hold it");
        }

        [Test]
        public void RightingTorqueAlignsTowardWaveSurfaceNormal()
        {
            // Wave face sloping with normal tilted towards +Z (e.g. 20 degrees)
            var waveNormal = new Vector3(0f, 0.94f, 0.34f).normalized;
            var sample = new WaveSample(
                true, 1.0f, waveNormal, Vector2.zero, 0f, Vector3.zero, 2f,
                Vector3.up, BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);

            // Board currently vertical (transform.up = Vector3.up)
            var torque = SurfboardPhysics.ComputeRightingTorque(Vector3.up, sample, Tuning);

            // Cross(Vector3.up, targetNormal) with targetNormal.z > 0 produces positive torque around +X,
            // which pitches the nose down (rotating from +Y towards +Z) to match the wave face!
            Assert.That(torque.x, Is.GreaterThan(0f), "board up-vector must be torqued down the wave slope");
        }

        [Test]
        public void PlaningDragReliefAndGlideTrimming()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            var neutralGlide = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(0f, 0f, 3.5f), Vector3.forward, Vector3.up, Vector2.zero, 1f, Tuning);
            var forwardTrimGlide = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(0f, 0f, 3.5f), Vector3.forward, Vector3.up, new Vector2(0f, 1f), 1f, Tuning);
            var tailBrake = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(0f, 0f, 3.5f), Vector3.forward, Vector3.up, new Vector2(0f, -1f), 1f, Tuning);

            // In HydrodynamicForce, along drag opposes relative motion. For forward motion (bodyVelocity.z = 3.5),
            // relative.z is -3.5, so along.z is negative (opposing motion).
            // A lower drag magnitude means less resistance.
            Assert.That(Mathf.Abs(forwardTrimGlide.z), Is.LessThan(Mathf.Abs(neutralGlide.z)),
                "forward weight trim must reduce along-axis drag for maximum entry glide");
            Assert.That(Mathf.Abs(tailBrake.z), Is.GreaterThan(Mathf.Abs(neutralGlide.z)),
                "tail weight must increase braking drag");
        }

        [Test]
        public void BankedBoardGeneratesCentripetalRailCarveForce()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            // Board banked 25 degrees to the right (right rail down, boardUp tilted to +X)
            var boardUp = Quaternion.Euler(0f, 0f, -25f) * Vector3.up;

            var carveForce = SurfboardPhysics.HydrodynamicForce(
                sample, new Vector3(0f, 0f, 3.5f), Vector3.forward, boardUp, new Vector2(1f, 0f), 1f, Tuning);

            Assert.That(carveForce.x, Is.GreaterThan(0f),
                "right-banked rail must generate centripetal hydrodynamic force to the right (+X)");
        }

        [Test]
        public void FinTorqueDampsRapidYawSpin()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            // Board spinning clockwise (positive Y angular velocity)
            var angularVel = new Vector3(0f, 2f, 0f);
            var finTorque = SurfboardPhysics.ComputeFinTorque(
                Vector3.forward, Vector3.forward * 3f, angularVel, sample, 1f, Tuning);

            Assert.That(finTorque.y, Is.LessThan(0f),
                "fins must produce counter-torque opposing the clockwise spin");
            Assert.That(Mathf.Abs(finTorque.y), Is.GreaterThan(50f),
                "fin damping torque must be substantial enough to arrest spin-outs");
        }

        [Test]
        public void FinTorqueTurnsNoseTowardTravelThroughWater()
        {
            var sample = MakeSample(surfaceHeight: 0f);
            // Rightward travel pushes the tail left, turning the nose right.
            var bodyVel = new Vector3(2f, 0f, 3f);
            var finTorque = SurfboardPhysics.ComputeFinTorque(
                Vector3.forward, bodyVel, Vector3.zero, sample, 1f, Tuning);

            Assert.That(finTorque.y, Is.GreaterThan(0f),
                "leftward drag at the tail must turn the nose right toward travel, not amplify sideslip");
        }

        [TestCase(-10f, 2f)]
        [TestCase(10f, 2f)]
        [TestCase(-10f, 7f)]
        [TestCase(10f, 7f)]
        public void FinsCorrectHeadingErrorAtPaddleAndWaveSpeed(float heading, float speed)
        {
            var forward = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            var torque = SurfboardPhysics.ComputeFinTorque(
                forward, Vector3.forward * speed, Vector3.zero, MakeSample(0f), 1f, Tuning);
            Assert.That(torque.y * heading, Is.LessThan(0f), "torque must reduce the heading error");
        }

        // Catching a wave is the one regime where the water overtakes the hull:
        // crest orbital flow runs shoreward faster than a paddling board. A pure
        // weathervane is stable at 0 degrees and UNSTABLE at 180, so in this
        // regime the restoring term inverts and drives the tail out.
        [TestCase(-10f)]
        [TestCase(10f)]
        public void FinsDoNotAmplifyHeadingErrorWhileTheWaterOvertakesTheBoard(float heading)
        {
            var forward = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            var crest = new WaveSample(
                true, 0f, Vector3.up, new Vector2(0f, 2.5f), 0f, Vector3.zero, 2f, Vector3.up,
                BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);

            var torque = SurfboardPhysics.ComputeFinTorque(
                forward, forward * 1.8f, Vector3.zero, crest, 1f, Tuning);

            Assert.That(torque.y * heading, Is.LessThanOrEqualTo(0f),
                "back-flowed fins must not amplify the heading error as the wave picks the board up");
        }

        [Test]
        public void FinsStillDampYawWhileTheWaterOvertakesTheBoard()
        {
            var crest = new WaveSample(
                true, 0f, Vector3.up, new Vector2(0f, 2.5f), 0f, Vector3.zero, 2f, Vector3.up,
                BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);

            var torque = SurfboardPhysics.ComputeFinTorque(
                Vector3.forward, Vector3.forward * 1.8f, new Vector3(0f, 2f, 0f), crest, 1f, Tuning);

            Assert.That(torque.y, Is.LessThan(0f),
                "stalling the restoring term must not disable yaw rate damping");
        }

        // FinStallSpeed is the ramp width, so it is the dial that decides how
        // loose the board feels on the drop. It is a tuning field rather than a
        // constant precisely so that trial costs a slider drag, not a build —
        // this pins the physics to the dial so it cannot quietly go back to
        // being hard-coded.
        [Test]
        public void RaisingFinStallSpeedWashesOutMoreFinAuthority()
        {
            var forward = Quaternion.Euler(0f, 10f, 0f) * Vector3.forward;
            var flat = new WaveSample(
                true, 0f, Vector3.up, Vector2.zero, 0f, Vector3.zero, 2f, Vector3.up,
                BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);

            var tight = Tuning;
            tight.FinStallSpeed = 0.5f;
            var loose = Tuning;
            loose.FinStallSpeed = 3f;

            var tightTorque = SurfboardPhysics.ComputeFinTorque(
                forward, forward * 1.5f, Vector3.zero, flat, 1f, tight);
            var looseTorque = SurfboardPhysics.ComputeFinTorque(
                forward, forward * 1.5f, Vector3.zero, flat, 1f, loose);

            Assert.That(Mathf.Abs(looseTorque.y), Is.LessThan(Mathf.Abs(tightTorque.y)),
                "a wider stall ramp must leave the fins with less authority at the same speed");
        }

        [Test]
        public void FinTorqueIsUnchangedBySharedWaterAndBoardVelocity()
        {
            var water = new Vector2(4f, 2f);
            var movingWater = new WaveSample(true, 0f, Vector3.up, water, 0f, Vector3.zero, 2f,
                Vector3.up, BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);
            var velocity = new Vector3(1f, 0f, 3f);
            var still = SurfboardPhysics.ComputeFinTorque(Vector3.forward, velocity, Vector3.up, MakeSample(0f), 1f, Tuning);
            var moving = SurfboardPhysics.ComputeFinTorque(Vector3.forward, velocity + new Vector3(4f, 0f, 2f), Vector3.up, movingWater, 1f, Tuning);
            Assert.That(moving.y, Is.EqualTo(still.y).Within(0.001f));
        }

        // Pumping is the rider driving the board down a sloped face. On flat
        // water there is no hill to convert the push into speed.
        [Test]
        public void PumpDoesNothingOnFlatWater()
        {
            ControlTuning.ResetToDefaults();
            var force = SurfboardPhysics.PumpForce(1f, MakeSample(0f), Vector3.forward * 2f, Vector3.forward, 1f, 1f);
            Assert.That(force, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void PumpDrivesTheBoardForwardOnAFace()
        {
            ControlTuning.ResetToDefaults();
            var face = FaceSample(depth: 2f);
            var force = SurfboardPhysics.PumpForce(1f, face, Vector3.forward * 2f, Vector3.forward, 1f, 1f);

            Assert.That(force.z, Is.GreaterThan(0f));
            Assert.That(force.z, Is.EqualTo(ControlTuning.PumpForce).Within(1e-2f),
                "a full stroke on a steep face on the rail is the whole pump force");
            Assert.That(force.x, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(force.y, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void PumpGainsLessOffTheRail()
        {
            ControlTuning.ResetToDefaults();
            var face = FaceSample(depth: 2f);
            var flat = SurfboardPhysics.PumpForce(1f, face, Vector3.forward * 2f, Vector3.forward, 0f, 1f);
            var railed = SurfboardPhysics.PumpForce(1f, face, Vector3.forward * 2f, Vector3.forward, 1f, 1f);

            Assert.That(flat.z, Is.GreaterThan(0f));
            Assert.That(flat.z, Is.LessThan(railed.z));
        }

        // Past the wave's own speed the board has outrun the face it is
        // pumping on, so the push fades out instead of letting the rider
        // accelerate forever.
        [Test]
        public void PumpFadesOutAtTheWaveSpeed()
        {
            ControlTuning.ResetToDefaults();
            var depth = 2f;
            var face = FaceSample(depth);
            var limit = Mathf.Sqrt(9.81f * depth) * ControlTuning.PumpSpeedLimit;

            var slow = SurfboardPhysics.PumpForce(1f, face, Vector3.forward * (limit * 0.3f), Vector3.forward, 1f, 1f);
            var near = SurfboardPhysics.PumpForce(1f, face, Vector3.forward * (limit * 0.9f), Vector3.forward, 1f, 1f);
            var past = SurfboardPhysics.PumpForce(1f, face, Vector3.forward * (limit * 1.05f), Vector3.forward, 1f, 1f);

            Assert.That(near.z, Is.LessThan(slow.z));
            Assert.That(past, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void PumpNeedsTheBoardInTheWaterAndGoingForward()
        {
            ControlTuning.ResetToDefaults();
            var face = FaceSample(depth: 2f);
            Assert.That(SurfboardPhysics.PumpForce(1f, face, Vector3.forward * 2f, Vector3.forward, 1f, 0f),
                Is.EqualTo(Vector3.zero), "an airborne board has nothing to push against");
            Assert.That(SurfboardPhysics.PumpForce(1f, face, Vector3.back * 2f, Vector3.forward, 1f, 1f),
                Is.EqualTo(Vector3.zero), "a board sliding backwards is not pumping");
            Assert.That(SurfboardPhysics.PumpForce(0f, face, Vector3.forward * 2f, Vector3.forward, 1f, 1f),
                Is.EqualTo(Vector3.zero));
            Assert.That(SurfboardPhysics.PumpForce(1f, WaveSample.Invalid, Vector3.forward * 2f, Vector3.forward, 1f, 1f),
                Is.EqualTo(Vector3.zero));
        }

        private static WaveSample FaceSample(float depth)
        {
            return new WaveSample(
                true, 0.5f, new Vector3(0f, 1f, -0.4f).normalized, Vector2.zero, 0f, Vector3.zero, depth,
                Vector3.up, BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);
        }

        private static WaveSample MakeSample(float surfaceHeight)
        {
            return new WaveSample(
                true, surfaceHeight, Vector3.up, Vector2.zero, 0f, Vector3.zero, 2f, Vector3.up,
                BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);
        }
    }
}
