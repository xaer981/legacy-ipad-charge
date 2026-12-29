# Changelog

## 0.5.0

- Added a 2.4 A option to the Windows app and the Windows and Linux CLI. The default stays at 2 A for daily use and 1 A for trials. All options use the same saved USB port rating.
- Hovering over a disabled charging limit now shows the saved port rating and how to change it, including when to restore 0.5 A first.
- Added battery level, signed battery current and charging status to the Windows app and tray when iOS shares the data over Apple USB. No SSH connection is needed.
- Separated the active USB limit from battery status so a draining battery is visible even when the iPad reports a higher limit.

## 0.4.1

- Renamed **Apply on reconnect** to **Apply automatically**. The saved limit works at app startup and on every matching connection. The app now shows when a manual override pauses it.
- Closing the Windows app now asks whether to keep it running in the system tray. Select **Remember my choice** to skip the prompt next time. Change it in **Device details → When I close the window**.
- **Start with Windows** now starts in the tray. If you enabled it in an earlier version, switch it off and back on in the new app. **Exit** in the tray still quits directly.

## 0.4.0

- Install the per-device charging filter from the Windows desktop app. The app checks the libusb-win32 1.4.0.2 ZIP against a pinned SHA-256 hash and requests administrator approval for setup.
- Follow the reconnect instructions in the window. **Device details** shows the rollback file and lets you remove a recorded installation. [Setup and recovery](docs/libusb-charge.md#install-the-device-filter)
- The manual CLI workflow remains available. Linux charging behavior is unchanged.

## 0.3.0

- Added automatic Microsoft WPD detection to Windows filter setup and charging. The GUI and CLI can change the limit without Apple software. [Windows setup](docs/libusb-charge.md#microsoft-wpd)
- Added Windows desktop controls for port confirmation, daily charging, restore and optional charging on reconnect. Live USB readings require Apple software. Without them the GUI labels the last successful request as unverified.
- Added Windows startup, tray controls and [keyboard shortcuts](docs/libusb-charge.md#windows-desktop-app). Run the GUI without arguments. CLI commands go to `legacy-ipad-charge.exe`.
- Choose the [light or dark theme](README.md#windows-desktop-app), or follow the Windows setting.
- The GUI shows an active CLI trial and can stop it. A manual limit or a restore takes priority over automatic charging until the iPad reconnects. Detected Windows guests allow manual use only.
- Recheck the USB path and device after opening the charging handle and before raising the limit.
- Verified 1 A and 2 A CLI trials and a manual 1 A GUI check with Microsoft WPD in a Windows 11 VM. Native Windows WPD and native Linux charging still need hardware testing. [Measurements and limitations](docs/compatibility.md#microsoft-wpd-in-a-windows-vm)
- Verified manual and automatic 2 A requests on an iPad with Apple USB, including restore, reconnect, GUI restart and timed CLI trials. [Desktop app results](docs/compatibility.md#windows-desktop-app-and-cli)

## 0.2.0

- Added a Linux x64 CLI using the system `libusb-1.0` with the same charging and telemetry commands as Windows. The packaged CLI requires an identifiable native USB path to request more current. [Linux setup](docs/linux.md)
- Added descriptions to `--help` and detailed help for individual commands, such as `charge trial --help`.
- Added parallel quick starts for Windows and Linux, from checking the USB port through a timed trial and daily charging. [Windows setup](README.md#quick-start-windows) · [Linux setup](README.md#quick-start-linux)
- Added Linux build, test, and packaging checks alongside the Windows workflow.

### Downloads

| Platform | Package | Checksum file |
| --- | --- | --- |
| Windows x64 | `legacy-ipad-charge-windows-x64.zip` | `SHA256SUMS.txt` |
| Linux x64 | `legacy-ipad-charge-linux-x64.tar.gz` | `legacy-ipad-charge-linux-x64.tar.gz.sha256` |

The Windows charging workflow was tested on an iPad 2 GSM. On Kali WSL, a separate libusb probe verified the Apple charging request at 1 A and 2 A. The Linux build and CLI were checked in Kali WSL, and testing charging with the packaged CLI on native Linux is pending. [Test results](docs/compatibility.md)

## 0.1.0

First release with one Windows x64 executable for setup, charging, and diagnostics. [Release notes](https://github.com/xaer981/legacy-ipad-charge/releases/tag/v0.1.0)
