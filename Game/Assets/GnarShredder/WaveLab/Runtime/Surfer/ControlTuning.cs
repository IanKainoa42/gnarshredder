using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Every dial that governs how the board and rider answer the player,
    /// gathered behind one enumerable registry so the tuning panel, the
    /// PlayerPrefs round trip and the clipboard export all walk the same list.
    /// Add a dial here and it appears in all three at once; there is nowhere
    /// else to register it.
    ///
    /// This is the *controls* half of the tuning surface. Wave shape — swell,
    /// period, direction, tide, group interval — is not here: it already has
    /// sliders on the main panel and it is a property of the ocean, not of the
    /// board.
    ///
    /// Dial labels are deliberately raw strings rather than
    /// <see cref="Localization"/> keys. This is a developer instrument, not
    /// player-facing text: the numbers exist to be read back to whoever is
    /// changing the code, and thirty translation keys for "Steer Torque" would
    /// bury the table that is actually player-visible.
    /// </summary>
    public static class ControlTuning
    {
        /// <summary>Board response, live. A field and not a property on
        /// purpose: <see cref="Dial"/> setters mutate a single member in place
        /// (<c>Board.SteerTorque = v</c>), which a property getter returning a
        /// copy would silently discard.</summary>
        public static SurfboardTuning Board = SurfboardTuning.Default;

        // Tilt. Held here rather than on DeviceTilt because DeviceTilt is
        // instanced per surfer and these are one setting for the player's hand,
        // not per board. RestingPitch stays on the instance — that one is a
        // calibration, and it already has a button.
        public const float DefaultTiltSensitivity = 1.0f;
        public const float DefaultTiltDeadZone = 0.04f;
        public const float DefaultTiltFilterRate = 12f;

        /// <summary>Degrees of lean that ask for a full turn.</summary>
        public const float DefaultTiltFullTurnDegrees = 25f;

        /// <summary>1 reads tilt from the motion sensor's gravity estimate,
        /// which a dip of the device does not move; 0 reads the raw
        /// accelerometer, where the dip lands on top of gravity and reads as a
        /// lean. Kept as a dial so the two can be ridden back to back.</summary>
        public const float DefaultTiltUsesGravity = 1f;

        // Pumping: a dip of the device, or alternating A / D, drives the board
        // along a wave face. BoardPump owns the gesture, SurfboardPhysics.PumpForce
        // the push.
        public const float DefaultPumpThreshold = 0.15f;
        public const float DefaultPumpStrokeSeconds = 0.4f;
        public const float DefaultPumpMinInterval = 0.3f;
        public const float DefaultPumpForce = 260f;
        public const float DefaultPumpRailFloor = 0.5f;
        public const float DefaultPumpSlopeReference = 0.25f;
        public const float DefaultPumpSpeedLimit = 1.2f;

        // Stand-up gates. The pose solver's thresholds: what speed will let a
        // rider to their feet, what speed puts them back down, and how long the
        // crouch is held on the way up.
        public const float DefaultPopUpSpeed = 2.6f;
        public const float DefaultDropSpeed = 1.2f;
        public const float DefaultCrouchSeconds = 0.6f;

        /// <summary>How long a stand request stays live after release. The
        /// press is a tap timed a beat early, so this is the difference between
        /// a take-off and a button the player reads as broken.</summary>
        public const float DefaultStandBufferSeconds = 0.4f;

        // Paddle gestures.
        public const float DefaultOarHoldSeconds = 0.26f;
        public const float DefaultOarStandHoldSeconds = 0.6f;
        public const float DefaultOarSprintThrust = 0.9f;
        public const float DefaultOarSteerRate = 7f;

        public static float TiltSensitivity = DefaultTiltSensitivity;
        public static float TiltDeadZone = DefaultTiltDeadZone;
        public static float TiltFilterRate = DefaultTiltFilterRate;
        public static float TiltFullTurnDegrees = DefaultTiltFullTurnDegrees;
        public static float TiltUsesGravity = DefaultTiltUsesGravity;

        public static float PumpThreshold = DefaultPumpThreshold;
        public static float PumpStrokeSeconds = DefaultPumpStrokeSeconds;
        public static float PumpMinInterval = DefaultPumpMinInterval;
        public static float PumpForce = DefaultPumpForce;
        public static float PumpRailFloor = DefaultPumpRailFloor;
        public static float PumpSlopeReference = DefaultPumpSlopeReference;
        public static float PumpSpeedLimit = DefaultPumpSpeedLimit;

        public static float PopUpSpeed = DefaultPopUpSpeed;
        public static float DropSpeed = DefaultDropSpeed;
        public static float CrouchSeconds = DefaultCrouchSeconds;
        public static float StandBufferSeconds = DefaultStandBufferSeconds;

        public static float OarHoldSeconds = DefaultOarHoldSeconds;
        public static float OarStandHoldSeconds = DefaultOarStandHoldSeconds;
        public static float OarSprintThrust = DefaultOarSprintThrust;
        public static float OarSteerRate = DefaultOarSteerRate;

        /// <summary>One tunable number: what to call it, what it may range
        /// over, and how to read and write it. <see cref="Key"/> is the stable
        /// identity — it names the PlayerPrefs entry and appears in the
        /// clipboard export — so renaming one silently drops a saved value.
        /// <see cref="Label"/> is free to change.</summary>
        public sealed class Dial
        {
            public Dial(
                string group, string key, string label,
                float minimum, float maximum, string format,
                Func<float> get, Action<float> set, float fallback)
            {
                Group = group;
                Key = key;
                Label = label;
                Minimum = minimum;
                Maximum = maximum;
                Format = format;
                Get = get;
                Set = set;
                Default = fallback;
            }

            public string Group { get; }
            public string Key { get; }
            public string Label { get; }
            public float Minimum { get; }
            public float Maximum { get; }
            public string Format { get; }
            public Func<float> Get { get; }
            public Action<float> Set { get; }
            public float Default { get; }

            public bool IsDefault => Mathf.Abs(Get() - Default) <= Mathf.Max(1e-4f, Mathf.Abs(Default) * 1e-4f);
        }

        private static readonly SurfboardTuning BoardDefaults = SurfboardTuning.Default;

        private static readonly Dial[] All =
        {
            // Wave Lip: live behavior of the pitching crest and barrel (throw,
            // aspect/cavernous ratio, height, curl sweep, and run length).
            new Dial("Wave Lip", "lipMeshVisible", "Lip Mesh Visible", 0f, 1f, "0",
                () => BarrelLipRenderer.MeshVisibleValue, v => BarrelLipRenderer.MeshVisibleValue = v, 1f),
            new Dial("Wave Lip", "lipThrow", "Lip Throw", 0.1f, 1.5f, "0.00",
                () => BarrelLipBuilder.ThrowFraction, v => BarrelLipBuilder.ThrowFraction = v, BarrelLipBuilder.DefaultThrowFraction),
            new Dial("Wave Lip", "lipMaxAspect", "Lip Aspect (Tunnel)", 1.2f, 4.5f, "0.00",
                () => BarrelLipBuilder.MaxAspect, v => BarrelLipBuilder.MaxAspect = v, BarrelLipBuilder.DefaultMaxAspect),
            new Dial("Wave Lip", "lipMinAspect", "Lip Min Aspect", 0.8f, 2.5f, "0.00",
                () => BarrelLipBuilder.MinAspect, v => BarrelLipBuilder.MinAspect = v, BarrelLipBuilder.DefaultMinAspect),
            new Dial("Wave Lip", "lipHeight", "Lip Height", 0.15f, 1.0f, "0.00",
                () => BarrelLipBuilder.RadiusPerFace, v => BarrelLipBuilder.RadiusPerFace = v, BarrelLipBuilder.DefaultRadiusPerFace),
            new Dial("Wave Lip", "lipCurlAngle", "Lip Curl Angle", 160f, 340f, "0",
                () => BarrelLipBuilder.MaxSweepDegrees, v => BarrelLipBuilder.MaxSweepDegrees = v, BarrelLipBuilder.DefaultMaxSweepDegrees),
            new Dial("Wave Lip", "lipRunLength", "Lip Run Length", 3f, 25f, "0.0",
                () => BarrelLipBuilder.RunTaperEnd, v => BarrelLipBuilder.RunTaperEnd = v, BarrelLipBuilder.DefaultRunTaperEnd),

            // Wipeout: what it takes for the lip to knock the rider down, and
            // how violently it does it. The first four measure the hit (gain,
            // how far the water reaches past where it lands, and the wave size
            // and closing speed that count as "full"); the last five decide what
            // the hit costs.
            new Dial("Wipeout", "lipBite", "Lip Bite", 0f, 3f, "0.00",
                () => LipImpact.Bite, v => LipImpact.Bite = v, LipImpact.DefaultBite),
            new Dial("Wipeout", "lipReach", "Lip Reach", 0.2f, 4f, "0.00",
                () => LipImpact.Reach, v => LipImpact.Reach = v, LipImpact.DefaultReach),
            new Dial("Wipeout", "lipSizeRef", "Lip Size Ref", 0.5f, 4f, "0.00",
                () => LipImpact.SizeReference, v => LipImpact.SizeReference = v, LipImpact.DefaultSizeReference),
            new Dial("Wipeout", "lipClosingRef", "Lip Closing Ref", 2f, 12f, "0.0",
                () => LipImpact.ClosingReference, v => LipImpact.ClosingReference = v, LipImpact.DefaultClosingReference),
            new Dial("Wipeout", "knockdown", "Knockdown Severity", 0.1f, 1.5f, "0.00",
                () => WipeoutSolver.KnockdownSeverity, v => WipeoutSolver.KnockdownSeverity = v, WipeoutSolver.DefaultKnockdownSeverity),
            new Dial("Wipeout", "stagger", "Stagger Severity", 0.02f, 0.6f, "0.00",
                () => WipeoutSolver.StaggerSeverity, v => WipeoutSolver.StaggerSeverity = v, WipeoutSolver.DefaultStaggerSeverity),
            new Dial("Wipeout", "tumbleThrow", "Tumble Throw", 1f, 12f, "0.0",
                () => WipeoutSolver.MaxThrowSpeed, v => WipeoutSolver.MaxThrowSpeed = v, WipeoutSolver.DefaultMaxThrowSpeed),
            new Dial("Wipeout", "tumbleSpin", "Tumble Spin", 220f, 1800f, "0",
                () => WipeoutSolver.MaxSpinDegrees, v => WipeoutSolver.MaxSpinDegrees = v, WipeoutSolver.DefaultMaxSpinDegrees),
            new Dial("Wipeout", "holdDown", "Hold Down", 1.4f, 8f, "0.0",
                () => WipeoutSolver.MaxRecoverySeconds, v => WipeoutSolver.MaxRecoverySeconds = v, WipeoutSolver.DefaultMaxRecoverySeconds),

            // Turning. The group Ian reaches for first: "very sharp and slows
            // you down" was every one of these compounding at once.
            new Dial("Turning", "steerTorque", "Steer Torque", 0f, 800f, "0",
                () => ControlTuning.Board.SteerTorque, v => ControlTuning.Board.SteerTorque = v, BoardDefaults.SteerTorque),
            new Dial("Turning", "carveSteer", "Carve Steer", 0f, 240f, "0",
                () => ControlTuning.Board.CarveSteer, v => ControlTuning.Board.CarveSteer = v, BoardDefaults.CarveSteer),
            new Dial("Turning", "carveGrip", "Carve Grip", 0f, 160f, "0",
                () => ControlTuning.Board.CarveGrip, v => ControlTuning.Board.CarveGrip = v, BoardDefaults.CarveGrip),
            new Dial("Turning", "carveSpeedRef", "Carve Speed Ref", 0.5f, 10f, "0.0",
                () => ControlTuning.Board.CarveSpeedReference, v => ControlTuning.Board.CarveSpeedReference = v, BoardDefaults.CarveSpeedReference),
            new Dial("Turning", "railCarveForce", "Rail Carve Force", 0f, 100f, "0",
                () => ControlTuning.Board.RailCarveForce, v => ControlTuning.Board.RailCarveForce = v, BoardDefaults.RailCarveForce),
            new Dial("Turning", "tailPivotBoost", "Tail Pivot Boost", 1f, 8f, "0.0",
                () => ControlTuning.Board.TailPivotBoost, v => ControlTuning.Board.TailPivotBoost = v, BoardDefaults.TailPivotBoost),
            new Dial("Turning", "tailDrag", "Tail Drag", 0f, 200f, "0",
                () => ControlTuning.Board.TailDrag, v => ControlTuning.Board.TailDrag = v, BoardDefaults.TailDrag),
            new Dial("Turning", "finStallSpeed", "Fin Stall Speed", 0.1f, 4f, "0.00",
                () => ControlTuning.Board.FinStallSpeed, v => ControlTuning.Board.FinStallSpeed = v, BoardDefaults.FinStallSpeed),

            // Weight shift: how far the rider's mass can move and how fast it
            // gets there. The lag between leaning and the board answering.
            new Dial("Weight", "maxLateralShift", "Max Rail Lean", 0f, 0.6f, "0.000",
                () => ControlTuning.Board.MaxLateralShift, v => ControlTuning.Board.MaxLateralShift = v, BoardDefaults.MaxLateralShift),
            new Dial("Weight", "maxLongShift", "Max Nose/Tail Shift", 0f, 0.6f, "0.000",
                () => ControlTuning.Board.MaxLongitudinalShift, v => ControlTuning.Board.MaxLongitudinalShift = v, BoardDefaults.MaxLongitudinalShift),
            new Dial("Weight", "weightShiftRate", "Weight Shift Rate", 1f, 40f, "0.0",
                () => ControlTuning.Board.WeightShiftRate, v => ControlTuning.Board.WeightShiftRate = v, BoardDefaults.WeightShiftRate),

            // Paddling out and getting up to speed.
            new Dial("Paddle", "paddleThrust", "Paddle Thrust", 0f, 250f, "0",
                () => ControlTuning.Board.PaddleThrust, v => ControlTuning.Board.PaddleThrust = v, BoardDefaults.PaddleThrust),
            new Dial("Paddle", "sprintThrust", "Sprint Multiplier", 1f, 4f, "0.00",
                () => ControlTuning.Board.SprintThrust, v => ControlTuning.Board.SprintThrust = v, BoardDefaults.SprintThrust),
            new Dial("Paddle", "sitPivotBoost", "Sit Pivot Boost", 1f, 8f, "0.0",
                () => ControlTuning.Board.SitPivotBoost, v => ControlTuning.Board.SitPivotBoost = v, BoardDefaults.SitPivotBoost),
            new Dial("Paddle", "sitDrag", "Sit Drag", 0f, 250f, "0",
                () => ControlTuning.Board.SitDrag, v => ControlTuning.Board.SitDrag = v, BoardDefaults.SitDrag),

            // Glide: how freely the board runs once the wave has it.
            new Dial("Glide", "lateralGrip", "Lateral Grip", 0f, 500f, "0",
                () => ControlTuning.Board.LateralGrip, v => ControlTuning.Board.LateralGrip = v, BoardDefaults.LateralGrip),
            new Dial("Glide", "forwardDrag", "Forward Drag", 1f, 150f, "0",
                () => ControlTuning.Board.ForwardDrag, v => ControlTuning.Board.ForwardDrag = v, BoardDefaults.ForwardDrag),
            new Dial("Glide", "planingLift", "Planing Lift", 0f, 30f, "0.0",
                () => ControlTuning.Board.PlaningLift, v => ControlTuning.Board.PlaningLift = v, BoardDefaults.PlaningLift),
            new Dial("Glide", "planingDragRelief", "Planing Drag Relief", 0f, 0.95f, "0.00",
                () => ControlTuning.Board.PlaningDragRelief, v => ControlTuning.Board.PlaningDragRelief = v, BoardDefaults.PlaningDragRelief),
            new Dial("Glide", "rollerPush", "Whitewater Push", 0f, 3000f, "0",
                () => ControlTuning.Board.RollerPush, v => ControlTuning.Board.RollerPush = v, BoardDefaults.RollerPush),
            new Dial("Glide", "waveNormalAlign", "Wave Normal Align", 0f, 1f, "0.00",
                () => ControlTuning.Board.WaveNormalAlignment, v => ControlTuning.Board.WaveNormalAlignment = v, BoardDefaults.WaveNormalAlignment),
            new Dial("Glide", "rightingTorque", "Righting Torque", 0f, 500f, "0",
                () => ControlTuning.Board.RightingTorque, v => ControlTuning.Board.RightingTorque = v, BoardDefaults.RightingTorque),

            // Tilt: how the phone's own angle reads as a lean.
            new Dial("Tilt", "tiltSensitivity", "Tilt Sensitivity", 0.1f, 6f, "0.00",
                () => TiltSensitivity, v => TiltSensitivity = v, DefaultTiltSensitivity),
            new Dial("Tilt", "tiltDeadZone", "Tilt Dead Zone", 0f, 0.25f, "0.000",
                () => TiltDeadZone, v => TiltDeadZone = v, DefaultTiltDeadZone),
            new Dial("Tilt", "tiltFilterRate", "Tilt Smoothing", 1f, 40f, "0.0",
                () => TiltFilterRate, v => TiltFilterRate = v, DefaultTiltFilterRate),
            new Dial("Tilt", "tiltFullTurn", "Full Turn Lean (deg)", 8f, 60f, "0",
                () => TiltFullTurnDegrees, v => TiltFullTurnDegrees = v, DefaultTiltFullTurnDegrees),
            new Dial("Tilt", "tiltUsesGravity", "Tilt Ignores Dips", 0f, 1f, "0",
                () => TiltUsesGravity, v => TiltUsesGravity = v, DefaultTiltUsesGravity),

            // Pump: dip the device (or alternate A / D) to drive along a face.
            // Threshold is in g of extra load; the push needs a sloped face and
            // fades out as the board reaches the wave's own speed.
            new Dial("Pump", "pumpThreshold", "Dip Threshold (g)", 0.03f, 0.6f, "0.00",
                () => PumpThreshold, v => PumpThreshold = v, DefaultPumpThreshold),
            new Dial("Pump", "pumpStroke", "Stroke Length", 0.1f, 1.5f, "0.00",
                () => PumpStrokeSeconds, v => PumpStrokeSeconds = v, DefaultPumpStrokeSeconds),
            new Dial("Pump", "pumpMinInterval", "Min Stroke Gap", 0.05f, 1f, "0.00",
                () => PumpMinInterval, v => PumpMinInterval = v, DefaultPumpMinInterval),
            new Dial("Pump", "pumpForce", "Pump Force", 0f, 1200f, "0",
                () => PumpForce, v => PumpForce = v, DefaultPumpForce),
            new Dial("Pump", "pumpRailFloor", "Pump Without Rail", 0f, 1f, "0.00",
                () => PumpRailFloor, v => PumpRailFloor = v, DefaultPumpRailFloor),
            new Dial("Pump", "pumpSlopeRef", "Face Slope For Full Pump", 0.05f, 0.8f, "0.00",
                () => PumpSlopeReference, v => PumpSlopeReference = v, DefaultPumpSlopeReference),
            new Dial("Pump", "pumpSpeedLimit", "Pump Speed Limit (x wave)", 0.3f, 3f, "0.00",
                () => PumpSpeedLimit, v => PumpSpeedLimit = v, DefaultPumpSpeedLimit),

            // Standing up: the gate between prone and on your feet.
            new Dial("Stand", "stanceOffset", "Stance Nose/Tail", -0.6f, 0.2f, "0.000",
                () => ControlTuning.Board.StanceOffset, v => ControlTuning.Board.StanceOffset = v, BoardDefaults.StanceOffset),
            new Dial("Stand", "popUpSpeed", "Pop-Up Speed", 0.5f, 8f, "0.00",
                () => PopUpSpeed, v => PopUpSpeed = v, DefaultPopUpSpeed),
            new Dial("Stand", "dropSpeed", "Drop Speed", 0.1f, 6f, "0.00",
                () => DropSpeed, v => DropSpeed = v, DefaultDropSpeed),
            new Dial("Stand", "crouchSeconds", "Crouch Hold", 0f, 2f, "0.00",
                () => CrouchSeconds, v => CrouchSeconds = v, DefaultCrouchSeconds),
            new Dial("Stand", "standBuffer", "Stand Buffer", 0f, 2f, "0.00",
                () => StandBufferSeconds, v => StandBufferSeconds = v, DefaultStandBufferSeconds),

            // Touch gestures: what a thumb on the glass is worth.
            new Dial("Gestures", "oarHold", "Hold Threshold", 0.05f, 1f, "0.00",
                () => OarHoldSeconds, v => OarHoldSeconds = v, DefaultOarHoldSeconds),
            new Dial("Gestures", "oarStandHold", "Stand Gesture Hold", 0.1f, 2f, "0.00",
                () => OarStandHoldSeconds, v => OarStandHoldSeconds = v, DefaultOarStandHoldSeconds),
            new Dial("Gestures", "oarSprintThrust", "Sprint Cadence", 0.2f, 1f, "0.00",
                () => OarSprintThrust, v => OarSprintThrust = v, DefaultOarSprintThrust),
            new Dial("Gestures", "oarSteerRate", "Steer Ramp Rate", 0.5f, 25f, "0.0",
                () => OarSteerRate, v => OarSteerRate = v, DefaultOarSteerRate),

            // Particles: control lip throw, crest, and whitewater particles.
            new Dial("Particles", "lipParticles", "Lip Throw Particles", 0f, 200f, "0",
                () => SplashParticleRenderer.GlobalLipRate, v => SplashParticleRenderer.GlobalLipRate = v, SplashParticleRenderer.DefaultLipRate),
            new Dial("Particles", "crestParticles", "Crest Particles", 0f, 50f, "0",
                () => SplashParticleRenderer.GlobalCrestRate, v => SplashParticleRenderer.GlobalCrestRate = v, SplashParticleRenderer.DefaultCrestRate),
            new Dial("Particles", "whitewaterParticles", "Whitewater Particles", 0f, 50f, "0",
                () => SplashParticleRenderer.GlobalEmitRate, v => SplashParticleRenderer.GlobalEmitRate = v, SplashParticleRenderer.DefaultEmitRate),
            new Dial("Particles", "showParticles", "Show Particles", 0f, 1f, "0",
                () => SplashParticleRenderer.ShowParticlesValue, v => SplashParticleRenderer.ShowParticlesValue = v, 1f)
        };

        public static IReadOnlyList<Dial> Dials => All;

        /// <summary>Every group in registration order, without duplicates —
        /// the panel draws its headings from this rather than hard-coding an
        /// order that a new dial could fall outside of.</summary>
        public static IReadOnlyList<string> Groups
        {
            get
            {
                var groups = new List<string>();
                foreach (var dial in All)
                {
                    if (!groups.Contains(dial.Group))
                    {
                        groups.Add(dial.Group);
                    }
                }

                return groups;
            }
        }

        public static int ChangedCount
        {
            get
            {
                var count = 0;
                foreach (var dial in All)
                {
                    if (!dial.IsDefault)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public static void ResetToDefaults()
        {
            foreach (var dial in All)
            {
                dial.Set(dial.Default);
            }

            BarrelLipBuilder.ResetToDefaults();
            BarrelLipRenderer.GlobalMeshVisible = true;
            SplashParticleRenderer.ResetToDefaults();
        }

        private const string PrefsPrefix = "wavelab.control.";

        /// <summary>Pulls whatever survived the last session. Missing keys keep
        /// the default, so a dial added after a save simply starts where the
        /// code says it should. Values are clamped on the way in: a prefs file
        /// written by an older range must not put the board somewhere the
        /// slider cannot bring it back from.</summary>
        public static void Load()
        {
            foreach (var dial in All)
            {
                var key = PrefsPrefix + dial.Key;
                if (!PlayerPrefs.HasKey(key))
                {
                    continue;
                }

                var stored = PlayerPrefs.GetFloat(key, dial.Default);
                if (float.IsNaN(stored) || float.IsInfinity(stored))
                {
                    continue;
                }

                dial.Set(Mathf.Clamp(stored, dial.Minimum, dial.Maximum));
            }
        }

        /// <summary>Writes the tuned set. Called when the panel closes rather
        /// than on every slider frame — a drag is hundreds of frames and the
        /// disk flush is the expensive half.
        ///
        /// Only what moved is stored; a dial sitting at its default has its key
        /// deleted instead. That keeps this and <see cref="Forget"/> telling the
        /// same story — a stock dial is an absent key, however it got there —
        /// and it means a shipped default I change in a later build still
        /// reaches a player who never touched that slider, rather than being
        /// pinned forever by a value they never chose.</summary>
        public static void Save()
        {
            foreach (var dial in All)
            {
                var key = PrefsPrefix + dial.Key;
                if (dial.IsDefault)
                {
                    PlayerPrefs.DeleteKey(key);
                }
                else
                {
                    PlayerPrefs.SetFloat(key, dial.Get());
                }
            }

            PlayerPrefs.Save();
        }

        /// <summary>Drops every stored value, so the next launch starts from the
        /// shipped set. Reset All calls this so the reset survives a force-quit
        /// that never reaches the panel's Close.</summary>
        public static void Forget()
        {
            foreach (var dial in All)
            {
                PlayerPrefs.DeleteKey(PrefsPrefix + dial.Key);
            }

            PlayerPrefs.Save();
        }

        /// <summary>The tuned set as text, for the clipboard. Only what moved:
        /// a wall of thirty unchanged numbers hides the two that matter, and
        /// the point of the button is to hand someone the delta. Each line
        /// carries the value it replaced so a change can be read without the
        /// original source next to it.</summary>
        public static string Describe()
        {
            // Plain ASCII throughout. Unity's systemCopyBuffer hands the
            // string to the macOS pasteboard in a single-byte encoding, so an
            // em dash arrives as one stray 0xD1 and the pasted report opens
            // with a mojibake character. Verified on the Mac player.
            var text = new StringBuilder();
            var changed = ChangedCount;
            text.Append("Wave Lab control tuning - ")
                .Append(changed)
                .Append(changed == 1 ? " dial changed" : " dials changed")
                .AppendLine();

            if (changed == 0)
            {
                text.AppendLine("(everything is at its shipped default)");
                return text.ToString();
            }

            var group = string.Empty;
            foreach (var dial in All)
            {
                if (dial.IsDefault)
                {
                    continue;
                }

                if (dial.Group != group)
                {
                    group = dial.Group;
                    text.Append("[").Append(group).Append("]").AppendLine();
                }

                text.Append("  ")
                    .Append(dial.Key)
                    .Append(" = ")
                    .Append(dial.Get().ToString(dial.Format, CultureInfo.InvariantCulture))
                    .Append("   // was ")
                    .Append(dial.Default.ToString(dial.Format, CultureInfo.InvariantCulture))
                    .AppendLine();
            }

            return text.ToString();
        }
    }
}
