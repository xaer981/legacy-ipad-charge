# USB charging on Windows

**Charging works without iTunes or Apple Mobile Device Support.** Both the desktop app and CLI use the signed libusb-win32 filter on top of the iPad's current USB driver. Connect one [listed iPad](compatibility.md) at a time. [Microsoft WPD](#microsoft-wpd) and Apple USB use the same commands.

[Quick start](../README.md#quick-start) · [All guides](README.md) · [Desktop app](#windows-desktop-app) · [Setup with or without iTunes](#apple-setup-for-live-readings) · [Verify downloads](#verify-the-downloads) · [Install the filter](#install-the-device-filter) · [Charging commands](#charging-commands) · [Troubleshooting](#troubleshooting) · [Remove the filter](#remove-the-device-filter)

## Windows desktop app

Run `legacy-ipad-charge-gui.exe` without arguments from the extracted Windows ZIP (v0.3.0 or later). The desktop app includes its .NET runtime. Use `legacy-ipad-charge.exe` for CLI commands. The GUI accepts `--help` and `--version` without starting monitoring. It rejects CLI commands without applying a limit. [Upgrade on Windows](#upgrade-on-windows) · [Build instructions](https://github.com/xaer981/legacy-ipad-charge#build-and-test)

1. Connect one [listed iPad](compatibility.md). For limit changes, look for **Filter ready**. If the filter is missing, [install libusb-win32 1.4.0.2 x64](#install-the-device-filter) and reconnect the iPad to the same port.
2. [Check the port, cable and adapter](#check-the-usb-port). If the port is unconfirmed, select **Confirm port…**. Under **Verified limit**, choose the highest setting that every component supports at 5 V with data. **Confirm rating** saves the rating for this USB path. Charging stays unchanged.
3. Under **Charging limit**, choose **1.0 A**, **1.5 A**, **2.0 A** (default) or **2.4 A** within that rating. For example, choose **1.0 A** and click **Apply 1.0 A**. With Microsoft WPD, look for **Last request** and [check charging on the iPad](#stock-ios). With Apple telemetry, compare **Reported limit** to your request. For a timed first test, use the [CLI trial](#charging-commands).
4. Choose **Restore 0.5 A** to return to the standard limit. Exiting the app stops monitoring and leaves the current limit in place until disconnection.

**Higher limit grayed out?** Hover over it to see the saved rating and the next step. If a higher limit is active, select **Restore 0.5 A** first. Then open **Device details → Change port rating…** and confirm the rating you verified for the entire USB connection.

**Daily use**

- **Start with Windows** starts the app in the system tray at sign-in in v0.4.1 and later. If you enabled it in an older version, switch it off and back on in the new app. Launch the app normally to bring its window back.
- **Apply automatically** saves the selected limit for this iPad, USB path and driver on a physical PC. The setting stays on until you turn it off. When the app starts and each time you reconnect, it checks that the filter and port are ready and that no request has already been made for this connection. To apply the limit immediately, click **Apply**.
- **Restore 0.5 A** pauses automatic charging for this connection. The same applies after a CLI trial or a manual change to another limit. Reopening the GUI keeps the manual choice. To raise the limit again, click **Apply** or reconnect the iPad. Turn off **Apply automatically** to keep it off across connections.
- Use both programs from the same version under the same Windows account. The GUI and CLI share the last request in `%LOCALAPPDATA%\LegacyIpadCharge\LastChargeRequest.json`. Keep this file private. It contains the USB instance ID and port path. Older CLI versions cannot share their requests with the GUI.
- A switch between Apple USB and Microsoft WPD pauses the saved preference. Check the filter and port, then clear the old setting and save the new one if needed.
- **Virtual machines.** The GUI disables automatic charging on detected guests or when it cannot read the PC model. Detection uses firmware identifiers and can miss a VM. Leave automation off for USB passthrough. Before any manual test, check the physical port, cable and adapter again.
- Before switching cables or adapters, turn off **Apply automatically** and restore **0.5 A**. Check the new hardware, then use **Device details → Change port rating…** to update a saved rating. Windows may reuse the same USB path.
- **Close (×) or Alt+F4** in v0.4.1 and later asks whether to keep running in the system tray. **Yes, keep in tray** keeps monitoring active. **No, exit** quits the app. Press **Esc** or close the prompt to return to the window. In v0.4.0, closing the window exits immediately.
- Select **Remember my choice** to skip the prompt next time. Under **Device details → When I close the window**, choose **Ask every time**, **Keep in system tray** or **Exit the app**.
- **Minimize** sends the app to the tray without asking. Click the tray icon to reopen it. Right-click for **Open window**, **Restore 0.5 A** or **Exit**. **Exit** always skips the prompt.
- Open **Device details** for the USB ID, filter version, Apple USB readings status and last successful request. **Theme** follows Windows by default, with **Light** and **Dark** overrides.

<details>
<summary>Keyboard shortcuts</summary>

Shortcuts work while the app window is active and the corresponding control is visible and enabled.

| Shortcut | Action |
| --- | --- |
| `Alt+A` | Apply or reapply the selected limit |
| `Alt+R` | Restore 0.5 A |
| `Alt+C` | Open **Confirm port…** for an unconfirmed port. Select **Confirm rating** to save. |
| `Alt+S` | Toggle **Start with Windows** |
| `Alt+N` | Toggle **Apply automatically** |
| `Alt+D` | Show or hide **Device details** |
| `Alt+F` | Refresh the status while **Device details** is open |

While the close prompt is open, shortcuts apply to the prompt only.

| Shortcut | Action |
| --- | --- |
| `Alt+Y` | Keep the app in the system tray |
| `Alt+N` | Exit the app |
| `Alt+R` | Toggle **Remember my choice** |
| `Esc` | Dismiss the prompt without saving a choice |

</details>

### Read power from the iPad over USB

Changing the limit and reading it back are separate operations. **Last request** shows the last successful command from the GUI or CLI for this connection and Windows account. **Request sent · unverified** means the transfer completed but the app has no live confirmation. A dash means no reading is available.

With Apple telemetry, **Reported limit** and **USB voltage** update automatically. **Limit not confirmed** means the iPad reports a different value. The limit is a ceiling. Use a USB meter with data passthrough to measure actual input current.

**Higher USB limit active** confirms the limit reported by iOS. The battery can still drain if the screen and apps use more power than the iPad receives. Check the battery card and the tray tooltip in v0.5.0 or later.

| Battery status | Current | What it means |
| --- | ---: | --- |
| Charging | Positive | Energy is going into the battery. |
| Discharging | Negative | The battery is helping power the iPad. Try lowering the brightness. |
| Idle | 0 mA | The reported battery current is zero. |
| Unavailable | — | iOS shared a percentage but no usable current reading. |

The card shows the battery percentage when available. It stays hidden if neither reading is available. The app reads these values over USBMUX without SSH. Support on stock iOS remains unverified. Readings can repeat for several refreshes. Watch them for a few minutes under your usual workload. [Brightness test on one iPad](compatibility.md#screen-brightness-and-battery-current)

| Feature | Required |
| --- | --- |
| Apply a limit or restore 0.5 A | Microsoft WPD or the existing Apple USB driver, plus the per-device libusb-win32 1.4.0.2 x64 filter |
| Raise the limit, including on reconnect | A [confirmed rating](#save-the-port-limit) for the port, cable and any adapter |
| Optional live readings in the GUI | Apple USB driver, Apple Mobile Device Support x64 with its service running, and an iPad that trusts the PC. The charging filter is optional for readings. |
| Optional CLI battery logging | Existing SSH access to the iPad and `ioreg`. This is independent of USBMUX. [Battery logging](#jailbreak-and-ssh) |

### Apple setup for live readings

Skip this section if you only want to charge or if the GUI already shows live readings. For live readings over USBMUX, choose **one** way to get Apple Mobile Device Support. Installing Apple software may change the iPad's driver. Restore 0.5 A first if charging is active, turn off **Apply automatically**, then reconnect and repeat `charge check` after setup.

- **With iTunes.** Use your existing desktop installation or install [iTunes for Windows (64-bit)](https://www.apple.com/itunes/). It includes Apple Mobile Device Support. You can close iTunes after pairing.
- **Without iTunes.** Install only Apple Mobile Device Support x64. Bonjour and Apple Software Update are optional.

> [!TIP]
> **To install just the MSI**, choose **Download iTunes for Windows now (64-bit)** on [Apple’s download page](https://www.apple.com/itunes/). Right-click `iTunes64Setup.exe` and select **7-Zip → Open archive**. Extract `AppleMobileDeviceSupport64.msi` and run only that file with administrator approval. [Extraction walkthrough](https://imazing.com/guides/install-and-uninstall-imazing-in-enterprise-environments#custom-apple-components-installation)

For either option, check that [Apple Mobile Device Service](https://support.apple.com/en-us/102347) is running. Connect the iPad with a USB data cable, unlock it and confirm **Trust This Computer** if prompted. The GUI uses existing trust. Check **Reported limit** and **USB voltage**. [Trust prompt](https://support.apple.com/en-us/109054) · [USB troubleshooting](https://support.apple.com/en-us/108643)

We verified readings on Windows 11 with an iPad 2 on iOS 9.3.5, desktop Apple Mobile Device Support, and an existing trust relationship. First-time pairing on a clean PC with only the MSI, Store-only Apple installations, and stock iOS field availability still need testing.

## Windows 10 x64 (untested)

Installation, USB data continuity during charging, and rollback still need a hardware test on Windows 10. The signed libusb-win32 package includes an x64 INF section for build 16299 and later. The executable includes .NET 10, whose supported Windows 10 editions are listed by Microsoft. Include your Windows edition and build and the last step that worked in any compatibility report. [Driver release](https://github.com/mcuee/libusb-win32/releases/tag/release_1.4.0.2) · [.NET Windows support](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions) · [Report your iPad](compatibility.md#report-your-ipad)

## Check the USB port

Check the motherboard USB port, data cable and every adapter or hub. Save the lowest verified rating at 5 V with USB data. For example, choosing 2.4 A requires every component to support at least 2.4 A at 5 V (12 W) with data. [Compare charging limits](README.md#check-the-usb-port)

## Verify the downloads

Check the app ZIP against the checksum published with your release. The v0.4.0 desktop installer verifies the driver ZIP automatically. For a manual check, open PowerShell in the downloads folder and run the command for each file you downloaded.

```powershell
Get-FileHash .\libusb-win32-bin-1.4.0.2.zip -Algorithm SHA256
Get-FileHash .\legacy-ipad-charge-windows-x64.zip -Algorithm SHA256
```

- **Driver ZIP.** The expected SHA-256 is `00004C92CDB99BE36E17FB2377165EB97E63B48BA895BFC04A642EA9C3E26D94`. [libusb-win32 1.4.0.2](https://github.com/mcuee/libusb-win32/releases/tag/release_1.4.0.2)
- **Windows app ZIP.** Compare the hash with the value for `legacy-ipad-charge-windows-x64.zip` in `SHA256SUMS.txt` from the same release. [Project releases](https://github.com/xaer981/legacy-ipad-charge/releases)

The project's GUI and CLI executables are unsigned. The separately distributed libusb-win32 driver package is signed. If the hash differs, stop and download the correct archive.

## Save the port limit

Connect the iPad to the port you checked. From the extracted ZIP folder, save a limit at or below the lowest confirmed rating in milliamps. For the first trial, save 1,000 mA if the port, cable, and any adapter all support it.

Windows sometimes reports two addresses for one port. The app accepts one PCI path and one ACPI path for the same device only if the USB root and every port in the chain agree. It saves the rating for that exact pair. If either address changes, verify the physical connection again before saving a new rating. Conflicting paths block higher limits. You can still run `charge restore`.

```powershell
.\legacy-ipad-charge.exe charge confirm-port --max-ma 1000
```

`PORT_LIMIT_SAVED` prints the saved limit and the Windows USB path. Run the command again when the confirmed limit changes. Use the same Windows account for saving a limit and running charging commands. Ratings under `%LOCALAPPDATA%\LegacyIpadCharge\PortLimits` from previous versions are still accepted. Recheck the rating after swapping a cable or adapter because the Windows path can stay the same.

## Charging commands

| Command | Default request | Return to 500 mA |
| --- | --- | --- |
| [`charge enable`](#enable-charging) | 2,000 mA, no timer | Run `charge restore` |
| [`charge trial`](#run-a-timed-trial) | 1,000 mA for 30 seconds | The CLI sends restore when the trial ends |
| [`charge restore`](#restore-500-ma) | 500 mA | Ends an active trial and sends the USB baseline request |

`charge enable` and `charge trial` accept `--limit-ma 1000`, `1500`, `2000` or `2400`. Both require a saved rating sufficient for the request. [Save the port limit](#save-the-port-limit)

Use `.\legacy-ipad-charge.exe --help` to list commands and `.\legacy-ipad-charge.exe charge trial --help` to see details for a specific command.

## Install the device filter

Connect one supported iPad and unlock it. Check USB data with the current driver. If **Device details** already shows **Filter ready**, keep the existing installation. Both setup methods need the [Microsoft Visual C++ v14 Redistributable (x64)](https://aka.ms/vc14/vc_redist.x64.exe) to attach or detach the filter. If prompted about `VCRUNTIME140.dll`, install or repair the runtime and retry.

### Install in the desktop app

1. Open `legacy-ipad-charge-gui.exe` (v0.4.0 or later) normally. Select **Install charging filter…**. Only this action downloads the [driver ZIP from GitHub](https://github.com/mcuee/libusb-win32/releases/tag/release_1.4.0.2). The app checks its [SHA-256](#verify-the-downloads) before requesting administrator approval.
2. Approve the Windows prompt and confirm the operation in **Charging filter setup**. The setup process checks the iPad, connection and package again, records the original driver and saves recovery files before installing the filter.
3. When prompted, unplug the iPad, reconnect it to the same port and unlock it. Check for **Filter ready** under **Device details** and verify that USB data still works. Keep the **Filter rollback** folder intact. [Choose a limit](#windows-desktop-app)

The desktop installer stores the rollback file and the files needed for offline removal under `%ProgramFiles%\Legacy iPad USB Charging\Backups\<installation-id>`. Keep these files private. A backup can contain device identifiers and an exported Apple driver package.

If GitHub is unavailable on this PC, download the verified ZIP elsewhere and use the CLI. If setup reports a conflict, keep the current driver and [check the installation](#troubleshooting) before retrying.

### Install from the CLI

1. Download and verify both ZIPs, then extract them. Keep all files in the driver package together. [Download names and hashes](#verify-the-downloads)
2. Connect the iPad and check USB data with its current driver. From the app folder, run `.\legacy-ipad-charge.exe devices` and verify its USB ID in the [device list](compatibility.md). The installer detects Microsoft WPD or the Apple composite driver. Keep the driver Windows already uses.
3. Open PowerShell as administrator. Use the folder containing `legacy-ipad-charge.exe` and the `bin` folder inside the extracted driver package. Save the path printed after `Rollback file:` and keep the extracted driver package for removal. The installer exports an existing Apple driver package. With WPD, Windows manages `wpdmtp.inf` and the installer records it in the rollback journal.

   ```powershell
   Set-Location "C:\path\to\legacy-ipad-charge"
   .\legacy-ipad-charge.exe filter install --bin "C:\path\to\libusb-win32-bin-1.4.0.2\bin"
   ```

4. Unplug the iPad and reconnect it to the same USB port. Confirm USB data still works and continue after this command reports `PASS`.

   ```powershell
   .\legacy-ipad-charge.exe charge check
   ```

## Microsoft WPD

Windows Portable Devices (WPD) is built into Windows. **Keep the current driver.** Starting with v0.3.0, both the GUI and CLI use the same filter setup, saved port rating, daily charging and restore commands on WPD and Apple USB.

With WPD, the GUI skips the Apple reader. It shows the last request when available, leaves voltage blank and hides the battery card. A missing reading does not block charging. Use the [stock iOS checks](#stock-ios) or [SSH logging](#jailbreak-and-ssh) to verify the result.

**Check the driver if needed.** Run this read-only probe with your iPad's product ID.

```powershell
.\legacy-ipad-charge.exe probe --dry-run --pid 12A2
```

Look for `device.microsoftWpd: true` on the physical iPad, with `started: true` and no problem code. A WPD child under an Apple composite device is a different configuration. Run `charge check` after installing the filter or after any driver change.

**Optional USB diagnostic.** On WPD only, after `charge check` passes, this command sends one standard USB status request.

```powershell
.\legacy-ipad-charge.exe charge check --wpd-get-status
```

`GET_STATUS_OK` confirms a two-byte status reply. It cannot verify charging. Older development builds used `--experimental-wpd` for `filter install` and `charge trial`. These commands now detect WPD automatically. The old flag still restricts them to WPD.

> [!NOTE]
> [Hardware checks](compatibility.md#microsoft-wpd-in-a-windows-vm) covered timed CLI trials at 1 A and 2 A and a manual GUI check at 1 A in a Windows 11 guest. Native Windows with WPD and automatic reconnect still need hardware verification.

## Upgrade on Windows

Keep the original rollback file and extracted driver package. Exit the old desktop app from the tray. Extract the new ZIP into its own folder and use both executables from that folder. Connect the iPad to the same USB port. Look for **Filter ready** in **Device details** or run the following check.

```powershell
.\legacy-ipad-charge.exe charge check
```

If the command reports `PASS`, keep the current filter. The CLI accepts the existing rollback file and the port rating saved for the same USB path. Recheck the rating if you changed the cable or adapter. If **Start with Windows** points to an older folder, turn it off and back on in the new app. [Troubleshooting](#troubleshooting) · [Filter rollback](#remove-the-device-filter)

## Enable charging

Save the USB path rating and run a trial at the intended current. Keep the iPad connected and run `charge enable` for a longer charging session.

```powershell
.\legacy-ipad-charge.exe charge enable
```

Use the same `--limit-ma` as your trial to keep that setting. Without it, `charge enable` requests 2 A. `ENABLE_OK` confirms completion of the USB transfer. Check charging on the iPad or with a meter. After reconnecting the iPad or restarting Windows, check the USB setup before enabling charging again. [Restore 500 mA](#restore-500-ma)

## Run a timed trial

Confirm USB data works, run `charge check`, and save the verified USB-path rating. Start with a 30-second trial at 1,000 mA.

```powershell
.\legacy-ipad-charge.exe charge trial
```

After observing charging and data at 1,000 mA, confirm the USB path is rated for your intended current and [update the saved limit](#save-the-port-limit). Use `charge trial --limit-ma 2000` for a timed 2 A test. For continuous use, run [charge enable](#enable-charging) afterward. A trial accepts `--seconds` between 1 and 180. `RAISE_OK` and `RESTORE_OK` show that the requests completed. The CLI attempts restore when the trial ends or when you interrupt it with Ctrl+C.

While the trial runs, the GUI shows **Charging trial in progress**. Choose **Restore 0.5 A** in the window or tray to stop it early. The GUI waits for the CLI to finish its restore, then sends its own restore. After a successful restore, automatic charging stays paused for this USB connection.

### Stock iOS

Note the charging indicator before, during, and after the trial. A data-capable USB meter can measure input current under the same workload. Check that Windows still sees the iPad with the meter connected. Hardware validation on stock iOS is pending. [Report your iPad](compatibility.md#report-your-ipad)

### Jailbreak and SSH

With existing SSH and `ioreg` access, start sampling in a second terminal before the trial. Replace `ipad` with your host or SSH alias.

```powershell
.\legacy-ipad-charge.exe monitor --source ssh --host ipad --interval 4 --duration 230 --format csv > charge-telemetry.csv
```

Compare `adapter_amperage_ma` before, during, and after the trial. Read `instant_amperage_ma` separately for battery current. [Telemetry fields](diagnostics.md#read-battery-current)

## Troubleshooting

| What you see | What to do next |
| --- | --- |
| No install button | Connect just one listed iPad, unlock it and check the original driver. A recorded or conflicting filter installation can block a new one. Check **Device details** and the [recovery steps](#remove-the-device-filter). |
| Setup failed or the iPad changed | Keep the rollback files. Reconnect the original iPad, inspect the current state and finish any pending removal before installing again. If Windows denied elevation, use an administrator account for setup. |
| `devices` doesn't list the iPad | Unlock it and check that Windows recognizes it with a USB data cable. Run `devices` again with only this iPad connected. [Check the USB ID](compatibility.md) |
| `charge check` doesn't show `PASS` | Reconnect the iPad to the same port. Check [the physical driver](#microsoft-wpd). If the problem persists, collect the error and a [read-only USB report](../README.md#help) before reinstalling. |
| The GUI shows **Last request** or a dash | With WPD this is expected. Check charging on the iPad. [Apple setup](#apple-setup-for-live-readings) is optional for live readings. |
| No confirmed current limit, or the request exceeds it | Check the rating of the current port, cable, and adapter, then [save the confirmed limit](#save-the-port-limit). Use a trial current that fits that limit. |
| The trial ended without `RESTORE_OK` | Turn off **Apply automatically**. [Restore 500 mA](#restore-500-ma) manually. If that fails, reconnect, run `charge check` and retry restore. |
| Automatic charging stays paused | A manual request or trial takes priority until reconnect. Check the filter, driver and port rating. If the history cannot be read or saved, turn off **Apply automatically** and use manual controls until the error is resolved. |

## Restore 500 mA

Run this while the iPad is connected and the filter is active. A saved USB-path rating is optional for restore.

```powershell
.\legacy-ipad-charge.exe charge restore
```

When run in another terminal under the same Windows account and session, it signals an active trial to finish before sending its own restore. If a process terminates before completing restore, follow the [trial recovery steps](#troubleshooting).

## Remove the device filter

Turn off **Apply automatically** for this iPad. End any trial and select **Restore 0.5 A** or [restore from the CLI](#restore-500-ma) before removal. Leave the iPad connected.

### Remove in the desktop app

1. Open **Device details** and note the **Filter rollback** path. Select **Remove charging filter…** and approve both prompts. This detaches the filter from the recorded iPad.
2. When prompted, unplug the iPad, reconnect it to the same port and unlock it. Select **Finish removal…** and approve the prompts again. The app checks for remaining bindings before removing the driver package, service and driver file.
3. Verify that Windows still recognizes the iPad and USB data works. The backup folder stays on disk.

If you closed the app between steps, reopen it with the original iPad connected. For an older installation without a matching journal, use the saved rollback file and the CLI.

### Remove from the CLI

Use an administrator terminal and the rollback file saved by the installer. Files from previous versions are supported.

```powershell
.\legacy-ipad-charge.exe filter remove --rollback-file "C:\path\to\libusb-rollback.clixml"
```

If the CLI asks you to reconnect, unplug the iPad, reconnect it, and run the same command again. The CLI detaches the saved iPad's filter first. It removes the recorded package, service, and driver file after the binding is out of use. Confirm that Windows still recognizes the iPad with the original driver.

Look for `libusb-rollback.clixml` in the installation folder under `%LOCALAPPDATA%\LegacyIpadCharge\Backups` for CLI installs or `%ProgramFiles%\Legacy iPad USB Charging\Backups` for desktop installs. The rollback command checks that the file matches the active installation.

### Recover an interrupted or earlier installation

If staging stopped before recording the package name, or you have a legacy rollback file from before the installer tracked installations, identify the libusb-win32 package with `pnputil /enum-drivers`. Confirm the published `oemNN.inf` name for the correct `libusb0.inf` package and supply it explicitly.

```powershell
.\legacy-ipad-charge.exe filter remove --rollback-file "C:\path\to\libusb-rollback.clixml" --recover-staged-package oem42.inf
```

The CLI checks the package, driver file, service, and bindings before cleaning up.

## Protocol details

The CLI sends a device-recipient vendor OUT request with `bRequest=0x40` and no data stage. It uses `wValue=0` and sets `wIndex` to the requested current in mA minus 500.

| Request | USB setup bytes |
| --- | --- |
| 500 mA restore | `40 40 00 00 00 00 00 00` |
| 1,000 mA | `40 40 00 00 F4 01 00 00` |
| 1,500 mA | `40 40 00 00 E8 03 00 00` |
| 2,000 mA | `40 40 00 00 DC 05 00 00` |
| 2,400 mA | `40 40 00 00 6C 07 00 00` |

The 24-byte `libusb_request` uses vendor type `2` for `LIBUSB_IOCTL_VENDOR_WRITE`. [libusb-win32 request layout](https://github.com/mcuee/libusb-win32/blob/release_1.4.0.2/libusb/src/driver/driver_api.h) · [Hardware results](compatibility.md#tested-configuration)
