using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace ScholayGame.EditorTools
{
    // Unity creates and ad-hoc signs a generated Info.plist. Set the LAN purpose before the final
    // signature, using the Mac module's bundle signer so builds from Windows are handled too.
    sealed class LanMacBundle : IPostprocessBuildWithReport
    {
        public int callbackOrder => 10;

        public void OnPostprocessBuild(BuildReport report)
        {
            string bundle = report.summary.outputPath;
            if (report.summary.platform != BuildTarget.StandaloneOSX ||
                !bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) return;

            string plist = Path.Combine(bundle, "Contents", "Info.plist");
            var document = XDocument.Load(plist);
            var dict = document.Root?.Element("dict");
            if (dict == null) throw new BuildFailedException("Invalid macOS application Info.plist: " + plist);
            const string key = "NSLocalNetworkUsageDescription";
            const string reason = "发现同一 Wi-Fi 或以太网上的队友，创建或加入 Scholay Game 合作房间。";
            var entry = dict.Elements("key").SingleOrDefault(e => e.Value == key);
            if (entry == null)
            {
                dict.Add(new XElement("key", key), new XElement("string", reason));
            }
            else
            {
                var value = entry.ElementsAfterSelf().FirstOrDefault();
                if (value == null || value.Name != "string")
                    throw new BuildFailedException("Invalid macOS local network usage description.");
                value.Value = reason;
            }

            // XDocument writes an empty internal subset as "[]" after the DOCTYPE, which macOS cannot read: the plist
            // then fails to load and the bundle signature is never written.
            if (document.DocumentType != null) document.DocumentType.InternalSubset = null;
            // The standalone module parses UTF8.GetString(bytes) with LoadXml. It does not strip
            // the UTF-8 preamble, so a BOM adds an invalid character in front of the declaration.
            using (var writer = XmlWriter.Create(plist,new XmlWriterSettings { Encoding=new UTF8Encoding(false), Indent=true }))
                document.Save(writer);
            try
            {
                // Windows-only and base Linux editors do not install this optional Unity assembly.
                var signer = Type.GetType("UnityEditor.OSXStandalone.MacOSCodeSigning, UnityEditor.OSXStandalone.Extensions", true);
                var sign = signer.GetMethod("CodeSignAppBundle", new[] { typeof(string) });
                if (sign == null) throw new MissingMethodException(signer.FullName, "CodeSignAppBundle");
                sign.Invoke(null, new object[] { bundle });
            }
            catch (Exception e) { throw new BuildFailedException("Unable to finalize macOS bundle signature: " + e.GetBaseException().Message); }
        }
    }
}
