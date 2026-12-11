# Connection guide

## Pairing the phone controller

1. Start Phone Controller on Windows. Keep the window open.
2. On the phone, grant Nearby devices permission when Android asks. This permission is used for local DNS-SD discovery.
3. Select the matching Phone Controller PC from the scan results.
4. Compare the eight-character TLS verification code displayed on the PC with the code shown on the phone. Confirm it in the app.
5. Enter the current six-digit PIN.
6. Read the device name, model, and network address in the desktop prompt. Accept only a device you recognize.
7. The desktop shows the connected device. Switch among keyboard, mouse, and gamepad. Disconnect from either app to end control.

The PIN expires after five minutes and is replaced after a successful approval. Five failed PIN attempts from one IP cause a five-minute lockout. The PC asks again for every new session.

## Manual connection

If the scan cannot find the PC, check that both devices are on the same private Wi-Fi. Copy the PC's local IPv4 address and TLS SHA-256 fingerprint from the desktop window. Enter the address and paste the fingerprint in the app, compare its eight-character verification code with the PC, then enter the PIN. The app hides the network port.

## Screen mirroring over USB

1. Install the official [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools) and [scrcpy](https://github.com/Genymobile/scrcpy/releases).
2. On Android, open **Settings > About phone** and tap **Build number** seven times. Android may ask for the lock-screen credential.
3. Open **Developer options** and enable **USB debugging**.
4. Connect the phone to Windows with a data-capable USB cable and unlock it.
5. Accept the **Allow USB debugging?** prompt. Choose the always-allow checkbox only for your own PC.
6. In the desktop app, open **Phone Screen**, click **Scan devices**, select the device with state `device`, and click **Start mirroring**.
7. Click inside the scrcpy screen to focus it, then use the laptop's mouse and keyboard to control the phone. Use **Open separate** to move the same window out of the panel, and **Return here** to embed it again.

If taps or typing are ignored on a Redmi/Xiaomi phone, open **Developer options > USB debugging (Security settings)**, enable it, reboot the phone, and reconnect. This extra MIUI/HyperOS permission may be required for Android to allow injected mouse and keyboard input.

## Wireless ADB

Wireless debugging availability and menus vary by Android version. On Android 11 or newer, connect the phone and PC to the same network, open **Developer options > Wireless debugging**, and choose **Pair device with pairing code**. Copy the pairing IP and port plus the six-digit pairing code into the Phone Screen tab and choose **Pair**. Then enter the separate connection IP and port shown on the Wireless debugging screen and choose **Connect**. Select the newly authorized device and start mirroring.

ADB wireless debugging is separate from Phone Controller's six-digit control PIN. Turn Wireless debugging and USB debugging off after use, especially on public networks. The Phone Controller mouse panel also behaves like a laptop touchpad: one finger moves and taps the pointer, two fingers scroll, two-finger tap right-clicks, and hold-then-move drags.

## Android permission and privacy

The Android app scans only for the `_phonecontroller._tcp` DNS-SD service. Android can require Nearby devices permission (or location permission on older releases) to scan. Older Android versions may require Wi-Fi multicast reception; the app holds that lock only during its brief scan. The app does not request contacts, location, microphone, camera, or storage access.
