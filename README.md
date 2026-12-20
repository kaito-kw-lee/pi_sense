<h1 align="center">Pi Sense</h1>

<p align="center">
  <a href="https://github.com/kaito-kw-lee/pi_sense/releases/latest"><img src="https://img.shields.io/badge/release-v0.1.0-blue" alt="Release v0.1.0"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20x64-0078D6" alt="Windows x64">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT License"></a>
</p>

<p align="center">
  <strong>English</strong> · <a href="docs/readme/README.ko.md">한국어</a> · <a href="docs/readme/README.zh-CN.md">简体中文</a> · <a href="docs/readme/README.ja.md">日本語</a><br>
  <a href="https://github.com/kaito-kw-lee/pi_sense/releases/latest"><strong>↓ Download Pi Sense for Windows (x64)</strong></a>
</p>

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
  <a href="#commands">Commands</a> ·
  <a href="#troubleshooting">Troubleshooting</a>
</p>

![A Raspberry Pi sends keyboard and mouse input to an Android phone as a gamepad](docs/images/hero.png)

**Move with WASD and look around with the mouse.** Use an Android game or test app with gamepad support. Start by [installing Pi Sense on the Pi](#quick-start).

- **[Button mapping](#6-change-button-mappings)** — Add a second key for an action or use the mouse side buttons.
- **[Camera control](#7-adjust-sticks-and-sensitivity)** — Adjust horizontal and vertical sensitivity separately and set how quickly the stick recenters.
- **[Game presets](#5-game-presets)** — Keep mappings and sensitivity on your PC. Pick a preset and select **Write to Pi** when switching games.

## How it works

**Dashed lines** show configuration changes. **Solid lines** trace the input path during play.

![Windows saves a profile to the Pi, which converts USB input to Bluetooth gamepad signals for Android](docs/images/en/architecture.svg)

| Step | Action | What happens |
| --- | --- | --- |
| 1 | Edit | Choose bindings and sensitivity in the Windows app. |
| 2 | Send | **Write to Pi** sends the profile over HTTPS on your local network. |
| 3 | Apply | The Pi Sense service saves and applies the profile. |
| 4 | Convert | By default, pressing **Space** on the Pi keyboard generates **A**. |
| 5 | Transmit | The Pi sends the signal to the paired phone over Bluetooth Classic HID. |
| 6 | Play | A compatible Android game receives the **A** button press. |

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

### 2. Test input

```sh
sudo pi-sense status
```

Check for `connected` set to `true` and two entries in `channels`.

### 3. Connect the Windows app

**Language** is at the top of **Connection & Status**. The app starts in English and remembers your selection on this PC. You can change languages before connecting.

1. [Download the latest Windows x64 ZIP](https://github.com/kaito-kw-lee/pi_sense/releases/latest) under **Assets**. Extract the entire ZIP and run `PiSense.exe` in the `PiSense` folder. The .NET runtime is included.

2. Find the **PC enrollment code** and certificate fingerprint printed at the end of installation. The single-use code expires in five minutes. To get another, run this **on the Pi**.

   ```sh
   sudo pi-sense enroll
   ```

3. In **Connection & Status**, enter the Pi hostname or IPv4 address and the code. Select **Connect**. Approve only if the fingerprint matches the Pi terminal exactly.

![Language, hostname and one-time enrollment code](docs/images/en/connection.png)

Next time, reuse the hostname and leave the code blank. Enrolling another PC revokes the previous one. Phone pairing uses a different code.

### 4. Select input devices

Leave both on **Auto** for one keyboard and mouse. Otherwise choose each under **Input Devices**. With identical devices, reuse the original USB ports.

<details>
<summary>Show device selection</summary>

![Keyboard and mouse selectors and USB device list](docs/images/en/devices.png)

</details>

### 5. Game presets

In **Button Mapping → Game presets**, select **Zenless Zone Zero**. This loads mappings, sensitivity, stick and trigger settings, report interval and return time while keeping your device selections.

![Zenless Zone Zero preset selected](docs/images/en/mapping.png)

| Zenless Zone Zero action | Keyboard and mouse | Output |
|---|---|---|
| Move / camera | WASD / mouse movement | Left / right stick |
| Basic attack / dodge | Left click / right click or left Shift | X / A |
| Special / ultimate / character ability | E / Q / R | Y / RT / B |
| Next / previous character | Space / C or the two mouse side buttons | RB / LB |
| Lock on / interact | Middle click / F | RS / A |

In-game controller settings affect these actions. F and dodge both send A. The game interprets it in context.

- **Save** overwrites the selected preset, including the built-in preset. **Revert changes** reloads the last save.
- A built-in override shows **Modified**. Confirming **Manage → Restore defaults** removes the saved override and current edits.
- **Save as new** creates a preset from your edits. **Manage** duplicates saved presets and lets you rename or delete your own.
- Presets live in `%LOCALAPPDATA%\PiSense\Presets`. **Write to Pi** applies only the current configuration. Save the preset separately to keep PC edits.
- **Profile → Load defaults** restores FPS settings. [Full profile files](#8-save-and-apply-profiles) include device selections.

### 6. Change button mappings

To add another key for A alongside Space in the FPS profile, follow these steps.

1. Click **A** on the diagram or select **A** in the output list.
2. Choose a gray key in **Input layout**, or select **Detect** and press the key on the **Pi keyboard**.
3. Select **Assign**. The key turns green. Hover over it to see the action.
4. To remove Space, click the green **Space** key and choose **Delete**. Use **Change** to reassign it.
5. Select **Write to Pi**.

Reassigning a key replaces its old mapping. Multiple keys can send the same button.

### 7. Adjust sticks and sensitivity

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

### 8. Save and apply profiles

![Profile files, restore and Write to Pi controls](docs/images/en/profile.png)

- **Save as** stores a file on your PC. Use **Open file** to load another game’s settings.
- **Write to Pi** applies the settings. Once the version increases, you can turn off the PC. Mapping and sensitivity changes require no new pairing.
- If disconnected during a write, reconnect and **Read from Pi** to verify the version. Use **Restore previous version** to roll back.

## Default controls

![Default stick, face button and mouse bindings](docs/images/en/key-mapping.svg)

| Keyboard and mouse | Gamepad |
| --- | --- |
| W / A / S / D | Left stick up / left / down / right |
| Mouse movement or I / J / K / L | Right stick |
| Arrow keys | D-pad |
| Space / C / R / E | A / B / X / Y |
| Left / right click | RT / LT |
| Mouse side buttons `BTN_SIDE` / `BTN_EXTRA` | RB / LB |
| Left Shift / middle click | LS / RS |
| Esc / F2 | Start / Select |
| Tab / F1 / M | Extra 1 / Home / Extra 2 |

Based on the [default FPS profile](pi/default.json). Special button support varies by phone and game.

## Updating an existing installation

Update the Windows app and run `sudo bash scripts/install.sh --update` from the latest source on the Pi. Bluetooth restarts. Pi Sense now uses only Generic HID. Your profiles, presets, PC credentials and phone registration are kept. Games requiring a specific controller may not accept generic input.

If Android still shows the old controller or inputs are wrong, forget the old device on Android. Run `sudo pi-sense forget` on the Pi, confirm the phone address, then run `sudo pi-sense pair` and select **Pi Sense**. Check both HID channels and test A/B/X/Y. Extra 1 and Extra 2 depend on phone and game support.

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

Check paired devices first. For a new phone, scan within 90 seconds of `sudo pi-sense pair`. Only the newly selected phone receives input after replacement.

</details>

<details>
<summary>Connected but no input in the game</summary>

1. Check both HID channels with `sudo pi-sense status`.
2. Open a gamepad tester on Android and run `sudo pi-sense demo` on the Pi. After reconnection, watch for A followed by right-stick motion. Press Enter to stop. USB input pauses during the demo.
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

[Setup and recovery](docs/SETUP_KO.md) · [Hardware verification](docs/VERIFICATION.md) (both in Korean)

<details>
<summary>Build the Windows app from source</summary>

Install Git and [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Run these commands in PowerShell. If you already cloned the repository, start with `dotnet` in its folder.

```powershell
git clone https://github.com/kaito-kw-lee/pi_sense.git
cd pi_sense
dotnet publish desktop -c Release -o dist/windows
.\dist\windows\PiSense.exe
```

</details>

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

## Disclaimer

Pi Sense is an independent open-source project. It is not affiliated with, endorsed by, or sponsored by Sony Interactive Entertainment, Raspberry Pi Ltd, or any game publisher.

Before using Pi Sense, check whether your game and platform allow input conversion. A preset does not imply permission to use it. You are responsible for following the applicable rules.

To the extent permitted by law, the authors are not liable for account restrictions or suspensions, data loss, or hardware damage resulting from use of Pi Sense.

## Trademarks

- Raspberry Pi is a trademark of Raspberry Pi Ltd.
- PlayStation and DualSense are trademarks or registered trademarks of Sony Interactive Entertainment Inc.
- The Bluetooth® word mark is a registered trademark of Bluetooth SIG, Inc.
- All other trademarks belong to their respective owners.

## License

Pi Sense is licensed under the [MIT License](LICENSE).
