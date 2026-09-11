using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Goofy is the regular stance reflected across the board's long axis and
    /// nothing else. The reflection has to leave the pitch of every joint
    /// alone, because the pitch is what the foot-plant guard measures — a
    /// stance that changed it would drop a goofy-footer's soles through the
    /// deck without touching a single line of that guard.
    /// </summary>
    public sealed class RiderStanceTests
    {
        private static readonly RiderPose[] AllPoses =
        {
            RiderPose.Prone, RiderPose.PopUp, RiderPose.Riding,
            RiderPose.Carving, RiderPose.Sitting,
        };

        private static void Targets(
            RiderPose pose,
            RiderStance stance,
            out Vector3 pelvisPosition,
            out Vector3 pelvisEuler,
            out Vector3 armLeft,
            out Vector3 armRight,
            out Vector3 thigh,
            out Vector3 shin) =>
            StickRider.GetPoseTargets(
                pose, stance, out pelvisPosition, out pelvisEuler,
                out armLeft, out armRight, out thigh, out shin);

        [Test]
        public void RegularMatchesTheAuthoredPose([ValueSource(nameof(AllPoses))] RiderPose pose)
        {
            StickRider.GetPoseTargets(
                pose, out var authoredPelvisPosition, out var authoredPelvis,
                out var authoredLeft, out var authoredRight, out var authoredThigh, out var authoredShin);
            Targets(
                pose, RiderStance.Regular, out var pelvisPosition, out var pelvis,
                out var left, out var right, out var thigh, out var shin);

            Assert.That(pelvisPosition, Is.EqualTo(authoredPelvisPosition));
            Assert.That(pelvis, Is.EqualTo(authoredPelvis));
            Assert.That(left, Is.EqualTo(authoredLeft));
            Assert.That(right, Is.EqualTo(authoredRight));
            Assert.That(thigh, Is.EqualTo(authoredThigh));
            Assert.That(shin, Is.EqualTo(authoredShin));
        }

        [Test]
        public void GoofyMirrorsTheStanceYaw([ValueSource(nameof(AllPoses))] RiderPose pose)
        {
            Targets(pose, RiderStance.Regular, out _, out var regular, out _, out _, out _, out _);
            Targets(pose, RiderStance.Goofy, out _, out var goofy, out _, out _, out _, out _);

            Assert.That(goofy.y, Is.EqualTo(-regular.y).Within(1e-4f), "yaw is the foot-forward sign");
            Assert.That(goofy.z, Is.EqualTo(-regular.z).Within(1e-4f), "roll mirrors with the yaw");
        }

        [Test]
        public void GoofyLeavesEveryPitchAlone([ValueSource(nameof(AllPoses))] RiderPose pose)
        {
            Targets(
                pose, RiderStance.Regular, out _, out var regularPelvis,
                out _, out _, out var regularThigh, out var regularShin);
            Targets(
                pose, RiderStance.Goofy, out _, out var goofyPelvis,
                out _, out _, out var goofyThigh, out var goofyShin);

            // FootDrop reads exactly these three, so the foot-plant guard holds
            // in both stances only while they are identical.
            Assert.That(goofyPelvis.x, Is.EqualTo(regularPelvis.x).Within(1e-4f));
            Assert.That(goofyThigh.x, Is.EqualTo(regularThigh.x).Within(1e-4f));
            Assert.That(goofyShin.x, Is.EqualTo(regularShin.x).Within(1e-4f));
        }

        [Test]
        public void GoofySwapsTheArmsAcrossTheBoard([ValueSource(nameof(AllPoses))] RiderPose pose)
        {
            Targets(pose, RiderStance.Regular, out _, out _, out var left, out var right, out _, out _);
            Targets(pose, RiderStance.Goofy, out _, out _, out var goofyLeft, out var goofyRight, out _, out _);

            Assert.That(goofyLeft, Is.EqualTo(new Vector3(right.x, -right.y, -right.z)));
            Assert.That(goofyRight, Is.EqualTo(new Vector3(left.x, -left.y, -left.z)));
        }

        [Test]
        public void MirroringTwiceIsTheOriginalPose([ValueSource(nameof(AllPoses))] RiderPose pose)
        {
            Targets(
                pose, RiderStance.Goofy, out _, out var pelvis,
                out var left, out var right, out _, out _);

            // Reflecting the goofy targets again has to land back on regular,
            // which is what makes this a mirror rather than a second pose.
            Targets(pose, RiderStance.Regular, out _, out var regular, out var regularLeft, out var regularRight, out _, out _);
            Assert.That(new Vector3(pelvis.x, -pelvis.y, -pelvis.z), Is.EqualTo(regular));
            Assert.That(new Vector3(right.x, -right.y, -right.z), Is.EqualTo(regularLeft));
            Assert.That(new Vector3(left.x, -left.y, -left.z), Is.EqualTo(regularRight));
        }

        /// <summary>The claim the whole stance feature rests on, driven end to
        /// end rather than pose-table deep: a goofy rider leaning one way is
        /// the exact mirror of a regular rider leaning the other. The board is
        /// symmetric, so reflecting the entire scene turns one into the other,
        /// and anything the weight shift adds afterwards has to survive that
        /// reflection. It does today only because every lateral term is odd in
        /// the shift and the two arms carry equal and opposite ones — an
        /// offset added with the same sign to both arms, or one built from an
        /// absolute value, would break it and show up as a goofy-footer whose
        /// arms counterbalance into the wave instead of away from it.</summary>
        [Test]
        public void GoofyUnderALeanIsRegularUnderTheOppositeLean(
            [ValueSource(nameof(AllPoses))] RiderPose pose)
        {
            for (var x = -1f; x <= 1.001f; x += 0.25f)
            {
                for (var y = -1f; y <= 1.001f; y += 0.5f)
                {
                    var shift = new Vector2(x, y);
                    Solve(pose, RiderStance.Goofy, shift, out var goofy);
                    Solve(pose, RiderStance.Regular, new Vector2(-x, y), out var regular);

                    Assert.That(goofy.PelvisPosition.x, Is.EqualTo(-regular.PelvisPosition.x).Within(1e-3f), $"{pose} hips at {shift}");
                    Assert.That(goofy.PelvisPosition.y, Is.EqualTo(regular.PelvisPosition.y).Within(1e-3f), $"{pose} hip height at {shift}");
                    Assert.That(goofy.PelvisPosition.z, Is.EqualTo(regular.PelvisPosition.z).Within(1e-3f), $"{pose} hip trim at {shift}");
                    AssertReflects(goofy.PelvisEuler, regular.PelvisEuler, $"{pose} pelvis at {shift}");
                    AssertReflects(goofy.ChestEuler, regular.ChestEuler, $"{pose} chest at {shift}");
                    // The limbs swap sides as well as reflecting: a goofy
                    // rider's leading arm is the one on the other shoulder.
                    AssertReflects(goofy.ArmLeftEuler, regular.ArmRightEuler, $"{pose} lead arm at {shift}");
                    AssertReflects(goofy.ArmRightEuler, regular.ArmLeftEuler, $"{pose} trailing arm at {shift}");
                    // The legs are the exception, and it is not an oversight:
                    // the rig builds the right leg as the reflection of the
                    // left, so reflecting the pair swaps two limbs that were
                    // already each other's mirror and lands back where it
                    // started. Sitting is where this bites — its thighs
                    // straddle the rails at plus and minus 35 degrees.
                    Assert.That(goofy.ThighEuler, Is.EqualTo(regular.ThighEuler), $"{pose} thigh at {shift}");
                    Assert.That(goofy.ShinEuler, Is.EqualTo(regular.ShinEuler), $"{pose} shin at {shift}");

                    // The gaze too, or the goofy rider looks back up his own wake.
                    var goofyGaze = StickRider.HeadRotation(goofy.PelvisEuler, goofy.ChestEuler) * Vector3.forward;
                    var regularGaze = StickRider.HeadRotation(regular.PelvisEuler, regular.ChestEuler) * Vector3.forward;
                    Assert.That(goofyGaze.x, Is.EqualTo(-regularGaze.x).Within(1e-3f), $"{pose} gaze at {shift}");
                    Assert.That(goofyGaze.y, Is.EqualTo(regularGaze.y).Within(1e-3f), $"{pose} gaze at {shift}");
                    Assert.That(goofyGaze.z, Is.EqualTo(regularGaze.z).Within(1e-3f), $"{pose} gaze at {shift}");
                }
            }
        }

        private readonly struct Joints
        {
            public Joints(
                Vector3 pelvisPosition, Vector3 pelvisEuler, Vector3 chestEuler,
                Vector3 armLeftEuler, Vector3 armRightEuler, Vector3 thighEuler, Vector3 shinEuler)
            {
                PelvisPosition = pelvisPosition;
                PelvisEuler = pelvisEuler;
                ChestEuler = chestEuler;
                ArmLeftEuler = armLeftEuler;
                ArmRightEuler = armRightEuler;
                ThighEuler = thighEuler;
                ShinEuler = shinEuler;
            }

            public Vector3 PelvisPosition { get; }

            public Vector3 PelvisEuler { get; }

            public Vector3 ChestEuler { get; }

            public Vector3 ArmLeftEuler { get; }

            public Vector3 ArmRightEuler { get; }

            public Vector3 ThighEuler { get; }

            public Vector3 ShinEuler { get; }
        }

        private static void Solve(RiderPose pose, RiderStance stance, Vector2 shift, out Joints result)
        {
            StickRider.GetPoseTargets(
                pose, stance, out var pelvisPosition, out var pelvisEuler,
                out var armLeft, out var armRight, out var thigh, out var shin);
            var chest = Vector3.zero;
            StickRider.ApplyWeightShift(
                pose, shift, SurfboardTuning.Default.StanceOffset, ref pelvisPosition, ref pelvisEuler, ref chest,
                ref armLeft, ref armRight, ref thigh, ref shin);
            pelvisPosition.y = StickRider.GroundedPelvisHeight(
                pose, pelvisPosition.y, pelvisEuler.x, thigh.x, shin.x);
            result = new Joints(pelvisPosition, pelvisEuler, chest, armLeft, armRight, thigh, shin);
        }

        private static void AssertReflects(Vector3 goofy, Vector3 regular, string what)
        {
            Assert.That(goofy.x, Is.EqualTo(regular.x).Within(1e-3f), what + " pitch");
            Assert.That(goofy.y, Is.EqualTo(-regular.y).Within(1e-3f), what + " yaw");
            Assert.That(goofy.z, Is.EqualTo(-regular.z).Within(1e-3f), what + " roll");
        }

        private static readonly RiderStance[] BothStances =
        {
            RiderStance.Regular, RiderStance.Goofy,
        };

        private static readonly RiderPose[] StandingPoses =
        {
            RiderPose.PopUp, RiderPose.Riding, RiderPose.Carving,
        };

        /// <summary>Which foot is actually forward, measured on the board
        /// rather than read off the yaw. Regular means left foot toward the
        /// nose; the pose table had the yaw sign the other way round, so every
        /// rider who picked Regular got a goofy-footer and vice versa, and
        /// nothing in the rig or the tests could tell because the mirror is
        /// self-consistent either way round.</summary>
        [Test]
        public void RegularPutsTheLeftFootTowardTheNose(
            [ValueSource(nameof(StandingPoses))] RiderPose pose)
        {
            Targets(pose, RiderStance.Regular, out _, out var regular, out _, out _, out _, out _);
            Targets(pose, RiderStance.Goofy, out _, out var goofy, out _, out _, out _, out _);
            var leftHip = new Vector3(-StickRider.HipHalfWidth, 0f, 0f);

            Assert.That((Quaternion.Euler(regular) * leftHip).z, Is.GreaterThan(0.05f),
                $"{pose} stands a regular footer with his left foot back");
            Assert.That((Quaternion.Euler(goofy) * leftHip).z, Is.LessThan(-0.05f),
                $"{pose} stands a goofy footer with his left foot forward");
        }

        /// <summary>The head is the one joint that does not travel with the
        /// spine: the stance turns the torso across the board, and the neck
        /// gives most of that back so the rider is looking down his own line
        /// rather than out to sea.</summary>
        [Test]
        public void TheRiderLooksDownTheLineInEitherStance(
            [ValueSource(nameof(StandingPoses))] RiderPose pose,
            [ValueSource(nameof(BothStances))] RiderStance stance)
        {
            Targets(pose, stance, out _, out var pelvis, out _, out _, out _, out _);
            var gaze = Quaternion.Euler(pelvis) * StickRider.HeadRotation(pelvis, Vector3.zero) * Vector3.forward;

            var chest = (Quaternion.Euler(pelvis) * Vector3.forward).z;
            Assert.That(gaze.z, Is.GreaterThan(0.7f), $"{pose} {stance} is not looking toward the nose");
            Assert.That(gaze.z, Is.GreaterThan(chest),
                "the neck has to turn the gaze further down the line than the chest already is");
        }

        [Test]
        public void StandingPosesActuallyFaceAcrossTheBoard()
        {
            // A stance that did not yaw would make the mirror a no-op and this
            // whole feature invisible, so pin the premise.
            Targets(RiderPose.Riding, RiderStance.Regular, out _, out var regular, out _, out _, out _, out _);
            Assert.That(Mathf.Abs(regular.y), Is.GreaterThan(45f));
        }
    }
}
