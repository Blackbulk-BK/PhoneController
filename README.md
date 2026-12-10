# PhoneController

Local-network keyboard, mouse, and gamepad controls with a native Android app, Windows desktop host, and React/TypeScript browser client.

## Stack

- Android: Kotlin, Jetpack Compose, OkHttp WebSocket
- Desktop: C# / .NET 8, ASP.NET Core WebSockets, Windows SendInput
- Browser: React, TypeScript, Vite, CSS
- Shared protocol: JSON over WebSocket on the local network

The clients connect directly to the desktop host. No cloud service or relay is used.

## Windows desktop

1. Install the .NET 8 SDK.
2. Optional browser client: open `apps/web`, run `npm install`, then `npm run build`.
3. Open `apps/desktop` and run `dotnet run`.
4. The host prints its local address and six-digit code. Approve each phone in the desktop console.

## Android APK

1. Install Android Studio and Android SDK 35.
2. Open `apps/android` in Android Studio and allow Gradle sync.
3. Build with the `app` run configuration or run `gradle assembleDebug`.
4. The APK is written to `apps/android/app/build/outputs/apk/debug/app-debug.apk`.
5. Put the phone and PC on the same Wi-Fi. Enter the desktop address and pairing code, then approve on the PC.

GitHub Actions also builds the APK and publishes it as a workflow artifact on pushes and pull requests. For this build, download the `phonecontroller-android-apk` artifact from the [successful workflow run](https://github.com/Blackbulk-BK/PhoneController/actions/runs/48615369095). The APK is also saved locally at `D:\PhoneController\apk\PhoneController-debug.apk`.

## Example

Start the desktop host; it may show `http://192.168.1.20:8765` and a pairing code. Enter `192.168.1.20`, port `8765`, and that code in the phone app. Approve the request, select Keyboard, Mouse, or Gamepad, and use Disconnect when done.

## Security and current scope

The host requires a short-lived pairing code and desktop approval. This prototype uses unencrypted local WebSocket traffic. Do not expose port 8765 to the internet or use it on public Wi-Fi. Gamepad output uses Nefarius ViGEm.Client and needs the ViGEmBus driver installed separately. That .NET client package is retired, so it may need replacement for future Windows releases; keyboard and mouse work without it.

## Project map

- `apps/android` — Kotlin Android app
- `apps/desktop` — C# Windows host
- `apps/web` — React/TypeScript client
- `protocol` — shared message contract
- `.github/workflows/build.yml` — build and APK artifact workflow
