#if UNITY_EDITOR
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
    ///
    /// Guarded on UNITY_EDITOR, not UNITY_IOS: in an editor assembly UNITY_IOS
    /// is only defined while iOS is the *active* build target, and
    /// scripts/build_ios.sh does not pass -buildTarget, so after any macOS
    /// build this whole class compiled out and the callback silently never
    /// registered. The BuildTarget check below is what keeps it iOS-only.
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
            // The replay exporter writes to Photos (add-only). Without the
            // usage string the first save crashes the app on the spot.
            plist.root.SetString("NSPhotoLibraryAddUsageDescription",
                "GnarShredder saves your exported ride videos to Photos.");
            plist.WriteToFile(plistPath);

            // GnarVideoWriter.mm calls PHPhotoLibrary; Unity links only the
            // frameworks its own player uses, so without this the framework
            // target fails to link with undefined PHPhotoLibrary symbols.
            var projectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            project.AddFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "Photos.framework", false);
            project.WriteToFile(projectPath);
        }
    }
}
#endif
