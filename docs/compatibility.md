# iPad compatibility

[All guides](README.md) · [Quick start](../README.md#quick-start)

The CLI automatically selects one connected iPad from the table below. Disconnect other listed iPads before installing or charging. For experimental IDs, start with a timed 1,000 mA trial and verify charging and USB data before trying a higher current. If an ID is missing from the table, use the read-only CLI to [report your iPad](#report-your-ipad).

The Windows `v0.1.0` executable was tested on iPad 2 GSM with Windows 11 x64. A separate probe verified the Apple charging request on the same model in Kali WSL. Native Linux verification of the packaged CLI is pending. [Windows 10 x64 status](libusb-charge.md#windows-10-x64-untested) · [Linux results](#linux)

An iPad 2 GSM [reported a 2.4 A input limit on Windows](#windows-desktop-app-and-cli) during v0.5.0 testing. The 2,400 mA limit observed on a Mac came from macOS itself. Neither reading measures current in the cable.

| Example iPad models | USB ID | Connector | Charging status on Windows |
| --- | --- | --- | --- |
| iPad (2010) | `05AC:129A` | 30-pin | Experimental |
| iPad 2 Wi-Fi | `05AC:129F` | 30-pin | Experimental |
| iPad 2 GSM | `05AC:12A2` | 30-pin | [Three-minute trials at 1 A and 2 A with `v0.1.0`](#tested-configuration) |
| iPad 2 CDMA | `05AC:12A3` | 30-pin | Experimental |
| iPad (3rd generation) | `05AC:12A4`, `05AC:12A5`, `05AC:12A6` | 30-pin | Experimental |
| iPad 2 Wi-Fi (rev. A), early iPad mini | `05AC:12A9` | 30-pin or Lightning | Experimental |
| iPad (4th generation), early iPad Air and iPad mini | `05AC:12AB` | Lightning | Experimental |

The model names and candidate IDs come from the [Linux implementations](references.md#apple-usb-charging). A USB ID can be shared across models. Use `devices` to read the connected iPad's ID and [Apple's model guide](https://support.apple.com/en-us/108043) to look up its A-number.

The original Windows releases used the Apple USB driver. A development CLI also completed [1 A and 2 A trials without Apple software in a Windows guest](#microsoft-wpd-in-a-windows-vm).

## Tested configuration

| Component | Tested setup |
| --- | --- |
| iPad | iPad 2 GSM, `A1396`, `iPad2,2`, USB `05AC:12A2`, iOS 9.3.5 |
| iOS setup | Jailbreak and SSH access for `ioreg` telemetry. A charging trial on stock iOS is pending. |
| Windows | Windows 11 x64 build 26300, Secure Boot enabled. Memory Integrity (HVCI) was inactive when checked. |
| Drivers | Apple USB `538.0.0.0` with `libusb-win32 1.4.0.2 x64` as a per-device filter |
| USB path | The tester confirmed at least 2 A at 5 V with data for the connection used in the `v0.1.0` trials. |
| Data check | Windows opened the iPad's `Internal Storage` during the trials and after rollback. |

On 23 November 2026, the `v0.1.0` executable ran both trials for 180 seconds. Each trial sent the 500 mA restore and `ioreg` confirmed the baseline afterward.

| Limit during trial | Successful `ioreg` samples at that limit | Median battery current before → during → after | Storage checks during trial |
| ---: | ---: | ---: | ---: |
| 1,000 mA | 34 | −1,065 → −49 → −567 mA | 12 of 12 |
| 2,000 mA | 36 | −566 → +358 → −619 mA | 12 of 12 |

The 1 A trial skipped two samples after SSH read errors. The README figure shows the 2 A trial. Input limits and battery current come from `ioreg`. USB bus current was not measured. Hands-on tests covered `charge trial`. The separate `charge enable` command is covered by automated tests. [Check the USB port](libusb-charge.md#check-the-usb-port)

### Screen brightness and battery current

On the iPad 2 GSM with jailbroken iOS 9.3.5, the iPad reported a 2 A input limit at 5 V throughout all three runs. With the same workload, we changed the brightness manually, waited 25 seconds and sampled over USBMUX every five seconds for three minutes. Each run included 37 readings. The battery sensor updated less often than we polled it.

| Brightness | Mean battery current | Range | Change in raw battery charge |
| ---: | ---: | ---: | ---: |
| 100% | −165 mA | −246 to −137 mA | −8 mAh |
| 75% | +60 mA | −14 to +106 mA | +4 mAh |
| 50% | +177 mA | +131 to +220 mA | +8 mAh |

The iOS `IsCharging` flag stayed true even at full brightness. The Windows app uses the sign of `InstantAmperage` for battery status. These results describe one setup. The current drawn at the USB port was not measured.

### Windows desktop app and CLI

**v0.5.0 · 2.4 A observation.** The Windows app recorded a completed 2,400 mA request for the connected iPad 2 GSM. Two USBMUX readings on that device showed a 2,400 mA limit at 5 V and +56 mA at the battery. This was a spot check. The workload and brightness were uncontrolled, so these readings cannot be compared directly with the brightness trials. The adapter's 2.4 A rating was unverified. Automated tests cover the 2.4 A trial and restore using a simulated USB connection.

On 17 December 2026, the Windows x64 v0.3.0 candidate ran on a physical Windows 11 PC with Apple USB, the existing libusb-win32 filter and an iPad 2 GSM. The tester confirmed a 2 A connection at 5 V with data. The GUI read the input limit and supply voltage over USB. Separate `ioreg` checks over SSH confirmed the limits below.

| Action | Reported input limit |
| --- | --- |
| Open the GUI after an earlier restore | 500 mA |
| Click **Apply 2.0 A**, then **Restore 0.5 A** | 2,000 → 500 mA |
| Restart the GUI with automatic charging enabled | Stayed at 500 mA |
| Unplug and reconnect to the same port, then click **Restore** | 2,000 → 500 mA |
| Run a 20-second CLI trial, then restart the GUI | 1,000 → 500 mA, stayed at 500 mA |
| Stop a second CLI trial early with **Restore** in the GUI | 1,000 → 500 mA |

During both trials the GUI showed **Charging trial in progress** and kept **Restore** available. The final `charge check` passed. These short checks verify control of the input limit. They do not measure USB current or long-term battery gain. Starting the app automatically at Windows sign-in was not tested.

### Earlier PowerShell results

The first public release used PowerShell for charging tests. On the same iPad, a three-minute 1.5 A trial showed −647 → +201 mA median battery current. Later three-minute trials showed +207 mA at 1.5 A and +212 mA at 2 A. A 30-minute trial reported 2 A across 298 successful samples, with a median of +210 mA and six samples at 500 mA after restore. These tests used a rear Thunderbolt 4 port, a USB-C to USB-A adapter, and a 30-pin data cable. The adapter's rating for those earlier tests was unverified.

## Filter installation and rollback

**v0.4.0 desktop setup.** On 17 December 2026, two runs used a physical iPad 2 GSM in a Windows 11 x64 VM (build 26100) with Microsoft WPD and no Apple software. The desktop app downloaded and verified libusb-win32 1.4.0.2, saved a rollback file and installed the filter. After USB passthrough was disconnected and restored, the app showed **Filter ready**. Removal finished offline. Windows still listed **Internal Storage** after removal.

**User Account Control (UAC).** In the second run, a local administrator started the app without elevation. All six checks passed. Windows asked for approval to install, detach and finish removal. Each prompt was declined first, then approved on retry. Declining installation left the filter absent. Declining detachment left `charge check` passing. After declining cleanup, reopening the app still offered **Finish removal**. Approving it removed the package and service and cleared the active rollback record.

These runs kept the reported input limit at 500 mA. They did not cover elevation with another account's credentials, Windows 10 or file transfers.

The `v0.1.0` ZIP was tested from the stock Apple stack. `filter install` created a rollback file. After reconnecting the iPad, `charge check` reported `PASS`.

`filter remove` detached the filter. After reconnecting, a second invocation removed the package, service, driver file, and installation journal. Windows kept Apple USB 538.0.0.0, File Explorer opened the iPad's storage, and `ioreg` reported 500 mA.

Earlier PowerShell tests also covered filter installation and rollback. A separate run verified 500 → 1,000 → 500 mA in `ioreg` with a manual restore.

## Microsoft WPD in a Windows VM

On 17 December 2026, a development CLI ran three timed trials on the same physical iPad 2 GSM (`05AC:12A2`). The Windows 11 Enterprise LTSC x64 guest (build 26100, Secure Boot on) had no Apple Mobile Device Service or Apple driver packages. The Windows host retained its Apple drivers. QEMU/KVM in Kali WSL 2 passed the iPad through over USB/IP.

The guest used Microsoft's `wpdmtp.inf` (`WUDFWpdMtp`) with the per-device libusb-win32 1.4.0.2 filter. The tester confirmed the physical connection's rating at 5 V with data before saving the corresponding 1 A or 2 A maximum for the guest's paired PCI and ACPI paths. `GET_STATUS` returned `0x0000`.

The CLI sent the charging requests over USB. A separate SSH session read `ioreg` on the jailbroken iPad every two seconds. Samples are grouped by the input limit reported by iOS.

| Limit | Duration | Samples at requested limit | Median battery current before → during → after | Storage checks during trial |
| ---: | ---: | ---: | ---: | ---: |
| 1,000 mA | 30 s | 15 | −510 → +7 → −508 mA | 3 of 3 |
| 2,000 mA | 30 s | 15 | −398 → −500 → −502 mA | 3 of 3 |
| 2,000 mA | 180 s | 90 | −532 → −27 → −515 mA | 18 of 18 |

All three trials automatically returned to 500 mA before disconnecting. Battery current updated less often than the input limit. In the 30-second 2 A run, the first nine readings stayed at −500 mA and the last six reached +31 mA. Over three minutes at 2 A, battery current averaged −16 mA. The iPad nearly broke even under this workload. Actual current on the USB cable was not measured.

The Windows Shell listed `Internal Storage` during the trials, after restore and after removing the filter. No files were transferred. The original Microsoft driver remained in place. A clean guest without `VCRUNTIME140.dll` also confirmed that setup stops before staging a driver.

**Desktop app check.** The CLI trials above used an earlier opt-in build. In a separate run, the installer detected WPD automatically. The GUI ran as administrator in the same guest. With a saved 1 A rating, the app disabled 1.5 A and 2 A. Clicking **Apply 1.0 A** raised the iPad's reported limit. After 30 seconds, **Restore 0.5 A** (`Alt+R`) returned it to 500 mA.

| GUI action | Limit from iOS | Samples at roughly 1 s intervals | Mean battery current |
| --- | ---: | ---: | ---: |
| Before applying | 500 mA | 15 | −524 mA |
| Apply 1.0 A | 1,000 mA | 30 | −323 mA |
| Restore 0.5 A | 500 mA | 31 | −404 mA |

The battery discharged more slowly at 1 A. The GUI displayed **Last request** and left voltage blank. A separate SSH session supplied these measurements. File Explorer showed storage before and after the test.

These WPD checks used development builds. WPD on native Windows, automatic reconnect with WPD, stock iOS and other models remain unverified. Automatic charging is disabled in detected Windows guests.

## Linux

An independent libusb probe tested the iPad 2 GSM (`A1396`, `05AC:12A2`, iOS 9.3.5 with jailbreak) through USB/IP on Kali WSL 2. The probe used the physical USB path rated for 2 A at 5 V with data. Each trial ran for 30 seconds.

| Requested limit | Samples at the requested limit | Last observed battery current during the trial | USB data checks |
| --- | --- | --- | --- |
| 1,000 mA | 15 of 15 | +88 mA | 6 of 6 |
| 2,000 mA | 15 of 15 | +440 mA | 6 of 6 |

Both trials returned to 500 mA in `ioreg`. The figures describe the limit reported by iOS and the battery current. Hardware verification of the packaged CLI on native Linux is pending. See the [Linux guide](linux.md) for scope and setup.

## macOS

An iPad 2 GSM charged using macOS's built-in USB charging when connected directly to a MacBook Pro through a USB-A to USB-C adapter. iOS reported a 2,400 mA input limit at 5 V and positive battery current.

## Report your iPad

1. Create and review a read-only USB report ([Windows](../README.md#help) · [Linux](linux.md#share-a-compatibility-report)). If the CLI cannot run, include its error and whether the host recognized the iPad.
2. On GitHub, select **Issues → New issue → iPad compatibility report**. Include the release tag, the CLI version or the source commit. Add your model, iOS version, whether the iPad has a jailbreak, host OS version, and the port, cable, and any adapter you used. Paste the reviewed USB report with personal identifiers removed from any additional logs.
3. Describe what you saw. A read-only report from Windows or Linux helps identify the device and plan a test. If you completed a charging trial, include the requested limit and duration, iPad workload, charging observations before, during, and after, the result of the restore, and whether USB data stayed connected.

For a charging report, identify the source of your evidence. The CLI output shows transfer outcomes. The iPad's charge icon and battery percentage describe observed behavior. A USB meter measures input current. `ioreg` provides the iOS-reported adapter limit and battery current. Reports with only transfer outcomes are useful for USB compatibility. Confirming a change in charging requires measurements or observed charging behavior.
