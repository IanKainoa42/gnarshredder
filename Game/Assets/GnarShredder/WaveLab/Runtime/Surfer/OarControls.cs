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
        public Vector2 WeightShift;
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
    /// * A thumb pushed *up* the band pops the rider up. Every other gesture
    ///   here is timing on a stationary thumb, so travel is the one dimension
    ///   nothing else uses — and it is the motion itself: palms on the rails,
    ///   push. Timing alone could not carry it. Tapping both thumbs together
    ///   used to, and it sat a hair either side of holding both thumbs to
    ///   stop; two gestures that far apart in meaning cannot be told apart by
    ///   260 ms on the same two thumbs.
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
        public static float HoldSeconds => ControlTuning.OarHoldSeconds;

        /// <summary>How long a pop-up request stays asserted. Only long enough
        /// for the pose solver to see it — <see cref="StickRider"/> remembers
        /// the pose from there, so nothing needs a toggle.</summary>
        public static float StandHoldSeconds => ControlTuning.OarStandHoldSeconds;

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

        /// <summary>Ceiling on a one-armed cadence. Paddling on one side still
        /// rewards a faster rhythm — the same thing a two-armed cadence does —
        /// but it tops out short of <see cref="SprintThrust"/>, because one arm
        /// dragging the board around an arc is not how anyone sprints into a
        /// wave.</summary>
        public const float OneArmPeakThrust = 0.75f;

        /// <summary>How far one stroke shifts the paddling imbalance. Two
        /// strokes on the same side reach the cap; alternating strokes push
        /// opposite ways and cancel, which is why a normal cadence tracks
        /// straight without any special case for it.</summary>
        public const float LeanPerStroke = 0.5f;

        /// <summary>Steer a fully one-sided cadence is worth. Deliberately a
        /// fraction of the unit pivot a dragging hand commands: paddling on one
        /// side arcs the board around, it does not spin it.</summary>
        public const float StrokeLeanSteer = 0.35f;

        /// <summary>Time for the paddling imbalance to unwind once the strokes
        /// stop, so the arc straightens out instead of latching.</summary>
        public const float LeanDecaySeconds = 1.2f;

        /// <summary>Gap between one hand leaving the water and the other going
        /// in that still reads as one sculling motion rather than two separate
        /// drags.</summary>
        public const float ScissorWindowSeconds = 0.9f;

        /// <summary>How long a scissor stays asserted after the last swap, so a
        /// rhythm sustains the spin instead of stuttering between hands.</summary>
        public const float ScissorHoldSeconds = 0.8f;

        /// <summary>Time for a stroke's thrust to bleed away completely. Long
        /// enough that a steady cadence reads as continuous effort, short
        /// enough that stopping is felt within a stroke or two.</summary>
        public const float StrokeDecaySeconds = 0.7f;

        /// <summary>Thrust drains this fast with a hand in the water.</summary>
        public const float HoldBrakeSeconds = 0.18f;

        /// <summary>Cadence above which the stroke is a sprint. Only reachable
        /// by alternating near <see cref="FastStrokeSeconds"/>.</summary>
        public static float SprintThrust => ControlTuning.OarSprintThrust;

        /// <summary>How fast the pivot builds. Instant would snap the board
        /// (and the chase camera with it) the moment a thumb landed.</summary>
        public static float SteerRatePerSecond => ControlTuning.OarSteerRate;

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
        private float _lean;
        private float _standUntil = float.NegativeInfinity;
        private readonly bool[] _wasHolding = new bool[2];

        /// <summary>Which thumbs have travelled far enough up the band to have
        /// become a pop-up. A swiped thumb is out of the oar game until it
        /// lifts: it ends no stroke and never matures into a hand in the
        /// water, so the push that stands you up cannot also stop you.</summary>
        private readonly bool[] _swiped = new bool[2];
        private int _lastLiftSide = -1;
        private float _lastLiftTime;
        private float _scissorUntil = float.NegativeInfinity;
        private float _scissorSteer;

        /// <summary>Forgets every finger and every stroke. Called when control
        /// hands back to the auto brain and when the screen rotates: without
        /// it, coming back picks up at a cadence from minutes ago and the board
        /// lurches on the first frame.</summary>
        public void Reset(float time)
        {
            _down[0] = false;
            _down[1] = false;
            _wasHolding[0] = false;
            _wasHolding[1] = false;
            _swiped[0] = false;
            _swiped[1] = false;
            _lastStrokeSide = -1;
            _lastLiftSide = -1;
            _lastStrokeTime = time;
            _lastLiftTime = time;
            _lastActivityTime = time;
            _thrust = 0f;
            _steer = 0f;
            _lean = 0f;
            _standUntil = float.NegativeInfinity;
            _scissorUntil = float.NegativeInfinity;
            _scissorSteer = 0f;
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
            _swiped[index] = false;
            _lastActivityTime = time;
        }

        /// <summary>That thumb has been pushed up the band: pop up. Caller owns
        /// the distance, because distance is screen space and this class has no
        /// screen — see <see cref="OarZones.SwipeUpDistance"/>.
        ///
        /// Unlike every other gesture here it leaves the thrust alone. The pose
        /// solver refuses to stand a rider mid-stroke *unless* standing was
        /// asked for, and it was; killing the paddle would only bleed off the
        /// speed the stand gate is about to measure.</summary>
        public void Swipe(OarSide side, float time)
        {
            var index = (int)side;
            _swiped[index] = true;
            _standUntil = time + StandHoldSeconds;
            _lastActivityTime = time;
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

            if (_swiped[index])
            {
                // The thumb that just pushed you to your feet is not also a
                // paddle stroke on the way back down.
                _swiped[index] = false;
                _lastStrokeSide = -1;
                return;
            }

            if (time - _pressTime[index] > HoldSeconds)
            {
                // That was an oar in the water. It ends no stroke and starts no
                // cadence, and it clears the history so the tap that follows
                // cannot pair with whatever came before the hold.
                _lastStrokeSide = -1;
                return;
            }

            var interval = time - _lastStrokeTime;
            var pulse = MinStrokeThrust;
            if (_lastStrokeSide >= 0 && interval <= CadenceWindowSeconds)
            {
                // Rhythm is what a stroke is worth, on one arm or two. How long
                // the thumb stayed down never enters into it — past HoldSeconds
                // it stopped being a stroke at all, and below that a tap is a
                // tap.
                var rate = Mathf.Clamp01(
                    (SlowStrokeSeconds - interval) / (SlowStrokeSeconds - FastStrokeSeconds));
                var peak = _lastStrokeSide != index ? 1f : OneArmPeakThrust;
                pulse = Mathf.Lerp(MinStrokeThrust, peak, rate);
            }

            // Max, not add: a stroke tops the effort up rather than stacking,
            // so mashing both thumbs cannot out-thrust a clean rhythm.
            _thrust = Mathf.Max(_thrust, pulse);

            // A stroke on the right pushes the nose left, which is the opposite
            // sign to dragging that same hand. Only the imbalance survives:
            // alternating strokes cancel to nothing, a one-armed rhythm walks
            // the lean out to the cap and the board arcs.
            _lean = Mathf.Clamp(
                _lean + (index == (int)OarSide.Right ? -LeanPerStroke : LeanPerStroke), -1f, 1f);

            _lastStrokeSide = index;
            _lastStrokeTime = time;
        }

        /// <param name="speed">Board speed, the only thing this needs from the
        /// world. It gates nothing but the idle sit — a hand in the water never
        /// sits the rider down, whatever the board is doing.</param>
        public OarCommand Step(float time, float deltaTime, float speed)
        {
            var leftHold = _down[0] && !_swiped[0] && time - _pressTime[0] >= HoldSeconds;
            var rightHold = _down[1] && !_swiped[1] && time - _pressTime[1] >= HoldSeconds;
            var holding = leftHold || rightHold;
            var bothHold = leftHold && rightHold;

            TrackScissor(0, leftHold, time);
            TrackScissor(1, rightHold, time);
            var scissoring = time < _scissorUntil;

            // Unwind the paddling imbalance before it is read, so the arc
            // straightens within the frame the strokes stop rather than
            // trailing a frame behind them.
            _lean = Mathf.MoveTowards(_lean, 0f, Mathf.Max(0f, deltaTime) / LeanDecaySeconds);

            // Both hands in is a stop, not a spin — the two drags cancel. One
            // hand in is a pivot toward it, and the rider stays prone through
            // it: a trailing hand is how you point the board, not how you sit
            // up. Sculling — one hand in, then the other, over and over — is
            // the spin, and it holds the direction the first hand set instead
            // of wobbling with each swap.
            float steerTarget;
            if (scissoring)
            {
                steerTarget = _scissorSteer;
            }
            else if (holding)
            {
                steerTarget = (rightHold ? 1f : 0f) - (leftHold ? 1f : 0f);
            }
            else
            {
                steerTarget = _lean * StrokeLeanSteer;
            }

            _steer = Mathf.MoveTowards(_steer, steerTarget, SteerRatePerSecond * Mathf.Max(0f, deltaTime));

            var drain = Mathf.Max(0f, deltaTime) /
                        (holding ? HoldBrakeSeconds : StrokeDecaySeconds);
            _thrust = Mathf.Max(0f, _thrust - drain);

            if (bothHold)
            {
                // Both hands in the water is "put me down" — it retracts a
                // live pop-up rather than firing alongside it and leaving
                // sitting to swallow the request downstream. One hand in is
                // not: that is the drag you steer with, standing or prone.
                _standUntil = float.NegativeInfinity;
            }

            var anyDown = _down[0] || _down[1];
            var standing = time < _standUntil;
            var resting = !anyDown && time - _lastActivityTime >= IdleSitSeconds;

            var weightX = _steer;
            var weightY = bothHold ? -1f : Mathf.Clamp(_thrust * 0.35f, -1f, 1f);

            return new OarCommand
            {
                Steer = _steer,
                Paddle = _thrust,
                WeightShift = new Vector2(weightX, weightY),
                Sprint = _thrust >= SprintThrust,
                // The idle sit is for a rider drifting about on their belly
                // doing nothing, never for one who just asked to stand: a
                // pop-up that lands slow used to get sat down out from under
                // the player a beat later.
                Sit = bothHold || scissoring || (resting && speed <= IdleSitSpeed && !standing),
                Stand = standing,
                Engaged = anyDown || _thrust > 0f || standing || scissoring
            };
        }

        /// <summary>Watches one hand for the moment it settles into the water,
        /// and calls it a scissor only when the other hand has just come out —
        /// two hands in at once is the stop, and must not read as a spin. The
        /// direction is latched off the hand that starts it and held through
        /// every swap, so a sustained sculling rhythm turns one way instead of
        /// arguing with itself each time the hands trade.</summary>
        private void TrackScissor(int index, bool holdingNow, float time)
        {
            if (holdingNow == _wasHolding[index])
            {
                return;
            }

            _wasHolding[index] = holdingNow;
            if (!holdingNow)
            {
                _lastLiftSide = index;
                _lastLiftTime = time;
                return;
            }

            var other = 1 - index;
            if (_wasHolding[other] || _lastLiftSide != other ||
                time - _lastLiftTime > ScissorWindowSeconds)
            {
                return;
            }

            if (time >= _scissorUntil)
            {
                _scissorSteer = index == (int)OarSide.Right ? 1f : -1f;
            }

            _scissorUntil = time + ScissorHoldSeconds;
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

        /// <summary>Share of the band a thumb must travel up before it reads as
        /// a pop-up rather than an oar. A third of the band is far enough that
        /// a thumb rocking on its own knuckle never reaches it and short enough
        /// to be one flick.</summary>
        public const float SwipeUpFraction = 0.34f;

        /// <summary>Floor on that travel, in pixels, for small viewports.</summary>
        public const float MinimumSwipeUp = 60f;

        /// <summary>How far up the screen a claimed thumb has to move to pop the
        /// rider up.</summary>
        public static float SwipeUpDistance(Rect guiSafe) => Mathf.Max(
            BandHeight(guiSafe) * SwipeUpFraction, MinimumSwipeUp);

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
