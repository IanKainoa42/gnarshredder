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
