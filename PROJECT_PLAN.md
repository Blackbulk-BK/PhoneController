# Phone Controller

## Current architecture

- Android controller: Kotlin, Jetpack Compose, OkHttp WebSockets, Android NSD discovery.
- Windows desktop host: C# / .NET 8 WinForms, ASP.NET Core WebSockets, SendInput, and DNS-SD discovery.
- Browser controller: React, TypeScript, and CSS, served by the Windows host.
- Shared versioned JSON protocol: `protocol/messages.json`.

## Implemented

- Six-digit PIN pairing with a confirmation prompt on the PC.
- LAN device discovery in the desktop and Android apps; the phone also accepts a manually entered PC address.
- Keyboard, mouse/touchpad, and gamepad controls in the mobile and browser apps.
- Mouse click/drag/scroll, keyboard key release on disconnect, gamepad button/stick/trigger messages, and reconnect/error states.
- A fixed internal host endpoint. The apps do not ask users to configure a port.
- GitHub Actions builds for web, Android APK, and self-contained Windows desktop app; tagged releases attach APK and Windows ZIP.

## Build and install

See [README.md](README.md) for Android installation, Windows desktop setup, pairing, controls, release downloads, and troubleshooting.

## Remaining device-specific checks

- Verify discovery and input on a real Redmi 12C and Windows PC over the same Wi-Fi network.
- Virtual gamepad input requires the separate ViGEmBus driver; keyboard and mouse controls work without it.
- Windows Firewall must allow the desktop host on a trusted private network for phone-to-PC connections.
- Connections use local unencrypted WebSockets and should stay on a trusted network.
