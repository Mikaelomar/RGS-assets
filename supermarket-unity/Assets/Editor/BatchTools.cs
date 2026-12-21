// Builds the game from the command line, without opening the Unity window. Two runs, because what the first
// run adds compiles only when Unity starts again:
//   1) Unity.exe -batchmode -quit -projectPath <project>
//        -importPackage <project>/Tools/Ads/GoogleMobileAds-v11.6.0.unitypackage
//        -executeMethod Supermarket.EditorTools.BatchTools.Prepare -logFile prepare.log
//   2) Unity.exe -batchmode -quit -projectPath <project> -buildTarget Android
//        -executeMethod Supermarket.EditorTools.AndroidBuild.BuildApk -logFile build.log    (BuildAab for Google Play)
// Run 1 imports the Google Mobile Ads plugin (-importPackage: AssetDatabase.ImportPackage finishes only after a
// command-line run has already quit), sets the project up (Supermarket → Setup Project) and adds the External
// Dependency Manager package that puts the Google ads libraries into the Android build.
using System.Diagnostics;
using System.Threading;
using UnityEditor;
using UnityEditor.PackageManager;
using Debug = UnityEngine.Debug;

namespace Supermarket.EditorTools
{
    public static class BatchTools
    {
        public static void Prepare()
        {
            ProjectSetup.Run();
            if (!AdsSetup.EdmDeclared()) AddPackage(AdsSetup.EdmName + "@" + AdsSetup.EdmVersion);
            if (AdsSetup.PluginFilesPresent) AdsSetup.FixPluginPlatforms();
            AssetDatabase.SaveAssets();
            // the ads define is turned on by the build once the plugin has compiled (AdsSetup.EnsureConfigured)
            if (!AdsSetup.PluginPresent && !AdsSetup.PluginFilesPresent)
                Debug.LogWarning("Supermarket: the Google Mobile Ads plugin is not in Assets yet. Add " +
                                 "-importPackage " + AdsSetup.PackagePath + " to this command (the build stops without it).");
            Debug.Log("Supermarket: the project is ready for a command-line build (run 2 builds it).");
        }

        /// <summary>Adds a package and waits for the Package Manager (it works in its own process).</summary>
        static void AddPackage(string spec)
        {
            var request = Client.Add(spec);
            var clock = Stopwatch.StartNew();
            while (!request.IsCompleted && clock.Elapsed.TotalMinutes < 10) Thread.Sleep(200);
            if (request.IsCompleted && request.Status == StatusCode.Success)
                Debug.Log("Supermarket: added the package " + spec + ".");
            else
            {
                Debug.LogError("Supermarket: could not add the package " + spec + ": " +
                               (request.IsCompleted && request.Error != null ? request.Error.message : "no answer in 10 minutes"));
                EditorApplication.Exit(1);
            }
        }
    }
}
