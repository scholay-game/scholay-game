using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace ScholayGame.EditorTools
{
    /// What the game asks of Android: to have the system install an apk (it updates itself, Runtime/Update), and the motor (Runtime/Feel/Haptics;
    /// an ordinary permission, no window asks the player).
    class AndroidInstallPermission : IPostGenerateGradleAndroidProject
    {
        const string Ns = "http://schemas.android.com/apk/res/android", Prefix = "android.permission.";
        static readonly string[] Needed = { "REQUEST_INSTALL_PACKAGES", "VIBRATE" };
        public int callbackOrder => 10;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string file = Path.Combine(path, "src/main/AndroidManifest.xml");
            var xml = new XmlDocument(); xml.Load(file);
            var have = new System.Collections.Generic.HashSet<string>();
            foreach (XmlElement e in xml.DocumentElement.GetElementsByTagName("uses-permission")) have.Add(e.GetAttribute("name", Ns));
            foreach (string name in Needed)
            {
                if (!have.Add(Prefix + name)) continue;
                var add = xml.CreateElement("uses-permission"); add.SetAttribute("name", Ns, Prefix + name);
                xml.DocumentElement.AppendChild(add);
            }
            xml.Save(file);
        }
    }
}
