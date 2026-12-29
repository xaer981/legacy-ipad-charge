# Documentation

[Overview](../README.md) · [Windows setup](libusb-charge.md) · [Linux setup](linux.md) · [Device compatibility](compatibility.md)

| I want to… | Where to go |
| --- | --- |
| Check my hardware | [USB port and cable](#check-the-usb-port) · [iPad model](compatibility.md) · [Windows 10 status](libusb-charge.md#windows-10-x64-untested) |
| Set up charging for the first time | [Windows quick start](../README.md#quick-start) · [Linux quick start](linux.md#1-get-the-cli) |
| Charge on Windows without Apple software | [Microsoft WPD in the GUI and CLI](libusb-charge.md#microsoft-wpd) · [Hardware results](compatibility.md#microsoft-wpd-in-a-windows-vm) |
| Use the Windows desktop app | [Change the limit, set up automatic charging or minimize to the tray](libusb-charge.md#windows-desktop-app) |
| Manage the Windows charging filter | [Install in the app](libusb-charge.md#install-the-device-filter) · [Manual setup](libusb-charge.md#install-from-the-cli) · [Remove or recover](libusb-charge.md#remove-the-device-filter) |
| Read USB and battery data on Windows | [Understand the readings](libusb-charge.md#read-power-from-the-ipad-over-usb) · [Setup with or without iTunes](libusb-charge.md#apple-setup-for-live-readings) |
| Try a higher current or enable it for daily use | [Windows charging commands](libusb-charge.md#charging-commands) · [Linux trial and daily use](linux.md#3-try-a-higher-current) |
| Check whether charging worked | [Stock iOS or jailbreak](#verify-charging) |
| Fix a setup or charging error | [Windows](libusb-charge.md#troubleshooting) · [Linux](linux.md#troubleshooting) · [Read-only diagnostics](diagnostics.md) |
| Return to 500 mA | [Windows](libusb-charge.md#restore-500-ma) · [Linux](linux.md#4-enable-charging-for-daily-use) |
| Upgrade the app or remove the Windows filter | [Upgrade on Windows](libusb-charge.md#upgrade-on-windows) · [Remove the filter](libusb-charge.md#remove-the-device-filter) |
| Share results for a model | [Report your iPad](compatibility.md#report-your-ipad) |

## Check the USB port

1. Check the motherboard manual for the exact USB port and the specifications for your cable and every adapter or hub. Use the lowest current rating at 5 V with USB data. Recheck it after changing a component, even if the USB path reported by the CLI stays the same.
2. Budget **500 mA** for a USB 2.0 iPad on a standard USB-A data port. A documented **BC 1.2 charging downstream port** supports **1,500 mA** with data. The default **2,000 mA** request needs a path rated for 2 A at 5 V with data. [USB-IF port limits](https://compliance.usb.org/index.asp?Format=Standard&UpdateFile=Policies) · [USB-IF charging port tests](https://compliance.usb.org/index.asp?UpdateFile=Battery+Charging&tgt=post)
3. Use `devices` and `inspect --pid <PID>` to identify the USB path. Get its electrical rating from the hardware specifications. `bMaxPower` is the device's descriptor value, and `ioreg` reports the limit recognized by iOS. A USB meter with data passthrough can measure input current and voltage during a trial. [USB diagnostics](diagnostics.md#inspect-an-ipad)

Keep the standard USB mode if the lowest rating is unknown or below 1 A. `charge confirm-port` records the rating you enter for the current path. You need to verify that value yourself.

| Charging limit | Power at 5 V | CLI option |
| --- | ---: | --- |
| 1.0 A · trial default | 5 W | `--limit-ma 1000` |
| 1.5 A | 7.5 W | `--limit-ma 1500` |
| **2.0 A · daily default** | **10 W** | `--limit-ma 2000` |
| 2.4 A | 12 W | `--limit-ma 2400` |

These are input limits. The iPad can draw less, and the screen and apps use part of that power. A path saved at 2 A still allows up to 2 A after an upgrade.

## Verify charging

- **Windows GUI with Apple USB.** Watch [battery current](libusb-charge.md#read-power-from-the-ipad-over-usb) for a few minutes under your usual load. A negative value means the battery is draining. The app needs no SSH connection.
- **Stock iOS.** If the iPad doesn't share battery current, track its percentage under the same workload. Use a USB meter with data passthrough to measure input current. [Windows observations](libusb-charge.md#stock-ios) · [Linux observations](linux.md#verify-charging)
- **Jailbroken iPad with existing SSH access.** Use `monitor` to log the reported adapter limit and battery current. [Read battery current](diagnostics.md#read-battery-current)

## Implementation

See [protocol details](libusb-charge.md#protocol-details) and [references and notices](references.md) for implementation background.
