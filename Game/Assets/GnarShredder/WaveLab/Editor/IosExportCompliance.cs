#if UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace GnarShredder.WaveLab.EditorTools
{
    /// <summary>
    /// Declares that the app uses no non-exempt encryption. Without this key,
    /// an upload lands on App Store Connect but sits at
    /// MISSING_EXPORT_COMPLIANCE and is never released to testers — the build
    /// looks uploaded and simply never appears in TestFlight. Unity has no
    /// PlayerSettings toggle for it, so it goes in on export.
    ///
    /// Wave Lab has no cryptography of its own; all it does is HTTPS through
    /// the system stack, which is exempt.
    /// </summary>
    public static class IosExportCompliance
    {
        [PostProcessBuild]
        public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

            var plistPath = System.IO.Path.Combine(pathToBuiltProject, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
            plist.WriteToFile(plistPath);
        }
    }
}
#endif
