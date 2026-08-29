#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GnarShredder.WaveLab.Editor
{
    public static class WaveLabSceneBuilder
    {
        private const string ScenePath = "Assets/GnarShredder/WaveLab/Scenes/WaveLab.unity";
        private const string MaterialPath = "Assets/GnarShredder/WaveLab/Runtime/Rendering/WaterSurface.mat";

        [MenuItem("GnarShredder/Wave Lab/Build Scene")]
        public static void Build()
        {
            EnsureFolder("Assets/GnarShredder/WaveLab/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = new GameObject("Wave Lab");
            var controller = root.AddComponent<WaveLabController>();
            root.AddComponent<WaveLabHUD>();
            root.AddComponent<WaveDiagnostics>();

            var solver = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breaker = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");
            var material = EnsureMaterial();
            controller.ConfigureAssets(solver, breaker, material);

            var cameraObject = new GameObject("Wave Lab Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.015f, 0.06f, 0.1f, 1f);
            camera.fieldOfView = 52f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 500f;
            cameraObject.AddComponent<AudioListener>();
            var cameraRig = cameraObject.AddComponent<WaveLabCamera>();
            cameraRig.Bind(camera);

            var lightObject = new GameObject("Sun");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(0.78f, 0.9f, 1f);
            lightObject.transform.rotation = Quaternion.Euler(45f, -28f, 0f);

            RenderSettings.ambientLight = new Color(0.05f, 0.11f, 0.16f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.02f, 0.08f, 0.12f);
            RenderSettings.fogDensity = 0.008f;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Built Wave Lab scene at {ScenePath}");
        }

        private static Material EnsureMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null)
            {
                return material;
            }

            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/GnarShredder/WaveLab/Runtime/Rendering/WaterSurface.shader");
            if (shader == null)
            {
                shader = Shader.Find("GnarShredder/WaveLab/WaterSurface");
            }
            material = new Material(shader) { name = "Water Surface Material" };
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            var absolute = Path.Combine(Application.dataPath, path.Substring("Assets/".Length));
            if (!Directory.Exists(absolute))
            {
                Directory.CreateDirectory(absolute);
                AssetDatabase.Refresh();
            }
        }
    }
}
#endif
