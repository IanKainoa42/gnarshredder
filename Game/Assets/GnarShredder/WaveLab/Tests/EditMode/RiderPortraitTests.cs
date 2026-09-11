using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Not a regression test ([Explicit], like the ride capture): it asserts
    /// nothing and prints every joint of every pose in board space, one
    /// "JOINTS &lt;pose&gt; &lt;lean&gt; name:x,y,z ..." line each, for plotting
    /// outside Unity.
    ///
    /// A stick figure is authored in euler angles and read as a silhouette, and
    /// the two came apart three separate times — arms rolled into the body,
    /// a Regular stance that stood goofy, a sitting straddle with the legs
    /// crossed. Every one of them was invisible in the numbers and obvious in a
    /// side-and-plan view, which is what this dumps.
    ///
    ///     ./scripts/unity_test.sh editmode   # or -testFilter RiderPortraitTests
    ///     grep '^JOINTS' TestResults/editmode.log
    ///
    /// It goes through <see cref="StickRider.HandOffset"/> and
    /// <see cref="StickRider.LegOffsets"/> rather than repeating their
    /// arithmetic, so a picture that looks right cannot be a picture of a rig
    /// nobody builds.
    /// </summary>
    public sealed class RiderPortraitTests
    {
        private static readonly Vector2[] Shifts = { Vector2.zero, new Vector2(0.8f, 0f) };

        [Test]
        [Explicit("joint dump for plotting, run via -testFilter")]
        public void DumpJoints()
        {
            foreach (RiderPose pose in Enum.GetValues(typeof(RiderPose)))
            {
                foreach (var shift in Shifts)
                {
                    Dump(pose, shift);
                }
            }
        }

        private static void Dump(RiderPose pose, Vector2 shift)
        {
            StickRider.GetPoseTargets(
                pose, RiderStance.Regular, out var pelvisPosition, out var pelvisEuler,
                out var armLeft, out var armRight, out var thigh, out var shin);
            var chest = Vector3.zero;
            StickRider.ApplyWeightShift(
                pose, shift, SurfboardTuning.Default.StanceOffset, ref pelvisPosition, ref pelvisEuler, ref chest,
                ref armLeft, ref armRight, ref thigh, ref shin);
            pelvisPosition.y = StickRider.GroundedPelvisHeight(
                pose, pelvisPosition.y, pelvisEuler.x, thigh.x, shin.x);

            var pelvisRot = Quaternion.Euler(pelvisEuler);
            var chestRot = pelvisRot * Quaternion.Euler(chest);
            var headRot = chestRot * StickRider.HeadRotation(pelvisEuler, chest);

            var points = new List<KeyValuePair<string, Vector3>>
            {
                new KeyValuePair<string, Vector3>("pelvis", pelvisPosition),
                new KeyValuePair<string, Vector3>("neck", pelvisPosition + chestRot * new Vector3(0f, 0.5f, 0f)),
                new KeyValuePair<string, Vector3>("head", pelvisPosition + chestRot * new Vector3(0f, 0.62f, 0f)),
            };
            // A gaze stub, because a head is a rotation and a rotation does not
            // show up in a line drawing on its own.
            points.Add(new KeyValuePair<string, Vector3>("gaze", points[2].Value + headRot * (Vector3.forward * 0.25f)));

            foreach (var left in new[] { true, false })
            {
                var tag = left ? "L" : "R";
                var shoulder = new Vector3(
                    left ? -StickRider.ShoulderHalfWidth : StickRider.ShoulderHalfWidth,
                    StickRider.ShoulderHeight, 0f);
                points.Add(new KeyValuePair<string, Vector3>("shoulder" + tag, pelvisPosition + chestRot * shoulder));
                points.Add(new KeyValuePair<string, Vector3>(
                    "hand" + tag,
                    pelvisPosition + chestRot * StickRider.HandOffset(left ? armLeft : armRight, left)));

                StickRider.LegOffsets(thigh, shin, left, out var knee, out var foot);
                var hip = new Vector3(left ? -StickRider.HipHalfWidth : StickRider.HipHalfWidth, 0f, 0f);
                points.Add(new KeyValuePair<string, Vector3>("hip" + tag, pelvisPosition + pelvisRot * hip));
                points.Add(new KeyValuePair<string, Vector3>("knee" + tag, pelvisPosition + pelvisRot * knee));
                points.Add(new KeyValuePair<string, Vector3>("foot" + tag, pelvisPosition + pelvisRot * foot));
            }

            var parts = new List<string>();
            foreach (var point in points)
            {
                parts.Add($"{point.Key}:{point.Value.x:0.0000},{point.Value.y:0.0000},{point.Value.z:0.0000}");
            }

            Debug.Log($"JOINTS {pose} {shift.x:0.0} {string.Join(" ", parts)}");
        }
    }
}
