# Can licensed Windows Bedrock run inside this Xbox Dev Mode UWP app?

**Verdict: no.** After a successful ownership check, this launcher still cannot download a licensed Windows Bedrock package and run that game inside its own UWP process on Xbox Series X|S.

This note covers the Windows (PC) Bedrock builds first, because those are the packages a licensed Microsoft account can obtain from Microsoft's own delivery network. The Xbox retail build is a separate product and is not the route under test. The same hard rule applies throughout: no DRM circumvention, no decryption of store packages, and no redistribution of game files.

## What Bandit Launcher can do that Bedrock cannot

Bandit Launcher runs Minecraft Java Edition on Xbox Series X|S in Developer Mode. That works because Mojang publishes Java client jars, libraries, and assets as ordinary downloads. After Microsoft, Xbox Live, XSTS, and Minecraft Services confirm Java ownership, the launcher downloads those official files into `LocalState` and starts the JVM inside the UWP process.

Windows Bedrock is not published that way. Mojang does not offer an unencrypted, launcher-ready Bedrock runtime equivalent to the Java client jar.

## Windows Bedrock packages

MCLauncher (`MCMrARM/mc-w10-version-launcher`) is the reference for licensed PC installs:

- Older Windows Bedrock builds, through the last UWP releases, are `.appx` packages. MCLauncher resolves a download URL from Microsoft's Windows Update / FE3 service (`fe3.delivery.mp.microsoft.com`) and downloads the package from Microsoft's CDN (`tlu.dl.delivery.mp.microsoft.com`).
- Current Windows Bedrock builds, from 1.21.120 onward, are GDK packages (`.msixvc`). MCLauncher takes those installer URLs from the public GDK link list that points at Microsoft / Xbox delivery hosts.
- Release packages can often be downloaded without signing in. Beta packages need a Microsoft account token. A download is not a license. MCLauncher itself says a Microsoft account that owns Minecraft for Windows is required, and a missing license shows up as a failure to decrypt `Minecraft.Windows.exe`.

### Store licensing and encryption

- Current GDK packages are encrypted. They cannot be unpacked or installed without the license of an account that owns the game. MCLauncher requires Minecraft to have been installed from the Microsoft Store first, because the Store installs the keys used to decrypt the MSIXVC. The installed `Minecraft.Windows.exe` is encrypted at rest.
- Older UWP `.appx` files can be unzipped as archives, but the game binary inside a Store install is still protected by the package license. Running it depends on Windows installing and licensing that package. Copying files out of the package is not a supported launch path, and decrypting the executable is outside what this project will do.
- This launcher will not decrypt MSIXVC or APPX payloads, will not copy a decrypted executable out of a licensed install, and will not ship Minecraft game files.

## Why a downloaded PC package cannot run here

Even if the signed-in account owns Bedrock and the official package bytes are saved into this app's `LocalState`:

1. **This app cannot install that package.** Xbox Dev Mode installs sideloaded UWP packages through Device Portal or Visual Studio. A UWP app cannot call the desktop `Add-AppxPackage` path, and Dev Mode does not install retail Store or GDK game packages as playable titles.
2. **This app cannot start the PC executable.** `Minecraft.Windows.exe` is a Windows Bedrock / GDK desktop binary. An Xbox Dev Mode UWP process cannot launch an arbitrary `.exe`, and it cannot host a second packaged game inside itself.
3. **Downloaded native code cannot be loaded from `LocalState`.** Xbox UWP only loads libraries that were packaged with the app, through `LoadPackagedLibrary`. A game DLL downloaded after sign-in cannot be loaded.
4. **GDK decryption is a Windows Store / Gaming Services operation.** The license and decryption path MCLauncher relies on exists on a licensed Windows PC. It is not available to a sideloaded UWP app on Xbox Series X|S. Reimplementing that decryption would be DRM circumvention.
5. **The PC package is the wrong platform binary.** Windows Bedrock is built for Windows desktop / GDK PC. Xbox Series uses a different console build. Owning the PC license does not produce an Xbox Dev Mode executable.

## Other routes checked

- **mcpelauncher** runs the Android Bedrock build on Linux or macOS after a Google Play ownership check. It extracts `libminecraftpe.so` and assets from the APK and uses a bionic compatibility layer. Xbox Dev Mode UWP cannot run that Android native stack, and this project will not download or redistribute those game files.
- **Xbox retail Minecraft** cannot be installed or launched while the console is in Developer Mode. That is why Bandit-style launchers exist for Java. It is not a way to run the PC package either.

## What this launcher does instead

Sign-in and the Bedrock ownership check still gate the app. **Launch Minecraft** keeps the existing `minecraft://` protocol launch. That can open Minecraft only when a launchable Minecraft package is actually available to the console. It does not download or run Windows Bedrock inside this UWP process.

If a future official Microsoft API ever delivered an Xbox Dev Mode Bedrock runtime that a licensed account could download and execute without decrypting store packages, that would be a different investigation. No such official route is available now.
