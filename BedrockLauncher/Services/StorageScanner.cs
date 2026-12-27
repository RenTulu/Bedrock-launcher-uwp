using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BedrockLauncher.Models;
using Windows.Storage;
using Windows.Storage.AccessCache;
using Windows.Storage.Search;

namespace BedrockLauncher.Services
{
    public static class StorageScanner
    {
        private const int MaxDepth = 4;
        private const int MaxFiles = 200;

        public static async Task<List<FoundFile>> ScanAsync()
        {
            var results = new List<FoundFile>();
            var local = ApplicationData.Current.LocalFolder;

            await ScanFolderAsync(local, "App folder", 0, results);

            try
            {
                var import = await local.CreateFolderAsync(AddonLibrary.ImportFolderName, CreationCollisionOption.OpenIfExists);
                await ScanFolderAsync(import, "App Import folder", 0, results);
            }
            catch (Exception)
            {
            }

            try
            {
                var devices = KnownFolders.RemovableDevices;
                var drives = await devices.GetFoldersAsync();
                foreach (var drive in drives)
                {
                    await ScanFolderAsync(drive, "USB: " + drive.DisplayName, 0, results);
                }
            }
            catch (Exception)
            {
                // Xbox may deny removable storage even in Dev Mode. The UI reports an empty USB list.
            }

            return Deduplicate(results);
        }

        public static async Task<StorageFile> ResolveAsync(FoundFile found)
        {
            if (found == null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(found.Token) &&
                StorageApplicationPermissions.FutureAccessList.ContainsItem(found.Token))
            {
                return await StorageApplicationPermissions.FutureAccessList.GetFileAsync(found.Token);
            }

            return await StorageFile.GetFileFromPathAsync(found.Path);
        }

        public static string Remember(StorageFile file)
        {
            try
            {
                return StorageApplicationPermissions.FutureAccessList.Add(file);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static async Task ScanFolderAsync(StorageFolder folder, string source, int depth, List<FoundFile> results)
        {
            if (folder == null || depth > MaxDepth || results.Count >= MaxFiles)
            {
                return;
            }

            IReadOnlyList<StorageFile> files;
            try
            {
                files = await folder.GetFilesAsync();
            }
            catch (Exception)
            {
                return;
            }

            foreach (var file in files)
            {
                if (results.Count >= MaxFiles)
                {
                    return;
                }
                if (!PackReader.IsSupportedExtension(file.FileType) &&
                    !PackReader.IsSupportedExtension(Path.GetExtension(file.Name)))
                {
                    continue;
                }

                results.Add(new FoundFile
                {
                    Name = file.Name,
                    Path = file.Path,
                    Source = source,
                    Token = Remember(file)
                });
            }

            if (depth == MaxDepth)
            {
                return;
            }

            IReadOnlyList<StorageFolder> children;
            try
            {
                children = await folder.GetFoldersAsync();
            }
            catch (Exception)
            {
                return;
            }

            foreach (var child in children)
            {
                if (IsSkippedFolder(child.Name))
                {
                    continue;
                }
                await ScanFolderAsync(child, source, depth + 1, results);
            }
        }

        private static bool IsSkippedFolder(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return true;
            }
            var n = name.ToLowerInvariant();
            return n == "library" ||
                   n == "system volume information" ||
                   n == "$recycle.bin" ||
                   n.StartsWith(".");
        }

        private static List<FoundFile> Deduplicate(List<FoundFile> results)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = new List<FoundFile>();
            foreach (var item in results)
            {
                var key = string.IsNullOrEmpty(item.Path) ? item.Name : item.Path;
                if (seen.Add(key))
                {
                    unique.Add(item);
                }
            }
            unique.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return unique;
        }
    }
}
