# Phone Controller

**Downloads:** [Android APK](https://github.com/Blackbulk-BK/PhoneController/releases/latest/download/PhoneController.apk) · [Windows desktop ZIP](https://github.com/Blackbulk-BK/PhoneController/releases/latest/download/PhoneController-Windows.zip) · [All releases](https://github.com/Blackbulk-BK/PhoneController/releases)

Phone Controller is a Windows desktop host and Android remote control app for keyboard, mouse, and virtual gamepad input over a local network. The desktop app also includes real Android screen mirroring through ADB and scrcpy.

## Download and install

- **Android APK:** download `PhoneController.apk` from [GitHub Releases](https://github.com/Blackbulk-BK/PhoneController/releases). On Android, open the downloaded APK and approve the install prompt.
- **Windows app:** download `PhoneController-Windows.zip`, extract it, and open `Phone Controller.exe`.
- **Source builds:** see [Build from source](#build-from-source).

GitHub Actions produces both release files. Each Android APK is debug signed by CI; Android may ask you to uninstall a debug APK built by an earlier CI run before installing a newer one. That removes that app's local preferences.

Android 1.3.0 adds separate Roblox and Letter Key layouts, a digital/analog D-pad option, gamepad opacity and turbo controls, and customized key controls. It also improves two-finger scrolling. The desktop mirror now forwards scrcpy audio on supported phones and reads the model from Android properties when wireless ADB omits it. Android 1.2.3 added laptop-style touchpad gestures and visible LT/RT trigger buttons; 1.2.2 fixed the mouse/gamepad JSON crash and retained the paired connection through rotation.

Android 1.3.2 clears stale pairing details and rescans after the desktop certificate changes or a PIN expires. Desktop 1.3.1 displays the Redmi 12C retail model and correctly labels wireless ADB DNS-SD connections as Wi-Fi.

## Pair the phone and PC

1. Put the Windows PC and phone on the same private Wi-Fi network.
2. Open Phone Controller on Windows. It shows a six-digit PIN and a TLS verification code.
3. Open the Android app. It requests nearby-device permission and scans for Phone Controller PCs. Choose your PC.
4. Compare the eight-character TLS verification code shown on both devices, check the confirmation box, then enter the PIN.
5. Read the device name and model in the Windows approval prompt. Choose **Yes** only for your phone.
6. Choose Keyboard, Mouse, or Gamepad. Use **Disconnect from PC** when you finish.

The IP address is normally discovered automatically. If local discovery is blocked by the router, enter the PC address and paste the SHA-256 TLS pin from the desktop app. The app does not ask users to configure a port.

Pairing PINs expire after five minutes, lock out an IP after five incorrect attempts for five minutes, and are consumed after an approval. Every new connection requires desktop approval. The desktop can end an active session with **Disconnect phone**. It does not keep a trusted-device list.

## Use the controls

- **Keyboard:** QWERTY, number row, Shift, Ctrl, Alt, space, navigation keys, function keys, and a symbols layer for punctuation. Shifted labels are shown on the key caps.
- **Mouse:** move the pointer with one finger and tap to click. Slide two fingers to scroll, pinch to zoom with Ctrl+wheel, and tap with two fingers for right-click. Hold then move to drag. The dedicated click, hold-to-drag, and scroll buttons remain available.
- **Gamepad:** D-pad, A/B/X/Y, two analog sticks, L3/R3, visible LT/RT trigger buttons and analog trigger sliders, shoulder buttons, View, Menu, and Guide. Tap **Edit layout** to drag supported controls, resize them, remap the face buttons, save the arrangement, or reset it.
- **Roblox:** a separate lower-left WASD pad, Shift beside it, Space near the bottom center, and a right-side camera joystick. Customize positions, scale, opacity, and key mappings in **Edit layout**.
- **Letter Key:** a separate X/C/V/B/N row with editable labels, key mappings, action captions, row position, spacing, size, and opacity.
- **Appearance:** open the gear menu for system/light/dark themes, accent color, font family, and text size. These preferences are saved on the phone.

Keyboard and mouse use Windows `SendInput`; Windows will block them from higher-privilege applications. Virtual Xbox gamepad output needs the ViGEmBus driver. The archived ViGEmBus project's final 1.22.0 setup removes its updater; the Windows desktop ZIP does not install system drivers automatically. If the driver is unavailable, keyboard and mouse remain usable.

## Mirror the Android screen

The Windows **Phone Screen** tab runs the official ADB and scrcpy tools; the Android phone's actual screen is displayed and controllable. Install [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools) and [scrcpy](https://github.com/Genymobile/scrcpy/releases), then use **Scan devices**.

For USB, enable Developer options and USB debugging, connect with a data-capable cable, unlock the phone, and accept the USB debugging prompt. Select the authorized device and press **Start mirroring**. Click inside the mirrored phone screen to focus it before typing or tapping. scrcpy starts with audio forwarding enabled: Android 12+ is supported, Android 11 requires the phone unlocked when mirroring starts, and Android 10 or older cannot capture playback audio. Apps that prohibit playback capture may remain silent. On Redmi/Xiaomi phones, if injected input is ignored, enable **Developer options > USB debugging (Security settings)**, reboot, and reconnect. For wireless ADB on supported Android versions, use the pairing address and code from Android's **Wireless debugging** settings, then connect using the separate IP and port shown there. These are Android debugging details; the Phone Controller input-pairing flow itself does not expose a port field.

**Open separate** and **Return here** move the same scrcpy window between the desktop panel and a separate window. **Fullscreen** expands that same window and returns to its previous view mode. These controls do not launch a second mirror session. scrcpy supports mouse and keyboard control for authorized ADB devices. Disable USB debugging when finished. Android setting names vary by version and manufacturer.

## Build from source

### Windows desktop

1. Install the .NET 8 SDK and Node.js 22 or later.
2. Run `npm ci` and `npm run build` in `apps/web`.
3. From the repository root, publish the desktop app:

   ```powershell
   dotnet publish apps/desktop/PhoneController.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/PhoneController
   ```

4. Run `artifacts/PhoneController/Phone Controller.exe`.

ADB and scrcpy are detected from the app directory, Android SDK environment paths, or `PATH`. They are not bundled in the release ZIP.

### Android APK

1. Install Android Studio with Android SDK 35 and JDK 17.
2. Open `apps/android` in Android Studio and sync Gradle.
3. Build the `app` debug configuration. The APK is at `apps/android/app/build/outputs/apk/debug/app-debug.apk`.

GitHub Actions builds the React/TypeScript web interface, Android APK, and Windows desktop ZIP on pushes. Tags beginning with `v` publish the APK and Windows ZIP to GitHub Releases.

This repository is distributed under the MIT License. External tools and drivers, including ADB, scrcpy, and ViGEmBus, remain under their own licenses.

## Network and security

- Android discovery uses Android NSD/DNS-SD and requests the nearby-device permission where the OS requires it. Older Android versions also use a short-lived Wi-Fi multicast lock while scanning.
- The desktop advertises a self-signed TLS certificate fingerprint with its DNS-SD service. The Android client pins that certificate and asks the user to compare the short verification code before sending a PIN. Manual-IP connections require pasting the full fingerprint.
- The desktop verifies PINs in constant time, expires them, rate-limits incorrect attempts, and requires local approval before input is enabled. Disconnecting ends the session; a new session needs a new approval.
- This release does not implement mutual-TLS client certificates or persistent device identities. Use a private network, and do not expose the desktop listener to the public internet.
- Windows Firewall may ask about network access. Allow Phone Controller only on private networks you trust. Wi-Fi client isolation can block discovery and direct connections.
- The browser controller is served by the desktop host over HTTPS. A browser may warn about the self-signed certificate; for the pin-checked mobile workflow, use the Android app.

## Project map

- `apps/android` — Kotlin, Jetpack Compose, OkHttp WebSocket client, Android NSD, local preferences.
- `apps/desktop` — C# WinForms host, ASP.NET Core HTTPS/WebSockets, SendInput, ViGEm gamepad output, ADB/scrcpy mirror host.
- `apps/web` — React, TypeScript, and CSS browser controller.
- `protocol/messages.json` — shared JSON message contract.
- `docs/` — connection and troubleshooting guides.
- `.github/workflows/build.yml` — Android, Windows, web, and release builds.

## Known validation limits

Live-device check: the attached Redmi 12C (model code 22120RN86G, Android 14) was detected over wireless ADB, its installed Android app launched in landscape, and the desktop scrcpy window displayed the live Roblox screen. Android model properties confirm the retail name is Redmi 12C; the desktop scanner now uses that name and reports the ADB DNS-SD connection as Wi-Fi. The source starts scrcpy with keyboard/mouse control and default audio forwarding enabled. A direct PC click/typing and audible loopback check were not performed during this check; device input can also require Xiaomi's **USB debugging (Security settings)** permission.
