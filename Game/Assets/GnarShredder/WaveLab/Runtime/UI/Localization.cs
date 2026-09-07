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
            ButtonSurferMarkerOn,
            ButtonSurferMarkerOff,
            ButtonStanceRegular,
            ButtonStanceGoofy
        }

        private static readonly Dictionary<Key, string> English = new()
        {
            { Key.HeaderTitle, "GNARSHREDDER  /  WAVE LAB" },
            { Key.PresetSectionLabel, "PRESET" },
            { Key.PresetBeach, "Beach" },
            { Key.PresetRightPoint, "Right Point" },
            { Key.PresetLeftPoint, "Left Point" },
            { Key.PresetReef, "Reef" },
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
            { Key.SpeedLabel, "Speed  {0}x" },
            {
                Key.SurfHint,
                "SURF [{0}]  {1} m/s    W/↑ paddle & lean into glide  ·  A/D or ←/→ rail carve  ·  " +
                "S/↓ tail brake (sit when slow)  ·  Shift digs harder  ·  Space or release paddle to pop up  ·  " +
                "any key takes over  ·  \"Control\" hands back  ·  gauge bands = 0.5 m"
            },
            {
                Key.SurfHintTouch,
                "SURF [{0}]  {1} m/s    thumbs are oars  ·  tap to paddle, faster = quicker  ·  " +
                "tap one side only and you arc the other way  ·  hold one to drag that hand and pivot  ·  " +
                "hold both to stop  ·  hold one then the other to sit and spin  ·  " +
                "swipe a thumb UP the band to pop up, once you have the wave  ·  " +
                "standing, hold a thumb to lean and turn that way  ·  gauge bands = 0.5 m"
            },
            { Key.StandCue, "▲  SWIPE UP TO STAND" },
            { Key.SurfModeManual, "MANUAL" },
            { Key.SurfModeAuto, "AUTO" },
            { Key.TouchOarLeft, "LEFT OAR" },
            { Key.TouchOarRight, "RIGHT OAR" },
            { Key.ButtonExperiments, "Experiments" },
            { Key.ButtonControls, "Controls" },
            { Key.ButtonNeonOn, "Neon grid: On" },
            { Key.ButtonNeonOff, "Neon grid: Off" },
            { Key.ExperimentsTitle, "EXPERIMENTS  /  CONTROLS" },
            {
                Key.ExperimentsDesktop,
                "Surfer Controls:\n\n" +
                "W / ↑ : Paddle & lean forward into the glide\n" +
                "A / D : Shift weight onto left / right rail (carve)\n" +
                "S / ↓ : Shift weight to tail (brake / pivot at speed; sit when slow)\n" +
                "Shift : Sprint paddle\n" +
                "Space : Pop up to stand"
            },
            {
                Key.ExperimentsTouch,
                "Your thumbs are oars.\n\n" +
                "Tap left, right, left to paddle.\n" +
                "Faster taps dig harder.\n" +
                "Tap one side only and you arc\n" +
                "away from it, still prone.\n\n" +
                "Hold one thumb to drag that hand\n" +
                "and pivot that way.\n" +
                "Hold both to stop.\n" +
                "Hold one, then the other, over and\n" +
                "over to sit up and spin.\n\n" +
                "Swipe a thumb UP the band to\n" +
                "pop up. It only works once you\n" +
                "have the wave and the speed —\n" +
                "SWIPE UP TO STAND appears when\n" +
                "the board is ready.\n\n" +
                "On your feet, hold a thumb to\n" +
                "lean on that rail and turn that\n" +
                "way. Let go to run straight.\n\n" +
                "Rest and you sit up."
            },
            { Key.ButtonClose, "Close" },
            { Key.ButtonMenu, "Menu" },
            { Key.ButtonSurferMarkerOn, "Surfer marker: ON" },
            { Key.ButtonSurferMarkerOff, "Surfer marker: OFF" },
            { Key.ButtonStanceRegular, "Stance: REGULAR" },
            { Key.ButtonStanceGoofy, "Stance: GOOFY" }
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
            WaveLabCamera.ViewMode.Overview => Get(Key.ViewOverview),
            WaveLabCamera.ViewMode.Shoreline => Get(Key.ViewShoreline),
            WaveLabCamera.ViewMode.Side => Get(Key.ViewSide),
            WaveLabCamera.ViewMode.Overhead => Get(Key.ViewOverhead),
            _ => mode.ToString()
        };
    }
}
