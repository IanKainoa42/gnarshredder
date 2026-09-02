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
            SpeedLabel,
            SurfHint,
            SurfHintTouch,
            SurfModeManual,
            SurfModeAuto,
            TouchSprint,
            TouchStand,
            ButtonExperiments,
            ExperimentsTitle,
            ExperimentsDesktop,
            ButtonPlaceControlsOn,
            ButtonPlaceControlsOff,
            SliderStickSize,
            ButtonStickFloating,
            ButtonStickFixed,
            ButtonResetLayout,
            ButtonClose,
            LayoutEditHint
        }

        private static readonly Dictionary<Key, string> English = new()
        {
            { Key.HeaderTitle, "GNARSHREDDER  /  WAVE LAB" },
            { Key.PresetSectionLabel, "PRESET" },
            { Key.PresetBeach, "Beach" },
            { Key.PresetRightPoint, "Right Point" },
            { Key.PresetLeftPoint, "Left Point" },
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
            { Key.SpeedLabel, "Speed  {0}x" },
            {
                Key.SurfHint,
                "SURF [{0}]  {1} m/s    hold W/↑ to paddle  ·  A/D or ←/→ steer  ·  " +
                "S/↓ sit + pivot  ·  Shift digs harder  ·  Space or let go of the paddle to pop up  ·  " +
                "any key takes over  ·  \"Control\" hands back  ·  gauge bands = 0.5 m"
            },
            {
                Key.SurfHintTouch,
                "SURF [{0}]  {1} m/s    push the stick forward to paddle  ·  sideways to lean  ·  " +
                "pull it back to sit and pivot  ·  UP pops you up  ·  SPRINT digs harder  ·  " +
                "\"Experiments\" moves the controls  ·  gauge bands = 0.5 m"
            },
            { Key.SurfModeManual, "MANUAL" },
            { Key.SurfModeAuto, "AUTO" },
            { Key.TouchSprint, "SPRINT" },
            { Key.TouchStand, "UP" },
            { Key.ButtonExperiments, "Experiments" },
            { Key.ExperimentsTitle, "EXPERIMENTS  /  CONTROLS" },
            {
                Key.ExperimentsDesktop,
                "Control placement is for touch screens.\n\n" +
                "On this Mac: hold W/↑ to paddle, A/D or ←/→ to steer,\n" +
                "S/↓ to sit, Shift to dig harder, Space to pop up."
            },
            { Key.ButtonPlaceControlsOn, "Place Controls: On" },
            { Key.ButtonPlaceControlsOff, "Place Controls: Off" },
            { Key.SliderStickSize, "Stick Size  {0}" },
            { Key.ButtonStickFloating, "Stick: Floating" },
            { Key.ButtonStickFixed, "Stick: Fixed" },
            { Key.ButtonResetLayout, "Reset Layout" },
            { Key.ButtonClose, "Close" },
            { Key.LayoutEditHint, "Drag the stick and the buttons where you want them." }
        };

        public static string Get(Key key) => English[key];

        public static string Format(Key key, params object[] args) => string.Format(English[key], args);

        public static string GetViewName(WaveLabCamera.ViewMode mode) => mode switch
        {
            WaveLabCamera.ViewMode.FollowCrest => Get(Key.ViewFollowWave),
            WaveLabCamera.ViewMode.Chase => Get(Key.ViewChaseSurfer),
            WaveLabCamera.ViewMode.Overview => Get(Key.ViewOverview),
            WaveLabCamera.ViewMode.Shoreline => Get(Key.ViewShoreline),
            WaveLabCamera.ViewMode.Side => Get(Key.ViewSide),
            WaveLabCamera.ViewMode.Overhead => Get(Key.ViewOverhead),
            _ => mode.ToString()
        };
    }
}
