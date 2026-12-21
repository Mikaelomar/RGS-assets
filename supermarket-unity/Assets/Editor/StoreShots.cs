// Turns phone screenshots into Google Play screenshots. Play wants no transparency, at most 3840 pixels and the long
// side at most twice the short side, and it recommends games only with 16:9 pictures (a 2340x1080 phone screenshot
// is 19.5:9), so each picture gets thin dark bands to exactly 16:9 (9:16 upright) and is saved as a 24-bit PNG:
//   Unity.exe -batchmode -quit -projectPath <project> -executeMethod Supermarket.EditorTools.StoreShots.Make
//             -shotsIn <folder with .png files> -shotsOut <folder> -logFile shots.log
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Supermarket.EditorTools
{
    public static class StoreShots
    {
        const int MaxSide = 3840;

        public static void Make()
        {
            string inDir = Arg("-shotsIn"), outDir = Arg("-shotsOut");
            if (string.IsNullOrEmpty(inDir) || string.IsNullOrEmpty(outDir) || !Directory.Exists(inDir))
            {
                Debug.LogError("StoreShots: give -shotsIn <folder with .png files> and -shotsOut <folder>.");
                EditorApplication.Exit(1);
                return;
            }
            Directory.CreateDirectory(outDir);
            var band = new Color32(24, 40, 54, 255);
            int made = 0;
            foreach (var file in Directory.GetFiles(inDir, "*.png"))
            {
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!src.LoadImage(File.ReadAllBytes(file)))
                {
                    Debug.LogWarning("StoreShots: not a picture: " + file);
                    Object.DestroyImmediate(src);
                    continue;
                }
                int w = src.width, h = src.height;
                // the smallest exact 16:9 (or 9:16) picture that holds the screenshot: bands fill the rest
                bool wide = w >= h;
                int k = wide ? Mathf.Max((w + 15) / 16, (h + 8) / 9) : Mathf.Max((w + 8) / 9, (h + 15) / 16);
                int W = wide ? 16 * k : 9 * k, H = wide ? 9 * k : 16 * k;
                if (W > MaxSide || H > MaxSide)
                {
                    Debug.LogWarning("StoreShots: too big for Google Play (over " + MaxSide + " pixels): " + file);
                    Object.DestroyImmediate(src);
                    continue;
                }
                var from = src.GetPixels32();
                var to = new Color32[W * H];
                for (int i = 0; i < to.Length; i++) to[i] = band;
                int ox = (W - w) / 2, oy = (H - h) / 2;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = from[y * w + x];
                        c.a = 255;
                        to[(y + oy) * W + x + ox] = c;
                    }
                var dst = new Texture2D(W, H, TextureFormat.RGB24, false);
                dst.SetPixels32(to);
                dst.Apply();
                File.WriteAllBytes(Path.Combine(outDir, Path.GetFileName(file)), dst.EncodeToPNG());
                Object.DestroyImmediate(src);
                Object.DestroyImmediate(dst);
                made++;
            }
            Debug.Log("StoreShots: wrote " + made + " Google Play screenshots to " + outDir);
        }

        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
