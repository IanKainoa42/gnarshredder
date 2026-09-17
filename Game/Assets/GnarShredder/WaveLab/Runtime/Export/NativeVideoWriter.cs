using System;
using System.Runtime.InteropServices;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Thin binding over <c>Plugins/iOS/GnarVideoWriter.mm</c>: an
    /// AVAssetWriter H.264 encoder plus Photos save and share sheet. The
    /// same binary runs on iPhone, iPad and iOS-on-Mac. Anywhere else
    /// <see cref="IsAvailable"/> is false and the export button says so.
    /// </summary>
    public static class NativeVideoWriter
    {
        public enum Status
        {
            Error = -1,
            Idle = 0,
            Writing = 1,
            Finishing = 2,
            Finished = 3,
            Saving = 4,
            Saved = 5
        }

#if UNITY_IOS && !UNITY_EDITOR
        public static bool IsAvailable => true;

        [DllImport("__Internal")] private static extern int GnarVideo_Begin(string path, int width, int height, int fps, int flipVertical);
        [DllImport("__Internal")] private static extern int GnarVideo_AppendFrame(byte[] bgra, int width, int height, int frameIndex);
        [DllImport("__Internal")] private static extern void GnarVideo_Finish();
        [DllImport("__Internal")] private static extern int GnarVideo_Status();
        [DllImport("__Internal")] private static extern IntPtr GnarVideo_LastError();
        [DllImport("__Internal")] private static extern void GnarVideo_SaveToPhotos(string path);
        [DllImport("__Internal")] private static extern void GnarVideo_Share(string path);

        public static bool Begin(string path, int width, int height, int fps, bool flipVertical) =>
            GnarVideo_Begin(path, width, height, fps, flipVertical ? 1 : 0) == 0;

        /// <summary>Blittable byte[] is pinned for the call and passed by
        /// address; no copy is made on the managed side.</summary>
        public static bool AppendFrame(byte[] bgra, int width, int height, int frameIndex) =>
            GnarVideo_AppendFrame(bgra, width, height, frameIndex) == 0;

        public static void Finish() => GnarVideo_Finish();

        public static Status CurrentStatus => (Status)GnarVideo_Status();

        public static string LastError => Marshal.PtrToStringAnsi(GnarVideo_LastError()) ?? string.Empty;

        public static void SaveToPhotos(string path) => GnarVideo_SaveToPhotos(path);

        public static void Share(string path) => GnarVideo_Share(path);
#else
        public static bool IsAvailable => false;

        public static bool Begin(string path, int width, int height, int fps, bool flipVertical) => false;

        public static bool AppendFrame(byte[] bgra, int width, int height, int frameIndex) => false;

        public static void Finish() { }

        public static Status CurrentStatus => Status.Error;

        public static string LastError => "video export needs the iPhone, iPad or Mac app build";

        public static void SaveToPhotos(string path) { }

        public static void Share(string path) { }
#endif
    }
}
