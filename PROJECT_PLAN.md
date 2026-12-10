# Implementation plan

## Architecture

- Android phone controller: Kotlin + Jetpack Compose.
- Windows desktop service: C# / .NET 8, local HTTP for static files and WebSockets for input messages.
- Optional browser client: React + TypeScript + CSS.
- Shared JSON protocol: `protocol/messages.json`.

## Included in this rebuild

- Six-digit pairing with a desktop approval prompt.
- Android connect screen and Keyboard, Mouse, and Gamepad mode screens.
- React browser client served from the desktop host when built.
- Windows keyboard/mouse input via SendInput.
- GitHub Actions jobs to build Android APK, Windows host, and web assets.

## Remaining before a production release

- TLS/WSS certificate provisioning and trusted pairing storage.
- Windows tray UI and installer.
- Test the ViGEm virtual gamepad adapter and document driver setup.
- QR code scanning and device discovery.
- Run the builds on real Android and Windows devices and refine based on those results.
