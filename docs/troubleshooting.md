# Troubleshooting

## The phone cannot find the PC

- Keep both devices on the same private Wi-Fi. Guest networks and router client-isolation settings often block local device traffic.
- On Android, allow Nearby devices permission. Tap **Scan** again after granting it.
- Allow Phone Controller through Windows Firewall on private networks only.
- If discovery still fails, use the desktop's PC IP and TLS fingerprint in the Android app. The app does not expose a port field.
- Some older Android versions need Wi-Fi multicast reception for DNS-SD. The app requests it during its eight-second scan.
- If the desktop app was restarted and TLS verification fails, use **Scan or try again** to discover its new certificate, compare the new verification code, and enter the currently displayed PIN. The phone now clears the stale PIN and fingerprint before rescanning.

## The desktop says HOST ERROR or pairing fails immediately

- Install the current Windows download from the GitHub release page. Version 1.2.1 fixes a Windows Schannel TLS server-key issue that could close connections before pairing.
- Allow Phone Controller through Windows Firewall on private networks only. If another copy was already running, close it and reopen the current app.
- Check `%LOCALAPPDATA%\PhoneController\logs\host.log` for Kestrel TLS errors and `app.log` for desktop exceptions.

## The PIN is rejected or expired

- Read the currently shown PIN from the desktop. It expires after five minutes and changes after a successful pairing.
- After five incorrect attempts from one source IP, wait five minutes or generate a new PIN on the desktop.
- A phone that has disconnected must be approved again. The desktop does not remember paired devices.

## TLS verification fails

- Run a new scan and select the current PC entry; its certificate changes when the desktop app restarts.
- Compare the eight-character code on both devices. Do not continue if it differs.
- For a manual address, copy the full SHA-256 fingerprint from the desktop. Remove any stale fingerprint from a previous run.
- Do not disable certificate checking or switch the controller back to unencrypted WebSockets.

## Keyboard or mouse input is ignored

- Keep the desktop host running and check that the connected phone name appears in the desktop window.
- Windows blocks `SendInput` from controlling programs running at a higher privilege level. Run Phone Controller at the same privilege level as the target app.
- The phone's keyboard and gameplay controls send physical key down/up events; Unicode text is reserved for the separate text message path. Hold Roblox WASD or Letter Key controls while the game needs a sustained key press.
- Some games filter injected input. If a key works in a text field but not gameplay, check that the target game allows synthetic input and that the correct game window has focus.
- Punctuation uses the standard Windows virtual-key positions and depends on the active Windows keyboard layout.
- On the phone, check that the touchpad recognizes taps and movement. Disconnect and reconnect to release all held keys and mouse buttons.

## Gamepad is unavailable

- The optional ViGEmBus driver must already be installed and working. Press **Retry** in the desktop dashboard after driver installation or restart.
- ViGEmBus has been archived by its maintainer and is no longer actively maintained. The project does not install the driver automatically. Keyboard and mouse do not depend on it.
- In the phone gamepad, use **Edit layout** to reposition or resize controls. **Reset** restores the default positions and scale.

## Android APK installation is blocked

- On Xiaomi/Redmi devices, `INSTALL_FAILED_USER_RESTRICTED: Install canceled by user` can mean USB installation is blocked by the phone. Xiaomi documents **Settings > Apps > Permissions > Install via USB** in its [HyperOS guide](https://gl123.alsgp0.mi-fds.com/gl123/Generic%20User%20Guide%20for%20HyperOS/Generic%20User%20Guide%20for%20HyperOS%20%28final%E4%BA%A4%E4%BB%98%29_1.11%E6%9B%B4%E6%96%B0.pdf#page=143).
- Accept the installation request on the phone if Android displays one. Do not uninstall the current version until the replacement is ready to install; uninstalling removes saved layouts and appearance preferences.

## ADB does not list the phone

- Install Android Platform Tools and confirm that `adb.exe` is on `PATH` or under `ANDROID_SDK_ROOT` / `ANDROID_HOME`.
- Use a USB cable that supports data, unlock the phone, enable USB debugging, and accept the PC authorization dialog.
- In Android Wireless debugging, pair first using the pairing endpoint and pairing code; then connect separately using the connection endpoint.
- The desktop **Phone Screen** status reports missing ADB/scrcpy tools, unauthorized devices, and failed commands.

## Phone mirror does not respond to PC mouse or keyboard

- Click inside the mirrored screen to give the embedded scrcpy window focus before typing or tapping.
- Confirm the phone appears as authorized in ADB and that its screen is unlocked.
- On Redmi/Xiaomi devices, enable **Developer options > USB debugging (Security settings)**, reboot, and reconnect. Android may require this additional vendor setting before allowing injected input.
- The phone app's Mouse panel controls the PC cursor; scrcpy controls the phone screen. They are separate input paths.

## Roblox or Letter Key controls disconnect the phone

- Update the Windows desktop app to version 1.4.1. This fixes the User32 scan-code lookup used by WASD, Shift, Space, and Letter Key controls.
- Keep the Roblox window focused on the PC. Android key-down is sent while a control is held and key-up is sent when released.
- If a future input message fails, the desktop logs the fault as an input error and keeps the paired session alive; it should not require entering the PIN again.

## scrcpy does not start or the mirror disappears

- Install a Windows build from the official scrcpy release page. Keep `scrcpy.exe` with its supporting files, or add it to `PATH`.
- Start the mirror only after ADB reports the device state as `device` (not `unauthorized` or `offline`).
- The app reparents scrcpy's existing window for integrated/separate viewing. If Windows or a device driver closes that window, stop the session and start it again.
- USB or wireless debugging must remain enabled while mirroring. Disconnect from the desktop tab to stop the scrcpy process.

## Phone audio is not heard on the PC

- scrcpy audio forwarding requires Android 11 or newer; Android 12+ generally works without extra steps.
- On Android 11, unlock the phone before starting mirroring.
- Some apps prevent Android playback capture. If audio is unavailable, scrcpy continues mirroring video.
- The desktop starts scrcpy with audio enabled by default; check Windows output device and volume.
