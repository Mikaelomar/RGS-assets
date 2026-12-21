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
        static bool PluginFilesPresent => File.Exists(Path.Combine(Application.dataPath, "GoogleMobileAds", "GoogleMobileAds.dll"));

        /// <summary>Imports the plugin now, without a dialog (command-line builds: BatchTools.Prepare).</summary>
        public static void ImportPluginNow()
        {
            if (PluginPresent || PluginFilesPresent) return;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", PACKAGE));
            if (!File.Exists(path))
            {
                Debug.LogError("Supermarket: " + PACKAGE + " was not found, so the build will have no ads.");
                return;
            }
            SessionState.SetBool(IMPORT_TRIED, true);
            Debug.Log("Supermarket: importing the Google Mobile Ads plugin (" + PACKAGE + ").");
            AssetDatabase.ImportPackage(path, false);
            SetDefine(true);
        }

        /// <summary>The External Dependency Manager is in Packages/manifest.json.</summary>
        public static bool EdmDeclared()
        {
            string manifest = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "manifest.json"));
            return File.Exists(manifest) && File.ReadAllText(manifest).Contains("\"" + EdmName + "\"");
        }

        /// <summary>App IDs and the define, when the plugin is there (before a build).</summary>
        public static void EnsureConfigured()
        {
            if (!PluginPresent) return;
            ConfigureAppIds(false);
            SetDefine(true);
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
