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
        private const string SurferMaterialPath = "Assets/GnarShredder/WaveLab/Resources/SurferSolid.mat";
        private const string CrestMaterialPath = "Assets/GnarShredder/WaveLab/Resources/CrestSheet.mat";
        private const string BarrelMaterialPath = "Assets/GnarShredder/WaveLab/Resources/BarrelLip.mat";

        // Shader.Find and RenderPipelineAsset.defaultMaterial return null in player
        // builds, so runtime-spawned objects (the surfer) need a shipped material
        // asset. Resources folders are always included in builds.
        [MenuItem("GnarShredder/Wave Lab/Ensure Surfer Material")]
        public static void EnsureSurferMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(SurferMaterialPath) != null)
            {
                return;
            }

            EnsureFolder("Assets/GnarShredder/WaveLab/Resources");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var material = new Material(shader) { name = "SurferSolid" };
            AssetDatabase.CreateAsset(material, SurferMaterialPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Created surfer material at {SurferMaterialPath}");
        }

        [MenuItem("GnarShredder/Wave Lab/Ensure Crest Material")]
        public static void EnsureCrestMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(CrestMaterialPath) != null)
            {
                return;
            }

            EnsureFolder("Assets/GnarShredder/WaveLab/Resources");
            var shader = Shader.Find("GnarShredder/WaveLab/CrestSheet");
            var material = new Material(shader) { name = "CrestSheet" };
            AssetDatabase.CreateAsset(material, CrestMaterialPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Created crest sheet material at {CrestMaterialPath}");
        }

        [MenuItem("GnarShredder/Wave Lab/Ensure Barrel Material")]
        public static void EnsureBarrelMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(BarrelMaterialPath) != null)
            {
                return;
            }

            EnsureFolder("Assets/GnarShredder/WaveLab/Resources");
            var shader = Shader.Find("GnarShredder/WaveLab/BarrelLip");
            var material = new Material(shader) { name = "BarrelLip" };
            AssetDatabase.CreateAsset(material, BarrelMaterialPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Created barrel lip material at {BarrelMaterialPath}");
        }

        [MenuItem("GnarShredder/Wave Lab/Build Scene")]
        public static void Build()
        {
            EnsureSurferMaterial();
            EnsureCrestMaterial();
            EnsureBarrelMaterial();
            EnsureFolder("Assets/GnarShredder/WaveLab/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = new GameObject("Wave Lab");
            var controller = root.AddComponent<WaveLabController>();
            root.AddComponent<WaveLabHUD>();
            root.AddComponent<WaveDiagnostics>();
            root.AddComponent<RideSessionManager>();

            var solver = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breaker = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");
            var material = EnsureMaterial();
            controller.ConfigureAssets(solver, breaker, material);

            var cameraObject = new GameObject("Wave Lab Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            // Light sky so the wave silhouettes against it — the mesh view lives
            // or dies on shape contrast, and a black sky swallowed the crest line.
            camera.backgroundColor = new Color(0.6f, 0.74f, 0.86f, 1f);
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

            RenderSettings.ambientLight = new Color(0.38f, 0.44f, 0.5f);
            RenderSettings.fog = true;
            // Fog fades to the sky color so the horizon reads as distance, not
            // as a black wall behind the wave.
            RenderSettings.fogColor = new Color(0.6f, 0.74f, 0.86f);
            RenderSettings.fogDensity = 0.004f;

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
