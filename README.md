# Phone Controller

Use an Android phone as a local keyboard, mouse, and virtual gamepad for a Windows PC. The phone and PC connect directly over the same private Wi-Fi. No account, cloud service, or relay is used.

## Get the apps

- **Android APK:** download `PhoneController.apk` from the [GitHub Releases page](https://github.com/Blackbulk-BK/PhoneController/releases).
- **Windows desktop app:** download the `PhoneController-Windows.zip` release asset, extract it, then open `Phone Controller.exe`.
- **Source and install instructions:** this repository contains the Kotlin phone app, the C# desktop host, and the React/TypeScript browser controller.

On Android, open the downloaded APK from **Downloads** and tap **Install**. If Android asks, allow the browser or file manager you used to install this APK. On Windows, extract the ZIP first and run `Phone Controller.exe` from the extracted folder.

If you already installed an older debug APK, Android may require uninstalling it before installing a newly downloaded APK because GitHub Actions creates a fresh debug signing key for each run. This removes that older app's saved data.

## Connect the phone

1. Connect the PC and Redmi 12C to the same private Wi-Fi network.
2. Open **Phone Controller** on Windows. Leave the app open; its pairing PIN is shown in the window.
3. Open the Android app and tap **Scan**. Choose the matching PC from the list. The address is filled in automatically.
4. Enter the six-digit PIN and tap **Connect to PC**.
5. Approve the request in the Windows app. The connected phone appears in the desktop window.
6. Select Keyboard, Mouse, or Gamepad in the phone app. Tap **Disconnect from PC** when finished.

The IP address is optional. If automatic scanning cannot find the PC, copy its Wi-Fi address from the Windows app and enter it in the phone app. The app does not ask you to enter a network port.

The desktop PIN remains active until you choose **Generate new PIN** or close the desktop app. The PC asks you to approve each connection.

## Quick example

1. Open Notepad on the PC and leave the cursor in its blank document.
2. Pair the phone using the steps above and approve it on the PC.
3. Choose **Keyboard** on the phone and tap keys; the characters should appear in Notepad. Use **Mouse** to move the pointer and click, or open a game that accepts an Xbox 360 controller and choose **Gamepad**.
4. Disconnect from the phone app when finished.

## Controls

- **Keyboard:** number and QWERTY rows, Tab, Shift, Ctrl, Alt, Space, Enter, Backspace, arrow keys, navigation keys, and F1–F12. Tap Shift, Ctrl, or Alt to hold it for a shortcut; tap again to release it.
- **Mouse:** drag on the touchpad area to move the pointer; tap for left click; long-press for right click; use the buttons for middle click, scrolling, and click-and-drag.
- **Gamepad:** left and right analog sticks, L3/R3, LT/RT triggers, LB/RB shoulders, D-pad, A/B/X/Y, View, Menu, and Guide.

Keyboard and mouse use the Windows `SendInput` API. They cannot send input into an application running at a higher Windows privilege level than Phone Controller. A virtual Xbox 360 gamepad requires the ViGEmBus driver on Windows; install that driver before pairing if you need gamepad output. Without it, keyboard and mouse still work.

## Build from source

### Windows desktop

1. Install the .NET 8 SDK.
2. In `apps/web`, run `npm install` and `npm run build` to build the browser assets used by the desktop host.
3. From the repository root, run:

   ```powershell
   dotnet publish apps/desktop/PhoneController.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/PhoneController
   ```

4. Open `artifacts/PhoneController/Phone Controller.exe`.

### Android APK

1. Install Android Studio with Android SDK 35 and JDK 17.
2. Open `apps/android` in Android Studio and allow Gradle to sync.
3. Build the `app` debug configuration. The APK is written to `apps/android/app/build/outputs/apk/debug/app-debug.apk`.

GitHub Actions builds the web assets, Android APK, and Windows self-contained app for every push. The APK and desktop zip are also attached to the latest GitHub Release.

## Security and network notes

- Only pair on a trusted, private Wi-Fi network. The prototype uses an unencrypted local WebSocket connection; do not expose the host to the internet or use it on public Wi-Fi.
- Windows Firewall may ask whether Phone Controller can communicate on a network. Allow it only on private networks so the phone can reach the PC.
- Device discovery uses DNS-SD/mDNS. If a router blocks multicast discovery, enter the PC's local IP address in the phone app instead.
- The service's network port is fixed internally and hidden from the app interface.

## Project map

- `apps/android` — Kotlin and Jetpack Compose Android app, OkHttp WebSocket client, Android NSD discovery
- `apps/desktop` — C# WinForms host, ASP.NET Core WebSocket server, SendInput, ViGEm gamepad output
- `apps/web` — React, TypeScript, and CSS browser controller
- `protocol/messages.json` — shared version 2 message contract
- `.github/workflows/build.yml` — Android, Windows, and web builds
