// Sets up AdMob when the project opens: imports the Google Mobile Ads plugin from Tools/Ads if it is missing,
// writes the AdMob app IDs (from the game data) into the plugin's settings, and turns on the GOOGLE_MOBILE_ADS
// define for Android and iOS (AdMobBridge is compiled only with it). Run again: Supermarket → Setup Ads.
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Supermarket.EditorTools
{
    [InitializeOnLoad]
    public static class AdsSetup
    {
        const string DEFINE = "GOOGLE_MOBILE_ADS";
        const string PACKAGE = "Tools/Ads/GoogleMobileAds-v11.6.0.unitypackage";
        const string IMPORT_TRIED = "Supermarket.AdsImportTried";
        // the External Dependency Manager version this plugin release installs (EdmDependencyInstaller): it adds
        // the Google ads libraries to the Android build
        public const string EdmName = "com.unity.external-dependency-manager";
        public const string EdmVersion = "2.1.0";

        static AdsSetup()
        {
            EditorApplication.delayCall += () => Run(false);
        }

        [MenuItem("Supermarket/Setup Ads")]
        static void RunFromMenu()
        {
            SessionState.SetBool(IMPORT_TRIED, false);
            Run(true);
        }

        /// <summary>The Google Mobile Ads plugin is in the project.</summary>
        public static bool PluginPresent => FindType("GoogleMobileAds.Api.MobileAds") != null;

        /// <summary>The plugin's files are in Assets (right after the import they compile only on the next reload).</summary>
        public static bool PluginFilesPresent => File.Exists(Path.Combine(Application.dataPath, "GoogleMobileAds", "GoogleMobileAds.dll"));

        /// <summary>The plugin package in the project (Tools/Ads), for Unity's -importPackage option.</summary>
        public const string PackagePath = PACKAGE;

        /// <summary>The External Dependency Manager is in Packages/manifest.json.</summary>
        public static bool EdmDeclared()
        {
            string manifest = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "manifest.json"));
            return File.Exists(manifest) && File.ReadAllText(manifest).Contains("\"" + EdmName + "\"");
        }

        /// <summary>Platforms of the plugin's assemblies, app IDs and the define, when the plugin is there (before a build).</summary>
        public static void EnsureConfigured()
        {
            if (!PluginPresent) return;
            FixPluginPlatforms();
            ConfigureAppIds(false);
            SetDefine(true);
        }

        // Each platform takes only its own ads assembly. The plugin's .meta files store this in a format that Unity 6.6
        // no longer reads ("PluginImporter object at version 1, below the supported minimum"), so it is set here again.
        static readonly string[] AndroidOnly = { "GoogleMobileAds.Android.dll", "GoogleMobileAds.Ump.Android.dll" };
        static readonly string[] IosOnly = { "GoogleMobileAds.iOS.dll", "GoogleMobileAds.Ump.iOS.dll" };
        static readonly string[] EditorOnly = { "GoogleMobileAds.Unity.dll", "GoogleMobileAds.Ump.Unity.dll" }; // placeholder ads
        static readonly BuildTarget[] OtherTargets =
        {
            BuildTarget.StandaloneWindows, BuildTarget.StandaloneWindows64, BuildTarget.StandaloneOSX,
            BuildTarget.StandaloneLinux64, BuildTarget.WebGL,
        };

        /// <summary>Android, iOS and the editor each get only their own Google Mobile Ads assembly.</summary>
        public static void FixPluginPlatforms()
        {
            int count = 0;
            foreach (var file in AndroidOnly) if (SetPlatforms(file, true, false, false)) count++;
            foreach (var file in IosOnly) if (SetPlatforms(file, false, true, false)) count++;
            foreach (var file in EditorOnly) if (SetPlatforms(file, false, false, true)) count++;
            if (count > 0) Debug.Log("Supermarket: set the platforms of " + count + " Google Mobile Ads assemblies.");
        }

        static bool SetPlatforms(string file, bool android, bool ios, bool editor)
        {
            string path = "Assets/GoogleMobileAds/" + file;
            var importer = AssetImporter.GetAtPath(path) as PluginImporter;
            if (importer == null) return false;
            string meta = File.Exists(path + ".meta") ? File.ReadAllText(path + ".meta") : "";
            int at = meta.IndexOf("PluginImporter:", StringComparison.Ordinal);
            bool oldFormat = at >= 0 && meta.Substring(at, Math.Min(120, meta.Length - at)).Contains("serializedVersion: 1");
            if (!oldFormat && !importer.GetCompatibleWithAnyPlatform() && importer.GetCompatibleWithEditor() == editor &&
                importer.GetCompatibleWithPlatform(BuildTarget.Android) == android &&
                importer.GetCompatibleWithPlatform(BuildTarget.iOS) == ios)
                return false;
            importer.SetCompatibleWithAnyPlatform(false);
            importer.SetCompatibleWithEditor(editor);
            importer.SetCompatibleWithPlatform(BuildTarget.Android, android);
            importer.SetCompatibleWithPlatform(BuildTarget.iOS, ios);
            foreach (var target in OtherTargets) importer.SetCompatibleWithPlatform(target, false);
            importer.SaveAndReimport();
            return true;
        }

        static Type FindType(string fullName)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = null;
                try { t = a.GetType(fullName, false); }
                catch { }
                if (t != null) return t;
            }
            return null;
        }

        static void Run(bool verbose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += () => Run(verbose);
                return;
            }
            bool plugin = FindType("GoogleMobileAds.Api.MobileAds") != null;
            if (!plugin)
            {
                // imported but not compiled yet: keep the define, the next reload loads the plugin
                if (PluginFilesPresent) return;
                SetDefine(false);
                string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", PACKAGE));
                if (!SessionState.GetBool(IMPORT_TRIED, false) && File.Exists(path))
                {
                    SessionState.SetBool(IMPORT_TRIED, true);
                    Debug.Log("Supermarket: importing the Google Mobile Ads plugin (" + PACKAGE + "). Unity recompiles after it.");
                    AssetDatabase.ImportPackage(path, false);
                }
                else if (verbose) Debug.LogWarning("Supermarket: the Google Mobile Ads plugin is missing and " + PACKAGE + " was not found.");
                return;
            }
            FixPluginPlatforms();
            ConfigureAppIds(verbose);
            SetDefine(true);
            if (verbose) Debug.Log("Supermarket: ads are set up (" + DEFINE + " is on for Android and iOS).");
        }

        static void SetDefine(bool on)
        {
            foreach (var target in new[] { NamedBuildTarget.Android, NamedBuildTarget.iOS })
            {
                string defs = PlayerSettings.GetScriptingDefineSymbols(target) ?? "";
                var list = new System.Collections.Generic.List<string>(defs.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                bool has = list.Contains(DEFINE);
                if (on == has) continue;
                if (on) list.Add(DEFINE);
                else list.Remove(DEFINE);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", list));
            }
        }

        /// <summary>The app IDs from data.json (ads.android.appId / ads.ios.appId) into the plugin's settings asset.</summary>
        static void ConfigureAppIds(bool verbose)
        {
            string json = Path.Combine(Application.dataPath, "Resources", "WebExport", "data.json");
            if (!File.Exists(json)) return;
            var root = JNode.Parse(File.ReadAllText(json));
            var ads = root["ads"];
            string android = ads["android"]["appId"].S(), ios = ads["ios"]["appId"].S();
            var type = FindType("GoogleMobileAds.Editor.GoogleMobileAdsSettings");
            var load = type != null ? type.GetMethod("LoadInstance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
            var settings = load != null ? load.Invoke(null, null) as ScriptableObject : null;
            if (settings == null)
            {
                Debug.LogWarning("Supermarket: set the AdMob app IDs by hand: Assets → Google Mobile Ads → Settings (Android " + android + ").");
                return;
            }
            var so = new SerializedObject(settings);
            bool changed = false;
            void Set(string field, string value)
            {
                var p = so.FindProperty(field);
                if (p == null || string.IsNullOrEmpty(value) || p.stringValue == value) return;
                p.stringValue = value;
                changed = true;
            }
            Set("adMobAndroidAppId", android);
            Set("adMobIOSAppId", ios);
            // the External Dependency Manager is already there (BatchTools.Prepare adds it): tell the plugin, so it
            // does not start adding it again in the middle of a build
            if (EdmDeclared())
            {
                var detected = so.FindProperty("edmPackageDetected");
                if (detected != null && !detected.boolValue)
                {
                    detected.boolValue = true;
                    changed = true;
                }
                Set("addedEdmVersion", EdmVersion);
            }
            if (!changed) return;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            if (verbose) Debug.Log("Supermarket: AdMob app IDs written to the Google Mobile Ads settings.");
        }
    }
}
