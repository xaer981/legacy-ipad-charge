# Legacy iPad USB Charging for Windows

**Charge an older iPad over USB and keep the data connection to your PC.**

[Quick start](#quick-start) · [Devices](docs/compatibility.md) · [Daily use](#daily-use) · [Documentation](docs/README.md)

**Already using an earlier release?** [Check the existing filter and keep your rollback file](docs/libusb-charge.md#upgrade-on-windows).

## Before you start

Use one [listed iPad](docs/compatibility.md) and a USB data cable. The .NET runtime is included. Tested on Windows 11 x64. [Windows 10 status](docs/libusb-charge.md#windows-10-x64-untested)

Jailbreak is optional. [Verify charging on stock iOS or with jailbreak](docs/README.md#verify-charging)

**You can charge without iTunes or other Apple software.** The GUI and CLI automatically use the iPad's current driver. Keep Microsoft WPD (built into Windows) or an existing Apple USB driver.

| Goal | What you need |
| --- | --- |
| Change the limit in the GUI or CLI | The libusb-win32 filter for this iPad. Confirm the USB connection's rating before raising the limit. |
| Optional live USB and battery readings | The Apple USB driver, Apple Mobile Device Support x64 and a trusted iPad. [Setup with or without iTunes](docs/libusb-charge.md#apple-setup-for-live-readings) |

With [Microsoft WPD](docs/libusb-charge.md#microsoft-wpd), the GUI shows **Last request** after you apply a limit. Check charging on the iPad or with a USB meter.

## Quick start

### 1. Check your USB port

Connect the iPad and check that Windows recognizes it. For the first trial, confirm that the motherboard USB port, cable and every adapter or hub support **1 A at 5 V with USB data**. Stay at the standard USB setting if you can't confirm the rating. [How to check the USB port](docs/README.md#check-the-usb-port)

> [!TIP]
> In my setup, a **USB-A → USB-C adapter** let me use the iPad's original USB-A data cable with a higher-current USB-C port on my PC. Check the ratings of the specific port and adapter you use.

### 2. Open the Windows app

Open **`legacy-ipad-charge-gui.exe`** from the extracted Windows ZIP. Connect one unlocked iPad. If **Device details** shows **Filter ready**, skip to step 4.

### 3. Install the filter and reconnect

Select **Install charging filter…**. The app downloads and verifies libusb-win32 1.4.0.2. Approve the Windows administrator prompt and confirm installation for this iPad. The existing USB driver stays in place.

When prompted, unplug the iPad, reconnect it to the **same port** and unlock it. Wait for **Filter ready**. Keep the rollback file shown in **Device details**. [Setup help](docs/libusb-charge.md#install-the-device-filter) · [Remove the filter](docs/libusb-charge.md#remove-the-device-filter)

### 4. Apply a charging limit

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

Use **desktop iTunes for Windows (64-bit)** or install **Apple Mobile Device Support x64** separately. If the GUI already shows the limit and voltage, skip this setup.

When iOS shares battery data, the app shows the charge percentage and signed battery current without SSH. **Charging** means the battery is gaining charge. **Discharging** means the battery is losing charge even if the USB limit is active. [Understand the readings](docs/libusb-charge.md#read-power-from-the-ipad-over-usb)

> [!TIP]
> **Prefer to skip iTunes?** Use 7-Zip to extract `AppleMobileDeviceSupport64.msi` from [Apple’s 64-bit desktop installer](https://www.apple.com/itunes/). [Read the setup and trust instructions](docs/libusb-charge.md#apple-setup-for-live-readings) before changing drivers.

</details>

## Daily use

Choose **1.0 A**, **1.5 A**, **2.0 A** (default) or **2.4 A**. Check the motherboard USB port, data cable and every adapter or hub. Use the lowest rating at **5 V with USB data**. For example, 2.0 A needs 10 W and 2.4 A needs 12 W. The iPad decides how much to draw. [Compare limits](docs/README.md#check-the-usb-port)

**Desktop app.** Choose a verified current and click **Apply** to use it now. Turn on **Apply automatically** to reuse that limit when the app starts and each time you reconnect the same iPad to the same USB port. Minimize to keep the app running in the system tray.

**Start with Windows** launches in the tray. Closing the window asks whether to keep running. Select **Remember my choice** to skip the prompt or change it later under **Device details → When I close the window**.

**Restore 0.5 A** pauses automatic charging until the next USB connection, even if you reopen the app. A timed CLI trial also ends at 0.5 A. To raise the limit again now, click **Apply**. [Desktop settings](docs/libusb-charge.md#windows-desktop-app)

**CLI.** The same commands work with Microsoft WPD and Apple USB.

For a connection verified at **2 A**, save the rating and run a new trial.

```powershell
.\legacy-ipad-charge.exe charge confirm-port --max-ma 2000
.\legacy-ipad-charge.exe charge trial --limit-ma 2000
```

Enable charging after verifying charging and USB data during the trial. This mode has no timer. Use `charge restore` to end it.

```powershell
.\legacy-ipad-charge.exe charge enable
```

For another limit, save the verified rating with `charge confirm-port` and pass the same `--limit-ma` value to both `charge trial` and `charge enable`. Use `1500` for 1.5 A or `2400` for 2.4 A. After reconnecting the iPad, run `charge check` before enabling charging again.

Run this command to return to 500 mA.

```powershell
.\legacy-ipad-charge.exe charge restore
```

To uninstall, turn off **Apply automatically** and restore 0.5 A. Select **Device details → Remove charging filter…**. Reconnect the iPad when prompted, then select **Finish removal…**. [Removal and CLI recovery](docs/libusb-charge.md#remove-the-device-filter)

## Help

Run `.\legacy-ipad-charge.exe --help` to list the commands. Use `.\legacy-ipad-charge.exe charge trial --help` for the options and defaults of a specific command.

To share a USB report, run this command and review the JSON before posting. [Compatibility report](docs/compatibility.md#report-your-ipad)

```powershell
.\legacy-ipad-charge.exe report --format json > usb-report.json
```

[Troubleshooting](docs/libusb-charge.md#troubleshooting) · [All guides](docs/README.md)

The ZIP includes `dotnet-THIRD-PARTY-NOTICES.txt`. [Project license](LICENSE)
