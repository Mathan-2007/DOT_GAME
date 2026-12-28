// In-app updates (Plugins/Android/DotUpdater.java): adds to the generated Android manifest
//   - REQUEST_INSTALL_PACKAGES, so the app may open Android's installer for its own update
//   - the DotApkProvider that hands the downloaded APK to the installer
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;

namespace DotBoard.EditorTools
{
    public sealed class AndroidManifestPatch : IPostGenerateGradleAndroidProject
    {
        const string Android = "http://schemas.android.com/apk/res/android";
        public int callbackOrder => 10;

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            string path = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            var doc = new XmlDocument();
            doc.Load(path);
            var manifest = doc.DocumentElement;
            var app = (XmlElement)manifest.SelectSingleNode("application");
            if (app == null) { app = doc.CreateElement("application"); manifest.AppendChild(app); }

            if (manifest.SelectSingleNode("uses-permission[@*[local-name()='name']='android.permission.REQUEST_INSTALL_PACKAGES']") == null)
            {
                var perm = doc.CreateElement("uses-permission");
                perm.SetAttribute("name", Android, "android.permission.REQUEST_INSTALL_PACKAGES");
                manifest.InsertBefore(perm, app);
            }
            if (app.SelectSingleNode("provider[@*[local-name()='name']='com.dotboard.DotApkProvider']") == null)
            {
                var p = doc.CreateElement("provider");
                p.SetAttribute("name", Android, "com.dotboard.DotApkProvider");
                p.SetAttribute("authorities", Android, PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android) + ".dotapk");
                p.SetAttribute("exported", Android, "false");
                p.SetAttribute("grantUriPermissions", Android, "true");
                app.AppendChild(p);
            }
            doc.Save(path);
        }
    }
}
