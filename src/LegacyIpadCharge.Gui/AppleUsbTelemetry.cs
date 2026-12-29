using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace LegacyIpadCharge.Gui;

internal sealed record UsbTelemetry(int? LimitMa = null, int? SupplyMv = null, string? Message = null,
    bool NeedsAppleSetup = false, int? BatteryMa = null, int? BatteryPercent = null);

internal static class AppleUsbTelemetry
{
    internal const string WorkerArgument = "--read-usb-telemetry";
    private const string MobileDevice = "MobileDevice.dll";
    private const string CoreFoundation = "CoreFoundation.dll";
    private static readonly string AppleSupportDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "Apple", "Mobile Device Support");
    private const string DeviceNotFound = "Apple Mobile Device Service cannot see this iPad over USB. Check the Apple USB connection.";
    private const string TrustRequired = "Unlock the iPad and confirm Trust This Computer in Apple's device software.";
    private const string TelemetryUnavailable = "This iPad did not report an input limit or supply voltage over USB.";

    internal static UsbTelemetry MissingSupport { get; } = new(
        Message: "Apple Mobile Device Support x64 is missing or could not load.", NeedsAppleSetup: true);

    internal static bool HasDesktopLibraries => File.Exists(Path.Combine(AppleSupportDirectory, MobileDevice)) &&
        File.Exists(Path.Combine(AppleSupportDirectory, CoreFoundation));

    internal static async Task<UsbTelemetry> ReadAsync(string instanceId)
    {
        if (!HasDesktopLibraries)
            return MissingSupport;

        // Keep Apple's native calls outside the window process so a stalled read can be stopped.
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };
        start.ArgumentList.Add(WorkerArgument);
        try
        {
            using var worker = Process.Start(start) ?? throw new IOException("Could not start the USB reader.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try
            {
                await worker.StandardInput.WriteLineAsync(instanceId.AsMemory(), timeout.Token).ConfigureAwait(false);
                worker.StandardInput.Close();
                var output = worker.StandardOutput.ReadToEndAsync(timeout.Token);
                await worker.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                if (worker.ExitCode == 0 && JsonSerializer.Deserialize<UsbTelemetry>(await output.ConfigureAwait(false)) is { } result)
                    return result;
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                if (!worker.HasExited)
                    worker.Kill();
                return new(Message: "USB telemetry timed out. Check that the iPad is unlocked and connected.");
            }
        }
        catch (Exception error) when (error is IOException or Win32Exception or JsonException or InvalidOperationException)
        {
            return new(Message: "The USB telemetry reader could not run.");
        }
        return new(Message: "Apple Mobile Device Support could not read USB telemetry.");
    }

    internal static int RunWorker()
    {
        using var deadline = new Timer(_ => Environment.Exit(1), null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);
        using var input = new StreamReader(Console.OpenStandardInput());
        var instanceId = input.ReadLine();
        if (instanceId is null || instanceId.Length > 256 || !ChargingIpad.Matches(instanceId))
            return 1;

        using var output = Console.OpenStandardOutput();
        JsonSerializer.Serialize(output, ReadDevice(instanceId));
        return 0;
    }

    private static UsbTelemetry ReadDevice(string instanceId)
    {
        try
        {
            return AppleDevice.Read(instanceId[(instanceId.LastIndexOf('\\') + 1)..]);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return MissingSupport;
        }
        catch (XmlException)
        {
            return new(Message: TelemetryUnavailable);
        }
    }

    internal static UsbTelemetry Parse(Stream xml)
    {
        using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        var reply = XDocument.Load(reader).Root?.Element("dict");
        var status = Value(reply, "Status");
        if (status?.Name != "string" || status.Value != "Success")
            return new(Message: TelemetryUnavailable);

        var power = Value(Value(reply, "Diagnostics"), "IORegistry");
        // IsCharging can stay true while the battery supplies part of the load.
        var current = Value(power, "InstantAmperage");
        var signed = current?.Name == "integer" ? BatteryTelemetry.ParseCurrent(current.Value) : null;
        int? batteryMa = signed is >= int.MinValue and <= int.MaxValue ? (int)signed.Value : null;
        var capacity = NonNegativeInteger(power, "CurrentCapacity");
        var maximum = NonNegativeInteger(power, "MaxCapacity");
        int? percent = maximum > 0 && capacity <= maximum
            ? (int)Math.Round(100m * capacity.Value / maximum.Value, MidpointRounding.AwayFromZero) : null;
        if (Value(power, "ExternalConnected")?.Name == "false")
            return new(Message: "The iPad reports no external power.", BatteryMa: batteryMa, BatteryPercent: percent);

        var adapter = Value(power, "AdapterDetails");
        var limit = PositiveInteger(adapter, "Amperage") ?? PositiveInteger(adapter, "Current");
        var supply = PositiveInteger(adapter, "AdapterVoltage") ?? PositiveInteger(adapter, "Voltage");
        return new(limit, supply, limit is null && supply is null ? TelemetryUnavailable : null,
            BatteryMa: batteryMa, BatteryPercent: percent);
    }

    private static XElement? Value(XElement? dictionary, string key) => dictionary?.Name == "dict"
        ? dictionary.Elements("key").FirstOrDefault(element => element.Value == key)?.ElementsAfterSelf().FirstOrDefault()
        : null;

    private static int? PositiveInteger(XElement? dictionary, string key)
    {
        var value = NonNegativeInteger(dictionary, key);
        return value > 0 ? value : null;
    }

    private static int? NonNegativeInteger(XElement? dictionary, string key) =>
        Value(dictionary, key) is { } value && value.Name == "integer" &&
        int.TryParse(value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static class AppleDevice
    {
        private const uint Utf8 = 0x08000100;
        private const int XmlFormat = 100;
        private const int UsbInterface = 1;
        static AppleDevice()
        {
            NativeLibrary.SetDllImportResolver(typeof(AppleDevice).Assembly, (name, _, _) =>
            {
                if (name is not (CoreFoundation or MobileDevice))
                    return 0;
                // Search the Apple install directory and System32 for dependencies.
                var library = LoadLibraryExW(Path.Combine(AppleSupportDirectory, name), 0, 0x100 | 0x800);
                return library != 0 ? library : throw new DllNotFoundException(name);
            });
        }

        internal static UsbTelemetry Read(string serial)
        {
            var devices = AMDCreateDeviceList();
            if (devices == 0)
                return new(Message: DeviceNotFound);
            try
            {
                var count = CFArrayGetCount(devices);
                for (nint index = 0; index < count; index++)
                {
                    var device = CFArrayGetValueAtIndex(devices, index);
                    if (device != 0 && AMDeviceGetInterfaceType(device) == UsbInterface && Matches(device, serial))
                        return ReadConnection(device);
                }
                return new(Message: DeviceNotFound);
            }
            finally { CFRelease(devices); }
        }

        private static bool Matches(nint device, string serial)
        {
            var identifier = AMDeviceCopyDeviceIdentifier(device);
            if (identifier == 0)
                return false;
            try
            {
                var buffer = new byte[128];
                if (!CFStringGetCString(identifier, buffer, buffer.Length, Utf8))
                    return false;
                var length = Array.IndexOf(buffer, (byte)0);
                if (length <= 0)
                    return false;
                var usbSerial = Encoding.ASCII.GetString(buffer, 0, length).Replace("-", "");
                return string.Equals(usbSerial, serial.Replace("-", ""), StringComparison.OrdinalIgnoreCase);
            }
            finally { CFRelease(identifier); }
        }

        private static UsbTelemetry ReadConnection(nint device)
        {
            if (AMDeviceConnect(device) != 0)
                return new(Message: DeviceNotFound);
            try
            {
                if (AMDeviceIsPaired(device) == 0 || AMDeviceValidatePairing(device) != 0 || AMDeviceStartSession(device) != 0)
                    return new(Message: TrustRequired);
                try { return ReadSession(device); }
                finally { AMDeviceStopSession(device); }
            }
            finally { AMDeviceDisconnect(device); }
        }

        private static UsbTelemetry ReadSession(nint device)
        {
            var name = CFStringCreateWithCString(0, "com.apple.mobile.diagnostics_relay", Utf8);
            if (name == 0)
                return new(Message: TelemetryUnavailable);
            nint channel;
            try
            {
                if (AMDeviceSecureStartService(device, name, 0, out channel) != 0 || channel == 0)
                    return new(Message: "Apple diagnostics is unavailable. Unlock the iPad and check trust on this PC.");
            }
            finally { CFRelease(name); }

            try
            {
                var result = Query(channel, "AppleARMPMUCharger");
                if (result.Message != TelemetryUnavailable)
                    return result;
                var fallback = Query(channel, "IOPMPowerSource");
                return fallback with
                {
                    BatteryMa = result.BatteryMa ?? fallback.BatteryMa,
                    BatteryPercent = result.BatteryPercent ?? fallback.BatteryPercent
                };
            }
            finally
            {
                AMDServiceConnectionInvalidate(channel);
                CFRelease(channel);
            }
        }

        private static UsbTelemetry Query(nint channel, string entryClass)
        {
            var xml = Encoding.UTF8.GetBytes($"<plist version=\"1.0\"><dict><key>Request</key><string>IORegistry</string><key>EntryClass</key><string>{entryClass}</string></dict></plist>");
            var input = CFDataCreate(0, xml, xml.Length);
            if (input == 0)
                return new(Message: TelemetryUnavailable);

            nint request;
            try { request = CFPropertyListCreateWithData(0, input, 0, 0, 0); }
            finally { CFRelease(input); }
            if (request == 0)
                return new(Message: TelemetryUnavailable);
            try
            {
                if (AMDServiceConnectionSendMessage(channel, request, XmlFormat) != 0)
                    return new(Message: TelemetryUnavailable);
            }
            finally { CFRelease(request); }

            if (AMDServiceConnectionReceiveMessage(channel, out var response, 0) != 0 || response == 0)
                return new(Message: TelemetryUnavailable);
            try
            {
                var data = CFPropertyListCreateData(0, response, XmlFormat, 0, 0);
                if (data == 0)
                    return new(Message: TelemetryUnavailable);
                try
                {
                    var length = CFDataGetLength(data);
                    if (length is <= 0 or > 262144)
                        return new(Message: TelemetryUnavailable);
                    var bytes = new byte[(int)length];
                    Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, bytes.Length);
                    using var stream = new MemoryStream(bytes, writable: false);
                    return Parse(stream);
                }
                finally { CFRelease(data); }
            }
            finally { CFRelease(response); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern nint LoadLibraryExW(string path, nint file, uint flags);

        [DllImport(CoreFoundation)] private static extern void CFRelease(nint value);
        [DllImport(CoreFoundation)] private static extern nint CFArrayGetCount(nint array);
        [DllImport(CoreFoundation)] private static extern nint CFArrayGetValueAtIndex(nint array, nint index);
        [DllImport(CoreFoundation)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool CFStringGetCString(nint text, [Out] byte[] buffer, nint size, uint encoding);
        [DllImport(CoreFoundation)] private static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);
        [DllImport(CoreFoundation)] private static extern nint CFDataCreate(nint allocator, byte[] bytes, nint length);
        [DllImport(CoreFoundation)] private static extern nint CFDataGetLength(nint data);
        [DllImport(CoreFoundation)] private static extern nint CFDataGetBytePtr(nint data);
        [DllImport(CoreFoundation)] private static extern nint CFPropertyListCreateWithData(nint allocator, nint data, nuint options, nint format, nint error);
        [DllImport(CoreFoundation)] private static extern nint CFPropertyListCreateData(nint allocator, nint plist, nint format, nuint options, nint error);

        [DllImport(MobileDevice)] private static extern nint AMDCreateDeviceList();
        [DllImport(MobileDevice)] private static extern int AMDeviceGetInterfaceType(nint device);
        [DllImport(MobileDevice)] private static extern nint AMDeviceCopyDeviceIdentifier(nint device);
        [DllImport(MobileDevice)] private static extern int AMDeviceConnect(nint device);
        [DllImport(MobileDevice)] private static extern int AMDeviceDisconnect(nint device);
        [DllImport(MobileDevice)] private static extern int AMDeviceIsPaired(nint device);
        [DllImport(MobileDevice)] private static extern int AMDeviceValidatePairing(nint device);
        [DllImport(MobileDevice)] private static extern int AMDeviceStartSession(nint device);
        [DllImport(MobileDevice)] private static extern int AMDeviceStopSession(nint device);
        [DllImport(MobileDevice)] private static extern int AMDeviceSecureStartService(nint device, nint name, nint options, out nint channel);
        [DllImport(MobileDevice)] private static extern int AMDServiceConnectionSendMessage(nint channel, nint message, nint format);
        [DllImport(MobileDevice)] private static extern int AMDServiceConnectionReceiveMessage(nint channel, out nint message, nint format);
        [DllImport(MobileDevice)] private static extern void AMDServiceConnectionInvalidate(nint channel);
    }
}
