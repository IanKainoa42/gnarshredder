using System.Collections.Generic;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Single source of translatable HUD text. English-only for now; every
    /// call site pulls text through here instead of a raw literal, so adding
    /// a language later means adding a table, not touching call sites.
    /// Runtime values are always threaded through as format args — never
    /// string-concatenated with a localized label — so word order and unit
    /// placement can change per language without touching call sites either.
    /// </summary>
    public static class Localization
    {
        public enum Key
        {
            HeaderTitle,
            PresetSectionLabel,
            PresetBeach,
            PresetRightPoint,
            PresetLeftPoint,
            PresetReef,
            PresetMavericks,
            PresetNazare,
            IdealizedLocationDescription,
            PresetTeahupoo,
            TeahupooDescription,
            SliderSwellHeight,
            SliderSwellPeriod,
            SliderDirection,
            SliderTide,
            SliderGroupInterval,
            ButtonPause,
            ButtonResume,
            ButtonStep,
            ButtonReset,
            ButtonReplay,
            ButtonSurferOn,
            ButtonSurferOff,
            ButtonControlManual,
            ButtonControlAuto,
            ViewLabel,
            ViewLabelNone,
            ViewOverview,
            ViewShoreline,
            ViewSide,
            ViewOverhead,
            ViewFollowWave,
            ViewChaseSurfer,
            ViewBehind,
            ViewWide,
            ViewShoulder,
            ViewTail,
            ViewNose,
            SpeedLabel,
            SurfHint,
            SurfHintTouch,
            StandCue,
            SurfModeManual,
            SurfModeAuto,
            TouchOarLeft,
            TouchOarRight,
            ButtonExperiments,
            ButtonControls,
            ButtonNeonOn,
            ButtonNeonOff,
            ExperimentsTitle,
            ExperimentsDesktop,
            ExperimentsTouch,
            ButtonClose,
            ButtonMenu,
            ButtonPaddleOut,
            ButtonSurferMarkerOn,
            ButtonSurferMarkerOff,
            ButtonStanceRegular,
            ButtonStanceGoofy,
            ButtonTiltOn,
            ButtonTiltOff,
            ButtonTiltLevelOn,
            ButtonTiltLevelOff,
            ButtonTiltTestOn,
            ButtonTiltTestOff,
            TiltLevelReadout,
            ButtonTuning,
            TuningTitle,
            TuningChanged,
            TuningStock,
            ButtonTuningReset,
            ButtonTuningCopy,
            TuningCopied,
            TuningAllGroups,
            ButtonDialReset,
            TabWave,
            TabRide,
            TabView,
            TabDebug,
            TabTuning,
            TabWaveTitle,
            TabRideTitle,
            TabViewTitle,
            TabDebugTitle,
            SwellSectionLabel,
            ClockSectionLabel,
            LookSectionLabel,
            CostSectionLabel,
            HealthSectionLabel,
            DeviceSectionLabel,
            ButtonTiltCalibrate,
            TiltCalibrated,
            TiltCalibrateHoldStill,
            ButtonTelemetryOn,
            ButtonTelemetryOff,
            ButtonCopyDiagnostics,
            DiagnosticsCopied,
            ChipFrame,
            ChipSim,
            ChipFault,
            DebugNoMetrics,
            DebugTick,
            DebugSubsteps,
            DebugTicksPerFrame,
            DebugRemainder,
            DebugSolverMs,
            DebugFrameMs,
            DebugFps,
            DebugFault,
            DebugNone,
            DebugVolumeError,
            DebugScreen,
            DebugSafeArea,
            DebugScale,
            DebugGraphPeak,
            RideNoSurfer,
            ViewNoRig
        }

        private static readonly Dictionary<Key, string> English = new()
        {
            { Key.HeaderTitle, "GNARSHREDDER  /  WAVE LAB" },
            { Key.PresetSectionLabel, "PRESET" },
            { Key.PresetBeach, "Beach" },
            { Key.PresetRightPoint, "Right Point" },
            { Key.PresetLeftPoint, "Left Point" },
            { Key.PresetReef, "Reef" },
            { Key.PresetMavericks, "Mavericks · California" },
            { Key.PresetNazare, "Nazaré · Portugal" },
            { Key.IdealizedLocationDescription, "Idealized · not surveyed" },
            { Key.PresetTeahupoo, "Teahupoʻo · Tahiti" },
            { Key.TeahupooDescription, "Inspired reef · left break · deep pass" },
            { Key.SliderSwellHeight, "Swell Height  {0}" },
            { Key.SliderSwellPeriod, "Swell Period  {0}" },
            { Key.SliderDirection, "Direction  {0}" },
            { Key.SliderTide, "Tide  {0}" },
            { Key.SliderGroupInterval, "Group Interval  {0}" },
            { Key.ButtonPause, "Pause" },
            { Key.ButtonResume, "Resume" },
            { Key.ButtonStep, "Step" },
            { Key.ButtonReset, "Reset" },
            { Key.ButtonReplay, "Replay" },
            { Key.ButtonSurferOn, "Surfer: On" },
            { Key.ButtonSurferOff, "Surfer: Off" },
            { Key.ButtonControlManual, "Control: Manual" },
            { Key.ButtonControlAuto, "Control: Auto" },
            { Key.ViewLabel, "View: {0}" },
            { Key.ViewLabelNone, "View: —" },
            { Key.ViewOverview, "Overview" },
            { Key.ViewShoreline, "Shoreline" },
            { Key.ViewSide, "Side" },
            { Key.ViewOverhead, "Overhead" },
            { Key.ViewFollowWave, "Follow Wave" },
            { Key.ViewChaseSurfer, "Chase Surfer" },
            { Key.ViewBehind, "Behind Surfer" },
            { Key.ViewWide, "Wide Follow" },
            { Key.ViewShoulder, "Over Shoulder" },
            { Key.ViewTail, "Tail Cam" },
            { Key.ViewNose, "Nose Cam" },
            { Key.SpeedLabel, "Speed  {0}x" },
            {
                Key.SurfHint,
                "SURF [{0}]  {1} m/s    W/↑ paddle & lean into glide  ·  A/D or ←/→ rail carve  ·  " +
                "S/↓ tail brake (sit when slow)  ·  E sprint paddle  ·  Space or release paddle to pop up  ·  " +
                "any key takes over  ·  \"Control\" hands back  ·  gauge bands = 0.5 m"
            },
            {
                Key.SurfHintTouch,
                "SURF [{0}]  {1} m/s    tilt device to carve & glide  ·  thumbs paddle oars (faster = quicker)  ·  " +
                "hold one thumb to drag hand and pivot  ·  hold both to stop  ·  " +
                "swipe UP to pop up once on the wave  ·  gauge bands = 0.5 m"
            },
            { Key.StandCue, "▲  SWIPE UP TO STAND" },
            { Key.SurfModeManual, "MANUAL" },
            { Key.SurfModeAuto, "AUTO" },
            { Key.TouchOarLeft, "LEFT OAR" },
            { Key.TouchOarRight, "RIGHT OAR" },
            { Key.ButtonExperiments, "Experiments" },
            { Key.ButtonControls, "Controls" },
            { Key.ButtonNeonOn, "Neon Grid: ON" },
            { Key.ButtonNeonOff, "Neon Grid: OFF" },
            { Key.ExperimentsTitle, "EXPERIMENTS  /  CONTROLS" },
            {
                Key.ExperimentsDesktop,
                "Surfer Controls:\n\n" +
                "W / ↑ : Paddle straight ahead & lean into the glide\n" +
                "A / D : Paddling — a stroke on that side, turning you left / right\n" +
                "        Standing — weight onto that rail (carve)\n" +
                "S / ↓ : Shift weight to tail (brake / pivot at speed; sit when slow)\n" +
                "E     : Sprint paddle (a hard stroke on its own — no need to hold W)\n" +
                "Space : Pop up to stand"
            },
            {
                Key.ExperimentsTouch,
                "Surf the phone:\n" +
                "Tilt forward to glide down the face.\n" +
                "Tilt back to stall or brake on the tail.\n" +
                "Tilt left/right to bank and carve the rails.\n\n" +
                "Thumbs are oars:\n" +
                "Tap left, right, left to paddle.\n" +
                "Faster taps dig harder.\n" +
                "Hold one thumb to drag that hand and pivot.\n" +
                "Hold both to stop.\n" +
                "Swipe a thumb UP the band to pop up.\n\n" +
                "Rest and you sit up."
            },
            { Key.ButtonClose, "Close" },
            { Key.ButtonMenu, "Menu" },
            { Key.ButtonPaddleOut, "Paddle Out" },
            { Key.ButtonSurferMarkerOn, "Surfer marker: ON" },
            { Key.ButtonSurferMarkerOff, "Surfer marker: OFF" },
            { Key.ButtonStanceRegular, "Stance: REGULAR" },
            { Key.ButtonStanceGoofy, "Stance: GOOFY" },
            { Key.ButtonTiltOn, "Device Tilt: ON" },
            { Key.ButtonTiltOff, "Device Tilt: OFF" },
            { Key.ButtonTiltLevelOn, "Tilt Level: ON" },
            { Key.ButtonTiltLevelOff, "Tilt Level: OFF" },
            { Key.ButtonTiltTestOn, "Tilt Test: ON (reads off the board)" },
            { Key.ButtonTiltTestOff, "Tilt Test: OFF" },
            { Key.TiltLevelReadout, "rail {0}  ·  nose/tail {1}  ·  grip {2}" },
            { Key.ButtonTuning, "Tuning" },
            { Key.TuningTitle, "CONTROL TUNING" },
            { Key.TuningChanged, "{0} changed — Copy hands the list to a developer" },
            { Key.TuningStock, "Everything at its shipped default" },
            { Key.ButtonTuningReset, "Reset All" },
            { Key.ButtonTuningCopy, "Copy" },
            { Key.TuningCopied, "Copied {0} to the clipboard" },
            { Key.TuningAllGroups, "All" },
            { Key.ButtonDialReset, "Reset" },
            { Key.TabWave, "Wave" },
            { Key.TabRide, "Ride" },
            { Key.TabView, "View" },
            { Key.TabDebug, "Debug" },
            { Key.TabTuning, "Tuning" },
            { Key.TabWaveTitle, "WAVE" },
            { Key.TabRideTitle, "RIDE" },
            { Key.TabViewTitle, "CAMERA" },
            { Key.TabDebugTitle, "DEBUG" },
            { Key.SwellSectionLabel, "SWELL" },
            { Key.ClockSectionLabel, "CLOCK" },
            { Key.LookSectionLabel, "LOOK" },
            { Key.CostSectionLabel, "COST" },
            { Key.HealthSectionLabel, "HEALTH" },
            { Key.DeviceSectionLabel, "DEVICE" },
            { Key.ButtonTiltCalibrate, "Level Tilt" },
            { Key.TiltCalibrated, "Tilt levelled to how you are holding it now" },
            { Key.TiltCalibrateHoldStill, "Hold it steady for a moment, then level again" },
            { Key.ButtonTelemetryOn, "Telemetry: ON" },
            { Key.ButtonTelemetryOff, "Telemetry: OFF" },
            { Key.ButtonCopyDiagnostics, "Copy Diagnostics" },
            { Key.DiagnosticsCopied, "Diagnostics copied to the clipboard" },
            { Key.ChipFrame, "{0} fps  ·  {1} ms" },
            { Key.ChipSim, "sim {0} ms  ·  {1} tick/frame" },
            { Key.ChipFault, "SOLVER FAULT: {0}" },
            { Key.DebugNoMetrics, "No metrics yet — the solver has not reported a tick." },
            { Key.DebugTick, "Public tick" },
            { Key.DebugSubsteps, "Substeps" },
            { Key.DebugTicksPerFrame, "Ticks / frame" },
            { Key.DebugRemainder, "Clock remainder" },
            { Key.DebugSolverMs, "Solver ms" },
            { Key.DebugFrameMs, "Frame ms" },
            { Key.DebugFps, "Frames / s" },
            { Key.DebugFault, "Solver fault" },
            { Key.DebugNone, "none" },
            { Key.DebugVolumeError, "Volume error" },
            { Key.DebugScreen, "Screen" },
            { Key.DebugSafeArea, "Safe area" },
            { Key.DebugScale, "Scale" },
            { Key.DebugGraphPeak, "peak {0} ms" },
            { Key.RideNoSurfer, "Turn the surfer on to hand over control" },
            { Key.ViewNoRig, "No camera rig in the scene — cameras cannot be switched." }
        };

        public static string Get(Key key) => English[key];

        public static string Format(Key key, params object[] args) => string.Format(English[key], args);

        public static string GetViewName(WaveLabCamera.ViewMode mode) => mode switch
        {
            WaveLabCamera.ViewMode.FollowCrest => Get(Key.ViewFollowWave),
            WaveLabCamera.ViewMode.Chase => Get(Key.ViewChaseSurfer),
            WaveLabCamera.ViewMode.Behind => Get(Key.ViewBehind),
            WaveLabCamera.ViewMode.Wide => Get(Key.ViewWide),
            WaveLabCamera.ViewMode.Shoulder => Get(Key.ViewShoulder),
            WaveLabCamera.ViewMode.TailCam => Get(Key.ViewTail),
            WaveLabCamera.ViewMode.NoseCam => Get(Key.ViewNose),
            WaveLabCamera.ViewMode.Overview => Get(Key.ViewOverview),
            WaveLabCamera.ViewMode.Shoreline => Get(Key.ViewShoreline),
            WaveLabCamera.ViewMode.Side => Get(Key.ViewSide),
            WaveLabCamera.ViewMode.Overhead => Get(Key.ViewOverhead),
            _ => mode.ToString()
        };
    }
}
