using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveLabCameraTests
    {
        [Test]
        public void SeawardLookIsUntouched()
        {
            var direction = new Vector3(0.3f, -0.2f, -1f);
            Assert.That(WaveLabCamera.ClampFacingTheWave(direction), Is.EqualTo(direction));
        }

        [Test]
        public void ShorewardLookIsClampedBackTowardTheWave()
        {
            var clamped = WaveLabCamera.ClampFacingTheWave(new Vector3(0f, -0.2f, 1f));
            Assert.That(clamped.z, Is.LessThan(0f), "the camera must never face the shore");
            Assert.That(clamped.y, Is.EqualTo(-0.2f).Within(1e-4f), "pitch is preserved");
        }

        [Test]
        public void PortraitOnAPhoneWidensWellPastTheDefaultLens()
        {
            // iPhone portrait. Unity's field of view is vertical, so the stock
            // 60° leaves barely 30° of horizontal — the wave arrives from
            // off-frame before you can see it coming.
            const float aspect = 1179f / 2556f;
            var stock = WaveLabCamera.VerticalFovFor(WaveLabCamera.BaseVerticalFov, 1f / aspect);
            var framed = WaveLabCamera.FramingFov(WaveLabCamera.MobileVerticalFov, aspect);
            var horizontal = WaveLabCamera.VerticalFovFor(framed, 1f / aspect);

            Assert.That(stock, Is.LessThan(35f), "this is the framing being fixed");
            Assert.That(horizontal, Is.GreaterThan(stock * 1.5f));
            Assert.That(framed, Is.LessThanOrEqualTo(WaveLabCamera.MaximumVerticalFov + 1e-3f),
                "widening stops before the frame edge distorts the wave face");
        }

        [Test]
        public void LandscapeIsAlreadyWideEnoughToLeaveAlone()
        {
            const float aspect = 2556f / 1179f;
            var framed = WaveLabCamera.FramingFov(WaveLabCamera.MobileVerticalFov, aspect);

            Assert.That(framed, Is.EqualTo(WaveLabCamera.MobileVerticalFov).Within(1e-3f),
                "a wide aspect already clears the horizontal minimum on its own");
        }

        [Test]
        public void HorizontalFovIsTheAspectInverseOfVertical()
        {
            var vertical = WaveLabCamera.VerticalFovFor(90f, 1.5f);
            var round = WaveLabCamera.VerticalFovFor(vertical, 1f / 1.5f);

            Assert.That(round, Is.EqualTo(90f).Within(1e-3f));
        }

        [Test]
        public void ADegenerateAspectDoesNotProduceANonsenseLens()
        {
            Assert.That(WaveLabCamera.VerticalFovFor(80f, 0f), Is.EqualTo(80f));
            Assert.That(WaveLabCamera.FramingFov(70f, 0f), Is.InRange(70f, 95f));
        }

        [Test]
        public void AlongShoreLookKeepsTrackingWithinTheLimit()
        {
            var clamped = WaveLabCamera.ClampFacingTheWave(new Vector3(1f, 0f, 0f)).normalized;
            var yaw = Vector3.SignedAngle(Vector3.back, clamped, Vector3.up);
            Assert.That(Mathf.Abs(yaw), Is.LessThanOrEqualTo(75.01f));
            Assert.That(clamped.x, Is.GreaterThan(0.5f), "still leans toward the target side");
        }

        [Test]
        public void ViewButtonReachesEveryView()
        {
            // The View button is the only way to change shot, so any mode it
            // cannot walk to is dead code the player will never see. Chase
            // shipped that way: implemented, named, and unreachable.
            var modes = (WaveLabCamera.ViewMode[])System.Enum.GetValues(typeof(WaveLabCamera.ViewMode));
            var seen = new System.Collections.Generic.HashSet<WaveLabCamera.ViewMode>();
            var mode = WaveLabCamera.ViewMode.FollowCrest;
            for (var i = 0; i < modes.Length + 1; i++)
            {
                seen.Add(mode);
                mode = WaveLabHUD.NextView(mode);
            }

            CollectionAssert.AreEquivalent(modes, seen,
                "every ViewMode must be reachable by pressing View repeatedly");
        }

        [Test]
        public void ViewCycleReturnsToWhereItStarted()
        {
            var modes = (WaveLabCamera.ViewMode[])System.Enum.GetValues(typeof(WaveLabCamera.ViewMode));
            var mode = WaveLabCamera.ViewMode.FollowCrest;
            for (var i = 0; i < modes.Length; i++)
            {
                mode = WaveLabHUD.NextView(mode);
            }

            Assert.That(mode, Is.EqualTo(WaveLabCamera.ViewMode.FollowCrest),
                "the cycle must be a single loop, not a chain with a dead end");
        }

        [Test]
        public void EveryViewHasItsOwnName()
        {
            var modes = (WaveLabCamera.ViewMode[])System.Enum.GetValues(typeof(WaveLabCamera.ViewMode));
            var names = new System.Collections.Generic.HashSet<string>();
            foreach (var mode in modes)
            {
                var name = Localization.GetViewName(mode);
                Assert.That(name, Is.Not.Null.And.Not.Empty, mode.ToString());
                Assert.That(names.Add(name), Is.True,
                    $"two views share the label '{name}' — the HUD cannot tell them apart");
            }
        }

        /// <summary>Places a rider and a camera rig in an empty scene and
        /// settles the shot. EditMode means <c>Application.isPlaying</c> is
        /// false, so the smoothing collapses and the camera lands on its
        /// desired pose in one call - the geometry is exact, not converged.</summary>
        private static (WaveLabCamera Rig, GameObject Rider) RigCamera(
            WaveLabCamera.ViewMode view, Vector3 riderPosition, Vector3 riderForward)
        {
            var rider = new GameObject("Rider");
            rider.transform.SetPositionAndRotation(
                riderPosition, Quaternion.LookRotation(riderForward, Vector3.up));

            var host = new GameObject("Camera");
            host.AddComponent<Camera>();
            var rig = host.AddComponent<WaveLabCamera>();
            rig.Awake();
            rig.SetFollowTarget(rider.transform);
            rig.SetView(view);
            return (rig, rider);
        }

        private static void Cleanup((WaveLabCamera Rig, GameObject Rider) rig)
        {
            Object.DestroyImmediate(rig.Rig.gameObject);
            Object.DestroyImmediate(rig.Rider);
        }

        // The one geometric fact the rider views exist for. A sign flip here
        // still compiles, still passes every enum test, and silently puts the
        // camera out in front of the rider looking back at them - which is the
        // exact shot the "follow behind the surfer" work was replacing.
        [TestCase(WaveLabCamera.ViewMode.Behind)]
        [TestCase(WaveLabCamera.ViewMode.Wide)]
        [TestCase(WaveLabCamera.ViewMode.TailCam)]
        public void RiderViewsSitBehindTheRider(WaveLabCamera.ViewMode view)
        {
            var rider = new Vector3(3f, 0.5f, 24f);
            var rig = RigCamera(view, rider, Vector3.forward);
            var camera = rig.Rig.transform;
            try
            {
                Assert.That(camera.position.z, Is.LessThan(rider.z),
                    "the camera must be seaward of the rider, not ahead of them");
                Assert.That(camera.position.y, Is.GreaterThan(rider.y),
                    "the camera looks down the line from above the deck");
                Assert.That(camera.forward.z, Is.GreaterThan(0f),
                    "the camera must be looking shoreward, at the rider's back");
            }
            finally
            {
                Cleanup(rig);
            }
        }

        // Wide is the one shot left that ignores the board: a fixed seaward
        // camera far enough out to keep the whole set framed while the surfer
        // turns inside it. Every other follow view orbits with the nose.
        [TestCase(WaveLabCamera.ViewMode.Wide)]
        public void WorldLockedViewsIgnoreTheBoardHeading(WaveLabCamera.ViewMode view)
        {
            var rider = new Vector3(0f, 0.5f, 24f);
            var facingShore = RigCamera(view, rider, Vector3.forward);
            var facingOut = RigCamera(view, rider, Vector3.back);
            var shorePosition = facingShore.Rig.transform.position;
            var outPosition = facingOut.Rig.transform.position;
            try
            {
                Assert.That(outPosition.x, Is.EqualTo(shorePosition.x).Within(1e-3f));
                Assert.That(outPosition.y, Is.EqualTo(shorePosition.y).Within(1e-3f));
                Assert.That(outPosition.z, Is.EqualTo(shorePosition.z).Within(1e-3f),
                    "turning the board around moved the camera");
            }
            finally
            {
                Cleanup(facingShore);
                Cleanup(facingOut);
            }
        }

        // The orbiting shots must do the opposite: turn the board around and
        // the camera swings to the new tail rather than staying put.
        [TestCase(WaveLabCamera.ViewMode.TailCam)]
        [TestCase(WaveLabCamera.ViewMode.Behind)]
        public void TailViewsTrackTheBoardHeading(WaveLabCamera.ViewMode view)
        {
            var rider = new Vector3(0f, 0.5f, 24f);
            var facingShore = RigCamera(view, rider, Vector3.forward);
            var facingOut = RigCamera(view, rider, Vector3.back);
            var shoreZ = facingShore.Rig.transform.position.z;
            var outZ = facingOut.Rig.transform.position.z;
            try
            {
                Assert.That(outZ, Is.GreaterThan(rider.z),
                    "paddling out should swing the camera round to the new tail");
                Assert.That(shoreZ, Is.LessThan(rider.z));
            }
            finally
            {
                Cleanup(facingShore);
                Cleanup(facingOut);
            }
        }

        // The swing views do not orbit. Whichever way the board points, the
        // eye stays shoreward of the rider so the wave is never between the
        // camera and the surfer.
        [TestCase(WaveLabCamera.ViewMode.Chase)]
        [TestCase(WaveLabCamera.ViewMode.FollowCrest)]
        public void TheSwingViewsStayOnTheShoreSideWhicheverWayTheBoardPoints(
            WaveLabCamera.ViewMode view)
        {
            var rider = new Vector3(0f, 0.5f, 24f);
            var facingShore = RigCamera(view, rider, Vector3.forward);
            var facingOut = RigCamera(view, rider, Vector3.back);
            try
            {
                Assert.That(facingShore.Rig.transform.position.z, Is.GreaterThan(rider.z),
                    "riding in, the camera crossed to the ocean side of the wave");
                Assert.That(facingOut.Rig.transform.position.z, Is.GreaterThan(rider.z),
                    "turning to paddle out swung the camera through the face");
            }
            finally
            {
                Cleanup(facingShore);
                Cleanup(facingOut);
            }
        }

        /// <summary>The rider's left. Unity is left-handed: right is up × forward.</summary>
        private static Vector3 LeftOf(Vector3 heading) => -Vector3.Cross(Vector3.up, heading);

        // "If I'm going right it would be over my left shoulder, kind of looking
        // down ... if we're going left, it would have to be out in front of the
        // rider on the right side." Going right is +X — a surfer facing the
        // beach (+Z) has +X on their right — and on either heading the shoulder
        // he named is the one facing the beach.
        [TestCase(1f, true)]
        [TestCase(-1f, false)]
        public void TheShoulderShotSitsOverTheBeachSideShoulder(float headingX, bool leftShoulder)
        {
            var rider = new Vector3(4f, 0.4f, 18f);
            var heading = new Vector3(headingX, 0f, 0f);
            var (eye, aim) = WaveLabCamera.ShoulderShot(rider, heading, 0f);
            var offset = eye - rider;
            var shoulder = leftShoulder ? LeftOf(heading) : -LeftOf(heading);

            Assert.That(Vector3.Dot(offset, shoulder), Is.GreaterThan(1f),
                leftShoulder ? "going right, the shot is not over the left shoulder"
                    : "going left, the shot is not over the right shoulder");
            Assert.That(offset.z, Is.GreaterThan(1f), "that shoulder faces the beach: in front of the wave");
            Assert.That(Vector3.Dot(offset, heading), Is.LessThan(0f), "over the shoulder, not out past the nose");
            Assert.That(offset.y, Is.GreaterThan(1.5f), "high enough to look down on the rider");

            var look = aim - eye;
            Assert.That(look.y, Is.LessThan(0f), "looking down");
            Assert.That(Vector3.Dot(new Vector3(look.x, 0f, look.z).normalized, heading), Is.GreaterThan(0.6f),
                "looking down the line the rider is driving along");
        }

        // Same rule as the swing views: in front of the wave whatever the board
        // does. A shoulder taken straight off the board swaps to the ocean side
        // the moment the rider points at the beach, and a nose shot on a rider
        // climbing the face would put the lens over the lip.
        [TestCase(WaveLabCamera.ViewMode.Shoulder, 1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, -1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, 0f, 1f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, 0f, -1f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, 0.26f, 0.97f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, 0.7f, 0.7f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, -0.7f, -0.7f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, 1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, -1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, 0f, 1f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, 0f, -1f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, 0.7f, -0.7f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, -0.7f, -0.7f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, 0.1f, -0.99f)]
        public void TheBeachSideShotsNeverCrossToTheOceanSide(
            WaveLabCamera.ViewMode view, float headingX, float headingZ)
        {
            var rider = new Vector3(0f, 0.5f, 24f);
            var rig = RigCamera(view, rider, new Vector3(headingX, 0f, headingZ).normalized);
            try
            {
                Assert.That(rig.Rig.transform.position.z, Is.GreaterThan(rider.z),
                    "the camera crossed to the ocean side of the wave");
            }
            finally
            {
                Cleanup(rig);
            }
        }

        // "Closer to a GoPro style on the back of the board, really tight."
        [TestCase(1f, 0f)]
        [TestCase(-1f, 0f)]
        public void TheTailCamRidesTightOnTheTailLookingDownTheLine(float headingX, float headingZ)
        {
            var rider = new Vector3(2f, 0.4f, 20f);
            var heading = new Vector3(headingX, 0f, headingZ).normalized;
            var rig = RigCamera(WaveLabCamera.ViewMode.TailCam, rider, heading);
            try
            {
                var camera = rig.Rig.transform;
                var offset = camera.position - rider;
                Assert.That(offset.magnitude, Is.LessThan(2.5f), "not tight on the board");
                Assert.That(Vector3.Dot(offset, heading), Is.LessThan(-1f), "not back on the tail");
                Assert.That(offset.y, Is.InRange(0.5f, 2f), "a tail mount sits low, not over the rider's head");
                var look = camera.forward;
                Assert.That(Vector3.Dot(new Vector3(look.x, 0f, look.z).normalized, heading), Is.GreaterThan(0.9f),
                    "not looking where the board is going");
            }
            finally
            {
                Cleanup(rig);
            }
        }

        // "It's on the nose, not beach side. It's in front of wherever the
        // surfboard is pointing, looking straight back at the surfboard, where
        // the barrel should be behind. You should be able to see the whole
        // wave. It's like leading the surfer on the wave."
        [TestCase(1f, 0f)]
        [TestCase(-1f, 0f)]
        public void TheNoseCamLeadsTheRiderLookingStraightBack(float headingX, float headingZ)
        {
            var rider = new Vector3(2f, 0.4f, 20f);
            var heading = new Vector3(headingX, 0f, headingZ).normalized;
            var rig = RigCamera(WaveLabCamera.ViewMode.NoseCam, rider, heading);
            try
            {
                var camera = rig.Rig.transform;
                var offset = camera.position - rider;
                Assert.That(Vector3.Dot(offset, heading), Is.GreaterThan(10f * SurferRig.Scale), "not leading far enough to see the wave");
                Assert.That(offset.magnitude, Is.LessThan(20f), "too far off to read the rider");
                Assert.That(Mathf.Abs(Vector3.Dot(offset, LeftOf(heading))), Is.LessThan(1.5f),
                    "off to the side: the nose cam sits on the board's line, not the beach side");
                Assert.That(offset.y, Is.GreaterThan(1.5f * SurferRig.Scale), "too low to see the wave over the rider");
                var look = camera.forward;
                Assert.That(Vector3.Dot(new Vector3(look.x, 0f, look.z).normalized, heading), Is.LessThan(-0.9f),
                    "not looking straight back at the board");
            }
            finally
            {
                Cleanup(rig);
            }
        }

        // A nose swinging through straight out to sea must not throw a 12 m
        // lever from one side of the rider to the other.
        [Test]
        public void TheNoseCamDoesNotFlipWhenTheBoardPointsOutToSea()
        {
            var rider = new Vector3(0f, 0.5f, 24f);
            var left = WaveLabCamera.NoseShot(rider, new Vector3(-0.05f, 0f, -1f).normalized, 0f).Eye;
            var right = WaveLabCamera.NoseShot(rider, new Vector3(0.05f, 0f, -1f).normalized, 0f).Eye;
            Assert.That(Vector3.Distance(left, right), Is.LessThan(3f), "the eye jumped across the rider");
        }

        // A 12 m sight line crosses far more water than the close shots. The
        // clearance pass may lift the lead shot, but tucking it toward the
        // rider turns it back into the close nose mount Ian rejected. The
        // face is oblique, as on a point, so the water under the line rises
        // toward the eye.
        [TestCase(1f, 0f, 0.25f)]
        [TestCase(1f, 0f, -0.25f)]
        [TestCase(-1f, 0f, 0.25f)]
        [TestCase(0.7f, -0.7f, 0.25f)]
        public void TheNoseCamStaysOutFrontOverAnObliqueFace(float headingX, float headingZ, float skew)
        {
            const float riderZ = 20f;
            System.Func<Vector2, float> face = p =>
            {
                var d = (p.y - (riderZ - 3f + skew * p.x)) / 3f;
                return 3f * Mathf.Exp(-d * d);
            };
            var heading = new Vector3(headingX, 0f, headingZ).normalized;
            var rider = new Vector3(2f, face(new Vector2(2f, riderZ)), riderZ);
            var rig = RigCamera(WaveLabCamera.ViewMode.NoseCam, rider, heading);
            try
            {
                rig.Rig.SetSurfaceSampler(face);
                rig.Rig.SetView(WaveLabCamera.ViewMode.NoseCam);
                var offset = rig.Rig.transform.position - rider;
                Assert.That(Vector3.Dot(offset, WaveLabCamera.NoseLeadDirection(heading)), Is.GreaterThan(8f * SurferRig.Scale),
                    "the clearance pass tucked the lead shot back onto the nose");
                Assert.That(offset.y, Is.LessThan(12f), "climbed off instead of leading");
            }
            finally
            {
                Cleanup(rig);
            }
        }

        // Close shots lose the rider first: a metre sideways is a quarter of
        // the frame at this range. Landscape 16:9 at the scene's 60°.
        [TestCase(WaveLabCamera.ViewMode.Shoulder, 1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, -1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.Shoulder, 0.7f, -0.7f)]
        [TestCase(WaveLabCamera.ViewMode.TailCam, 1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.TailCam, -1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, 1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, -1f, 0f)]
        [TestCase(WaveLabCamera.ViewMode.NoseCam, 0.7f, -0.7f)]
        public void TheCloseShotsKeepTheRiderInFrame(WaveLabCamera.ViewMode view, float headingX, float headingZ)
        {
            var rider = new Vector3(2f, 0.4f, 20f);
            var rig = RigCamera(view, rider, new Vector3(headingX, 0f, headingZ).normalized);
            try
            {
                var camera = rig.Rig.GetComponent<Camera>();
                camera.fieldOfView = WaveLabCamera.BaseVerticalFov;
                camera.aspect = 16f / 9f;
                var chest = camera.WorldToViewportPoint(rider + Vector3.up * 0.6f);
                Assert.That(chest.z, Is.GreaterThan(0f), "rider behind the lens");
                Assert.That(chest.x, Is.InRange(0.1f, 0.9f), "rider off the side of the frame");
                Assert.That(chest.y, Is.InRange(0.1f, 0.9f), "rider off the top or bottom of the frame");
            }
            finally
            {
                Cleanup(rig);
            }
        }

        /// <summary>A crest this tall, a Gaussian bump centred this far
        /// seaward of the rider. Flat water everywhere else.</summary>
        private static System.Func<Vector2, float> Crest(float height, float seawardOf, float riderZ)
        {
            var centre = riderZ - seawardOf;
            return p =>
            {
                var d = (p.y - centre) / 3f;
                return height * Mathf.Exp(-d * d);
            };
        }

        // "The camera should rise as the wave gets closer so you can tell when
        // a wave is coming." A set at the edge of the watch range counts for
        // nothing; the same set a few board-lengths behind lifts the shot in
        // full. The wave that has already passed - shoreward, +Z - counts for
        // nothing either: the rider is on its back, not in front of it.
        [Test]
        public void ApproachingWaveLiftGrowsAsTheSetGetsCloser()
        {
            var rider = new Vector3(0f, 0.3f, 10f);
            var far = WaveLabCamera.ApproachingWaveLift(Crest(2f, 27f, rider.z), rider);
            var mid = WaveLabCamera.ApproachingWaveLift(Crest(2f, 15f, rider.z), rider);
            var near = WaveLabCamera.ApproachingWaveLift(Crest(2f, 5f, rider.z), rider);
            var passed = WaveLabCamera.ApproachingWaveLift(Crest(2f, -8f, rider.z), rider);

            Assert.That(WaveLabCamera.ApproachingWaveLift(null, rider), Is.EqualTo(0f));
            Assert.That(WaveLabCamera.ApproachingWaveLift(_ => 0.4f, rider), Is.EqualTo(0f), "flat water");
            Assert.That(far, Is.LessThan(0.4f), "a set 27 m out has barely started to lift");
            Assert.That(mid, Is.GreaterThan(far));
            Assert.That(near, Is.GreaterThan(mid));
            Assert.That(near, Is.GreaterThan(1.4f), "a 2 m crest 5 m behind lifts most of its height");
            Assert.That(passed, Is.EqualTo(0f), "a wave that already passed under the rider");
        }

        // Off the grid the surface sampler answers negative infinity. Two of
        // those differenced is NaN, and Unity's Mathf.Min(NaN, cap) returns the
        // *cap*, so "there is no water out there" used to read as an
        // eight-metre wave and throw the shot twelve metres into the air on the
        // frame the probe line crossed the boundary.
        [Test]
        public void ApproachingWaveLiftIgnoresWaterOffTheGrid()
        {
            var rider = new Vector3(0f, 0.3f, 10f);

            System.Func<Vector2, float> offTheGridBehind =
                p => p.y < -5f ? float.NegativeInfinity : 0f;
            Assert.That(WaveLabCamera.ApproachingWaveLift(offTheGridBehind, rider), Is.EqualTo(0f),
                "flat water that runs off the grid is still flat water");

            Assert.That(WaveLabCamera.ApproachingWaveLift(_ => float.NegativeInfinity, rider),
                Is.EqualTo(0f), "a rider off the grid has no wave behind them");

            // A real crest inside the range still counts even when the far end
            // of the probe line has left the grid.
            System.Func<Vector2, float> crestThenNothing = p =>
            {
                if (p.y < -5f) { return float.NegativeInfinity; }
                var d = (p.y - (rider.z - 5f)) / 3f;
                return 2f * Mathf.Exp(-d * d);
            };
            var lift = WaveLabCamera.ApproachingWaveLift(crestThenNothing, rider);
            Assert.That(lift, Is.GreaterThan(1.4f).And.LessThan(2f));
        }

        // The shot the rider asked for by name: out on the flat water they are
        // driving toward, looking back up the face at them. Seaward of the
        // rider is the back of the wave, which is what this replaced.
        [TestCase(0f, 1f)]
        [TestCase(1f, 0f)]
        [TestCase(-1f, 0f)]
        [TestCase(0.5f, -0.87f)]
        public void TheRidingShotWatchesFromInFrontOfTheWave(float headingX, float headingZ)
        {
            var rider = new Vector3(4f, 0.4f, 18f);
            var heading = new Vector3(headingX, 0f, headingZ).normalized;
            var (eye, aim) = WaveLabCamera.RideShot(rider, heading, 0f);

            Assert.That(eye.z, Is.GreaterThan(rider.z + 2f),
                "the eye must be shoreward of the rider — in front of the wave, not behind it");
            Assert.That(eye.y, Is.GreaterThan(rider.y + 1f), "and above the deck");
            Assert.That((aim - eye).z, Is.LessThan(0f),
                "the shot has to look back seaward, up the face");

            // Waves arrive from -Z, so the wave is behind the rider from here:
            // the surfer sits between the camera and the face, never behind it.
            var toRider = (rider - eye).normalized;
            Assert.That(Vector3.Dot(toRider, Vector3.back), Is.GreaterThan(0.4f));
        }

        [Test]
        public void ThePaddlingShotAlsoWatchesFromTheShoreSide()
        {
            var rider = new Vector3(4f, 0.2f, 18f);
            var (eye, aim) = WaveLabCamera.PaddleShot(rider, Vector3.forward, 0f);

            Assert.That(eye.z, Is.GreaterThan(rider.z),
                "the paddler is watched from the shore side too, so the swing to " +
                "the riding shot never crosses the wave");
            Assert.That(eye.y, Is.GreaterThan(rider.y + 5f), "and from well above");
            Assert.That(aim.z, Is.LessThan(rider.z),
                "aimed seaward past them, so the set they are waiting for is in frame");
        }

        [Test]
        public void ASetBehindTheRiderRaisesTheRidingShot()
        {
            var rider = new Vector3(0f, 0.4f, 18f);
            var flat = WaveLabCamera.RideShot(rider, Vector3.forward, 0f).Eye;
            var set = WaveLabCamera.RideShot(rider, Vector3.forward, 3f).Eye;

            Assert.That(set.y, Is.GreaterThan(flat.y + 1f));
            Assert.That(set.z, Is.EqualTo(flat.z).Within(1e-4f), "only the height answers the set");
        }

        // The eye used to pick its tuck from a ladder of four fixed fractions,
        // so a face growing smoothly in front of the camera moved it in
        // quarter-of-the-way-to-the-rider jumps — the yank. The test for that
        // is refinement: sweep a wall upward in steps, then in steps a quarter
        // the size, and a shot that travels moves a quarter as far per step
        // while a shot that teleports crosses the same cliff either way.
        [Test]
        public void TheShotMovesContinuouslyAsAFaceGrows()
        {
            var coarse = WorstStepOverAGrowingFace(0.25f);
            var fine = WorstStepOverAGrowingFace(0.0625f);

            Assert.That(coarse, Is.GreaterThan(0f), "the sweep never moved the camera");
            Assert.That(fine, Is.LessThan(coarse * 0.5f),
                $"refining the sweep four times did not shrink the largest move " +
                $"({coarse:0.00} m -> {fine:0.00} m): the shot is jumping, not travelling");
        }

        /// <summary>Largest distance the settled shot moves for one step of a
        /// wall of water growing between the camera and the rider.</summary>
        private static float WorstStepOverAGrowingFace(float step)
        {
            var rider = new GameObject("Rider");
            rider.transform.SetPositionAndRotation(
                new Vector3(0f, 0.1f, 20f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
            var host = new GameObject("Camera");
            host.AddComponent<Camera>();
            var rig = host.AddComponent<WaveLabCamera>();
            rig.Awake();
            rig.SetFollowTarget(rider.transform);

            try
            {
                var previous = Vector3.zero;
                var worst = 0f;
                for (var index = 0; index * step <= 12f; index++)
                {
                    var height = index * step;
                    // A smooth face rather than a step wall: a sampler that
                    // jumps in z would put its own discontinuity in the shot
                    // and this test would be measuring the fixture.
                    rig.SetSurfaceSampler(
                        position => height / (1f + Mathf.Exp((position.y - 19f) * 2.4f)));
                    rig.SetView(WaveLabCamera.ViewMode.FollowCrest);
                    var eye = host.transform.position;
                    Assert.That(
                        float.IsNaN(eye.x) || float.IsNaN(eye.y) || float.IsNaN(eye.z),
                        Is.False, $"non-finite pose at a {height} m face");
                    if (index > 0)
                    {
                        worst = Mathf.Max(worst, Vector3.Distance(previous, eye));
                    }

                    previous = eye;
                }

                return worst;
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(rider);
            }
        }

        // Once the set is right behind the rider the eye is above it and the
        // aim has swung back down onto the surfer, so the wave never hides
        // them when they stand: the rider stays framed, not under the pads.
        [Test]
        [TestCase(WaveLabCamera.ViewMode.Chase)]
        [TestCase(WaveLabCamera.ViewMode.Behind)]
        public void RiderViewsRiseAndTiltDownAsASetApproaches(WaveLabCamera.ViewMode view)
        {
            var riderPosition = new Vector3(0f, 0.5f, 10f);
            var rig = RigCamera(view, riderPosition, Vector3.forward);
            try
            {
                rig.Rig.SetSurfaceSampler(_ => 0f);
                rig.Rig.SetView(view);
                var flatEye = rig.Rig.transform.position;
                var flatPitch = rig.Rig.transform.forward.y;

                rig.Rig.SetSurfaceSampler(Crest(2f, 5f, riderPosition.z));
                rig.Rig.SetView(view);
                var setEye = rig.Rig.transform.position;
                var setPitch = rig.Rig.transform.forward.y;

                Assert.That(setEye.y, Is.GreaterThan(flatEye.y + 1f), "the shot rises ahead of the set");
                Assert.That(setPitch, Is.LessThan(flatPitch), "and tilts down onto the rider");

                var camera = rig.Rig.GetComponent<Camera>();
                var chest = camera.WorldToViewportPoint(riderPosition + Vector3.up * 0.6f);
                Assert.That(chest.z, Is.GreaterThan(0f), "rider in front of the camera");
                Assert.That(chest.x, Is.InRange(0.2f, 0.8f));
                Assert.That(chest.y, Is.InRange(0.25f, 0.75f), "rider stays framed while the set lifts the shot");
            }
            finally
            {
                Cleanup(rig);
            }
        }

        /// <summary>The opening frame is the whole report: a Mac player that
        /// loses focus stops updating (runInBackground), so whatever the very
        /// first frames showed is what stays on screen. If the camera is still
        /// flying in from its parked seaward pose, that frozen frame is empty
        /// ocean - which is exactly how "there's no surfer" gets reported.
        /// </summary>
        [Test]
        public void FollowTargetIsInFrameImmediately()
        {
            var rider = new GameObject("Rider");
            rider.transform.position = new Vector3(-12f, 0.1f, 15.6f);

            var host = new GameObject("Camera");
            var camera = host.AddComponent<Camera>();
            camera.fieldOfView = 52f;
            camera.aspect = 2.44f;
            var rig = host.AddComponent<WaveLabCamera>();
            rig.Awake();
            rig.SetView(WaveLabCamera.ViewMode.FollowCrest);

            // The parked pose Awake() lands on with nobody to follow.
            host.transform.position = new Vector3(0f, 3.2f, -24f);

            rig.SetFollowTarget(rider.transform);

            // Inside the frustum is not the bar: the parked pose is 41 m out,
            // which keeps the rider technically on screen as a handful of
            // pixels. The chase shot sits ~7 m back, so anything past 12 m
            // means the camera is still flying in.
            var viewport = camera.WorldToViewportPoint(rider.transform.position);
            Assert.That(viewport.z, Is.GreaterThan(0f), "rider is behind the camera");
            Assert.That(viewport.x, Is.InRange(0.25f, 0.75f), "rider is not centred");
            Assert.That(viewport.y, Is.InRange(0.1f, 0.9f), "rider is off frame vertically");
            Assert.That(
                Vector3.Distance(camera.transform.position, rider.transform.position),
                Is.LessThan(12f), "camera has not closed on the rider");

            Object.DestroyImmediate(host);
            Object.DestroyImmediate(rider);
        }

        /// <summary>A wave pool that stops solving the moment another window
        /// takes focus reads as a broken build: the surfer is frozen wherever
        /// the last frame left them, and clicking back in snaps time forward.
        /// </summary>
        [Test]
        public void ThePlayerKeepsRunningWithoutFocus()
        {
            Assert.That(UnityEditor.PlayerSettings.runInBackground, Is.True);
        }

        /// <summary>The follow camera used to be a driving-game chase cam:
        /// wherever the nose points is what you see, always the same distance
        /// behind it. That was tried against a shore-side shot once and kept,
        /// because parking the eye on the shore outright meant a turn spun the
        /// surfer inside a static frame rather than the world turning under
        /// them. Ian asked for the shore side again on 2026-09-06 — "I wanna be
        /// on the shore side of the wave, not the ocean side" — so the shot is
        /// now shoreward-dominant rather than shore-locked:
        /// <c>WaveLabCamera.HeadingShade</c> lets the board swing the eye
        /// through a cone about 37 degrees either side of straight-on, which
        /// keeps the world turning under a carve while making it arithmetically
        /// impossible for the eye to end up seaward. Do not restore the orbit.
        /// This test keeps the tripwire that came out of the original decision:
        /// whatever the shot does, the rider may not end up behind a wall of
        /// water, and the camera may not solve that by flying off.</summary>
        [Test]
        public void TheCameraClimbsOverAWaveStandingBetweenItAndTheRider()
        {
            // A wall of water sits behind the rider, exactly where a chase
            // camera wants to be. The shot has to clear it or the surfer is
            // hidden behind the face — the "surfer disappears" report.
            var rider = new GameObject("Rider");
            rider.transform.SetPositionAndRotation(
                new Vector3(0f, 0.1f, 20f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
            var host = new GameObject("Camera");
            var camera = host.AddComponent<Camera>();
            var rig = host.AddComponent<WaveLabCamera>();
            rig.Awake();
            rig.SetSurfaceSampler(position => position.y < 19f ? 2.5f : 0f);
            rig.SetView(WaveLabCamera.ViewMode.FollowCrest);
            rig.SetFollowTarget(rider.transform);

            var eye = camera.transform.position;
            var chest = rider.transform.position + Vector3.up * 0.6f;
            var worstClearance = float.PositiveInfinity;
            for (var step = 0; step <= 12; step++)
            {
                var point = Vector3.Lerp(eye, chest, step / 12f);
                var surface = point.z < 19f ? 2.5f : 0f;
                worstClearance = Mathf.Min(worstClearance, point.y - surface);
            }

            Assert.That(worstClearance, Is.GreaterThanOrEqualTo(0f),
                "the wave face still stands between the camera and the rider");
            Assert.That(eye.y, Is.LessThan(20f), "the camera flew to orbit instead of clearing the face");

            // From the shore side the board is coming at the lens, so facing
            // seaward is facing the rider — and the swell behind them.
            var look = camera.transform.forward;
            Assert.That(Vector3.Dot(new Vector3(look.x, 0f, look.z).normalized, Vector3.back),
                Is.GreaterThan(0.5f), "the camera stopped looking back at the rider");
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(rider);
        }

        [TestCase(1f, 0f)]
        [TestCase(-1f, 0f)]
        [TestCase(0f, 1f)]
        [TestCase(0.7f, -0.7f)]
        public void TheFollowCameraLeansWithTheBoardWithoutCrossingTheWave(
            float headingX, float headingZ)
        {
            var heading = new Vector3(headingX, 0f, headingZ).normalized;

            var rider = new GameObject("Rider");
            rider.transform.SetPositionAndRotation(
                new Vector3(-4f, 0.2f, 20f), Quaternion.LookRotation(heading, Vector3.up));

            var host = new GameObject("Camera");
            var camera = host.AddComponent<Camera>();
            var rig = host.AddComponent<WaveLabCamera>();
            rig.Awake();
            rig.SetView(WaveLabCamera.ViewMode.FollowCrest);

            rig.SetFollowTarget(rider.transform);

            var offset = camera.transform.position - rider.transform.position;
            var flatOffset = new Vector3(offset.x, 0f, offset.z);

            // front = +Z + heading * HeadingShade, normalised. With a shade of
            // 0.6 the worst case is a heading 127 degrees off shore, which
            // leans the eye 37 degrees off straight-on — cos 37 = 0.8. The sum
            // cannot reach 90 degrees at any heading, so no board angle puts
            // the camera on the ocean side of the wave.
            Assert.That(Vector3.Dot(flatOffset.normalized, Vector3.forward), Is.GreaterThan(0.79f),
                "the board swung the camera further than a lean off the shore side");
            Assert.That(offset.z, Is.GreaterThan(0f), "camera crossed to the ocean side of the wave");
            Assert.That(flatOffset.magnitude, Is.InRange(2f, 10f), "camera is not a watching distance out");
            Assert.That(offset.y, Is.GreaterThan(1f), "camera is not above the deck");

            var look = camera.transform.forward;
            var flatLook = new Vector3(look.x, 0f, look.z).normalized;
            Assert.That(Vector3.Dot(flatLook, Vector3.back), Is.GreaterThan(0.79f),
                "camera is not looking back seaward at the rider and the swell behind them");

            Object.DestroyImmediate(host);
            Object.DestroyImmediate(rider);
        }

        /// <summary>
        /// The riding eye is not allowed to sit on the back of the wave. The
        /// shot already aims downwave, but the swing out of the paddling shot,
        /// the glide lag and a pose that flickers in and out of standing can
        /// each leave the eye behind the crest, so the floor is what actually
        /// guarantees it.
        /// </summary>
        [Test]
        public void RidingEyeIsHeldOnTheFaceSideOfTheWave()
        {
            var rider = new Vector3(-6f, 0.7f, 48.6f);

            // The paddling shot: high and upwave, the worst case the swing
            // starts from.
            var behind = new Vector3(-6f, 11f, 44f);
            var held = WaveLabCamera.FrontOfTheWave(behind, rider, 1f);
            Assert.That(held.z, Is.GreaterThan(rider.z), "eye stayed on the back of the wave while riding");
            Assert.That(held.x, Is.EqualTo(behind.x), "the floor moved the eye sideways");
            Assert.That(held.y, Is.EqualTo(behind.y), "the floor changed the eye height");
        }

        [Test]
        public void FrontFloorLeavesTheEyeAloneBeforeTheRiderstands()
        {
            var rider = new Vector3(-6f, 0.7f, 48.6f);
            var behind = new Vector3(-6f, 11f, 44f);

            // swing 0 is prone or sitting: Ian asked for the front-side shot
            // only while riding, so the paddling camera must be untouched.
            Assert.That(WaveLabCamera.FrontOfTheWave(behind, rider, 0f), Is.EqualTo(behind));
        }

        [Test]
        public void FrontFloorNeverPullsAnAlreadyGoodShotBack()
        {
            var rider = new Vector3(-6f, 0.7f, 48.6f);
            var far = new Vector3(-4f, 4.4f, 55.8f);

            // A shot already out on the flat is further downwave than the floor
            // asks for, and the floor is a maximum, not a target.
            Assert.That(WaveLabCamera.FrontOfTheWave(far, rider, 1f), Is.EqualTo(far));
        }

        /// <summary>The transition is the part Ian is watching. The swing takes
        /// 0.7 s out of a shot 4.5 m seaward, so a floor that only reaches full
        /// standoff at swing 1 spends the whole stand-up behind the crest. This
        /// is the test that a mid-swing eye is already out front.</summary>
        [Test]
        public void FrontFloorBindsDuringTheStandUpNotJustAfterIt()
        {
            var rider = new Vector3(-6f, 0.7f, 48.6f);
            var behind = new Vector3(-6f, 11f, 44f);

            for (var swing = 0.25f; swing <= 1f; swing += 0.25f)
            {
                Assert.That(
                    WaveLabCamera.FrontOfTheWave(behind, rider, swing).z,
                    Is.GreaterThanOrEqualTo(rider.z + WaveLabCamera.FrontStandoff - 1e-4f),
                    $"swing {swing} left the eye short of the standoff");
            }

            // And still moving off the eye's own position at the very bottom,
            // so nothing snaps the instant the rider twitches into a stand.
            Assert.That(
                WaveLabCamera.FrontOfTheWave(behind, rider, 0.02f).z,
                Is.LessThan(rider.z + WaveLabCamera.FrontStandoff));
        }
    }
}
