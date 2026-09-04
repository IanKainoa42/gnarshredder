#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace GnarShredder.WaveLab.Editor
{
    /// <summary>
    /// Fails a player build that would ship the surfer with no shader.
    /// The surfer, board and gauge poles all draw with URP Lit from
    /// <c>Resources/SurferSolid.mat</c>. Build stripping can leave that
    /// shader's ForwardLit pass with zero variants for the device's render
    /// path, and a material with no matching variant draws nothing: no error,
    /// no magenta, just no surfer. TestFlight build 11 shipped exactly that
    /// after the export ran with the wrong build target active. The water
    /// has its own keyword-free shader, so it never shows the problem.
    /// </summary>
    public sealed class SurferShaderGuard : IPreprocessBuildWithReport, IPreprocessShaders, IPostprocessBuildWithReport
    {
        public const string ShaderName = "Universal Render Pipeline/Lit";
        public const string PassName = "ForwardLit";

        private static int _survivingVariants;

        /// <summary>Runs after URP's own stripper, so the count is what the
        /// player will actually carry.</summary>
        public int callbackOrder => 10_000;

        public void OnPreprocessBuild(BuildReport report)
        {
            _survivingVariants = 0;
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (shader.name == ShaderName && snippet.passName == PassName)
            {
                _survivingVariants += data.Count;
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (_survivingVariants > 0)
            {
                Debug.Log($"Wave Lab surfer shader guard: {ShaderName} {PassName} kept {_survivingVariants} variants for {report.summary.platform}.");
                return;
            }

            throw new BuildFailedException(
                $"{ShaderName} pass {PassName} was stripped to zero variants for {report.summary.platform}; " +
                "the surfer, board and gauge poles would be invisible in this build. " +
                "Check that the active build target matched the player target before shader stripping ran.");
        }
    }
}
#endif
