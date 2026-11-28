#if UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;
using UnityEditor.Build;

namespace AstroDX.Editor
{
    public sealed class AndroidOnlineImportManifest : IPostGenerateGradleAndroidProject
    {
        // PICO's SDK adds its activity settings at order 10000.
        public int callbackOrder => 10001;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            const string playerActivity = "com.unity3d.player.UnityPlayerActivity";
            string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var manifest = XDocument.Load(manifestPath);
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var activity = manifest.Root?.Element("application")?.Elements("activity")
                .FirstOrDefault(element => (string)element.Attribute(android + "name") == playerActivity);
            if (activity == null)
                throw new BuildFailedException("Could not register the AstroDX online link on the PICO player activity.");

            if (activity.Elements("intent-filter").Any(filter => filter.Elements("data").Any(data =>
                (string)data.Attribute(android + "scheme") == "astrodx-import" &&
                (string)data.Attribute(android + "host") == "majdata"))) return;

            activity.Add(new XElement("intent-filter",
                new XElement("action", new XAttribute(android + "name", "android.intent.action.VIEW")),
                new XElement("category", new XAttribute(android + "name", "android.intent.category.DEFAULT")),
                new XElement("category", new XAttribute(android + "name", "android.intent.category.BROWSABLE")),
                new XElement("data",
                    new XAttribute(android + "scheme", "astrodx-import"),
                    new XAttribute(android + "host", "majdata"),
                    new XAttribute(android + "pathPrefix", "/"))));
            manifest.Save(manifestPath);
        }
    }
}
#endif
