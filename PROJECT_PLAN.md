# Phone Controller project status

## Current implementation

- Windows desktop host and Android controller app with keyboard, mouse, and virtual Xbox gamepad controls.
- Phone PIN pairing with short expiration, attempt throttling, pinned TLS, short verification code, and desktop approval for each session.
- Android DNS-SD discovery of compatible Phone Controller hosts.
- Windows ADB device/service scanning and actual scrcpy screen mirroring over authorized USB or wireless ADB.
- Integrated and separate mirror views reuse one scrcpy process/window.
- Android theme, accent, font, text-size, and saved gamepad layout customization.
- Build and install instructions in `README.md`; detailed pairing steps in `docs/connection-guide.md`; troubleshooting in `docs/troubleshooting.md`.

## Confirmed crash finding

Windows Error Reporting contained a prior unhandled port-bind exception when two desktop instances started together. The new desktop process uses a single-instance mutex and handles host startup failures. No available event-log record tied the mouse/gamepad report to a specific native input exception; those paths now validate input and contain driver failures.

## Device validation still needed

- Install the current APK on the Redmi 12C and verify Nearby devices permission, discovery, PIN expiry, TLS code confirmation, and keyboard/mouse/gamepad input.
- Install Android Platform Tools and scrcpy on Windows, authorize the phone over USB, and verify mirroring and same-session window switching.
- Verify the optional ViGEmBus driver installation on Windows if virtual Xbox input is needed.

See `TECHNICAL_DOCUMENTATION.md` for component boundaries, security details, limitations, and build validation.
