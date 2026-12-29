using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LegacyIpadCharge;

internal sealed record ChargeDevice(string InstanceId, bool Ready, string? Service, string? DriverInf,
    string[] LocationPaths, string[] UpperFilters, UsbIdentity? Usb = null, long? Arrival = null,
    string? DriverProvider = null)
{
    internal bool MicrosoftWpd => ChargingIpad.IsMicrosoftWpd(InstanceId, Service, DriverInf, DriverProvider);
}

internal sealed record ChargeTarget(string InstanceId, string? PortPath, long? Arrival, bool MicrosoftWpd = false);

internal static class ChargingIpad
{
    private static readonly Regex WindowsUsbPath = new(
        @"\A(?:PCIROOT|ACPI|ACPI_HAL)\([A-Z0-9_]+\)(?:#(?:ACPI|PCI)\([A-Z0-9_]+\))*#USBROOT\([0-9]+\)(?:#USB\([0-9]+\))+\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool Matches(string id) =>
        !id.Any(char.IsWhiteSpace) && Matches(UsbIdentity.Parse(id));

    internal static bool Matches(UsbIdentity? identity) => identity is
        { Vendor: 0x05AC, Interface: null, Product: 0x129A or 0x129F or 0x12A2 or 0x12A3 or
            0x12A4 or 0x12A5 or 0x12A6 or 0x12A9 or 0x12AB };

    // The Apple composite stack can also have a WPD child. Only the physical device qualifies.
    internal static bool IsMicrosoftWpd(string id, string? service, string? inf, string? provider) =>
        string.Equals(service, "WUDFWpdMtp", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(inf, "wpdmtp.inf", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(provider, "Microsoft", StringComparison.OrdinalIgnoreCase) && Matches(id);

    internal static ChargeDevice Select(IEnumerable<ChargeDevice> devices)
    {
        var ipads = devices.Where(d => d.Usb is { } usb ? Matches(usb) : Matches(d.InstanceId)).ToArray();
        if (ipads is not [{ Ready: true } device])
            throw new IOException("Expected one ready iPad with a listed USB ID. Connect it alone and check the compatibility guide.");
        return device;
    }

    internal static string? WindowsPortPath(ChargeDevice device)
    {
        var locations = device.LocationPaths.Where(path => WindowsUsbPath.IsMatch(path))
            .Select(path => path.ToUpperInvariant()).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        if (locations is [var location])
            return location;

        // Windows can name the same controller via ACPI and PCI. Bind the rating to both names.
        if (locations is not [var acpi, var pci] ||
            !acpi.StartsWith("ACPI", StringComparison.Ordinal) ||
            !pci.StartsWith("PCIROOT(", StringComparison.Ordinal))
            return null;

        static string UsbChain(string path) => path[path.IndexOf("#USBROOT(", StringComparison.Ordinal)..];
        return UsbChain(pci) == UsbChain(acpi) ? $"{pci}|{acpi}" : null;
    }
}

internal sealed record ChargingPaths(string SystemDirectory, string UserData, string Temp)
{
    internal string DriverFile => Path.Combine(SystemDirectory, "drivers", "libusb0.sys");
    internal string Journal => Path.Combine(SystemDirectory, "drivers", "LegacyIpadCharge-libusb.clixml");
    internal string ChargeLock => Path.Combine(Temp, "LegacyIpadCharge-libusb.lock");
}

internal static class LibusbFiles
{
    internal const string DriverHash = "CDA0070FE4F7C5DE5D3BB06FA6D7E29E6F6740C0F2FA319FB5C1AF235D78D616";
    internal const string InfHash = "62ABAB852A7FE61CFC9490A57908ED2793F3681575FABFB52987FEB44FD51AA3";
    internal const string ToolHash = "95F4F575639B9A4BF4F8A2F2EE226720CF87FB962AA33B6327EF0C704B63A3C4";

    internal static FileStream Lock(string path) =>
        new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    internal static void WriteAtomic(string path, string text, bool concurrentReaders = false)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporary, text);
            if (concurrentReaders && OperatingSystem.IsWindows() && File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}

internal interface IChargeConnection : IDisposable
{
    void Send(int offsetMa);
    ushort GetStatus() => throw new IOException("USB GET_STATUS is unavailable on this transport.");
}

internal interface IChargeHardware
{
    ChargeDevice[] Devices();
    string? PortPath(ChargeDevice device);
    IChargeConnection Open(ChargeDevice device);
}

internal sealed class ChargeCommands(IChargeHardware hardware, string userData, IChargeCoordination coordination,
    string transportName, TextWriter output, TextWriter errors, ChargeRequestState? requests = null)
{
    internal static bool IsSupportedLimit(int limitMa) => limitMa is 1000 or 1500 or 2000 or 2400;

    internal ChargeTarget Target(ChargeDevice device) =>
        new(device.InstanceId.ToUpperInvariant(), hardware.PortPath(device), device.Arrival, device.MicrosoftWpd);

    internal void Check(ChargeTarget? expected = null, bool wpdGetStatus = false)
    {
        using var operation = coordination.Lock();
        var device = SelectDevice(expected);
        if (wpdGetStatus && !device.MicrosoftWpd)
            throw new IOException("GET_STATUS requires Microsoft WPD on the physical iPad.");
        using var handle = hardware.Open(device);
        if (wpdGetStatus)
            output.WriteLine($"GET_STATUS_OK 0x{handle.GetStatus():X4} (USB device status only)");
        else
        {
            output.WriteLine($"PASS {transportName} matches the connected iPad. No USB requests sent.");
            if (device.MicrosoftWpd)
                output.WriteLine("Microsoft WPD detected. No Apple software is required to send requests. Verify charging on the iPad.");
        }
    }

    internal void ConfirmPort(int maxMa, ChargeTarget? expected = null)
    {
        using var operation = coordination.Lock();
        var device = SelectDevice(expected);
        var (location, file) = PortProfile(device);
        LibusbFiles.WriteAtomic(file, maxMa.ToString(CultureInfo.InvariantCulture));
        output.WriteLine($"PORT_LIMIT_SAVED {maxMa} mA {location}");
    }

    internal void Enable(int limitMa, ChargeTarget? expected = null, bool automatic = false)
    {
        using var operation = coordination.Lock();
        if (automatic && (expected is null || requests?.CanApplyAutomatically(expected) != true))
            return;
        using var handle = OpenForCharging(limitMa, out var target, expected);
        if (automatic)
            requests!.Record(target, limitMa, trial: false, pending: true);
        try { Send(handle, target, limitMa, prepared: automatic); }
        catch
        {
            try { Restore(handle, target); }
            catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
            {
                errors.WriteLine($"Restore after the failed transfer also failed. Reconnect the iPad before retrying. {error.Message}");
            }
            throw;
        }
        output.WriteLine($"ENABLE_OK {limitMa} mA {DateTimeOffset.Now:O}");
    }

    internal void Trial(int limitMa, TimeSpan duration, CancellationToken cancellationToken, bool requireWpd = false)
    {
        using var operation = coordination.Lock();
        using var handle = OpenForCharging(limitMa, out var target, requireWpd: requireWpd);
        using var signal = coordination.BeginTrial();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!signal.Requested)
            {
                Send(handle, target, limitMa, trial: true);
                output.WriteLine($"RAISE_OK {DateTimeOffset.Now:O}");
                signal.Wait(duration, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
        finally { Restore(handle, target); }
    }

    internal void Restore(CancellationToken cancellationToken, ChargeTarget? expected = null)
    {
        using var operation = coordination.LockForRestore(cancellationToken);
        var device = SelectDevice(expected);
        using var handle = hardware.Open(device);
        Restore(handle, requests is null ? null : Target(device));
    }

    private void Restore(IChargeConnection handle, ChargeTarget? target)
    {
        Send(handle, target, 500);
        output.WriteLine($"RESTORE_OK {DateTimeOffset.Now:O}");
    }

    private void Send(IChargeConnection handle, ChargeTarget? target, int limitMa, bool trial = false, bool prepared = false)
    {
        if (!prepared && requests is not null && target is not null)
            UpdateRequestState(() => requests.Record(target, limitMa, trial, pending: true));
        handle.Send(limitMa - 500);
        if (requests is not null && target is not null)
            UpdateRequestState(() => requests.Record(target, limitMa, trial));
    }

    private void UpdateRequestState(Action update)
    {
        try { update(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            errors.WriteLine($"Could not update the shared charging status. {error.Message}");
        }
    }

    private ChargeDevice SelectDevice(ChargeTarget? expected)
    {
        var device = ChargingIpad.Select(hardware.Devices());
        if (expected is not null && Target(device) != expected)
            throw new IOException("The iPad or USB connection changed. Check the current connection and try again.");
        return device;
    }

    private IChargeConnection OpenForCharging(int limitMa, out ChargeTarget target, ChargeTarget? expected = null,
        bool requireWpd = false)
    {
        if (!IsSupportedLimit(limitMa))
            throw new ArgumentOutOfRangeException(nameof(limitMa), "Use a charging limit of 1000, 1500, 2000, or 2400 mA.");
        var device = SelectDevice(expected);
        if (requireWpd && !device.MicrosoftWpd)
            throw new IOException("Expected Microsoft WPD on the physical iPad. Check the current driver.");
        var (location, file) = PortProfile(device);
        if (ReadPortLimit(location, file) is not { } limit)
            throw new IOException($"No confirmed current limit for {location}. Verify the rating and run charge confirm-port --max-ma <mA>.");
        if (limitMa > limit)
            throw new IOException($"Requested {limitMa} mA exceeds the confirmed limit of {limit} mA for {location}.");
        target = new ChargeTarget(device.InstanceId.ToUpperInvariant(), location, device.Arrival, device.MicrosoftWpd);
        var handle = hardware.Open(device);
        try
        {
            // The same instance ID can move to another USB port while the handle opens.
            var current = SelectDevice(target);
            if (current.Service != device.Service || !current.UpperFilters.SequenceEqual(device.UpperFilters))
                throw new IOException("The USB driver changed while opening the iPad. Check the connection and try again.");
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal int? PortLimit(ChargeDevice device)
    {
        var (location, file) = PortProfile(device);
        return ReadPortLimit(location, file);
    }

    private static int? ReadPortLimit(string location, string file)
    {
        if (!File.Exists(file))
            return null;
        if (!int.TryParse(File.ReadAllText(file).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit < 1)
            throw new IOException($"Invalid saved current limit for {location}. Verify the rating and run charge confirm-port again.");
        return limit;
    }

    private (string Location, string File) PortProfile(ChargeDevice device)
    {
        var location = hardware.PortPath(device)
            ?? throw new IOException("Cannot identify a single USB port path for the connected iPad.");
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(location)));
        return (location, Path.Combine(userData, "PortLimits", key + ".txt"));
    }
}
