using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Data.Json;
using Windows.Storage;
using Windows.Storage.Streams;

namespace BedrockLauncher.Services
{
    public sealed class PackInfo
    {
        public string Name { get; set; }
        public string Version { get; set; }
        public string TypeLabel { get; set; }
        public string Description { get; set; }
        public byte[] IconBytes { get; set; }
    }

    public static class PackReader
    {
        public static async Task<PackInfo> ReadAsync(StorageFile file)
        {
            var info = new PackInfo
            {
                Name = Path.GetFileNameWithoutExtension(file.Name),
                Version = "unknown",
                TypeLabel = GuessTypeFromExtension(file.FileType),
                Description = ""
            };

            try
            {
                using (var ras = await file.OpenReadAsync())
                using (var stream = ras.AsStreamForRead())
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, false))
                {
                    ReadFromArchive(zip, file.FileType, info);
                }
            }
            catch (Exception)
            {
                info.Description = "The file could not be read as a Minecraft package. It is still stored in this launcher.";
            }

            if (string.IsNullOrWhiteSpace(info.Name))
            {
                info.Name = Path.GetFileNameWithoutExtension(file.Name);
            }

            return info;
        }

        private static void ReadFromArchive(ZipArchive zip, string extension, PackInfo info)
        {
            var ext = (extension ?? "").ToLowerInvariant();
            if (ext == ".mcworld")
            {
                ReadWorld(zip, info);
                return;
            }

            var manifests = FindManifests(zip);
            if (manifests.Count == 0)
            {
                var nested = zip.Entries.Where(e => IsPackExtension(e.Name)).ToList();
                if (nested.Count > 0)
                {
                    ReadNestedPacks(nested, info, ext);
                    return;
                }

                if (ext == ".mctemplate")
                {
                    ReadWorld(zip, info);
                    info.TypeLabel = "World template";
                }
                return;
            }

            var types = new List<string>();
            PackInfo first = null;
            foreach (var manifest in manifests)
            {
                var parsed = ParseManifest(zip, manifest);
                if (parsed == null)
                {
                    continue;
                }
                if (first == null)
                {
                    first = parsed;
                }
                if (!types.Contains(parsed.TypeLabel))
                {
                    types.Add(parsed.TypeLabel);
                }
            }

            if (first != null)
            {
                info.Name = first.Name;
                info.Version = first.Version;
                info.Description = first.Description;
                info.IconBytes = first.IconBytes;
                info.TypeLabel = types.Count > 1 ? "Add-on (" + string.Join(" + ", types) + ")" : first.TypeLabel;
            }

            if (ext == ".mcaddon" && types.Count > 1)
            {
                info.TypeLabel = "Add-on (" + string.Join(" + ", types) + ")";
            }
            else if (ext == ".mctemplate")
            {
                info.TypeLabel = "World template";
            }
        }

        private static void ReadNestedPacks(List<ZipArchiveEntry> nested, PackInfo info, string ext)
        {
            var types = new List<string>();
            PackInfo first = null;
            foreach (var entry in nested)
            {
                try
                {
                    using (var entryStream = entry.Open())
                    using (var copy = new MemoryStream())
                    {
                        entryStream.CopyTo(copy);
                        copy.Position = 0;
                        using (var inner = new ZipArchive(copy, ZipArchiveMode.Read, true))
                        {
                            foreach (var manifest in FindManifests(inner))
                            {
                                var parsed = ParseManifest(inner, manifest);
                                if (parsed == null)
                                {
                                    continue;
                                }
                                if (first == null)
                                {
                                    first = parsed;
                                }
                                if (!types.Contains(parsed.TypeLabel))
                                {
                                    types.Add(parsed.TypeLabel);
                                }
                            }
                        }
                    }
                }
                catch (Exception)
                {
                }
            }

            if (first != null)
            {
                info.Name = first.Name;
                info.Version = first.Version;
                info.Description = first.Description;
                info.IconBytes = first.IconBytes;
            }

            if (types.Count > 1 || ext == ".mcaddon")
            {
                info.TypeLabel = types.Count > 0
                    ? "Add-on (" + string.Join(" + ", types) + ")"
                    : "Add-on";
            }
            else if (types.Count == 1)
            {
                info.TypeLabel = types[0];
            }
        }

        private static void ReadWorld(ZipArchive zip, PackInfo info)
        {
            info.TypeLabel = "World";
            var levelName = FindEntry(zip, "levelname.txt");
            if (levelName != null)
            {
                info.Name = ReadEntryText(levelName).Trim();
            }

            var icon = FindEntry(zip, "world_icon.jpeg")
                       ?? FindEntry(zip, "world_icon.jpg")
                       ?? FindEntry(zip, "world_icon.png");
            if (icon != null)
            {
                info.IconBytes = ReadEntryBytes(icon);
            }

            var manifests = FindManifests(zip);
            if (manifests.Count > 0)
            {
                var parsed = ParseManifest(zip, manifests[0]);
                if (parsed != null)
                {
                    if (string.IsNullOrWhiteSpace(info.Name) || info.Name == "world")
                    {
                        info.Name = parsed.Name;
                    }
                    info.Version = parsed.Version;
                    info.Description = parsed.Description;
                    if (info.IconBytes == null)
                    {
                        info.IconBytes = parsed.IconBytes;
                    }
                    if (parsed.TypeLabel == "World template")
                    {
                        info.TypeLabel = "World template";
                    }
                }
            }
        }

        private static List<ZipArchiveEntry> FindManifests(ZipArchive zip)
        {
            return zip.Entries
                .Where(e => e.Name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)
                            && !e.FullName.EndsWith("/"))
                .OrderBy(e => e.FullName.Count(c => c == '/' || c == '\\'))
                .ToList();
        }

        private static PackInfo ParseManifest(ZipArchive zip, ZipArchiveEntry manifestEntry)
        {
            try
            {
                var jsonText = StripJsonComments(ReadEntryText(manifestEntry));
                var root = JsonObject.Parse(jsonText);
                var header = root.GetNamedObject("header", null);
                if (header == null)
                {
                    return null;
                }

                var folder = GetFolder(manifestEntry.FullName);
                var name = ResolveText(zip, folder, header.GetNamedString("name", ""));
                var description = ResolveText(zip, folder, header.GetNamedString("description", ""));
                var version = FormatVersion(header.GetNamedValue("version"));
                var typeLabel = ReadModuleType(root);

                byte[] iconBytes = null;
                var icon = FindRelative(zip, folder, "pack_icon.png")
                           ?? FindRelative(zip, folder, "pack_icon.jpg");
                if (icon != null)
                {
                    iconBytes = ReadEntryBytes(icon);
                }

                return new PackInfo
                {
                    Name = name,
                    Version = version,
                    TypeLabel = typeLabel,
                    Description = description,
                    IconBytes = iconBytes
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string ReadModuleType(JsonObject root)
        {
            var modules = root.GetNamedArray("modules", null);
            if (modules == null || modules.Count == 0)
            {
                return "Pack";
            }

            var labels = new List<string>();
            foreach (var item in modules)
            {
                if (item.ValueType != JsonValueType.Object)
                {
                    continue;
                }
                var type = item.GetObject().GetNamedString("type", "").ToLowerInvariant();
                string label;
                switch (type)
                {
                    case "resources":
                        label = "Resource";
                        break;
                    case "data":
                    case "client_data":
                    case "javascript":
                        label = "Behavior";
                        break;
                    case "world_template":
                        label = "World template";
                        break;
                    case "skin_pack":
                        label = "Skin pack";
                        break;
                    default:
                        label = string.IsNullOrEmpty(type) ? "Pack" : type;
                        break;
                }
                if (!labels.Contains(label))
                {
                    labels.Add(label);
                }
            }

            return labels.Count == 0 ? "Pack" : string.Join(" + ", labels);
        }

        private static string FormatVersion(IJsonValue value)
        {
            if (value == null)
            {
                return "unknown";
            }
            if (value.ValueType == JsonValueType.String)
            {
                return value.GetString();
            }
            if (value.ValueType == JsonValueType.Array)
            {
                var parts = new List<string>();
                foreach (var part in value.GetArray())
                {
                    if (part.ValueType == JsonValueType.Number)
                    {
                        parts.Add(((int)part.GetNumber()).ToString());
                    }
                    else if (part.ValueType == JsonValueType.String)
                    {
                        parts.Add(part.GetString());
                    }
                }
                return parts.Count == 0 ? "unknown" : string.Join(".", parts);
            }
            if (value.ValueType == JsonValueType.Number)
            {
                return value.GetNumber().ToString();
            }
            return "unknown";
        }

        private static string ResolveText(ZipArchive zip, string folder, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return value ?? "";
            }

            if (value.IndexOf('.') < 0 && value.IndexOf(' ') >= 0)
            {
                return value;
            }

            var lang = FindRelative(zip, folder, "texts/en_US.lang")
                       ?? FindRelative(zip, "", "texts/en_US.lang");
            if (lang == null)
            {
                return value;
            }

            var text = ReadEntryText(lang);
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.StartsWith("#") || line.IndexOf('=') < 0)
                    {
                        continue;
                    }
                    var idx = line.IndexOf('=');
                    var key = line.Substring(0, idx).Trim();
                    if (string.Equals(key, value, StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring(idx + 1).Trim();
                    }
                }
            }

            return value;
        }

        private static ZipArchiveEntry FindRelative(ZipArchive zip, string folder, string relative)
        {
            var prefix = string.IsNullOrEmpty(folder) ? "" : folder.TrimEnd('/', '\\') + "/";
            var target = (prefix + relative).Replace('\\', '/');
            return zip.Entries.FirstOrDefault(e =>
                e.FullName.Replace('\\', '/').Equals(target, StringComparison.OrdinalIgnoreCase));
        }

        private static ZipArchiveEntry FindEntry(ZipArchive zip, string fileName)
        {
            return zip.Entries.FirstOrDefault(e => e.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
        }

        private static string GetFolder(string fullName)
        {
            var normalized = fullName.Replace('\\', '/');
            var idx = normalized.LastIndexOf('/');
            return idx < 0 ? "" : normalized.Substring(0, idx);
        }

        private static string ReadEntryText(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        private static byte[] ReadEntryBytes(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                return copy.ToArray();
            }
        }

        private static string StripJsonComments(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return "{}";
            }
            var noBlock = Regex.Replace(json, @"/\*.*?\*/", "", RegexOptions.Singleline);
            var noLine = Regex.Replace(noBlock, @"^\s*//.*$", "", RegexOptions.Multiline);
            return noLine;
        }

        private static bool IsPackExtension(string name)
        {
            var ext = Path.GetExtension(name ?? "").ToLowerInvariant();
            return ext == ".mcpack" || ext == ".mcaddon" || ext == ".mctemplate" || ext == ".zip";
        }

        public static string GuessTypeFromExtension(string extension)
        {
            switch ((extension ?? "").ToLowerInvariant())
            {
                case ".mcworld":
                    return "World";
                case ".mctemplate":
                    return "World template";
                case ".mcaddon":
                    return "Add-on";
                case ".mcpack":
                    return "Pack";
                default:
                    return "Pack";
            }
        }

        public static bool IsSupportedExtension(string extension)
        {
            var ext = (extension ?? "").ToLowerInvariant();
            return ext == ".mcpack" || ext == ".mcaddon" || ext == ".mcworld" || ext == ".mctemplate" || ext == ".zip";
        }

        public static async Task WriteBytesAsync(StorageFolder folder, string fileName, byte[] bytes)
        {
            var file = await folder.CreateFileAsync(fileName, CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteBytesAsync(file, bytes);
        }

        public static async Task<IRandomAccessStream> ToStreamAsync(byte[] bytes)
        {
            var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            return stream;
        }
    }
}
