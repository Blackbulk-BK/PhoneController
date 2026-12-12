# Technical documentation

## Stack and component boundaries

- Android: Kotlin + Jetpack Compose, Android NSD for discovery, OkHttp WebSockets pinned to the desktop's SHA-256 server-certificate fingerprint, SharedPreferences for appearance and gamepad layout.
- Desktop: C# / .NET 8 WinForms and Kestrel HTTPS/WebSockets, DNS-SD advertisement, Windows `SendInput`, and optional ViGEm Xbox 360 output.
- Mirroring: desktop process integration with Android Platform Tools (`adb`) and the official scrcpy executable. ADB handles USB and Android wireless-debugging connections; scrcpy provides actual screen capture and input control.
- Browser controller: React + TypeScript + CSS, built with Vite and served by the desktop Kestrel host.
- Message contract: JSON events in `protocol/messages.json`.

No extra language was added solely to increase the stack. Kotlin and C# match the native APIs needed by the phone and Windows host; React and TypeScript remain the existing browser UI.

## Pairing and network security

At each desktop process start, Kestrel creates a self-signed certificate. Its private key uses a temporary current-user key container because Windows Schannel does not support ephemeral keys for a TLS server; disposing the certificate at shutdown removes that key container. The desktop publishes its SHA-256 certificate fingerprint in the Phone Controller DNS-SD TXT record. Android uses that fingerprint as its trust anchor and also checks an eight-character verification code with the user before submitting the PIN. Manual-IP pairing requires the user to paste the desktop fingerprint.

The PIN is generated with a cryptographically secure random number generator, expires after five minutes, is checked in constant time, and is rate-limited to five incorrect attempts per source IP per five-minute lockout. The desktop shows the phone's reported device name/model and source address and requires explicit approval. A successful approval rotates the PIN. The active socket can be aborted from the desktop; a new session needs a new approval.

TLS protects control traffic from passive observation. The current release does not use mutual TLS, persist Android client identities, or maintain a remembered-device revocation list. The per-session PIN and desktop approval identify and authorize each controller session. DNS-SD is local-network discovery and is not a replacement for verifying the short code on both screens. Keep the listener on a private network.

The certificate changes when the desktop app restarts. Android's scan obtains the current fingerprint automatically. A manual-IP user must copy the current fingerprint each time. TLS/Kestrel warnings are written to `%LOCALAPPDATA%\PhoneController\logs\host.log`.

## Input paths and crash findings

Windows Event Log/WER inspection found a confirmed earlier desktop crash: two desktop processes tried to bind the same fixed local listener, and the older host left an unhandled `IOException` / socket error 10048. The event log did not attribute the crash to mouse or gamepad messages. The desktop now uses a per-user single-instance mutex and focuses the existing window on duplicate launch; Kestrel startup errors are caught and shown in the UI.

Mouse and gamepad crash reports had no matching dump in the available event logs, so a lower-level device-specific root cause could not be proven from this machine. The current input path validates finite numeric data, bounds deltas and button lists, serializes input state access, releases held controls on disconnect, rate-limits/coalesces mobile mouse and gamepad updates, and catches virtual-driver initialization/update failures. The driver can be retried without restarting keyboard/mouse control.

Keyboard controls on Android and in the browser send physical key down/up messages. The desktop maps those virtual-key names to Windows scan codes and injects scan-code transitions, which lets games read gameplay keys as well as text fields. The scan-code lookup explicitly imports `MapVirtualKeyW` from User32. Control dispatch faults are logged and reported as nonfatal input errors so they do not get mistaken for pairing rejection. Unicode `SendInput` remains a separate text message path. Shifted punctuation is sent as its physical base key plus Shift, so the active Windows keyboard layout determines the resulting character.

Roblox WASD and Letter Key controls keep a key down for the duration of the touch and release it on touch-up or cancellation. The ordinary keyboard layout emits a key tap. These are still injected Windows events; individual games may filter synthetic input or require the game window to have focus.

## Screen mirroring

The Phone Screen desktop tab scans `adb devices -l` and `adb mdns services`, supports the Android Wireless debugging `adb pair` and `adb connect` steps, and starts scrcpy for an authorized device serial. It does not implement a fake preview or a second stream. The integrated/separate controls change the parent/style of the same scrcpy window so the existing ADB/scrcpy session remains active.

ADB and scrcpy are external tools, detected from the app directory, Android SDK environment variables, and `PATH`; they are not bundled in the Windows ZIP. Android must authorize the PC for USB debugging or complete Wireless debugging pairing. Android permissions and settings vary by release and manufacturer.

## Local state and customization

Android appearance choices (theme, accent, font family, text scale), keyboard scale, gamepad positions/size/opacity/mappings/sensitivity, Roblox control positions/mappings/sensitivity, and Letter Key labels/actions/mappings/row layout are stored in app-private SharedPreferences. Invalid layout/mapping JSON is ignored and falls back to defaults. Reset controls restore default layouts and values.

## Build and validation

The GitHub Actions workflow builds the web app, Android debug APK, and self-contained win-x64 desktop ZIP. Tags matching `v*` publish the APK and ZIP as a release. Required tools and commands are listed in [docs/installation.md](docs/installation.md).

The v1.4.0 Android APK, Windows desktop, and web interface compiled successfully in GitHub Actions, and the Windows app launched after installation. The Redmi blocked installation with `INSTALL_FAILED_USER_RESTRICTED`, so v1.4.0 phone input, orientation retention, gameplay input, mirroring, and audio were not tested on hardware. CI compilation alone does not prove that Windows game input, every Android gesture, screen mirroring, virtual gamepad output, or audio capture works on all devices. Audio crackle is a known user-reported issue and remains outside the 1.4.0 update.
