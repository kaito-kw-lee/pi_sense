<h1 align="center">Pi Sense</h1>

<p align="center"><strong>English</strong> · <a href="README.ko.md">한국어</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a></p>

<p align="center">
  <strong>Play Android games with a USB keyboard and mouse.</strong><br>
  Raspberry Pi turns your keystrokes and mouse movements into Bluetooth gamepad input.
</p>

<p align="center">
  <kbd>Raspberry Pi 4B</kbd>  <kbd>Bluetooth Classic HID</kbd>  <kbd>Android</kbd>  <kbd>Windows · .NET 8</kbd>
</p>

<p align="center">
  <a href="#quick-start">Quick start</a> ·
  <a href="#default-controls">Default controls</a> ·
  <a href="#windows-app-setup">Windows app setup</a> ·
  <a href="#commands">Commands</a> ·
  <a href="#troubleshooting">Troubleshooting</a>
</p>

![A Raspberry Pi sends keyboard and mouse input to an Android phone as a gamepad](docs/images/hero.png)

**Move with WASD and look around with the mouse.** Use an Android game or test app with gamepad support. To use the defaults, [install Pi Sense and pair your phone](#quick-start).

- **[Button mapping](#change-button-mappings)** — Add a second key for an action or use the mouse side buttons.
- **[Camera control](#adjust-sticks-and-sensitivity)** — Adjust horizontal and vertical sensitivity separately and set how quickly the stick recenters.
- **[Game presets](#game-presets)** — Keep mappings and sensitivity on your PC. Pick a preset and select **Write to Pi** when switching games.

## How it works

**Dashed lines** show configuration changes. **Solid lines** trace the input path during play.

![Windows saves a profile to the Pi, which converts USB input to Bluetooth gamepad signals for Android](docs/images/en/architecture.svg)

| Step | Action | What happens |
| --- | --- | --- |
| 1 | Edit | Choose bindings and sensitivity in the Windows app. |
| 2 | Send | **Write to Pi** sends the profile over HTTPS on your local network. |
| 3 | Apply | The Pi Sense service saves and applies the profile. |
| 4 | Convert | By default, pressing **Space** on the Pi keyboard generates **×**. |
| 5 | Transmit | The Pi sends the signal to the paired phone over Bluetooth Classic HID. |
| 6 | Play | A compatible Android game receives the **×** button press. |

> [!TIP]
> **Skip steps 1–3 to use the defaults.** Once you write a profile, you can turn off the PC. The Pi loads it on every boot.

## Hardware and connections

![Pi 4B USB ports, power, phone and optional PC connections](docs/images/en/hardware-setup.svg)

| Item | Setup |
| --- | --- |
| [Raspberry Pi 4 Model B](https://www.raspberrypi.com/products/raspberry-pi-4-model-b/) | Use 64-bit Raspberry Pi OS Lite with SSH and internet access. |
| Keyboard and mouse | Use wired devices or 2.4 GHz receivers in the black USB 2.0 ports. Bluetooth-only inputs are unsupported. |
| Power | Connect a USB-C power adapter and wait for the Pi to boot. |
| Android phone | Enable Bluetooth and open a gamepad tester. |
| Windows PC (optional) | Use the same trusted network as the Pi while configuring it. |

> [!WARNING]
> **Check SSH access first.** Installation restarts Bluetooth and can drop existing connections. Pi Sense takes exclusive control of the selected keyboard and mouse while running.

## Quick start

### 1. Install on the Pi

From your PC, replace `user` and `raspberrypi.local` with your username and the Pi’s hostname or IP address.

```sh
ssh user@raspberrypi.local
```

In the **Pi SSH session**, run the following. Skip the first two lines if Git is installed.

```sh
sudo apt update
sudo apt install -y git
git clone https://github.com/kaito-kw-lee/pi_sense.git
cd pi_sense
bash scripts/check.sh
sudo bash scripts/install.sh
sudo pi-sense status
```

Look for `active (running)` and `SDP registered`. Before pairing, `bonded=False` is normal.

### 2. Pair your phone

Run this on the Pi, or use **Bluetooth → Pair new phone** in the [connected Windows app](#connect-the-windows-app).

```sh
sudo pi-sense pair
```

1. **Within 90 seconds**, scan for new Bluetooth devices on Android and select **Pi Sense**.
2. Verify the requesting phone. If a number appears, compare it on both screens.
3. Accept on the phone. Then type `yes` on the Pi or click **Pair** in Windows. One of those two confirmations is enough.

<details>
<summary>Show the pairing prompt</summary>

![Example phone, comparison code and pairing buttons](docs/images/en/pairing.png)

The device and number are examples. Select **Reject** if the numbers differ.

</details>

### 3. Test input

```sh
sudo pi-sense status
```

Check for `connected` set to `true` and two entries in `channels`. Windows shows **Bluetooth → HID channels 2 / 2**.

<p align="center">
  <img src="docs/images/en/bluetooth.png" width="720" alt="Bluetooth page with two active HID channels">
</p>

*Screenshots use offline test data. “Test phone” is simulated. “Offline” refers to the Windows app’s connection to the Pi.*

In the Android tester, **W** should move the left stick up and **Space** should activate ×. Move the mouse and stop. The right stick should recenter.

The Pi reconnects automatically on boot. After 60 seconds, select **Pi Sense** from Android’s paired devices if needed.

## Default controls

![Default stick, face button and mouse bindings](docs/images/en/key-mapping.svg)

| Keyboard and mouse | Gamepad |
| --- | --- |
| W / A / S / D | Left stick up / left / down / right |
| Mouse movement or I / J / K / L | Right stick |
| Arrow keys | D-pad |
| Space / C / R / E | × / ○ / □ / △ |
| Left / right click | R2 / L2 |
| Mouse side buttons `BTN_SIDE` / `BTN_EXTRA` | R1 / L1 |
| Left Shift / middle click | L3 / R3 |
| Esc / F2 | Options / Create |
| Tab / F1 / M | Touchpad click / PS / mute |

Based on the [default FPS profile](pi/default.json). Special button support varies by phone and game.

## Windows app setup

### Connect the Windows app

**Language** is at the top of **Connection & Status**. The app starts in English and remembers your selection on this PC. You can change languages before connecting.

1. Install Git and [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Run these commands in PowerShell. If you already cloned the repository, start with `dotnet` in its folder.

   ```powershell
   git clone https://github.com/kaito-kw-lee/pi_sense.git
   cd pi_sense
   dotnet publish desktop -c Release -o dist/windows
   .\dist\windows\PiSense.exe
   ```

2. Find the **PC enrollment code** and certificate fingerprint printed at the end of installation. The single-use code expires in five minutes. To get another, run this **on the Pi**.

   ```sh
   sudo pi-sense enroll
   ```

3. In **Connection & Status**, enter the Pi hostname or IPv4 address and the code. Select **Connect**. Approve only if the fingerprint matches the Pi terminal exactly.

![Language, hostname and one-time enrollment code](docs/images/en/connection.png)

Next time, reuse the hostname and leave the code blank. Enrolling another PC revokes the previous one. Phone pairing uses a different code.

### Select input devices

Leave both on **Auto** for one keyboard and mouse. Otherwise choose each under **Input Devices**. With identical devices, reuse the original USB ports.

<details>
<summary>Show device selection</summary>

![Keyboard and mouse selectors and USB device list](docs/images/en/devices.png)

</details>

### Game presets

In **Button Mapping → Game presets**, select **Zenless Zone Zero**. This loads mappings, sensitivity, stick and trigger settings, report interval and return time while keeping your device selections.

![Zenless Zone Zero preset selected](docs/images/en/mapping.png)

| Zenless Zone Zero action | Keyboard and mouse | Output |
|---|---|---|
| Move / camera | WASD / mouse movement | Left / right stick |
| Basic attack / dodge | Left click / right click or left Shift | □ / × |
| Special / ultimate / character ability | E / Q / R | △ / R2 / ○ |
| Next / previous character | Space / C or the two mouse side buttons | R1 / L1 |
| Lock on / interact | Middle click / F | R3 / × |

In-game controller settings affect these actions. F and dodge both send ×. The game interprets it in context.

- **Save** overwrites the selected preset, including the built-in preset. **Revert changes** reloads the last save.
- A built-in override shows **Modified**. Confirming **Manage → Restore defaults** removes the saved override and current edits.
- **Save as new** creates a preset from your edits. **Manage** duplicates saved presets and lets you rename or delete your own.
- Presets live in `%LOCALAPPDATA%\PiSense\Presets`. **Write to Pi** applies only the current configuration. Save the preset separately to keep PC edits.
- **Profile → Load defaults** restores FPS settings. [Full profile files](#save-and-apply-profiles) include device selections.

### Change button mappings

To add another key for × alongside Space in the FPS profile, follow these steps.

1. Click **×** on the diagram or select **CROSS** in the output list.
2. Choose a gray key in **Input layout**, or select **Detect** and press the key on the **Pi keyboard**.
3. Select **Assign**. The key turns green. Hover over it to see the action.
4. To remove Space, click the green **Space** key and choose **Delete**. Use **Change** to reassign it.
5. Select **Write to Pi**.

Reassigning a key replaces its old mapping. Multiple keys can send the same button.

### Adjust sticks and sensitivity

![Right stick, radial skip, axis sensitivity and timing](docs/images/en/sensitivity.png)

| Setting | Default | Adjustment |
| --- | --- | --- |
| Mouse movement | Right stick | Select the stick that controls the camera. |
| X / Y sensitivity | 3.00 / 3.00 | Lower the value for any axis that feels too fast. |
| Dead zone | Radial skip, 20 | Adjust gradually if small movements are ignored. |
| Scale from first count | On | Apply sensitivity to the first count of each report during dead zone compensation. |
| Report interval | 4 ms | Check for missed ticks and stutter when testing 2 ms. |
| Return mode | Instant | Clear mouse output on the first idle report. Excess motion beyond full tilt is discarded. |
| Return time | 8 ms when timed | Set above the report interval. For stutter with a 125 Hz mouse, try **Timed** at 10 ms. |

**Upgrading?** Update the Pi service and app together. Older profiles and presets retain their behavior. Enable **Scale from first count**, choose **Instant**, then **Write to Pi**. Save the PC preset separately.

**Still turning slowly?** Map a key to `RS_RIGHT` with stick tilt 128. Compare holding it with a quick swipe right. If both are slow, raise in-game controller sensitivity. At full tilt, higher Pi sensitivity cannot increase turn speed.

### Save and apply profiles

![Profile files, restore and Write to Pi controls](docs/images/en/profile.png)

- **Save as** stores a file on your PC. Use **Open file** to load another game’s settings.
- **Write to Pi** applies the settings. Once the version increases, you can turn off the PC. Mapping and sensitivity changes require no new pairing.
- If disconnected during a write, reconnect and **Read from Pi** to verify the version. Use **Restore previous version** to roll back.

## DualSense mode

Switch between Generic HID and DualSense under **Bluetooth → Controller mode**. For an existing installation, update the app and run `sudo bash scripts/install.sh --update` once from the latest source directory on the Pi.

1. Select **DualSense → Change mode**. If paired, verify the phone’s name and address before selecting **Forget and change mode**. This removes the pairing on the Pi.
2. Bluetooth and Pi Sense restart. The app retries for up to 45 seconds using existing credentials. Mappings and presets stay intact.
3. Once applied, forget **Pi Sense** on Android. Select **Pair new phone**, then choose **Wireless Controller** on Android within 90 seconds and verify the number.
4. To return to Generic HID, forget **Wireless Controller** and pair **Pi Sense**. Verify the mode, both HID channels and game input. DualSense compatibility varies by device and game.

If switching fails, the Pi tries to restore the previous mode. Removed pairings stay deleted. See [recovery instructions (Korean)](docs/SETUP_KO.md) if reconnection fails.

**To switch over SSH**

1. Forget the previous gamepad on Android.
2. Run these on the Pi. Check the address shown by `forget` and confirm with `yes`.

   ```sh
   sudo pi-sense forget
   sudo pi-sense mode dualsense
   sudo pi-sense pair
   ```

3. Pair **Wireless Controller** and test sticks, triggers and buttons. For the default mode, replace the second command with `sudo pi-sense mode generic`.

## Commands

Run these on the Pi over SSH.

| Task | Command |
| --- | --- |
| Check status and recent logs | `sudo pi-sense status` |
| Issue a PC enrollment code | `sudo pi-sense enroll` |
| Pair or replace a phone | `sudo pi-sense pair` |
| Retry for 60 seconds | `sudo pi-sense connect` |
| Disconnect and stop retries | `sudo pi-sense disconnect` |
| Verify and forget a device | `sudo pi-sense forget` |
| Send test input until Enter | `sudo pi-sense demo` |
| Use keyboard and mouse locally | `sudo systemctl stop pi-sense` |
| Resume input forwarding | `sudo systemctl start pi-sense` |

## Troubleshooting

<details>
<summary>Android cannot find Pi Sense</summary>

Check paired devices first. For a new phone, scan within 90 seconds of `sudo pi-sense pair`. DualSense appears as **Wireless Controller**. Only the newly selected phone receives input after replacement.

</details>

<details>
<summary>Connected but no input in the game</summary>

1. Check both HID channels with `sudo pi-sense status`.
2. Open a gamepad tester on Android and run `sudo pi-sense demo` on the Pi. After reconnection, watch for × followed by right-stick motion. Press Enter to stop. USB input pauses during the demo.
3. If only the demo works, check **Input Devices** and receiver mode. If real input works in the tester, check the game’s controller support and settings.

</details>

<details>
<summary>The Windows app cannot connect</summary>

Try the LAN IPv4 address from `hostname -I` on the Pi. Check the network, service and firewall access from the PC to TCP 8743. Do not forward this port on your router.

</details>

<details>
<summary>Update or restore the original Bluetooth configuration</summary>

For Git installations, run this inside the Pi repository. Use `--update` only after initial installation because it skips OS packages.

```sh
git pull --ff-only
sudo bash scripts/install.sh --update
sudo pi-sense status
```

Run `sudo pi-sense disable` to stop automatic startup and restore Bluetooth settings. Profiles and pairing records are retained.

</details>

## Developer resources

[Setup and recovery](docs/SETUP_KO.md) · [Hardware verification](docs/VERIFICATION.md) · [Implementation plan](IMPLEMENTATION_PLAN.md) (all in Korean)

<details>
<summary>Components and local tests</summary>

The Rust [core](core/src/lib.rs) calculates stick values and builds HID reports. The [Pi service](pi) manages USB, Bluetooth, profiles and the management API. The [Windows app](desktop) uses .NET 8 WPF.

Windows tests require .NET 8 SDK, MSVC build tools, Rust, Python 3.11 or later and the OpenSSL CLI.

```powershell
dotnet publish desktop -c Release -o dist/windows
dotnet run --project desktop -c Debug -- --render-test .tools/screens
cargo test --manifest-path core/Cargo.toml --offline
cargo build --manifest-path core/Cargo.toml --release --offline
python -B -m unittest discover -s tests -v
python -B tests/windows_client.py
```

The Windows client test briefly uses local TCP 8743. On the Pi, test the pairing agent with `dbus-run-session -- python3 -B tests/agent_bus.py`.

</details>
