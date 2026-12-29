# Legacy iPad USB Charging

<p align="center"><strong>Charge an older iPad while it stays connected over USB for data.</strong></p>

<p align="center">
  <a href="https://github.com/xaer981/legacy-ipad-charge/releases"><strong>Downloads</strong></a> ·
  <a href="#windows-desktop-app">Desktop app</a> ·
  <a href="#quick-start-windows">Quick start Windows</a> ·
  <a href="#quick-start-linux">Quick start Linux</a> ·
  <a href="#devices">Devices</a> ·
  <a href="#daily-use">Daily use</a> ·
  <a href="docs/README.md">Documentation</a>
</p>

<p align="center">
  <a href="#quick-start-windows"><img src="https://img.shields.io/badge/Windows-x64-35638c?style=flat-square" alt="Windows x64"></a>
  <a href="#quick-start-linux"><img src="https://img.shields.io/badge/Linux-x64-6c654a?style=flat-square" alt="Linux x64"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-61746c?style=flat-square" alt="MIT license"></a>
  <a href="https://boosty.to/xaer981"><img src="https://img.shields.io/badge/Boosty-support-c97932?style=flat-square" alt="Support on Boosty"></a>
</p>

<p align="center"><img src="docs/assets/battery-current.png" width="680" alt="Median battery current rose from −566 mA to +358 mA during a three-minute trial."></p>
<p align="center"><a href="#test-results">Battery current on an iPad 2 during a 2 A trial on Windows 11</a></p>

## Problem

An older iPad can lose battery charge while plugged into a computer, especially when used as a second screen or dashboard at full brightness. This tool tells supported iPads that more charging current is available on a compatible USB connection while keeping USB data active.

## Before you start

Use one [listed iPad](#devices) and a USB data cable. Jailbreak is optional. The Windows app can read battery current over USB when iOS shares it. Use a USB meter with data passthrough to measure current in the cable. [How to verify charging](docs/README.md#verify-charging)

## Windows desktop app

Set up the charging filter, choose a limit and apply it when your iPad reconnects. Restore 0.5 A at any time. The app follows your Windows theme by default. Choose **Light** or **Dark** under **Device details → Theme**.

**Is the battery gaining charge?** In v0.5.0, check **Battery current** alongside the USB limit. A positive value means **Charging**. A negative value means **Discharging**, even when a higher limit is active. The app shows battery level and current when available through [Apple USB](docs/libusb-charge.md#read-power-from-the-ipad-over-usb). No SSH setup is needed.

<table>
  <tr>
    <th width="50%">Light</th>
    <th width="50%">Dark</th>
  </tr>
  <tr>
    <td><a href="docs/assets/windows-desktop.png"><img src="docs/assets/windows-desktop.png" alt="Light theme. At a 2 A limit the battery is charging at +177 mA."></a></td>
    <td><a href="docs/assets/windows-desktop-dark.png"><img src="docs/assets/windows-desktop-dark.png" alt="Dark theme. Under a heavier load the battery is discharging at −165 mA with the same 2 A limit."></a></td>
  </tr>
</table>
<p align="center">
  <sub>Sample readings with optional Apple telemetry · Click either screenshot to enlarge</sub><br>
  <a href="docs/libusb-charge.md#windows-desktop-app">Desktop guide and keyboard shortcuts</a>
</p>

## Quick start

Both builds include the .NET runtime. [Quick start Windows](#quick-start-windows) · [Quick start Linux](#quick-start-linux)

### Quick start Windows

**You can charge without iTunes or other Apple software.** The GUI and CLI automatically use the iPad's current driver. Keep Microsoft WPD (built into Windows) or an existing Apple USB driver.

| Goal | What you need |
| --- | --- |
| Change the limit in the GUI or CLI | The libusb-win32 filter for this iPad. Confirm the USB connection's rating before raising the limit. |
| Optional live USB and battery readings | The Apple USB driver, Apple Mobile Device Support x64 and a trusted iPad. [Setup with or without iTunes](docs/libusb-charge.md#apple-setup-for-live-readings) |

With [Microsoft WPD](docs/libusb-charge.md#microsoft-wpd), the GUI shows **Last request** after you apply a limit. Check charging on the iPad or with a USB meter.

Tested on Windows 11 x64. [Windows 10 status](docs/libusb-charge.md#windows-10-x64-untested) · [Switch to Linux](#quick-start-linux)

#### 1. Check your USB port

Connect the iPad and check that Windows recognizes it. For the first trial, confirm that the motherboard USB port, cable and every adapter or hub support **1 A at 5 V with USB data**. Stay at the standard USB setting if you can't confirm the rating. [How to check the USB port](docs/README.md#check-the-usb-port)

> [!TIP]
> In my setup, a **USB-A → USB-C adapter** let me use the iPad's original USB-A data cable with a higher-current USB-C port on my PC. Check the ratings of the specific port and adapter you use.

#### 2. Open the Windows app

Get `legacy-ipad-charge-windows-x64.zip` from [Releases](https://github.com/xaer981/legacy-ipad-charge/releases), [check its hash](docs/libusb-charge.md#verify-the-downloads) and extract it. Open **`legacy-ipad-charge-gui.exe`**. Connect one unlocked iPad. If **Device details** shows **Filter ready**, skip to step 4.

In-app filter setup starts with **v0.4.0**. If you have v0.3.0, use the [manual installer](docs/libusb-charge.md#install-from-the-cli) or [build from source](#build-and-test). [Upgrade guide](docs/libusb-charge.md#upgrade-on-windows)

#### 3. Install the filter and reconnect

Select **Install charging filter…**. The app downloads and verifies libusb-win32 1.4.0.2. Approve the Windows administrator prompt and confirm installation for this iPad. The existing USB driver stays in place.

When prompted, unplug the iPad, reconnect it to the **same port** and unlock it. Wait for **Filter ready**. Keep the rollback file shown in **Device details**. [Setup help](docs/libusb-charge.md#install-the-device-filter) · [Remove the filter](docs/libusb-charge.md#remove-the-device-filter)

#### 4. Apply a charging limit

For the first check, select **Confirm port… → 1.0 A → Confirm rating** if your entire connection supports it. Choose **1.0 A**, select **Apply 1.0 A** and check charging and USB data. The limit stays active until you select **Restore 0.5 A** or disconnect. [Daily use](#daily-use) · [Automatic charging](docs/libusb-charge.md#windows-desktop-app)

For [experimental models](docs/compatibility.md), start with the timed CLI trial below.

<details>
<summary>CLI alternative · Manual setup and a 30-second trial</summary>

If you skipped the desktop setup, [install the filter from the CLI](docs/libusb-charge.md#install-from-the-cli). In the app folder, open a regular PowerShell window and run `.\legacy-ipad-charge.exe charge check`. Continue when it reports `PASS`.

Save the verified 1 A limit for this USB connection.

```powershell
.\legacy-ipad-charge.exe charge confirm-port --max-ma 1000
```

After `PORT_LIMIT_SAVED`, start the 30-second trial. Look for `RAISE_OK` and `RESTORE_OK`.

```powershell
.\legacy-ipad-charge.exe charge trial
```

If both messages appear and charging and USB data worked during the trial, enable 1 A without a timer. [Verify charging on the iPad](docs/README.md#verify-charging)

```powershell
.\legacy-ipad-charge.exe charge enable --limit-ma 1000
```

Look for `ENABLE_OK`. To return to 500 mA, run `.\legacy-ipad-charge.exe charge restore`. [Choose a different limit](#daily-use) · [Remove the filter](docs/libusb-charge.md#remove-the-device-filter)

</details>

<details>
<summary>Optional · Show live readings in the GUI</summary>

Use **desktop iTunes for Windows (64-bit)** or install **Apple Mobile Device Support x64** separately. If the GUI already shows the limit and voltage, skip this setup. Available battery readings depend on the iPad and iOS version.

> [!TIP]
> **Prefer to skip iTunes?** Use 7-Zip to extract `AppleMobileDeviceSupport64.msi` from [Apple’s 64-bit desktop installer](https://www.apple.com/itunes/). [Read the setup and trust instructions](docs/libusb-charge.md#apple-setup-for-live-readings) before changing drivers.

</details>

### Quick start Linux

Use a glibc-based Linux x64 system and connect the iPad to a native USB port for charging. **Native Linux charging verification is pending.** Use WSL and virtual machines with USB passthrough for diagnostics. A guest USB path can hide the physical port. [Kali WSL results](docs/compatibility.md#linux) · [Switch to Windows](#quick-start-windows)

#### 1. Check the USB connection

Connect one supported iPad using a USB data cable and unlock it. For the first trial, confirm that the port, cable, and any adapter or hub support **1 A at 5 V with USB data**. [How to check the USB port](docs/README.md#check-the-usb-port)

#### 2. Download and extract the Linux app

Get `legacy-ipad-charge-linux-x64.tar.gz` and `legacy-ipad-charge-linux-x64.tar.gz.sha256` from [Releases](https://github.com/xaer981/legacy-ipad-charge/releases). If the archive isn't listed, [build it from source](docs/linux.md#build-from-source).

In the folder containing both files, check the archive's SHA-256.

```bash
sha256sum -c legacy-ipad-charge-linux-x64.tar.gz.sha256
```

When it reports `OK`, extract the archive and open its folder.

```bash
mkdir -p legacy-ipad-charge-linux
tar -xf legacy-ipad-charge-linux-x64.tar.gz -C legacy-ipad-charge-linux
cd legacy-ipad-charge-linux
```

#### 3. Install libusb

Install your distribution's package for `libusb-1.0.so.0` if it isn't already present. On Debian, Ubuntu, and Kali, use `apt`.

```bash
sudo apt install libusb-1.0-0
```

#### 4. Check device access

Run these commands as your normal user.

```bash
./legacy-ipad-charge devices
./legacy-ipad-charge charge check
```

Continue when `devices` shows the iPad with a non-null `locationPath` and `charge check` reports `PASS`. In detected VMs and on USB/IP paths, `locationPath` is `null`. Use a physical USB port on a supported native Linux controller for charging.

<details>
<summary>Fix a USB permission error</summary>

For an active desktop session managed by systemd, add this rule to `/etc/udev/rules.d/70-legacy-ipad-charge.rules` with administrator permissions. Replace `12a2` with your iPad's product ID from `devices` in lowercase.

```udev
SUBSYSTEM=="usb", ENV{DEVTYPE}=="usb_device", ATTR{idVendor}=="05ac", ATTR{idProduct}=="12a2", TAG+="uaccess"
```

Run `sudo udevadm control --reload`, reconnect the iPad to the same port, and repeat `charge check`. Keep using the same account for charging commands. [USB permissions on headless systems](docs/linux.md#2-check-detection-and-access)

</details>

#### 5. Run a 1 A trial and enable charging

Save the verified 1 A limit for this USB connection.

```bash
./legacy-ipad-charge charge confirm-port --max-ma 1000
```

After `PORT_LIMIT_SAVED`, start the 30-second trial and check for `RAISE_OK` and `RESTORE_OK`.

```bash
./legacy-ipad-charge charge trial
```

If both messages appear and charging and USB data worked during the trial, enable 1 A without a timer. [Verify charging](docs/linux.md#verify-charging)

```bash
./legacy-ipad-charge charge enable --limit-ma 1000
```

Look for `ENABLE_OK`. To return to 500 mA, run `./legacy-ipad-charge charge restore`. [Choose a different limit](docs/linux.md#4-enable-charging-for-daily-use) · [Linux troubleshooting](docs/linux.md#troubleshooting)

## Devices

| iPad | Windows x64 | Linux x64 |
| --- | --- | --- |
| **iPad 2 GSM**<br>`A1396` · `05AC:12A2` | [Apple USB](docs/compatibility.md#tested-configuration) and [Microsoft WPD in a VM](docs/compatibility.md#microsoft-wpd-in-a-windows-vm) at 1 A and 2 A | [1 A and 2 A with a separate Kali WSL probe](docs/compatibility.md#linux). Native CLI test pending. |
| **Other 30-pin iPads**<br>iPad (2010), iPad 2 Wi-Fi and CDMA, iPad (3rd generation) | Experimental | Experimental |
| **Early Lightning iPads**<br>iPad (4th generation), early iPad mini and iPad Air | Experimental | Experimental |

The tested setup used **Windows 11 x64** and **jailbroken iOS 9.3.5**. Hardware tests with [stock iOS](docs/libusb-charge.md#stock-ios) and [Windows 10 x64](docs/libusb-charge.md#windows-10-x64-untested) are pending. [Full device list and USB IDs](docs/compatibility.md)

## Daily use

Choose **1.0 A**, **1.5 A**, **2.0 A** (default) or **2.4 A**. Check the motherboard USB port, data cable and every adapter or hub. Use the lowest rating at **5 V with USB data**. For example, 2.0 A needs 10 W and 2.4 A needs 12 W. The iPad decides how much to draw. [Compare limits](docs/README.md#check-the-usb-port)

**Desktop app.** Choose a verified current and click **Apply** to use it now. Turn on **Apply automatically** to reuse that limit when the app starts and each time you reconnect the same iPad to the same USB port. Minimize to keep the app running in the system tray.

Starting with v0.4.1, **Start with Windows** launches in the tray. Closing the window asks whether to keep running. Select **Remember my choice** to skip the prompt or change it later under **Device details → When I close the window**.

**Restore 0.5 A** pauses automatic charging until the next USB connection, even if you reopen the app. A timed CLI trial also ends at 0.5 A. To raise the limit again now, click **Apply**. [Desktop settings](docs/libusb-charge.md#windows-desktop-app)

**CLI.** The same commands work with Microsoft WPD and Apple USB. [Linux commands for daily use](docs/linux.md#4-enable-charging-for-daily-use)

For a connection verified at **2 A**, save the rating and run a new trial.

```powershell
.\legacy-ipad-charge.exe charge confirm-port --max-ma 2000
.\legacy-ipad-charge.exe charge trial --limit-ma 2000
```

**Enable charging** after verifying charging and USB data during the trial. This mode has no timer. Use `charge restore` to end it.

```powershell
.\legacy-ipad-charge.exe charge enable
```

For another limit, save the verified rating with `charge confirm-port` and pass the same `--limit-ma` value to both `charge trial` and `charge enable`. Use `1500` for 1.5 A or `2400` for 2.4 A. After reconnecting the iPad, run `charge check` before enabling charging again.

**Return to 500 mA** with `charge restore`. This works without a saved port rating.

```powershell
.\legacy-ipad-charge.exe charge restore
```

[All charging commands](docs/libusb-charge.md#charging-commands) · [Remove the filter](docs/libusb-charge.md#remove-the-device-filter)

## Test results

**Windows 11 x64 with Apple USB.** At the **2 A** reported input limit, median battery current went from **−566 mA to +358 mA** during a three-minute trial. Both the 1 A and 2 A trials returned to **500 mA**. [Windows measurements](docs/compatibility.md#tested-configuration)

The [desktop app test](docs/compatibility.md#windows-desktop-app-and-cli) confirmed automatic 2 A on reconnect and a return to 500 mA that persisted across app restarts.

**Windows 11 VM with Microsoft WPD.** Without Apple software in the guest, iOS reported **2 A for 90 consecutive samples** during a CLI trial, then **500 mA** after automatic restore. The GUI also applied **1 A** and restored **500 mA** manually. Native Windows with WPD still needs testing. [WPD measurements](docs/compatibility.md#microsoft-wpd-in-a-windows-vm)

**Kali WSL.** A separate libusb probe verified the Apple charging request at 1 A and 2 A on the same iPad 2. Testing the packaged CLI on a native Linux USB port is still pending. [Kali WSL measurements](docs/compatibility.md#linux)

## Help

Run `.\legacy-ipad-charge.exe --help` on Windows or `./legacy-ipad-charge --help` on Linux to list the commands. Add `--help` after a command, such as `charge trial --help`, for its options and defaults.

| I want to… | Where to go |
| --- | --- |
| Fix a setup or charging error | [Windows troubleshooting](docs/libusb-charge.md#troubleshooting) · [Linux troubleshooting](docs/linux.md#troubleshooting) |
| Check USB detection or collect details about the driver | [Read-only USB diagnostics](docs/diagnostics.md#inspect-an-ipad) |
| Check charging on stock iOS | [Charging indicator and USB meter](docs/libusb-charge.md#stock-ios) |
| Measure battery current on a jailbroken iPad | [SSH and ioreg](docs/libusb-charge.md#jailbreak-and-ssh) |
| Share results for my iPad | [Compatibility report](docs/compatibility.md#report-your-ipad) |

To share a read-only USB report, run this from the extracted Windows ZIP folder and review the JSON before posting. [Linux report command](docs/linux.md#share-a-compatibility-report)

```powershell
.\legacy-ipad-charge.exe report --format json > usb-report.json
```

## Build and test

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source. The tests run without an iPad. [Windows build troubleshooting](docs/diagnostics.md#build-troubleshooting) · [Linux build and test](docs/linux.md#build-from-source)

```powershell
dotnet build LegacyIpadCharge.slnx '-p:Platform=Any CPU' -warnaserror
dotnet run --no-build --project tests/LegacyIpadCharge.Tests -p:Platform=AnyCPU
dotnet .\src\LegacyIpadCharge.Gui\bin\Debug\net10.0-windows\legacy-ipad-charge-gui.dll --smoke-test
.\tools\Build-Release.ps1
```

The Windows smoke test uses simulated devices and exits without starting USB monitoring. The build writes the Windows ZIP and `SHA256SUMS.txt` to `bin/release`.

To check the official driver download and extraction, run `dotnet run --no-build --project tests/LegacyIpadCharge.Tests -p:Platform=AnyCPU -- --verify-filter-download`. This optional test uses a simulated Windows driver installer. It never requests administrator access or installs drivers.

## Roadmap

- [ ] Verify charging with the CLI on **native Linux**

## Support the project

[Support development on Boosty](https://boosty.to/xaer981) or help by sharing a [compatibility report](docs/compatibility.md#report-your-ipad).

## License

[MIT License](LICENSE) · [References and third-party notices](docs/references.md)

<p align="center"><a href="https://github.com/xaer981"><img src="https://raw.githubusercontent.com/xaer981/xaer981/0aa64a3f8982d7dd0f90d5eaf2254ccc3d614994/main_cat.gif" alt="Animated cat" width="128" height="40"></a></p>
