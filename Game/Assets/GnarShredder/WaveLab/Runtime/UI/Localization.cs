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
            TouchPose,
            TouchPoseSitting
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
                "SURF [{0}]  {1} m/s    paddling is automatic  ·  A/D or ←/→ steer  ·  " +
                "S/↓ sit + pivot  ·  Space releases the paddle to pop up  ·  " +
                "W/↑ and Shift override the assist  ·  any key takes over  ·  " +
                "\"Control\" hands back  ·  gauge bands = 0.5 m"
            },
            {
                Key.SurfHintTouch,
                "SURF [{0}]  {1} m/s    paddling is automatic  ·  ◀/▶ steer  ·  " +
                "hold to sit + pivot  ·  tap to let go and pop up  ·  " +
                "any control takes over  ·  \"Control\" hands back  ·  gauge bands = 0.5 m"
            },
            { Key.SurfModeManual, "MANUAL" },
            { Key.SurfModeAuto, "AUTO" },
            { Key.TouchPose, "HOLD  SIT\nTAP  GO" },
            { Key.TouchPoseSitting, "SITTING\nRELEASE TO PADDLE" }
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
