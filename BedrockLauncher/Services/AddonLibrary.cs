using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BedrockLauncher.Models;
using Windows.Data.Json;
using Windows.Storage;
using Windows.UI.Xaml.Media.Imaging;

namespace BedrockLauncher.Services
{
    public sealed class AddonLibrary
    {
        public const string LibraryFolderName = "Library";
        public const string ImportFolderName = "Import";

        public async Task<StorageFolder> GetLibraryFolderAsync()
        {
            return await ApplicationData.Current.LocalFolder.CreateFolderAsync(
                LibraryFolderName, CreationCollisionOption.OpenIfExists);
        }

        public async Task<StorageFolder> GetImportFolderAsync()
        {
            return await ApplicationData.Current.LocalFolder.CreateFolderAsync(
                ImportFolderName, CreationCollisionOption.OpenIfExists);
        }

        public async Task<List<AddonItem>> LoadAsync()
        {
            var items = new List<AddonItem>();
            var library = await GetLibraryFolderAsync();
            var folders = await library.GetFoldersAsync();
            foreach (var folder in folders)
            {
                var item = await LoadItemAsync(folder);
                if (item != null)
                {
                    items.Add(item);
                }
            }

            items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return items;
        }

        public async Task<AddonItem> ImportAsync(StorageFile source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }
            if (!PackReader.IsSupportedExtension(source.FileType) &&
                !PackReader.IsSupportedExtension(Path.GetExtension(source.Name)))
            {
                throw new InvalidOperationException("That file type is not a Minecraft add-on, pack, world, or template.");
            }

            var info = await PackReader.ReadAsync(source);
            var library = await GetLibraryFolderAsync();
            var id = Guid.NewGuid().ToString("N");
            var folder = await library.CreateFolderAsync(id, CreationCollisionOption.FailIfExists);

            var extension = source.FileType;
            if (string.IsNullOrEmpty(extension))
            {
                extension = Path.GetExtension(source.Name);
            }
            if (string.IsNullOrEmpty(extension))
            {
                extension = ".mcpack";
            }

            var storedName = "package" + extension.ToLowerInvariant();
            var stored = await source.CopyAsync(folder, storedName, NameCollisionOption.ReplaceExisting);

            string iconPath = null;
            if (info.IconBytes != null && info.IconBytes.Length > 0)
            {
                await PackReader.WriteBytesAsync(folder, "icon.png", info.IconBytes);
                iconPath = Path.Combine(folder.Path, "icon.png");
            }

            var item = new AddonItem
            {
                Id = id,
                Name = info.Name,
                Version = info.Version,
                TypeLabel = info.TypeLabel,
                FileName = source.Name,
                FileExtension = extension.ToLowerInvariant(),
                Description = info.Description,
                FolderPath = folder.Path,
                PackFilePath = stored.Path,
                IconPath = iconPath
            };

            await SaveMetaAsync(folder, item);
            await LoadIconAsync(item);
            return item;
        }

        public async Task RemoveAsync(AddonItem item)
        {
            if (item == null)
            {
                return;
            }
            var library = await GetLibraryFolderAsync();
            var folder = await library.GetFolderAsync(item.Id);
            await folder.DeleteAsync(StorageDeleteOption.PermanentDelete);
        }

        public async Task<StorageFile> GetPackFileAsync(AddonItem item)
        {
            return await StorageFile.GetFileFromPathAsync(item.PackFilePath);
        }

        public async Task LoadIconAsync(AddonItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.IconPath))
            {
                return;
            }

            try
            {
                var file = await StorageFile.GetFileFromPathAsync(item.IconPath);
                using (var stream = await file.OpenReadAsync())
                {
                    var image = new BitmapImage();
                    await image.SetSourceAsync(stream);
                    item.Icon = image;
                }
            }
            catch (Exception)
            {
            }
        }

        private async Task<AddonItem> LoadItemAsync(StorageFolder folder)
        {
            try
            {
                var metaFile = await folder.GetFileAsync("meta.json");
                var json = JsonObject.Parse(await FileIO.ReadTextAsync(metaFile));
                var item = new AddonItem
                {
                    Id = json.GetNamedString("id", folder.Name),
                    Name = json.GetNamedString("name", folder.Name),
                    Version = json.GetNamedString("version", "unknown"),
                    TypeLabel = json.GetNamedString("type", "Pack"),
                    FileName = json.GetNamedString("fileName", ""),
                    FileExtension = json.GetNamedString("extension", ""),
                    Description = json.GetNamedString("description", ""),
                    FolderPath = folder.Path,
                    PackFilePath = json.GetNamedString("packFilePath", ""),
                    IconPath = json.GetNamedString("iconPath", "")
                };

                if (string.IsNullOrEmpty(item.PackFilePath))
                {
                    var files = await folder.GetFilesAsync();
                    foreach (var file in files)
                    {
                        if (PackReader.IsSupportedExtension(file.FileType))
                        {
                            item.PackFilePath = file.Path;
                            item.FileExtension = file.FileType;
                            break;
                        }
                    }
                }

                await LoadIconAsync(item);
                return item;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static async Task SaveMetaAsync(StorageFolder folder, AddonItem item)
        {
            var json = new JsonObject
            {
                ["id"] = JsonValue.CreateStringValue(item.Id ?? ""),
                ["name"] = JsonValue.CreateStringValue(item.Name ?? ""),
                ["version"] = JsonValue.CreateStringValue(item.Version ?? ""),
                ["type"] = JsonValue.CreateStringValue(item.TypeLabel ?? ""),
                ["fileName"] = JsonValue.CreateStringValue(item.FileName ?? ""),
                ["extension"] = JsonValue.CreateStringValue(item.FileExtension ?? ""),
                ["description"] = JsonValue.CreateStringValue(item.Description ?? ""),
                ["packFilePath"] = JsonValue.CreateStringValue(item.PackFilePath ?? ""),
                ["iconPath"] = JsonValue.CreateStringValue(item.IconPath ?? "")
            };
            var file = await folder.CreateFileAsync("meta.json", CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteTextAsync(file, json.Stringify());
        }
    }
}
