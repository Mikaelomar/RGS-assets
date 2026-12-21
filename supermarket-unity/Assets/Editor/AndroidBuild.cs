// Android release settings and one-click builds (menu Supermarket):
//   Build Android App Bundle (Google Play) → Builds/SupermarketLife-<version>.aab, signed with the upload key
//   Build Android APK (test on a phone)    → Builds/SupermarketLife-<version>-test.apk (Google's test ads)
// The upload key is read from keystore.properties next to the Assets folder (never committed):
//   storeFile=Keystore/upload-key.jks
//   storePassword=...
//   keyAlias=upload
//   keyPassword=...
// "Create Upload Key" makes a new key and that file when there is none yet. Keep both safe: every
// update of the game on Google Play must be signed with the same upload key.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Supermarket.EditorTools
{
    public static class AndroidBuild
    {
        public const string Package = "com.supermarketlife.sim";
        public const string Version = "2.0.0";
        // the web version went to Google Play as versionCode 10; the Unity version continues above it
        public const int VersionCode = 100;
        const string Props = "keystore.properties";
        const string IconPath = "Assets/Icons/AppIcon.png";

        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        /// <summary>Release settings for Android (called by Supermarket → Setup Project).</summary>
        public static void Apply()
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, Package);
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.Android.bundleVersionCode = VersionCode;
            // Android 7.0 or newer (the ads SDK needs 24); never below the lowest level this Unity supports
            if ((int)PlayerSettings.Android.minSdkVersion < 24)
                PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
            PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Release);
            SetIcon();
            ApplyKeystore(false);
        }

        static void SetIcon()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (tex == null) return;
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { tex }, IconKind.Any);
        }

        // ------------------------------------------------------------------ upload key
        static Dictionary<string, string> ReadProps()
        {
            string path = Path.Combine(ProjectRoot, Props);
            if (!File.Exists(path)) return null;
            var d = new Dictionary<string, string>();
            foreach (var raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int i = line.IndexOf('=');
                if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            return d;
        }

        /// <summary>Signs with the upload key from keystore.properties; false when there is none.</summary>
        static bool ApplyKeystore(bool verbose)
        {
            var p = ReadProps();
            if (p == null || !p.TryGetValue("storeFile", out var file) || string.IsNullOrEmpty(file))
            {
                PlayerSettings.Android.useCustomKeystore = false;
                if (verbose) Debug.LogWarning("Supermarket: no " + Props + " found: the build is signed with the debug key.");
                return false;
            }
            string store = Path.IsPathRooted(file) ? file : Path.GetFullPath(Path.Combine(ProjectRoot, file));
            if (!File.Exists(store))
            {
                Debug.LogError("Supermarket: the upload key " + store + " (from " + Props + ") does not exist.");
                PlayerSettings.Android.useCustomKeystore = false;
                return false;
            }
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = store;
            PlayerSettings.Android.keystorePass = p.TryGetValue("storePassword", out var sp) ? sp : "";
            PlayerSettings.Android.keyaliasName = p.TryGetValue("keyAlias", out var ka) ? ka : "upload";
            PlayerSettings.Android.keyaliasPass = p.TryGetValue("keyPassword", out var kp) ? kp : PlayerSettings.Android.keystorePass;
            return true;
        }

        static string KeytoolPath()
        {
            string exe = Application.platform == RuntimePlatform.WindowsEditor ? "keytool.exe" : "keytool";
            // the JDK that Unity's Android module installed
            var t = Type.GetType("UnityEditor.Android.AndroidExternalToolsSettings, UnityEditor.Android.Extensions");
            var prop = t != null ? t.GetProperty("jdkRootPath") : null;
            string jdk = prop != null ? prop.GetValue(null) as string : null;
            if (!string.IsNullOrEmpty(jdk) && File.Exists(Path.Combine(jdk, "bin", exe))) return Path.Combine(jdk, "bin", exe);
            string home = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(home) && File.Exists(Path.Combine(home, "bin", exe))) return Path.Combine(home, "bin", exe);
            return exe; // on the PATH
        }

        [MenuItem("Supermarket/Create Upload Key (once)")]
        public static void CreateUploadKey()
        {
            if (ReadProps() != null)
            {
                EditorUtility.DisplayDialog("Upload key", Props + " already exists. Use that key: every update must be signed with the same key.", "OK");
                return;
            }
            string dir = Path.Combine(ProjectRoot, "Keystore");
            Directory.CreateDirectory(dir);
            string store = Path.Combine(dir, "upload-key.jks");
            if (File.Exists(store))
            {
                EditorUtility.DisplayDialog("Upload key", store + " already exists. Write its passwords into " + Props + ".", "OK");
                return;
            }
            string pass = NewPassword();
            var psi = new ProcessStartInfo
            {
                FileName = KeytoolPath(),
                Arguments = $"-genkeypair -v -keystore \"{store}\" -alias upload -keyalg RSA -keysize 2048 -validity 10000 " +
                            $"-storepass {pass} -keypass {pass} -dname \"CN=Supermarket Life Games, O=Supermarket Life Games, C=FI\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            try
            {
                using (var proc = Process.Start(psi))
                {
                    string err = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(60000);
                    if (proc.ExitCode != 0 || !File.Exists(store)) throw new Exception(err);
                }
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("Upload key", "Could not run keytool: " + e.Message + "\nInstall Android Build Support (with OpenJDK) in Unity Hub.", "OK");
                return;
            }
            File.WriteAllText(Path.Combine(ProjectRoot, Props),
                "# Upload key for Google Play. Keep this file and Keystore/upload-key.jks safe and never share them.\n" +
                "storeFile=Keystore/upload-key.jks\n" +
                "storePassword=" + pass + "\nkeyAlias=upload\nkeyPassword=" + pass + "\n");
            ApplyKeystore(true);
            EditorUtility.DisplayDialog("Upload key created",
                "Keystore/upload-key.jks and " + Props + " were created in the project folder.\n\n" +
                "Copy BOTH files to two safe places (e.g. a USB stick and your own cloud folder). " +
                "Every update on Google Play must be signed with this key.", "OK");
        }

        static string NewPassword()
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
            var bytes = new byte[20];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return new string(bytes.Select(b => chars[b % chars.Length]).ToArray());
        }

        // ------------------------------------------------------------------ builds
        [MenuItem("Supermarket/Build Android App Bundle (Google Play)")]
        public static void BuildAab() => Build(true);

        [MenuItem("Supermarket/Build Android APK (test on a phone)")]
        public static void BuildApk() => Build(false);

        /// <summary>Stops a build: a dialog in the editor; on the command line an error and exit code 1.</summary>
        static void Fail(string message)
        {
            Debug.LogError("Supermarket: " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else EditorUtility.DisplayDialog("Android build", message, "OK");
        }

        static void Build(bool bundle)
        {
            bool batch = Application.isBatchMode;
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Fail("Switching to Android failed. Install Android Build Support in Unity Hub.");
                return;
            }
            Apply();
            if (!AdsSetup.PluginPresent)
            {
                if (batch)
                {
                    Fail("The Google Mobile Ads plugin is not in the project yet: run Supermarket.EditorTools.BatchTools.Prepare first.");
                    return;
                }
                if (!EditorUtility.DisplayDialog("Android build", "The Google Mobile Ads plugin is not in the project yet, so this build would have no ads.\n\n" +
                        "Run Supermarket → Setup Ads first (it imports the plugin), wait for Unity to finish, then build again.",
                        "Build without ads", "Cancel"))
                    return;
            }
            AdsSetup.EnsureConfigured();
            bool signed = ApplyKeystore(true);
            if (bundle && !signed)
            {
                const string noKey = "No upload key (" + Props + "). Google Play needs a bundle signed with your upload key.\n\n" +
                    "Create one with Supermarket → Create Upload Key, or copy your earlier upload-key.jks and keystore.properties into the project folder.";
                if (batch)
                {
                    Fail(noKey);
                    return;
                }
                if (!EditorUtility.DisplayDialog("Android build", noKey, "Build anyway (debug key)", "Cancel")) return;
            }
            // the test APK only for 64-bit phones (every phone sold in years): half the build time; the bundle keeps both
            if (!bundle) PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            EditorUserBuildSettings.buildAppBundle = bundle;
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { "Assets/Scenes/Main.unity" };
            string outDir = Path.Combine(ProjectRoot, "Builds");
            Directory.CreateDirectory(outDir);
            string path = Path.Combine(outDir, $"SupermarketLife-{Version}" + (bundle ? ".aab" : "-test.apk"));
            // the test APK runs like the release (no "Development Build" mark, so its screenshots can go to the store)
            // but always shows Google's test ads (SUPERMARKET_TEST_BUILD): tapping them on your own phone is safe, while
            // tapping your own live ads can get the AdMob account closed. The bundle for Google Play has the real ads.
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
                extraScriptingDefines = bundle ? null : new[] { "SUPERMARKET_TEST_BUILD" },
            });
            var sum = report.summary;
            if (sum.result == BuildResult.Succeeded)
            {
                Debug.Log($"Supermarket: built {path} ({sum.totalSize / (1024 * 1024)} MB)");
                if (!batch) EditorUtility.RevealInFinder(path);
            }
            else Fail($"the build failed ({sum.result}, {sum.totalErrors} errors). See the Console.");
        }
    }
}
