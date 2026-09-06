using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>Which input the player actually has in front of them, as
    /// opposed to which player binary is running. TestFlight on an Apple
    /// silicon Mac installs the iOS build, and inside it
    /// <see cref="Application.isMobilePlatform"/> is true — so every screen
    /// gated on that showed the thumbs-are-oars text to someone sitting at a
    /// keyboard, while <see cref="SurferInput"/> was reading W/A/S/D the whole
    /// time. The keyboard legend follows the keyboard, not the binary.</summary>
    public static class WaveLabPlatform
    {
        /// <summary>True on the desktop players and for the iOS build when
        /// it is running on a Mac.</summary>
        public static bool HasKeyboard => !Application.isMobilePlatform || IosAppOnMac;

        /// <summary>The iOS binary running under macOS (TestFlight "Mac" or
        /// "Designed for iPad" in Xcode). Only the iOS engine module exposes
        /// the flag; the macOS standalone module does not have it at all.</summary>
        public static bool IosAppOnMac =>
#if UNITY_IOS
            UnityEngine.iOS.Device.iosAppOnMac;
#else
            false;
#endif
    }
}
