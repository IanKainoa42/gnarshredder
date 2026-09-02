using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace GnarShredder.WaveLab.EditorTools
{
    /// <summary>
    /// Assigns the app icon into every iOS icon slot. Like the scene, this is
    /// generated rather than hand-set in the inspector so a fresh checkout can
    /// produce an uploadable build without anyone clicking through
    /// PlayerSettings — App Store Connect rejects an upload outright when the
    /// 1024 marketing icon is missing from the asset catalog.
    /// </summary>
    public static class AppIconSetup
    {
        private const string IconPath = "Assets/GnarShredder/AppIcon.png";

        [MenuItem("GnarShredder/Wave Lab/Assign App Icons")]
        public static void Assign()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null)
            {
                Debug.LogError($"AppIconSetup: no texture at {IconPath}");
                EditorApplication.Exit(1);
                return;
            }

            var assigned = 0;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.iOS))
            {
                var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.iOS, kind);
                foreach (var slot in icons)
                {
                    // Every layer of every slot gets the same art; Unity
                    // downscales per slot on export.
                    for (var layer = 0; layer < slot.maxLayerCount; layer++)
                    {
                        slot.SetTexture(icon, layer);
                    }

                    assigned++;
                }

                PlayerSettings.SetPlatformIcons(NamedBuildTarget.iOS, kind, icons);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"AppIconSetup: filled {assigned} iOS icon slots from {IconPath}");
        }
    }
}
