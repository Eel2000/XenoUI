using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace XenoUI.BuildTasks
{
    /// <summary>Build-only XML generation; never loaded by an application.</summary>
    public sealed class GeneratePlatformManifest : Task
    {
        [Required] public string Platform { get; set; }
        [Required] public string SourceManifest { get; set; }
        [Required] public string OutputManifest { get; set; }
        public string AppId { get; set; }
        public string AppName { get; set; }
        public ITaskItem[] Permissions { get; set; }
        /// <summary>Semicolon-separated UIBackgroundModes values (iOS only), for example <c>audio</c>.</summary>
        public string BackgroundModes { get; set; }
        [Output] public string ManifestPath { get; set; }

        public override bool Execute()
        {
            try
            {
                ManifestPath = Path.GetFullPath(OutputManifest);
                if (string.Equals(Path.GetFullPath(SourceManifest), ManifestPath, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The generated manifest must not overwrite its source.");
                var document = XDocument.Load(SourceManifest);
                if (Platform == "android")
                {
                    var manifest = document.Root;
                    if (manifest == null || manifest.Name.LocalName != "manifest") throw new InvalidDataException("Invalid Android manifest.");
                    XNamespace android = "http://schemas.android.com/apk/res/android";
                    foreach (var permission in Permissions ?? Array.Empty<ITaskItem>())
                    {
                        string name = permission.ItemSpec;
                        if (!name.Contains(".")) name = "android.permission." + name.ToUpperInvariant();
                        if (!manifest.Elements("uses-permission").Any(x => (string)x.Attribute(android + "name") == name))
                            manifest.Add(new XElement("uses-permission", new XAttribute(android + "name", name)));
                    }
                }
                else if (Platform == "ios")
                {
                    var dictionary = document.Root?.Element("dict") ?? throw new InvalidDataException("Invalid Info.plist.");
                    SetPlistString(dictionary, "CFBundleIdentifier", AppId);
                    SetPlistString(dictionary, "CFBundleName", AppName);
                    foreach (var permission in Permissions ?? Array.Empty<ITaskItem>())
                    {
                        string key = permission.GetMetadata("IosKey"), reason = permission.GetMetadata("Reason");
                        if (string.IsNullOrEmpty(key)) continue; // Android-only permission.
                        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidDataException("An iOS permission requires a non-empty Reason.");
                        SetPlistString(dictionary, key, reason);
                    }
                    AddBackgroundModes(dictionary);
                }
                else throw new InvalidOperationException("Unsupported manifest platform: " + Platform);
                Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath));
                string content = document.ToString();
                if (!File.Exists(ManifestPath) || File.ReadAllText(ManifestPath) != content) File.WriteAllText(ManifestPath, content);
                return true;
            }
            catch (Exception error) { Log.LogErrorFromException(error, true); return false; }
        }

        private void AddBackgroundModes(XElement dictionary)
        {
            var modes = (BackgroundModes ?? string.Empty)
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(mode => mode.Trim()).Where(mode => mode.Length > 0).Distinct().ToList();
            if (modes.Count == 0) return;
            var key = dictionary.Elements("key").FirstOrDefault(x => x.Value == "UIBackgroundModes");
            XElement array;
            if (key == null)
            {
                array = new XElement("array");
                dictionary.Add(new XElement("key", "UIBackgroundModes"), array);
            }
            else array = key.ElementsAfterSelf().FirstOrDefault(x => x.Name.LocalName == "array")
                ?? throw new InvalidDataException("UIBackgroundModes must be an array.");
            foreach (var mode in modes)
                if (!array.Elements("string").Any(x => x.Value == mode))
                    array.Add(new XElement("string", mode));
        }

        private static void SetPlistString(XElement dictionary, string key, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            var existing = dictionary.Elements("key").FirstOrDefault(x => x.Value == key);
            if (existing == null) dictionary.Add(new XElement("key", key), new XElement("string", value));
            else
            {
                var next = existing.ElementsAfterSelf().FirstOrDefault();
                if (next == null) throw new InvalidDataException("Missing plist value for " + key);
                next.ReplaceWith(new XElement("string", value));
            }
        }
    }
}
