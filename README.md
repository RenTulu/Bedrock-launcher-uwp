# Bedrock Launcher

Unofficial Minecraft Bedrock launcher and add-on manager for **Xbox Dev Mode**. It is a UWP app you sideload through Device Portal.

This project is not affiliated with Mojang, Microsoft, or Minecraft. It does not bundle or redistribute Minecraft game files.

## Features

- First-run Microsoft sign-in with a device code, `microsoft.com/link`, and a QR code.
- Refresh token stored in the Windows Credential Locker.
- Ownership check through Xbox Live, XSTS, and Minecraft Services. The launcher opens only when the signed-in account owns Minecraft Bedrock, or has a Minecraft / Game Pass entitlement that includes Bedrock.
- No offline mode, cracked accounts, or skip button.
- Gamertag shown after sign-in, plus **Sign out**.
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

## Sign in

1. Open **Bedrock Launcher**.
2. On a phone or PC, open [microsoft.com/link](https://www.microsoft.com/link), or scan the QR code.
3. Enter the code shown on the TV and sign in with the Microsoft account that owns Minecraft Bedrock.
4. The launcher exchanges that sign-in through Xbox Live and XSTS, signs in to Minecraft Services, and checks `entitlements/mcstore`.
5. If the account owns Bedrock, or has `product_minecraft` / `game_minecraft` or a Game Pass entitlement that includes Minecraft, the launcher opens and shows the gamertag.
6. If the account does not own the game, the launcher stays on the sign-in screen.

The refresh token is kept in the Credential Locker so the next launch can restore the session. **Sign out** asks for a second press, then deletes that token.

This build signs in with the official Minecraft launcher public client ID, because a new Azure app cannot call Minecraft Services until Mojang approves it. Replace `MicrosoftAuth.ClientId` if you register and get approval for your own app.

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
7. Sign in with a Microsoft account that owns Minecraft Bedrock.

Each CI build uses version `1.0.<build>.0`, so a newer package installs as an update. If the install is refused, uninstall the old app first. Uninstalling also clears this launcher's imported library and Credential Locker entry.

## Getting packs onto the Xbox

The app can only read storage the UWP sandbox allows:

1. **This app's folder.** In Device Portal, open the file explorer for `BedrockLauncherXbox` and copy packs into `LocalState` or `LocalState\Import`. Then use **Import → Scan USB and app folder**.
2. **USB drive.** Plug in a drive that contains the pack files and scan. Xbox may still deny USB access; if the scan finds nothing, use Device Portal or a URL.
3. **File picker.** **Browse files** tries the system file picker. Folder pickers are not supported on Xbox, and the file picker can fail on some consoles.
4. **URL.** Paste a direct download link and choose **Download**.

After a pack is in the library, select it and choose **Send to Minecraft**.

## What is and isn't possible

**Launching Windows Bedrock inside this app is not possible.** See [docs/FEASIBILITY.md](docs/FEASIBILITY.md) for the full investigation.

In short:

- A licensed account can obtain official Windows Bedrock packages from Microsoft's delivery network: older UWP `.appx` builds through Windows Update / FE3, and current GDK `.msixvc` builds from Microsoft / Xbox download hosts. That is the same class of official source MCLauncher uses.
- Those packages are licensed store content. Current GDK packages are encrypted, and MCLauncher needs the Store license on a Windows PC before the package can be decrypted. Older UWP game binaries are also license-protected at rest.
- This project does not decrypt those packages, does not extract a runnable game from them, and does not redistribute game files.
- Even with the package bytes on disk, a Dev Mode UWP app on Xbox Series X|S cannot install that PC package, cannot start `Minecraft.Windows.exe`, and cannot load downloaded game libraries from `LocalState`.
- mcpelauncher's Android route and the Xbox retail build do not provide a legal, runnable Bedrock runtime for this UWP process either.

**Launch Minecraft** therefore stays on the existing protocol launch. That works only when a launchable Minecraft package is available to the console. Developer Mode itself cannot install or run retail store games.

## Known limits

These are platform limits, not missing buttons.

- **This app cannot read or write Minecraft's data folder.** Xbox Minecraft stores worlds and packs under its own package. A sideloaded UWP app runs in a separate AppContainer. `broadFileSystemAccess` is not supported on Xbox.
- **The supported add-on install route is handing the file to Minecraft.** **Send to Minecraft** calls `LaunchFileAsync`. Success means Minecraft was launched with the file, not that the import finished.
- **Xbox Minecraft often does not accept file imports the way Windows does.** If the file launch fails, the app reports that. The pack stays in this launcher's library.
- **`minecraft://?import=<path>` is not used.** Minecraft cannot read this app's sandbox path.
- **Remove only deletes the copy in this launcher.**
- **The library is not Minecraft's library.**
- **USB and file picker access can fail.** Device Portal copy into `LocalState` is the most reliable sideload path.
- **Launching Minecraft depends on a launchable Minecraft package.** If none can be launched, the app says Minecraft isn't installed.
- **Sign-in needs the network and a Microsoft account with an Xbox profile.** The launcher will not continue without a verified Bedrock entitlement.

## Build

GitHub Actions builds on `windows-2022` for every push and pull request, signs a sideloadable x64 `.msix`, and uploads `BedrockLauncher-xbox` with the package, `Dependencies\x64`, and `BedrockLauncher.cer`.

Local packaging needs Visual Studio with the UWP workload, then the same MSBuild sideload flags used in `.github/workflows/build.yml`.
