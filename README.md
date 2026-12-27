# Bedrock Launcher

Unofficial Minecraft Bedrock launcher and add-on manager for **Xbox Dev Mode**. It is a UWP app you sideload through Device Portal.

This project is not affiliated with Mojang, Microsoft, or Minecraft.

## Features

- Home screen with a large **Launch Minecraft** button.
- Launch uses the `minecraft://` protocol, targeted at the installed Minecraft package when the console reports one.
- If Minecraft is not installed, the app says so instead of failing silently.
- Add-on manager for `.mcpack`, `.mcaddon`, `.mcworld`, and `.mctemplate` files.
- Import from storage this app can reach: a USB drive, this app's own folder, files opened with the app, or a download from an `http`/`https` URL.
- Imported packs show name, icon, version, and type (behavior, resource, add-on, world, or world template) read from `manifest.json` or world files.
- Remove a pack from this launcher's library.
- **Send to Minecraft** hands the file to Minecraft with a file launch so Minecraft can import it.
- Fully usable with a controller (D-pad and A/B, with a visible focus ring) and a keyboard (arrow keys, Enter, Escape as back).
- Dark theme with Minecraft-style green accents.

## Controls

| Input | Action |
|---|---|
| D-pad / left stick / arrow keys | Move focus |
| **A** / Enter | Select |
| **B** / Escape | Back, or close a message |
| On-screen keyboard | Appears when the URL box is focused |

## Install through Device Portal

You need an Xbox with **Developer Mode** and a browser on the same network.

1. Download the CI artifact `BedrockLauncher-xbox` (or `BedrockLauncher-Xbox.zip` from a GitHub Release) and unzip it if needed.
2. Inside the build output you will find the main package (`.msix`) and a `Dependencies` folder with an `x64` folder of `.appx` files.
3. Open the Xbox **Device Portal** and go to the **Add** / install app section.
4. Choose the `.msix`, then add **every** `.appx` file from `Dependencies\x64`. Do not skip any.
5. If Device Portal asks for a certificate, install `BedrockLauncher.cer`.
6. Start the install, wait for it to finish, and open **Bedrock Launcher**.

Each CI build uses version `1.0.<build>.0`, so a newer package installs as an update. If the install is refused, uninstall the old app first. Uninstalling also clears this launcher's imported library.

## Getting packs onto the Xbox

The app can only read storage the UWP sandbox allows:

1. **This app's folder.** In Device Portal, open the file explorer for `BedrockLauncherXbox` and copy packs into `LocalState` or `LocalState\Import`. Then use **Import → Scan USB and app folder**.
2. **USB drive.** Plug in a drive that contains the pack files and scan. Xbox may still deny USB access; if the scan finds nothing, use Device Portal or a URL.
3. **File picker.** **Browse files** tries the system file picker. Folder pickers are not supported on Xbox, and the file picker can fail on some consoles.
4. **URL.** Paste a direct download link and choose **Download**.

After a pack is in the library, select it and choose **Send to Minecraft**.

## Known limits

These are platform limits, not missing buttons.

- **This app cannot read or write Minecraft's data folder.** Xbox Minecraft stores worlds and packs under its own package, `Microsoft.MinecraftUWPConsole_8wekyb3d8bbwe\LocalState\games\com.mojang`. A sideloaded UWP app runs in a separate AppContainer. `broadFileSystemAccess` is not supported on Xbox, so this launcher cannot list, install, or delete packs inside Minecraft.
- **The supported install route is handing the file to Minecraft.** **Send to Minecraft** calls `LaunchFileAsync` and asks Minecraft to open the `.mcpack` / `.mcaddon` / `.mcworld` / `.mctemplate` file. Success means Minecraft was launched with the file, not that the import finished. Confirm the import in Minecraft.
- **Xbox Minecraft often does not accept file imports the way Windows does.** Retail and many console builds do not register `.mcpack` and related file types with the OS. If the file launch fails, the app reports that. The pack stays in this launcher's library. This app does not copy files into Minecraft's folder and does not pretend the pack is installed.
- **`minecraft://?import=<path>` is not used.** Minecraft would have to read a filesystem path, and it cannot read this app's sandbox path.
- **Remove only deletes the copy in this launcher.** Packs already imported into Minecraft have to be removed in Minecraft, if that option is available on your build.
- **The library is not Minecraft's library.** The list shows packs imported into this app, with metadata read from the package. It does not show packs that are already inside Minecraft.
- **USB and file picker access can fail.** Folder picker scenarios are unsupported on Xbox. Removable storage needs the removable-storage capability and can still be blocked. Device Portal copy into `LocalState` is the most reliable sideload path.
- **Launching Minecraft depends on the installed package.** The app looks for Xbox Minecraft (`Microsoft.MinecraftUWPConsole`), Xbox preview packages, and Windows Minecraft packages. If none of those can be launched, it shows that Minecraft isn't installed.

## Build

GitHub Actions builds on `windows-2022` for every push and pull request, signs a sideloadable x64 `.msix`, and uploads `BedrockLauncher-xbox` with the package, `Dependencies\x64`, and `BedrockLauncher.cer`.

Local packaging needs Visual Studio with the UWP workload, then the same MSBuild sideload flags used in `.github/workflows/build.yml`.
