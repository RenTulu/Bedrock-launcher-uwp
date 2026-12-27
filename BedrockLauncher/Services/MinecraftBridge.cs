using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System;

namespace BedrockLauncher.Services
{
    public sealed class MinecraftStatus
    {
        public bool Installed { get; set; }
        public string PackageFamilyName { get; set; }
        public string Detail { get; set; }
    }

    public sealed class LaunchResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }

    public static class MinecraftBridge
    {
        // Xbox retail / Dev Mode Minecraft is a different package from Windows Bedrock.
        // Windows family names are included so the same package can be smoke-tested on a PC.
        private static readonly string[] PackageFamilies =
        {
            "Microsoft.MinecraftUWPConsole_8wekyb3d8bbwe",
            "Microsoft.MinecraftUWPBeta_8wekyb3d8bbwe",
            "Microsoft.MinecraftBeta_8wekyb3d8bbwe",
            "Microsoft.MinecraftUWP_8wekyb3d8bbwe",
            "Microsoft.MinecraftWindowsBeta_8wekyb3d8bbwe"
        };

        private static readonly Uri MinecraftUri = new Uri("minecraft://");

        public static async Task<MinecraftStatus> ProbeAsync()
        {
            foreach (var family in PackageFamilies)
            {
                try
                {
                    var status = await Launcher.QueryUriSupportAsync(
                        MinecraftUri, LaunchQuerySupportType.Uri, family);

                    if (status == LaunchQuerySupportStatus.Available)
                    {
                        return new MinecraftStatus
                        {
                            Installed = true,
                            PackageFamilyName = family,
                            Detail = "Minecraft is installed (" + family + ")."
                        };
                    }

                    if (status == LaunchQuerySupportStatus.NotSupported)
                    {
                        // The package is present, but this build may not advertise minecraft://.
                        return new MinecraftStatus
                        {
                            Installed = true,
                            PackageFamilyName = family,
                            Detail = "Minecraft is installed, but this build did not report the minecraft:// protocol."
                        };
                    }
                }
                catch (Exception)
                {
                }
            }

            try
            {
                var any = await Launcher.QueryUriSupportAsync(MinecraftUri, LaunchQuerySupportType.Uri);
                if (any == LaunchQuerySupportStatus.Available)
                {
                    return new MinecraftStatus
                    {
                        Installed = true,
                        PackageFamilyName = null,
                        Detail = "A handler for minecraft:// is installed."
                    };
                }
            }
            catch (Exception)
            {
            }

            return new MinecraftStatus
            {
                Installed = false,
                PackageFamilyName = null,
                Detail = "Minecraft isn't installed. Install Minecraft from the Microsoft Store, then try again."
            };
        }

        public static async Task<LaunchResult> LaunchMinecraftAsync()
        {
            var probe = await ProbeAsync();
            if (!probe.Installed)
            {
                return new LaunchResult { Success = false, Message = probe.Detail };
            }

            var families = new List<string>();
            if (!string.IsNullOrEmpty(probe.PackageFamilyName))
            {
                families.Add(probe.PackageFamilyName);
            }
            foreach (var family in PackageFamilies)
            {
                if (!families.Contains(family))
                {
                    families.Add(family);
                }
            }

            foreach (var family in families)
            {
                try
                {
                    var options = new LauncherOptions
                    {
                        TargetApplicationPackageFamilyName = family
                    };
                    if (await Launcher.LaunchUriAsync(MinecraftUri, options))
                    {
                        return new LaunchResult
                        {
                            Success = true,
                            Message = "Launching Minecraft."
                        };
                    }
                }
                catch (Exception)
                {
                }
            }

            try
            {
                if (await Launcher.LaunchUriAsync(MinecraftUri))
                {
                    return new LaunchResult { Success = true, Message = "Launching Minecraft." };
                }
            }
            catch (Exception)
            {
            }

            return new LaunchResult
            {
                Success = false,
                Message = "Minecraft isn't installed, or this Xbox build refused the minecraft:// launch. Install Minecraft from the Store and try again."
            };
        }

        public static async Task<LaunchResult> SendFileAsync(StorageFile file)
        {
            var probe = await ProbeAsync();
            if (!probe.Installed)
            {
                return new LaunchResult { Success = false, Message = probe.Detail };
            }

            var families = new List<string>();
            if (!string.IsNullOrEmpty(probe.PackageFamilyName))
            {
                families.Add(probe.PackageFamilyName);
            }
            foreach (var family in PackageFamilies)
            {
                if (!families.Contains(family))
                {
                    families.Add(family);
                }
            }

            foreach (var family in families)
            {
                try
                {
                    var options = new LauncherOptions
                    {
                        TargetApplicationPackageFamilyName = family
                    };
                    if (await Launcher.LaunchFileAsync(file, options))
                    {
                        return new LaunchResult
                        {
                            Success = true,
                            Message = "Sent " + file.Name + " to Minecraft. If Minecraft opens, confirm the import there. This launcher cannot see Minecraft's own pack folders."
                        };
                    }
                }
                catch (Exception)
                {
                }
            }

            try
            {
                if (await Launcher.LaunchFileAsync(file))
                {
                    return new LaunchResult
                    {
                        Success = true,
                        Message = "Handed " + file.Name + " to the default app for that file type. Confirm the import in Minecraft."
                    };
                }
            }
            catch (Exception)
            {
            }

            return new LaunchResult
            {
                Success = false,
                Message = "Minecraft did not accept the file launch. Xbox Minecraft often does not register .mcpack / .mcaddon / .mcworld handlers the way Windows does. The file is still in this launcher's library. This app cannot write into Minecraft's storage folder."
            };
        }
    }
}
