# References and notices

[All guides](README.md) · [Quick start](../README.md#quick-start)

## Apple USB charging

- The CLI uses candidate iPad USB IDs from the Linux tools [`mkorenkov/ipad_charge`](https://github.com/mkorenkov/ipad_charge/blob/master/ipad_charge.c) and [`FD-/usb_charge`](https://github.com/FD-/usb_charge/blob/master/usb_charge.c). The same ID list applies on Windows and Linux.
- Both backends use the project's request layout with `wValue=0`. The upstream Linux tools use a different value. See [protocol details](libusb-charge.md#protocol-details) and [hardware results by platform](compatibility.md).
- [Apple accessory documentation](https://developer.apple.com/accessories/) and the [Linux Apple MFi fast-charge driver](https://github.com/torvalds/linux/blob/master/drivers/usb/misc/apple-mfi-fastcharge.c) provide protocol context.

## Windows USB stack

- [Microsoft USB control transfers](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/usb-control-transfer) and [WinUSB considerations](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/winusb-considerations).
- [USB composite device configuration](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/selecting-the-configuration-for-a-multiple-interface--composite--usb-d) and [driver package catalogs](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/catalog-files).
- [WinUSB initialization](https://learn.microsoft.com/en-us/windows/win32/api/winusb/nf-winusb-winusb_initialize), [Configuration Manager](https://learn.microsoft.com/en-us/windows/win32/api/cfgmgr32/) and [USBView](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/usbview).

## Licenses

- The project's source and documentation use the [MIT License](../LICENSE).
- The Windows ZIP includes the desktop app and CLI. The [libusb-win32 1.4.0.2 filter](https://github.com/mcuee/libusb-win32/releases/tag/release_1.4.0.2) is distributed separately under its own license. The app downloads it from the upstream release when you select **Install charging filter…**. CLI users download it manually. Apple software is optional for live readings and is distributed separately.
- The Linux binary uses the distribution's [libusb-1.0 runtime](https://github.com/libusb/libusb) under its own LGPL license.
- Each archive includes the .NET runtime license and third-party notices. The Windows ZIP also includes the Windows Desktop runtime license.
