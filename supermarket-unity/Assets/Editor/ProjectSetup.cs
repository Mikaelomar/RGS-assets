// One-time project setup for Supermarket Life: player settings for Android / iOS, Linear color space,
// classic input, and the Main scene. Runs automatically the first time the project is opened
// (menu: Supermarket > Setup Project runs it again).
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Supermarket.EditorTools
{
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        const string Marker = "ProjectSettings/SupermarketSetup.txt";
        const string ScenePath = "Assets/Scenes/Main.unity";

        // raise when Run() changes, so projects set up with an older version get the new settings
        const string SetupVersion = "setup v2";

        static bool Done => File.Exists(Marker) && File.ReadAllText(Marker).Contains(SetupVersion);

        static ProjectSetup()
        {
            if (Done) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || Done) return;
                Run();
            };
        }

        [MenuItem("Supermarket/Setup Project")]
        public static void Run()
        {
            PlayerSettings.companyName = "Supermarket Life Games";
            PlayerSettings.productName = "Supermarket Life";
            PlayerSettings.bundleVersion = "2.0.0";
#if UNITY_2021_2_OR_NEWER
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.supermarketlife.sim");
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, "com.supermarketlife.sim");
#else
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.supermarketlife.sim");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.supermarketlife.sim");
#endif
            // the web version published as versionCode 10; the Unity version continues above it
            PlayerSettings.Android.bundleVersionCode = 100;
            PlayerSettings.iOS.buildNumber = "100";
            PlayerSettings.colorSpace = ColorSpace.Linear;

            // landscape game, either way round
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

#if UNITY_2021_2_OR_NEWER
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
#else
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.iOS, ScriptingImplementation.IL2CPP);
#endif
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            bool inputChanged = UseClassicInput();
            CreateScene();
            AndroidBuild.Apply();
            File.WriteAllText(Marker, "Supermarket Life project " + SetupVersion + " done. Delete this file to run the setup again on the next start.\n");
            AssetDatabase.SaveAssets();
            Debug.Log("Supermarket Life: project set up (Android/iOS settings, Linear color, scene " + ScenePath + "). Press Play to walk around the store.");
            // the input setting takes effect only after a restart; before it the game cannot read the touches and keys
            // (a command-line build needs no restart: the player reads the saved setting)
            if (inputChanged && !Application.isBatchMode && EditorUtility.DisplayDialog("Supermarket Life",
                    "Unity has to restart once so the game can read the keyboard, mouse and touches (Active Input Handling: Both).",
                    "Restart Unity now", "Later"))
                EditorApplication.OpenProject(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
        }

        /// <summary>The game reads touches and keys with the classic Input class: allow it ("Both"). True when the
        /// setting changed (Unity must restart before it applies).</summary>
        static bool UseClassicInput()
        {
            var ps = Resources.FindObjectsOfTypeAll<PlayerSettings>().FirstOrDefault();
            if (ps == null) return false;
            var so = new SerializedObject(ps);
            var prop = so.FindProperty("activeInputHandler");
            if (prop == null || prop.intValue != 1) return false;
            prop.intValue = 2;
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log("Supermarket Life: Active Input Handling set to Both. Restart Unity before pressing Play.");
            return true;
        }

        static void CreateScene()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Supermarket").AddComponent<GameRoot>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            else EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }

    /// <summary>Import settings for the files exported from the web version.</summary>
    public class SupermarketTextureImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (assetPath.Contains("/Resources/UI/"))
            {
                // UI icons (the emoji atlas): sharp, with transparency, never repeated
                var ui = (TextureImporter)assetImporter;
                ui.textureType = TextureImporterType.Default;
                ui.alphaSource = TextureImporterAlphaSource.FromInput;
                ui.alphaIsTransparency = true;
                ui.mipmapEnabled = true;
                ui.wrapMode = TextureWrapMode.Clamp;
                ui.filterMode = FilterMode.Trilinear;
                ui.maxTextureSize = 2048; // the emoji atlas is 2048 x 1280 (16 x 10 icons of 128 px)
                ui.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            if (!assetPath.Contains("/Resources/WebExport/")) return;
            var ti = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            if (name.EndsWith("_n")) ti.textureType = TextureImporterType.NormalMap;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            ti.wrapMode = name == "city_19" || name == "city_20" || name.Contains("atlas") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.maxTextureSize = name.Contains("atlas") ? 2048 : 1024;
            ti.textureCompression = name.Contains("atlas") ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
        }
    }
}
