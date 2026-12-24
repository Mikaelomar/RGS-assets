// The game is made for children (Google Play Families policy): the app must not use the advertising ID, so the
// AD_ID permission that the Google Mobile Ads SDK adds is removed from the final Android manifest. Runs on every
// Android build, after Unity has written the Gradle project.
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace Supermarket.EditorTools
{
    public class KidsManifest : IPostGenerateGradleAndroidProject
    {
        const string ANDROID = "http://schemas.android.com/apk/res/android";
        const string TOOLS = "http://schemas.android.com/tools";
        public const string AdIdPermission = "com.google.android.gms.permission.AD_ID";

        public int callbackOrder => 1000;

        /// <param name="path">The unityLibrary module of the Gradle project.</param>
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            // the launcher (app) manifest wins over every library manifest in the merge
            string manifest = Path.GetFullPath(Path.Combine(path, "..", "launcher", "src", "main", "AndroidManifest.xml"));
            if (!File.Exists(manifest))
            {
                Debug.LogError("KidsManifest: launcher manifest not found at " + manifest);
                return;
            }
            var doc = new XmlDocument();
            doc.Load(manifest);
            var root = doc.DocumentElement;
            if (root.GetAttribute("xmlns:tools") != TOOLS) root.SetAttribute("xmlns:tools", TOOLS);
            XmlElement perm = null;
            foreach (XmlNode n in root.ChildNodes)
                if (n is XmlElement e && e.Name == "uses-permission" && e.GetAttribute("name", ANDROID) == AdIdPermission) perm = e;
            if (perm == null)
            {
                perm = doc.CreateElement("uses-permission");
                Attr(doc, perm, "android", "name", ANDROID, AdIdPermission);
                root.InsertBefore(perm, root.FirstChild);
            }
            perm.RemoveAttribute("node", TOOLS);
            Attr(doc, perm, "tools", "node", TOOLS, "remove");
            doc.Save(manifest);
            Debug.Log("KidsManifest: the AD_ID permission is removed from the app");
        }

        static void Attr(XmlDocument doc, XmlElement e, string prefix, string name, string ns, string value)
        {
            var a = doc.CreateAttribute(prefix, name, ns);
            a.Value = value;
            e.Attributes.Append(a);
        }
    }
}
