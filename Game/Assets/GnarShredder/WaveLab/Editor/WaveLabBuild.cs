#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GnarShredder.WaveLab.Editor
{
    public static class WaveLabBuild
    {
        private const string MacOutput = "Builds/macOS/GnarShredder Wave Lab.app";
        private const string IosOutput = "Builds/iOS";
        private const string IosSimulatorOutput = "Builds/iOS-Simulator";
        private const string BundleIdentifier = "com.ianrichardson.gnarshredder";

        public static void BuildMac()
        {
            Build(BuildTarget.StandaloneOSX, MacOutput, BuildTargetGroup.Standalone);
        }

        public static void BuildIOS()
        {
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            Build(BuildTarget.iOS, IosOutput, BuildTargetGroup.iOS);
        }

        /// <summary>Same export against the simulator SDK, to a separate
        /// folder so a device export is never clobbered. The Xcode project
        /// Unity writes is single-SDK: a DeviceSDK export only knows
        /// iphoneos, so it cannot be compiled for a simulator destination.</summary>
        public static void BuildIOSSimulator()
        {
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.SimulatorSDK;
            Build(BuildTarget.iOS, IosSimulatorOutput, BuildTargetGroup.iOS);
        }

        private static void Build(BuildTarget target, string outputPath, BuildTargetGroup group)
        {
            var scenes = new string[EditorBuildSettings.scenes.Length];
            for (var index = 0; index < scenes.Length; index++)
            {
                scenes[index] = EditorBuildSettings.scenes[index].path;
            }

            if (scenes.Length == 0)
            {
                throw new InvalidOperationException("Wave Lab has no enabled build scenes.");
            }

            var absoluteOutput = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), outputPath));
            Directory.CreateDirectory(Path.GetDirectoryName(absoluteOutput));
            PlayerSettings.SetApplicationIdentifier(group, BundleIdentifier);
            PlayerSettings.productName = "GnarShredder Wave Lab";
            PlayerSettings.companyName = "Ian Richardson";
            if (target == BuildTarget.iOS)
            {
                PlayerSettings.SetScriptingBackend(group, ScriptingImplementation.IL2CPP);
                PlayerSettings.SetArchitecture(group, 1);
            }

            // Shader stripping reads the quality levels of the target that is
            // active when the build starts, not the one being built. With the
            // editor left on Standalone (a Mac build, or a test run) an iOS
            // export strips URP Lit against the PC pipeline's Forward+ path and
            // ships zero ForwardLit variants for the phone's Forward path: the
            // surfer, board and poles simply do not draw. Switching first makes
            // the export independent of whatever ran before it.
            if (EditorUserBuildSettings.activeBuildTarget != target &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(group, target))
            {
                throw new InvalidOperationException($"Could not switch the active build target to {target}.");
            }

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = absoluteOutput,
                target = target,
                targetGroup = group,
                options = BuildOptions.StrictMode
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"{target} build failed: {report.summary.result}");
            }

            Debug.Log($"Wave Lab {target} build succeeded: {absoluteOutput}");
        }
    }
}
#endif
