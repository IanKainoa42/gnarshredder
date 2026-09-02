using UnityEngine;

namespace GnarShredder.WaveLab
{
    public enum OarSide
    {
        Left = 0,
        Right = 1
    }

    /// <summary>What the thumbs are asking the board to do this frame.</summary>
    public struct OarCommand
    {
        public float Steer;
        public float Paddle;
        public bool Sprint;
        public bool Sit;
        public bool Stand;

        /// <summary>True while the player is actually working the oars, so the
        /// HUD can hand control over from the auto brain. Deliberately excludes
        /// the idle sit: resting is the absence of input, and it must not read
        /// as someone taking the wheel.</summary>
        public bool Engaged;
    }

    /// <summary>
    /// Thumbs as oars.
    ///
    /// One primitive — a thumb on the left half of the band or the right — does
    /// all four jobs, told apart by how long it stays down and what came before
    /// it:
    ///
    /// * Alternating short strokes (left, right, left, right) paddle forward.
    ///   The interval between them is the cadence, and the cadence is the
    ///   speed: dig faster and each stroke lands a bigger pulse, and at the top
    ///   of the range it asks for a sprint as well. Stop and the thrust bleeds
    ///   off over <see cref="StrokeDecaySeconds"/>, which is what lets
    ///   <see cref="RiderPoseSolver"/> stand the rider up on its own.
    /// * Holding a thumb down is that hand trailing in the water. It kills the
    ///   thrust on that side and pivots the board toward it — the way you spin
    ///   a board to face a set. Below riding speed it sits the rider, because
    ///   dragging a hand and sitting up are the same manoeuvre; at speed it is
    ///   a rail-drag carve and the rider stays on their feet.
    /// * Both thumbs down is both hands in: a straight stop, no rotation.
    /// * Two taps on the *same* side pop the rider up. Same-side is what makes
    ///   this unambiguous — a paddle stroke always crosses to the other thumb,
    ///   so a stroke pair can never read as a double tap.
    /// * Resting sits, once the board has actually come to rest. The speed gate
    ///   is the "don't sit me while I'm prone" rule: a rider still gliding out
    ///   through the impact zone is not resting, they are between strokes.
    ///
    /// Pure C#: time arrives as an argument and nothing here reads
    /// <see cref="Time"/>, <see cref="Screen"/> or the board. EditMode tests
    /// drive it directly, which is the only lane that can — a two-thumb cadence
    /// cannot be reproduced with the simulator's single mouse pointer.
    /// </summary>
    public sealed class OarPaddle
    {
        /// <summary>Longer than this and the thumb is an oar in the water, not
        /// a stroke. Set past a comfortable tap but well short of a deliberate
        /// hold, so neither gesture has to be performed carefully.</summary>
        public const float HoldSeconds = 0.26f;

        /// <summary>Gap between a lift and the next press on the same side that
        /// still reads as a double tap.</summary>
        public const float DoubleTapSeconds = 0.3f;

        /// <summary>How long a pop-up request stays asserted. Only long enough
        /// for the pose solver to see it — <see cref="StickRider"/> remembers
        /// the pose from there, so nothing needs a toggle.</summary>
        public const float StandHoldSeconds = 0.6f;

        /// <summary>Stroke interval that counts as flat out. Measured
        /// release to release, and deliberately clear of
        /// <see cref="HoldSeconds"/>: a thumb is on the glass for something
        /// like 100 ms per tap, so an interval near the hold threshold is not
        /// a rhythm a hand can actually produce, and setting the ceiling there
        /// would leave the top of the range — the sprint — unreachable.</summary>
        public const float FastStrokeSeconds = 0.28f;

        /// <summary>Stroke interval at which the cadence bonus has run out and
        /// each stroke is worth <see cref="MinStrokeThrust"/> alone.</summary>
        public const float SlowStrokeSeconds = 0.9f;

        /// <summary>Past this the previous stroke is forgotten, so the next one
        /// starts a fresh cadence rather than inheriting a stale interval.</summary>
        public const float CadenceWindowSeconds = 1.2f;

        /// <summary>What a single stroke is worth with no rhythm behind it.
        /// Enough to move the board; not enough to catch anything.</summary>
        public const float MinStrokeThrust = 0.45f;

        /// <summary>Time for a stroke's thrust to bleed away completely. Long
        /// enough that a steady cadence reads as continuous effort, short
        /// enough that stopping is felt within a stroke or two.</summary>
        public const float StrokeDecaySeconds = 0.7f;

        /// <summary>Thrust drains this fast with a hand in the water.</summary>
        public const float HoldBrakeSeconds = 0.18f;

        /// <summary>Cadence above which the stroke is a sprint. Only reachable
        /// by alternating near <see cref="FastStrokeSeconds"/>.</summary>
        public const float SprintThrust = 0.9f;

        /// <summary>How fast the pivot builds. Instant would snap the board
        /// (and the chase camera with it) the moment a thumb landed.</summary>
        public const float SteerRatePerSecond = 7f;

        /// <summary>At or above this the rider is committed to a wave, and a
        /// trailing hand is a carve rather than a request to sit down. Shared
        /// with the pose solver so the two never disagree about what riding
        /// means.</summary>
        public const float RideGuardSpeed = RiderPoseSolver.PopUpSpeed;

        /// <summary>Hands off this long with the board stopped and the rider
        /// sits up on their own.</summary>
        public const float IdleSitSeconds = 1.4f;

        /// <summary>"Resting" means stopped, not merely un-stroked — a board
        /// still carrying way is a prone rider between strokes.</summary>
        public const float IdleSitSpeed = 1.1f;

        private readonly bool[] _down = new bool[2];
        private readonly float[] _pressTime = new float[2];

        private int _lastStrokeSide = -1;
        private float _lastStrokeTime;
        private float _lastActivityTime;
        private float _thrust;
        private float _steer;
        private float _standUntil = float.NegativeInfinity;

        /// <summary>Forgets every finger and every stroke. Called when control
        /// hands back to the auto brain and when the screen rotates: without
        /// it, coming back picks up at a cadence from minutes ago and the board
        /// lurches on the first frame.</summary>
        public void Reset(float time)
        {
            _down[0] = false;
            _down[1] = false;
            _lastStrokeSide = -1;
            _lastStrokeTime = time;
            _lastActivityTime = time;
            _thrust = 0f;
            _steer = 0f;
            _standUntil = float.NegativeInfinity;
        }

        public void Press(OarSide side, float time)
        {
            var index = (int)side;
            if (_down[index])
            {
                return;
            }

            _down[index] = true;
            _pressTime[index] = time;
            _lastActivityTime = time;

            if (_lastStrokeSide != index || time - _lastStrokeTime > DoubleTapSeconds)
            {
                return;
            }

            // Pop-up. The thrust is dropped because you cannot stand
            // mid-stroke: leaving it up would have the pose solver refuse the
            // very request that just came in. The history is cleared so this
            // press starts a fresh pair rather than chaining off the tap it
            // just consumed.
            _standUntil = time + StandHoldSeconds;
            _lastStrokeSide = -1;
            _thrust = 0f;
        }

        public void Release(OarSide side, float time)
        {
            var index = (int)side;
            if (!_down[index])
            {
                return;
            }

            _down[index] = false;
            _lastActivityTime = time;

            if (time - _pressTime[index] > HoldSeconds)
            {
                // That was an oar in the water. It ends no stroke and starts no
                // cadence, and it clears the history so the tap that follows
                // cannot pair with whatever came before the hold.
                _lastStrokeSide = -1;
                return;
            }

            var alternating = _lastStrokeSide >= 0 && _lastStrokeSide != index;
            var interval = time - _lastStrokeTime;
            var pulse = MinStrokeThrust;
            if (alternating && interval <= CadenceWindowSeconds)
            {
                var rate = Mathf.Clamp01(
                    (SlowStrokeSeconds - interval) / (SlowStrokeSeconds - FastStrokeSeconds));
                pulse = Mathf.Lerp(MinStrokeThrust, 1f, rate);
            }

            // Max, not add: a stroke tops the effort up rather than stacking,
            // so mashing both thumbs cannot out-thrust a clean rhythm.
            _thrust = Mathf.Max(_thrust, pulse);
            _lastStrokeSide = index;
            _lastStrokeTime = time;
        }

        /// <param name="speed">Board speed, the only thing this needs from the
        /// world. It gates sitting: on a wave a trailing hand carves, off one
        /// it sits you down.</param>
        public OarCommand Step(float time, float deltaTime, float speed)
        {
            var leftHold = _down[0] && time - _pressTime[0] >= HoldSeconds;
            var rightHold = _down[1] && time - _pressTime[1] >= HoldSeconds;
            var holding = leftHold || rightHold;

            // Both hands in is a stop, not a spin — the two drags cancel.
            var steerTarget = (rightHold ? 1f : 0f) - (leftHold ? 1f : 0f);
            _steer = Mathf.MoveTowards(_steer, steerTarget, SteerRatePerSecond * Mathf.Max(0f, deltaTime));

            var drain = Mathf.Max(0f, deltaTime) /
                        (holding ? HoldBrakeSeconds : StrokeDecaySeconds);
            _thrust = Mathf.Max(0f, _thrust - drain);

            var anyDown = _down[0] || _down[1];
            var standing = time < _standUntil;
            var resting = !anyDown && time - _lastActivityTime >= IdleSitSeconds;

            return new OarCommand
            {
                Steer = _steer,
                Paddle = _thrust,
                Sprint = _thrust >= SprintThrust,
                Sit = (holding && speed < RideGuardSpeed) || (resting && speed <= IdleSitSpeed),
                Stand = standing,
                Engaged = anyDown || _thrust > 0f || standing
            };
        }
    }

    /// <summary>
    /// Where the oars live on screen. A band across the bottom of the safe
    /// area, split down the middle — no ring to find and nothing to miss,
    /// because the target is half the screen.
    ///
    /// Screen metrics arrive as arguments rather than being read from
    /// <see cref="Screen"/>, so EditMode tests exercise the geometry without a
    /// display.
    /// </summary>
    public static class OarZones
    {
        /// <summary>Share of the safe area's height the band occupies. Deep
        /// enough that a thumb never has to reach for it on an iPad, shallow
        /// enough to leave the wave the top of the screen — and, in landscape,
        /// to leave the HUD's surf hint a row between the settings panel and
        /// the band it has to sit above.</summary>
        public const float BandHeightFraction = 0.3f;

        /// <summary>Floor on the band, in pixels. Only ever binds on a small
        /// editor Game view — on a device a third of the safe area is always
        /// far more than this.</summary>
        public const float MinimumBandHeight = 120f;

        /// <summary>Clearance above the home indicator, as a share of the safe
        /// area's height. A *hold* right on that edge is exactly the gesture
        /// iOS steals for the app switcher, and a hold is now the main control
        /// — so the band stops short of it. A fraction rather than a pixel
        /// count because the HUD draws in raw device pixels (resolution
        /// scaling is off), where a fixed 22 would be under three points on a
        /// 3x phone and clear nothing at all.</summary>
        public const float GestureClearanceFraction = 0.045f;

        /// <summary>Floor on that clearance, again for small viewports.</summary>
        public const float MinimumGestureClearance = 22f;

        /// <summary>Dead strip down the middle, as a share of the safe area's
        /// width. A thumb reaching across is rare; a thumb resting on the seam
        /// and flickering between sides is not, and this is what stops
        /// it.</summary>
        public const float CentreGapFraction = 0.03f;

        /// <summary><see cref="Screen.safeArea"/> counts up from the bottom of
        /// the screen; IMGUI counts down from the top. This is the same
        /// rectangle in IMGUI's frame.</summary>
        public static Rect GuiSafeArea(Rect safeArea, float screenHeight) => new Rect(
            safeArea.xMin,
            screenHeight - safeArea.yMax,
            safeArea.width,
            safeArea.height);

        /// <summary>How much of the bottom edge the band gives back to iOS.</summary>
        public static float GestureClearance(Rect guiSafe) => Mathf.Min(
            Mathf.Max(guiSafe.height * GestureClearanceFraction, MinimumGestureClearance),
            Mathf.Max(0f, guiSafe.height));

        public static float BandHeight(Rect guiSafe) => Mathf.Min(
            Mathf.Max(guiSafe.height * BandHeightFraction, MinimumBandHeight),
            Mathf.Max(0f, guiSafe.height - GestureClearance(guiSafe)));

        public static Rect Zone(Rect guiSafe, OarSide side)
        {
            var height = BandHeight(guiSafe);
            var top = guiSafe.yMax - GestureClearance(guiSafe) - height;
            var half = Mathf.Max(0f, (guiSafe.width - guiSafe.width * CentreGapFraction) * 0.5f);
            var x = side == OarSide.Left ? guiSafe.xMin : guiSafe.xMax - half;
            return new Rect(x, top, half, height);
        }

        /// <summary>Which oar a touch lands on, or null for the gap, the
        /// gesture strip and everything above the band.</summary>
        public static OarSide? Hit(Rect guiSafe, Vector2 guiPoint)
        {
            if (Zone(guiSafe, OarSide.Left).Contains(guiPoint))
            {
                return OarSide.Left;
            }

            return Zone(guiSafe, OarSide.Right).Contains(guiPoint) ? OarSide.Right : (OarSide?)null;
        }
    }
}
