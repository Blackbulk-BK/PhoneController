# Phone Controller

**Downloads:** [Android APK](https://github.com/Blackbulk-BK/PhoneController/releases/latest/download/PhoneController.apk) · [Windows desktop ZIP](https://github.com/Blackbulk-BK/PhoneController/releases/latest/download/PhoneController-Windows.zip) · [All releases](https://github.com/Blackbulk-BK/PhoneController/releases)

Phone Controller is a Windows desktop host and Android remote control app for keyboard, mouse, and virtual gamepad input over a local network. The desktop app also includes real Android screen mirroring through ADB and scrcpy.

## Download and install

- **Android:** Android 8.0 or newer. Download `PhoneController.apk` from [GitHub Releases](https://github.com/Blackbulk-BK/PhoneController/releases), open it on the phone, and approve Android's install prompt.
- **Windows:** Windows 10/11 x64. Download `PhoneController-Windows.zip`, extract the folder, and open `Phone Controller.exe`.
- **Source builds:** see [Installation and development setup](docs/installation.md).

Pairing needs both devices on the same local network. You do not need Android Studio, Java, .NET, Node.js, ADB, or scrcpy just to run the released controller apps. ADB and scrcpy are optional unless you use Phone Screen mirroring; ViGEmBus is optional unless you need virtual gamepad output.

Version 1.4.0 adds the supplied transparent logo to both apps and improves physical keyboard events for gameplay, including the Roblox and Letter Key layouts. It also adds whole-keyboard resizing, expanded gamepad mappings and joystick positioning, the Blackbulk Co. copyright line, and updated setup instructions. The existing controller modes and pairing flow are retained.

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

- **Keyboard:** QWERTY, number row, Shift, Ctrl, Alt, space, navigation keys, function keys, and a symbols layer for punctuation. Drag the resize handle below the keyboard to change its size. Keys send physical key events; punctuation uses the active Windows keyboard layout.
- **Mouse:** move the pointer with one finger and tap to click. Slide two fingers to scroll, pinch to zoom with Ctrl+wheel, and tap with two fingers for right-click. Hold then move to drag. The dedicated click, hold-to-drag, and scroll buttons remain available.
- **Gamepad:** D-pad, A/B/X/Y, two analog sticks, L3/R3, LT/RT, shoulder buttons, View, Menu, and Guide. Tap **Edit layout** to move controls and both sticks, change their shared size and opacity, adjust stick sensitivity, remap controls, save the arrangement, or reset it. Analog LT/RT sliders are also available below the layout.
- **Roblox:** a separate lower-left WASD pad, Shift beside it, Space near the bottom center, and a right-side camera joystick. Customize positions, scale, opacity, and key mappings in **Edit layout**.
- **Letter Key:** a separate X/C/V/B/N row with editable labels, key mappings, action captions, row position, spacing, size, and opacity.
- **Appearance:** open the gear menu for system/light/dark themes, accent color, font family, and text size. These preferences are saved on the phone.

Keyboard and mouse use Windows `SendInput`; Windows blocks them from higher-privilege applications, and some games may filter injected input. Virtual Xbox gamepad output needs the ViGEmBus driver. The archived ViGEmBus project's final 1.22.0 setup removes its updater; the Windows desktop ZIP does not install system drivers automatically. If the driver is unavailable, keyboard and mouse remain usable.

## Mirror the Android screen

The Windows **Phone Screen** tab runs the official ADB and scrcpy tools; the Android phone's actual screen is displayed and controllable. Install [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools) and [scrcpy](https://github.com/Genymobile/scrcpy/releases), then use **Scan devices**.

For USB, enable Developer options and USB debugging, connect with a data-capable cable, unlock the phone, and accept the USB debugging prompt. Select the authorized device and press **Start mirroring**. Click inside the mirrored phone screen to focus it before typing or tapping. scrcpy starts with audio forwarding enabled: Android 12+ is supported, Android 11 requires the phone unlocked when mirroring starts, and Android 10 or older cannot capture playback audio. Apps that prohibit playback capture may remain silent. On Redmi/Xiaomi phones, if injected input is ignored, enable **Developer options > USB debugging (Security settings)**, reboot, and reconnect. For wireless ADB on supported Android versions, use the pairing address and code from Android's **Wireless debugging** settings, then connect using the separate IP and port shown there. These are Android debugging details; the Phone Controller input-pairing flow itself does not expose a port field.

**Open separate** and **Return here** move the same scrcpy window between the desktop panel and a separate window. **Fullscreen** expands that same window and returns to its previous view mode. These controls do not launch a second mirror session. scrcpy supports mouse and keyboard control for authorized ADB devices. Disable USB debugging when finished. Android setting names vary by version and manufacturer.

## Build from source

See [Installation and development setup](docs/installation.md) for the tools, dependencies, and commands needed for the desktop app, Android APK, and web interface. GitHub Actions builds all three on pushes and pull requests; tags beginning with `v` publish the APK and Windows ZIP.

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

## Languages and libraries

| Component | Languages | Main libraries and APIs |
|---|---|---|
| Android app | Kotlin, XML manifest | Jetpack Compose, AndroidX, OkHttp, Kotlin Coroutines, Android NSD, SharedPreferences |
| Windows desktop | C# | .NET 8 WinForms, ASP.NET Core HTTPS/WebSockets, Makaretu DNS-SD, Windows `SendInput`, Nefarius ViGEm Client |
| Browser UI | TypeScript, React, CSS, HTML | React, Vite, TypeScript, browser WebSocket API |
| Shared connection | JSON | TLS-protected WebSocket messages over the local network |

ADB and scrcpy are optional external tools for screen mirroring. ViGEmBus is an optional Windows driver for virtual Xbox gamepad output. See [installation and development setup](docs/installation.md) for what to install and why.

## Desktop 1.4.1 gameplay input fix

The desktop resolves physical key scan codes through the explicit User32 `MapVirtualKeyW` entry point. Input dispatch faults are logged and reported as nonfatal input errors, so they do not force the Android app to pair again.

## Known validation limits

The v1.4.0 Android APK, Windows desktop, and web interface all built successfully in GitHub Actions. The updated desktop app launched on Windows with the bundled ADB/scrcpy tools preserved. ADB rejected installing the v1.4.0 APK on a Redmi with `INSTALL_FAILED_USER_RESTRICTED`; the Xiaomi **Install via USB** setting must permit the install. As a result, v1.4.0 phone input, orientation retention, game input, mirroring, and audio were not live-tested on that phone. Audio crackle remains a reported issue for a later update.
