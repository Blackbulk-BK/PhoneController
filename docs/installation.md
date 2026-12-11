# Install and build Phone Controller

## Run the published apps

- **Windows desktop:** Windows 10/11 x64. Download `PhoneController-Windows.zip` from [GitHub Releases](https://github.com/Blackbulk-BK/PhoneController/releases), extract it, then run `Phone Controller.exe`.
- **Android phone:** Android 8.0 or newer. Install `PhoneController.apk` from [GitHub Releases](https://github.com/Blackbulk-BK/PhoneController/releases).
- Put both devices on the same private Wi-Fi for controller pairing. Follow the [connection guide](connection-guide.md).

On Xiaomi/Redmi phones, ADB may return `INSTALL_FAILED_USER_RESTRICTED` when USB app installation is disabled. Xiaomi documents the setting at **Settings > Apps > Permissions > Install via USB**; follow the phone's on-screen instructions. See the [Xiaomi HyperOS guide](https://gl123.alsgp0.mi-fds.com/gl123/Generic%20User%20Guide%20for%20HyperOS/Generic%20User%20Guide%20for%20HyperOS%20%28final%E4%BA%A4%E4%BB%98%29_1.11%E6%9B%B4%E6%96%B0.pdf#page=143). Do not remove an installed version until the replacement install is allowed to complete.

The published apps do not require Android Studio, a Java or .NET SDK, Node.js, ADB, or scrcpy merely to pair and use the controller. The extra tools below are only needed for the features that use them.

## Optional Windows features

### Phone screen mirroring

Install the official [Android SDK Platform Tools](https://developer.android.com/tools/releases/platform-tools) for `adb` and a Windows build of [scrcpy](https://github.com/Genymobile/scrcpy/blob/master/doc/windows.md). Keep `scrcpy.exe` together with its support files. The desktop app searches its own folder, Android SDK environment paths, and `PATH` for these tools. Use USB debugging or Android Wireless debugging; the [connection guide](connection-guide.md) explains both.

### Virtual gamepad output

Install [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) to expose a virtual Xbox controller to Windows games. The driver is optional for keyboard and mouse input. The desktop ZIP does not install system drivers; Windows may require administrator permission to install a driver. ViGEmBus is archived upstream, so review its status and license before distributing it with another product.

## Build from source

### Windows desktop and web interface

Install:

1. [Git for Windows](https://git-scm.com/download/win).
2. [Node.js 22 LTS](https://nodejs.org/) with npm, to build the React, TypeScript, and CSS web UI embedded in the desktop app.
3. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), to build the C# WinForms desktop host.

From the repository root, build the web UI and publish the Windows desktop app:

```powershell
cd apps/web
npm ci
npm run build
cd ../..
dotnet publish apps/desktop/PhoneController.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/PhoneController
```

Run `artifacts/PhoneController/Phone Controller.exe`. ADB and scrcpy are only needed for screen mirroring. ViGEmBus is only needed for virtual gamepad output.

### Android APK

Install [Android Studio](https://developer.android.com/studio), JDK 17, and Android SDK Platform 35. The project uses Kotlin, Jetpack Compose, Android Gradle Plugin 8.7.3, and Gradle 8.9. From `apps/android`, run:

```powershell
gradle assembleDebug
```

The debug APK is written to `apps/android/app/build/outputs/apk/debug/app-debug.apk`. Android Studio can also open `apps/android` and run the `app` configuration. This repository does not include a Gradle wrapper; GitHub Actions installs Gradle 8.9 for CI builds.

### Web interface alone

The React and TypeScript client can be built or served separately from `apps/web`:

```powershell
npm ci
npm run dev
```

Use `npm run build` for a production build.

## Continuous integration and release files

GitHub Actions builds the Android APK, Windows desktop ZIP, and web interface on pushes and pull requests. A tag beginning with `v` publishes the APK and Windows ZIP to GitHub Releases. CI-generated Android APKs use a debug signing key; a later build may have a different key. Android can require removing an app signed by a different debug key before installing the replacement. Uninstalling removes local preferences, so export or record any customized layout settings first if Android reports a signature mismatch.

For pairing steps, mirroring and controls, see the [connection guide](connection-guide.md). For input, driver, discovery, and mirroring problems, see [troubleshooting](troubleshooting.md).
