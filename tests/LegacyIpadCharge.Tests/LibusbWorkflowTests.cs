using System.Collections.Concurrent;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using LegacyIpadCharge;

internal static class LibusbWorkflowTests
{
    private const string Ipad = @"USB\VID_05AC&PID_12A2\MOCK";
    private const string Candidate = @"USB\VID_05AC&PID_12AB\MOCK";
    private const string FirstPort = "PCIROOT(80)#PCI(1400)#USBROOT(0)#USB(2)";
    private const string SecondPort = FirstPort + "#USB(1)";

    internal static void RequestsAndDevices()
    {
        Check(Convert.ToHexString(LibusbConnection.RequestHeader()) == "B80B0000" + new string('0', 40));
        const string prefix = "B80B000002000000000000004000000000000000";
        foreach (var (offset, suffix) in new[] { (0, "00000000"), (500, "F4010000"), (1000, "E8030000"),
            (1500, "DC050000"), (1900, "6C070000") })
        {
            Check(Convert.ToHexString(LibusbConnection.Request(offset)) == prefix + suffix);
            Check(Convert.ToHexString(AppleChargingProtocol.ActiveCurrent(offset).ToBytes()) == "40400000" + suffix);
        }

        var buffer = new byte[256];
        var bytes = Encoding.ASCII.GetBytes(@"\Registry\Machine\System\CurrentControlSet\Enum\" + Ipad + "\\Device Parameters\0");
        bytes.CopyTo(buffer, 0);
        Check(LibusbConnection.MatchesInstance(buffer, (uint)bytes.Length, Ipad.ToLowerInvariant()));
        Check(!LibusbConnection.MatchesInstance(buffer, (uint)bytes.Length, Candidate));
        Check(!LibusbConnection.MatchesInstance(buffer, (uint)bytes.Length - 1, Ipad));
        foreach (var pid in new[] { "129A", "129F", "12A2", "12A3", "12A4", "12A5", "12A6", "12A9", "12AB" })
            Check(ChargingIpad.Matches($@"USB\VID_05AC&PID_{pid}\MOCK"));
        Check(!ChargingIpad.Matches(@"USB\VID_05AC&PID_12A8\IPHONE"));
        Check(!ChargingIpad.Matches(@"USB\VID_05AC&PID_12AB&MI_00\FUNCTION"));
        Check(!ChargingIpad.Matches(@"USB\VID_DEAD&PID_12AB\OTHER"));
        Fails(() => ChargingIpad.Select([Device(), Device(Candidate)]), "one ready iPad");
        Fails(() => ChargingIpad.Select([Device() with { Ready = false }]), "one ready iPad");
    }

    private static ChargeDevice WpdDevice() => Device() with
    {
        Service = "WUDFWpdMtp", DriverInf = "wpdmtp.inf", DriverProvider = "Microsoft", Arrival = 41
    };

    internal static void WindowsPortAliases()
    {
        const string pci = "PCIROOT(0)#PCI(0200)#USBROOT(0)#USB(6)";
        const string acpi = "ACPI(_SB_)#ACPI(PCI0)#ACPI(S10_)#USBROOT(0)#USB(6)";
        const string otherPci = "PCIROOT(0)#PCI(0400)#PCI(0000)#USBROOT(0)#USB(6)";
        const string otherAcpi = "ACPI(_SB_)#ACPI(PCI0)#ACPI(S20_)#PCI(0000)#USBROOT(0)#USB(6)";
        using var rig = new Rig();
        var commands = new ChargeCommands(rig, rig.Paths.UserData, Coordination(rig), "mock", TextWriter.Null, TextWriter.Null);
        ChargeDevice Connect(params string[] paths)
        {
            var device = WpdDevice() with { LocationPaths = paths };
            rig.DevicesList = [device];
            return device;
        }

        Check(ChargingIpad.WindowsPortPath(Connect(pci, acpi)) == $"{pci}|{acpi}");
        commands.ConfirmPort(1000);
        Check(commands.PortLimit(Connect(acpi.ToLowerInvariant(), pci, acpi)) == 1000);
        Check(commands.PortLimit(Connect(pci)) is null);
        Check(commands.PortLimit(Connect(acpi)) is null);
        Check(commands.PortLimit(Connect(otherPci, acpi)) is null);
        Check(commands.PortLimit(Connect(pci, otherAcpi)) is null);
        Check(commands.PortLimit(Connect(otherAcpi, otherPci)) is null);
        Check(commands.PortLimit(Connect(pci + "#USB(3)", acpi + "#USB(3)")) is null);

        foreach (var paths in new string[][]
        {
            [pci, otherPci], [acpi, otherAcpi], [pci, acpi, otherPci],
            [pci, acpi.Replace("USBROOT(0)", "USBROOT(1)")], [pci, acpi.Replace("USB(6)", "USB(5)")],
            [pci, acpi + "#USB(3)"], [pci + "#USB(3)", acpi.Replace("USB(6)", "USB(5)") + "#USB(3)"]
        })
        {
            Connect(paths);
            Fails(() => commands.ConfirmPort(1000), "single USB port path");
            Fails(() => commands.Trial(1000, TimeSpan.Zero, CancellationToken.None),
                "single USB port path");
        }
        Check(rig.OpenCount == 0 && rig.Requests.IsEmpty);
        Connect(acpi, pci);
        Fails(() => commands.Trial(1500, TimeSpan.Zero, CancellationToken.None), "exceeds");
        commands.Trial(1000, TimeSpan.Zero, CancellationToken.None);
        Check(rig.Requests.SequenceEqual([500, 0]));
    }

    internal static void MaximumLimit()
    {
        using var rig = new Rig();
        var state = new ChargeRequestState(rig.Paths.UserData);
        var commands = new ChargeCommands(rig, rig.Paths.UserData, Coordination(rig), "mock",
            TextWriter.Null, TextWriter.Null, state);
        var device = Device() with { Arrival = 1 };
        rig.DevicesList = [device];
        var target = commands.Target(device);
        void Trial() => commands.Trial(2400, TimeSpan.Zero, CancellationToken.None);

        Fails(Trial, "No confirmed current limit");
        commands.ConfirmPort(2000);
        Fails(Trial, "confirmed limit of 2000");
        Fails(() => commands.Enable(2400), "confirmed limit of 2000");
        Fails(() => commands.Enable(2400, target, automatic: true), "confirmed limit of 2000");
        commands.ConfirmPort(2399);
        Fails(Trial, "confirmed limit of 2399");
        Check(rig.OpenCount == 0 && rig.Requests.IsEmpty && state.Read(target) is null);

        commands.ConfirmPort(2400);
        Trial();
        Check(rig.Requests.SequenceEqual([1900, 0]) && state.Read(target) is { LimitMa: 500, Trial: false });
        commands.Enable(2400);
        Check(state.Read(target) is { LimitMa: 2400, Trial: false });
        commands.ConfirmPort(2000);
        commands.Restore(CancellationToken.None);
        Check(rig.Requests.SequenceEqual([1900, 0, 1900, 0]));

        rig.DevicesList = [device with { Arrival = 2 }];
        commands.ConfirmPort(3000);
        commands.Enable(2400, commands.Target(rig.DevicesList.Single()), automatic: true);
        Check(rig.Requests.Last() == 1900);
        try
        {
            commands.Enable(2401);
            throw new InvalidOperationException("Accepted more than 2400 mA.");
        }
        catch (ArgumentOutOfRangeException) { }
        rig.FailNextTransfer = true;
        Fails(Trial, "transfer interrupted");
        Check(rig.Requests.SequenceEqual([1900, 0, 1900, 0, 1900, 1900, 0]));
    }

    internal static void WpdInstallation()
    {
        using var rig = new Rig();
        var command = new FilterInstallation(rig, rig.Paths, TextWriter.Null);
        var wpd = WpdDevice() with { UpperFilters = [] };
        Check((wpd with { Service = "wudfwpdmtp", DriverInf = "WPDMTP.INF" }).MicrosoftWpd);
        foreach (var other in new[]
        {
            Device(), wpd with { Service = "winusb" }, wpd with { DriverInf = "oem11.inf" },
            wpd with { DriverProvider = null }, wpd with { DriverProvider = "Other" },
            wpd with { InstanceId = @"USB\VID_05AC&PID_12A2&MI_00\MOCK" }
        })
        {
            Check(!other.MicrosoftWpd);
            rig.DevicesList = [other];
            Fails(() => command.Install(rig.Bin, requireWpd: true),
                ChargingIpad.Matches(other.InstanceId) ? "Expected Microsoft WPD" : "one ready iPad");
            if (other.Service != "usbccgp")
                Fails(() => command.Install(rig.Bin),
                    ChargingIpad.Matches(other.InstanceId) ? "Expected Microsoft WPD" : "one ready iPad");
        }
        rig.DevicesList = [wpd];
        Check(rig.Operations.Count == 0 && !File.Exists(rig.Paths.Journal));

        // Simulate Windows Update switching drivers after the package is staged.
        rig.AfterStaging = () => rig.DevicesList = [Device()];
        Fails(() => command.Install(rig.Bin), "changed during setup");
        var interrupted = FilterReceipt.Read(rig.Paths.Journal);
        Check(interrupted.InboxInf == "wpdmtp.inf" && !File.Exists(rig.Paths.DriverFile));
        command.Remove(interrupted.RollbackFile!, null);
        Check(rig.Operations.SequenceEqual(["/add-driver", "/delete-driver"]));

        rig.AfterStaging = null;
        rig.DevicesList = [wpd];
        rig.Operations.Clear();
        command.Install(rig.Bin);
        var state = FilterReceipt.Read(rig.Paths.Journal);
        Check(state.AppleInf is null && state.InboxInf == "wpdmtp.inf" && state.LibusbInf == "oem42.inf");
        Check(rig.Operations.SequenceEqual(["/add-driver", "install"]));
        foreach (var invalid in new[] { state with { InboxInf = "usb.inf" }, state with { AppleInf = "oem1.inf" },
            state with { LibusbInf = "wpdmtp.inf" } })
        {
            invalid.Save(rig.Paths.Journal);
            Fails(() => command.Remove(state.RollbackFile!, null), "Invalid rollback data");
        }
        state.Save(rig.Paths.Journal);
        rig.Bindings = [new(Ipad, FilterBindingKind.Upper), new(Ipad, FilterBindingKind.Stack)];
        command.Remove(state.RollbackFile!, null);
        Fails(() => command.Remove(state.RollbackFile!, null), "Reconnect");
        rig.Bindings = [];
        command.Remove(state.RollbackFile!, null);
        Check(rig.Operations.SequenceEqual(["/add-driver", "install", "uninstall", "/delete-driver"]));
        Check(!File.Exists(rig.Paths.Journal) && !File.Exists(rig.Paths.DriverFile));
    }

    internal static void WpdTrial()
    {
        using var rig = new Rig();
        using var output = new StringWriter();
        var commands = new ChargeCommands(rig, rig.Paths.UserData, Coordination(rig), "mock", output, TextWriter.Null);
        void Trial() => commands.Trial(1000, TimeSpan.Zero, CancellationToken.None, requireWpd: true);
        Fails(() => commands.Check(wpdGetStatus: true), "requires Microsoft WPD");
        Fails(Trial, "Expected Microsoft WPD");
        Check(rig.OpenCount == 0);

        rig.DevicesList = [WpdDevice()];
        commands.Check();
        Check(rig.StatusReads == 0 && rig.Requests.IsEmpty && output.ToString().Contains("Microsoft WPD"));
        commands.Check(wpdGetStatus: true);
        Check(rig.StatusReads == 1 && output.ToString().Contains("GET_STATUS_OK 0x0001") && rig.Requests.IsEmpty);
        commands.Restore(CancellationToken.None);
        Check(rig.Requests.SequenceEqual([0]));
        rig.Requests.Clear();
        Fails(Trial, "No confirmed current limit");
        commands.ConfirmPort(1000);
        Fails(() => commands.Trial(2000, TimeSpan.Zero, CancellationToken.None), "confirmed limit");
        Check(rig.Requests.IsEmpty);
        Trial();
        Check(rig.Requests.SequenceEqual([500, 0]));
        rig.Requests.Clear();
        rig.FailNextTransfer = true;
        Fails(Trial, "transfer interrupted");
        Check(rig.Requests.SequenceEqual([500, 0]));
    }

    internal static void WpdDailyCharging()
    {
        using var rig = new Rig();
        var state = new ChargeRequestState(rig.Paths.UserData);
        var commands = new ChargeCommands(rig, rig.Paths.UserData, Coordination(rig), "mock",
            TextWriter.Null, TextWriter.Null, state);
        var device = WpdDevice();
        rig.DevicesList = [device];
        var target = commands.Target(device);
        Check(target.MicrosoftWpd);
        Fails(() => commands.Enable(2000), "No confirmed current limit");
        commands.ConfirmPort(1000, target);
        Fails(() => commands.Enable(1500, target), "exceeds");
        Check(rig.OpenCount == 0 && rig.Requests.IsEmpty);

        commands.ConfirmPort(2000);
        commands.Enable(2000);
        Check(rig.Requests.SequenceEqual([1500]) && state.Read(target) is { LimitMa: 2000, Trial: false });
        var composite = device with { Service = "usbccgp", DriverInf = "oem11.inf" };
        rig.DevicesList = [composite];
        Check(state.Read(commands.Target(composite)) is null);
        Fails(() => commands.Enable(2000, target), "USB connection changed");
        rig.DevicesList = [device];
        commands.Restore(CancellationToken.None, target);
        Check(state.Read(target) is { LimitMa: 500, Trial: false });
        commands.Enable(1500, target);
        Check(state.Read(target) is { LimitMa: 1500 });
        rig.FailNextTransfer = true;
        Fails(() => commands.Enable(1000), "transfer interrupted");
        Check(rig.Requests.SequenceEqual([1500, 0, 1000, 500, 0]));
        Check(state.Read(target) is { LimitMa: 500 } && rig.StatusReads == 0);
    }

    internal static void AutomaticAfterRestore()
    {
        using var rig = new Rig();
        var device = WpdDevice();
        rig.DevicesList = [device];
        ChargeCommands Session() => new(rig, rig.Paths.UserData, Coordination(rig), "mock",
            TextWriter.Null, Console.Error, new ChargeRequestState(rig.Paths.UserData));
        var cli = Session();
        var target = cli.Target(device);
        cli.ConfirmPort(2000);
        var gui = Session();
        cli.Restore(CancellationToken.None);
        gui.Enable(2000, target, automatic: true);
        Session().Enable(2000, target, automatic: true);
        Check(rig.Requests.SequenceEqual([0]));

        cli.Trial(1000, TimeSpan.Zero, CancellationToken.None);
        gui.Enable(2000, target, automatic: true);
        Check(rig.Requests.SequenceEqual([0, 500, 0]));
        gui.Enable(1000, target);
        Session().Enable(2000, target, automatic: true);
        Check(rig.Requests.SequenceEqual([0, 500, 0, 500]));

        rig.DevicesList = [device with { Arrival = 42 }];
        var next = cli.Target(rig.DevicesList.Single());
        gui.Enable(2000, next, automatic: true);
        Session().Enable(2000, next, automatic: true);
        Check(rig.Requests.SequenceEqual([0, 500, 0, 500, 1500]));

        var history = new ChargeRequestState(rig.Paths.UserData);
        history.Record(next, 500, false, pending: true);
        Check(history.Read(next) is null && !history.CanApplyAutomatically(next));
        File.WriteAllText(Path.Combine(rig.Paths.UserData, "LastChargeRequest.json"), "{}");
        Fails(() => gui.Enable(2000, next, automatic: true), "Invalid charging history");
        cli.Restore(CancellationToken.None);
        Check(history.Read(next) is { LimitMa: 500 } && rig.Requests.Count == 6);
    }

    internal static void RecheckAfterOpen()
    {
        using var rig = new Rig();
        var device = WpdDevice();
        rig.DevicesList = [device];
        var commands = new ChargeCommands(rig, rig.Paths.UserData, Coordination(rig), "mock", TextWriter.Null, TextWriter.Null);
        commands.ConfirmPort(2000);
        foreach (var changed in new[] { device with { LocationPaths = [SecondPort] },
                     device with { Arrival = 42 }, device with { Service = "usbccgp" } })
        {
            rig.DevicesList = [device];
            rig.AfterOpen = () => rig.DevicesList = [changed];
            Fails(() => commands.Enable(2000), "USB connection changed");
            rig.DevicesList = [device];
            Fails(() => commands.Trial(1000, TimeSpan.Zero, CancellationToken.None), "USB connection changed");
        }
        rig.DevicesList = [device];
        rig.AfterOpen = () => rig.DevicesList = [device with { UpperFilters = ["other"] }];
        Fails(() => commands.Enable(2000), "USB driver changed");
        Check(rig.Requests.IsEmpty && rig.OpenCount == 7 && rig.CloseCount == 7);
    }

    private static IChargeCoordination Coordination(Rig rig)
    {
        if (OperatingSystem.IsWindows())
            return new WindowsChargeCoordination(rig.Paths.ChargeLock, @"Local\LegacyIpadCharge-test-" + Guid.NewGuid());
        if (OperatingSystem.IsLinux())
            return new LinuxChargeCoordination(rig.Paths.UserData);
        throw new PlatformNotSupportedException();
    }

    internal static void Charging()
    {
        using var rig = new Rig();
        var coordination = Coordination(rig);
        var commands = new ChargeCommands(rig, rig.Paths.UserData, coordination, "mock", TextWriter.Null, Console.Error,
            new ChargeRequestState(rig.Paths.UserData));
        var shared = new ChargeRequestState(rig.Paths.UserData);
        commands.Check();
        rig.DevicesList = [Device(Candidate)];
        Fails(() => commands.Enable(2000), "No confirmed current limit");
        Check(rig.Requests.IsEmpty);
        Check(rig.OpenCount == 1);

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FirstPort)));
        var oldProfile = Path.Combine(rig.Paths.UserData, "PortLimits", hash + ".txt");
        Directory.CreateDirectory(Path.GetDirectoryName(oldProfile)!);
        File.WriteAllText(oldProfile, "2000");
        rig.DevicesList = [Device(Candidate) with { LocationPaths = [FirstPort.ToLowerInvariant(), FirstPort], Arrival = 41 }];
        var target = commands.Target(rig.DevicesList.Single());
        Check(commands.PortLimit(rig.DevicesList.Single()) == 2000);
        Fails(() => commands.Enable(2000, target with { Arrival = 42 }), "USB connection changed");
        Fails(() => commands.ConfirmPort(1000, target with { PortPath = SecondPort }), "USB connection changed");
        Check(commands.PortLimit(rig.DevicesList.Single()) == 2000);
        Check(rig.Requests.IsEmpty && rig.OpenCount == 1);
        commands.Enable(2000, target);
        Check(shared.Read(target) is { LimitMa: 2000, Trial: false });
        Check(shared.Read(target with { Arrival = 42 }) is null);
        Check(shared.Read(target with { PortPath = SecondPort }) is null);
        Check(shared.Read(target with { InstanceId = Ipad }) is null);
        commands.Restore(CancellationToken.None);
        Check(shared.Read(target) is { LimitMa: 500, Trial: false });
        Check(rig.Requests.SequenceEqual([1500, 0]));

        rig.Requests.Clear();
        rig.DevicesList = [Device(Candidate) with { LocationPaths = [SecondPort], Arrival = 42 }];
        var trialTarget = commands.Target(rig.DevicesList.Single());
        commands.ConfirmPort(1000);
        Fails(() => commands.Enable(2000), "confirmed limit of 1000");
        Check(rig.Requests.IsEmpty);
        commands.Trial(1000, TimeSpan.Zero, CancellationToken.None);
        Check(rig.Requests.SequenceEqual([500, 0]));

        rig.Requests.Clear();
        rig.FailNextTransfer = true;
        Fails(() => commands.Enable(1000), "transfer interrupted");
        Check(rig.Requests.SequenceEqual([500, 0]));
        Check(shared.Read(trialTarget) is { LimitMa: 500, Trial: false });

        rig.Requests.Clear();
        using var ready = new ManualResetEventSlim();
        rig.TransferObserved = offset => { if (offset > 0) ready.Set(); };
        var trial = Task.Run(() => commands.Trial(1000, TimeSpan.FromSeconds(8), CancellationToken.None));
        Check(ready.Wait(TimeSpan.FromSeconds(4)));
        var seen = SpinWait.SpinUntil(() => shared.Read(trialTarget) is { LimitMa: 1000, Trial: true }, TimeSpan.FromSeconds(2));
        IOException? busy = null;
        if (OperatingSystem.IsWindows())
        {
            try { commands.Check(trialTarget); }
            catch (IOException error) when (((WindowsChargeCoordination)coordination).TrialHoldsLock(error)) { busy = error; }
        }
        commands.Restore(CancellationToken.None);
        Check(trial.Wait(TimeSpan.FromSeconds(4)));
        Check(seen);
        if (OperatingSystem.IsWindows())
            Check(busy is not null && !((WindowsChargeCoordination)coordination).TrialHoldsLock(busy));
        Check(rig.Requests.SequenceEqual([500, 0, 0]));

        rig.Requests.Clear();
        using var canceled = new CancellationTokenSource();
        rig.TransferObserved = offset => { if (offset > 0) canceled.Cancel(); };
        try
        {
            commands.Trial(1000, TimeSpan.FromSeconds(8), canceled.Token);
            throw new InvalidOperationException("Expected a canceled trial.");
        }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested) { }
        Check(rig.Requests.SequenceEqual([500, 0]));

        rig.Requests.Clear();
        rig.DevicesList = [Device(Candidate) with { LocationPaths = [] }];
        Fails(() => commands.ConfirmPort(2000), "single USB port path");
        Fails(() => commands.Trial(1000, TimeSpan.Zero, CancellationToken.None), "single USB port path");
        commands.Restore(CancellationToken.None);
        Check(rig.Requests.SequenceEqual([0]));
    }

    internal static void LinuxTopology()
    {
        using var rig = new Rig();
        var sysfs = Path.Combine(rig.Paths.Temp, "sysfs");
        var backend = new LinuxIpadSystem(sysfs, cpuReportsHypervisor: false, dmi: Path.Combine(rig.Paths.Temp, "dmi"));
        Check(backend.Read(0x05ac).Length == 0);
        Directory.CreateDirectory(sysfs);
        LinuxRoot(sysfs, 3, "0000:03:00.0", "2.00");
        LinuxRoot(sysfs, 4, "vhci_hcd.0", "2.00");
        var physical = LinuxDevice(sysfs, "3-2.1", "3", "7");
        var virtualIpad = LinuxDevice(sysfs, "4-2.1", "4", "2");
        LinuxDevice(sysfs, "3-2.1:1.0", "3", "7");
        var devices = backend.Read(0x05ac, 0x12a2);
        Check(devices.Length == 2 && devices[0].Ready && devices[1].Ready);
        Check(devices[0].PortPath == "linux:pci:0000:03:00.0:usb2.00:2.1");
        Check(devices[0].Ports.SequenceEqual([2, 1]) && devices[1].PortPath is null);

        Directory.Delete(virtualIpad, recursive: true);
        var first = ChargingIpad.Select(backend.Devices());
        File.WriteAllText(Path.Combine(physical, "devnum"), "8\n");
        var reconnected = ChargingIpad.Select(backend.Devices());
        Check(first.InstanceId != reconnected.InstanceId && backend.PortPath(first) == backend.PortPath(reconnected));
        Fails(() => backend.Open(first), "path changed");

        LinuxRoot(sysfs, 5, "0000:03:00.0", "2.00");
        Check(backend.PortPath(ChargingIpad.Select(backend.Devices())) is null);
    }

    [SupportedOSPlatform("linux")]
    internal static void LinuxVirtualCharging()
    {
        using var rig = new Rig();
        var sysfs = Path.Combine(rig.Paths.Temp, "sysfs");
        var dmi = Path.Combine(rig.Paths.Temp, "dmi");
        Directory.CreateDirectory(sysfs);
        Directory.CreateDirectory(dmi);
        LinuxRoot(sysfs, 3, "0000:00:04.0", "2.00");
        var ipad = LinuxDevice(sysfs, "3-2", "3", "7");
        var native = new LinuxIpadSystem(sysfs, cpuReportsHypervisor: false, dmi: dmi);
        var commands = new ChargeCommands(rig, rig.Paths.UserData, new LinuxChargeCoordination(rig.Paths.UserData),
            "mock", TextWriter.Null, TextWriter.Null);
        rig.GetPortPath = native.PortPath;
        rig.DevicesList = native.Devices();
        commands.ConfirmPort(2000);
        var savedProfile = Directory.GetFiles(Path.Combine(rig.Paths.UserData, "PortLimits")).Single();

        File.WriteAllText(Path.Combine(ipad, "devnum"), "8\n");
        CheckBlocked(new LinuxIpadSystem(sysfs, cpuReportsHypervisor: true, dmi: dmi));

        var product = Path.Combine(dmi, "product_name");
        File.WriteAllText(product, "VirtualBox\n");
        CheckBlocked(new LinuxIpadSystem(sysfs, cpuReportsHypervisor: false, dmi: dmi));
        File.Delete(product);

        var systemVendor = Path.Combine(dmi, "sys_vendor");
        File.WriteAllText(systemVendor, "QEMU\n");
        CheckBlocked(new LinuxIpadSystem(sysfs, cpuReportsHypervisor: false, dmi: dmi));
        File.Delete(systemVendor);

        var controller = Path.Combine(rig.Paths.Temp, "0000:00:04.0");
        File.WriteAllText(Path.Combine(controller, "vendor"), "0x1b36\n");
        File.WriteAllText(Path.Combine(controller, "device"), "0x000d\n");
        CheckBlocked(native);

        File.Delete(Path.Combine(controller, "device"));
        CheckBlocked(native);

        void CheckBlocked(LinuxIpadSystem backend)
        {
            Check(backend.Read(0x05ac, 0x12a2).Single().PortPath is null);
            rig.GetPortPath = backend.PortPath;
            rig.DevicesList = backend.Devices();
            rig.Requests.Clear();
            var openCount = rig.OpenCount;
            Fails(() => commands.ConfirmPort(1500), "single USB port path");
            Fails(() => commands.Enable(2000), "single USB port path");
            Fails(() => commands.Trial(2000, TimeSpan.Zero, CancellationToken.None), "single USB port path");
            Check(rig.OpenCount == openCount && rig.Requests.IsEmpty);
            Check(File.ReadAllText(savedProfile) == "2000");
            commands.Check();
            commands.Restore(CancellationToken.None);
            Check(rig.OpenCount == openCount + 2 && rig.Requests.SequenceEqual([0]));
        }
    }

    private static void LinuxRoot(string sysfs, int bus, string controller, string version)
    {
        var parent = Path.Combine(Path.GetDirectoryName(sysfs)!, controller);
        var root = Path.Combine(parent, $"usb{bus}");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(parent, "vendor"), "0x8086\n");
        File.WriteAllText(Path.Combine(parent, "device"), "0xa36d\n");
        File.WriteAllText(Path.Combine(root, "version"), version + "\n");
        Directory.CreateSymbolicLink(Path.Combine(sysfs, $"usb{bus}"), root);
    }

    private static string LinuxDevice(string sysfs, string name, string bus, string address)
    {
        var folder = Path.Combine(sysfs, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "idVendor"), "05ac\n");
        File.WriteAllText(Path.Combine(folder, "idProduct"), "12a2\n");
        File.WriteAllText(Path.Combine(folder, "busnum"), bus + "\n");
        File.WriteAllText(Path.Combine(folder, "devnum"), address + "\n");
        File.WriteAllText(Path.Combine(folder, "authorized"), "1\n");
        return folder;
    }

    internal static void FilterRuntime()
    {
        using var rig = new Rig { RuntimeAvailable = false };
        var command = new FilterInstallation(rig, rig.Paths, TextWriter.Null);
        Fails(() => command.Install(rig.Bin), "VCRUNTIME140.dll");
        rig.DevicesList = [WpdDevice() with { UpperFilters = [] }];
        Fails(() => command.Install(rig.Bin), "Redistributable x64");
        Check(rig.Operations.Count == 0 && !File.Exists(rig.Paths.Journal) && !File.Exists(rig.Paths.DriverFile));
        Check(!Directory.Exists(Path.Combine(rig.Paths.UserData, "Backups")));

        rig.RuntimeAvailable = true;
        command.Install(rig.Bin, requireWpd: true);
        var receipt = FilterReceipt.Read(rig.Paths.Journal).RollbackFile!;
        rig.RuntimeAvailable = false;
        rig.Bindings = [new(Ipad, FilterBindingKind.Upper)];
        Fails(() => command.Remove(receipt, null), "VCRUNTIME140.dll");
        Check(rig.Operations.SequenceEqual(["/add-driver", "install"]));
        // A staged package with no binding can still be cleaned up without install-filter.exe.
        rig.Bindings = [];
        command.Remove(receipt, null);
        Check(!File.Exists(rig.Paths.Journal) && !File.Exists(rig.Paths.DriverFile));
    }

    internal static void ReadOnlyDriver()
    {
        using var rig = new Rig();
        var source = new FileInfo(Path.Combine(rig.Bin, "amd64", "libusb0.sys"));
        var copy = new FileInfo(rig.Paths.DriverFile);
        var command = new FilterInstallation(rig, rig.Paths, TextWriter.Null);
        source.IsReadOnly = true;
        try
        {
            command.Install(rig.Bin);
            source.Refresh();
            Check(source.IsReadOnly && !copy.IsReadOnly);
            var receipt = FilterReceipt.Read(rig.Paths.Journal).RollbackFile!;
            copy.IsReadOnly = true;
            rig.UnmatchedFile = copy.FullName;
            Fails(() => command.Remove(receipt, null), "does not match the tested release");
            copy.Refresh();
            Check(copy.IsReadOnly);
            rig.UnmatchedFile = null;
            command.Remove(receipt, null);
            Check(!File.Exists(copy.FullName) && !File.Exists(rig.Paths.Journal));
            source.Refresh();
            Check(source.IsReadOnly);
        }
        finally
        {
            source.IsReadOnly = false;
            if (File.Exists(copy.FullName))
                copy.IsReadOnly = false;
        }
    }

    internal static void Installation()
    {
        using var rig = new Rig();
        rig.DevicesList = [Device(Candidate)];
        rig.FailStaging = true;
        var command = new FilterInstallation(rig, rig.Paths, TextWriter.Null);
        Fails(() => command.Install(rig.Bin), "Staging libusb0 failed");
        var recorded = FilterReceipt.Read(rig.Paths.Journal);
        Check(recorded.InstanceId == Candidate && recorded.LibusbInf is null && File.Exists(recorded.RollbackFile));
        Fails(() => command.Remove(recorded.RollbackFile!, null), "--recover-staged-package");
        Fails(() => command.Remove(recorded.RollbackFile!, "oem43.inf"), "does not match");
        command.Remove(recorded.RollbackFile!, "oem42.inf");
        command.Remove(recorded.RollbackFile!, null);
        Check(rig.Operations.SequenceEqual(["/export-driver", "/add-driver", "/delete-driver"]));
        Check(!File.Exists(rig.Paths.Journal));

        rig.Operations.Clear();
        rig.FailStaging = false;
        command.Install(rig.Bin);
        var installed = FilterReceipt.Read(rig.Paths.Journal);
        Check(installed.LibusbInf == "oem42.inf" && File.Exists(rig.Paths.DriverFile));
        Check(rig.Operations.SequenceEqual(["/export-driver", "/add-driver", "install"]));
    }

    internal static void DesktopSetup()
    {
        using var rig = new Rig();
        var device = WpdDevice() with { UpperFilters = [] };
        rig.DevicesList = [device];
        var requests = new ChargeRequestState(rig.Paths.UserData);
        var setup = new FilterInstallation(rig, rig.Paths, TextWriter.Null, requests);
        var plan = FilterPlan.ForDevice(device, null, true)!;
        Check(plan.Step == FilterStep.Install && plan.RollbackFile is null);
        Check(FilterPlan.ForDevice(device, null, false) is null);
        Check(FilterPlan.ForDevice(device with { Service = "WinUSB" }, null, true) is null);
        Check(FilterPlan.ForDevice(device with { Ready = false }, null, true) is null);
        Check(FilterPlan.ForDevice(Device(), null, true) is null);
        foreach (var other in new[] { device with { Arrival = 42 }, device with { LocationPaths = [SecondPort] },
                     device with { InstanceId = Candidate }, device with { DriverProvider = "Other" } })
            Fails(() => plan.Verify(other, null), "changed");
        Fails(() => setup.InstallPackage(new byte[FilterPackage.Length], plan), "SHA-256");
        Fails(() => setup.InstallPackage([], plan), "SHA-256");
        Check(!File.Exists(rig.Paths.Journal) && rig.Operations.Count == 0);

        setup.Install(rig.Bin);
        var journal = FilterReceipt.Read(rig.Paths.Journal);
        var attached = WpdDevice();
        Check(FilterPlan.ForDevice(attached with { InstanceId = Candidate }, journal, false) is null);
        Check(FilterPlan.ForDevice(attached, journal with { InstallId = "bad" }, false) is null);
        var remove = FilterPlan.ForDevice(attached, journal, false)!;
        Check(remove.Step == FilterStep.Remove && remove.RollbackFile == journal.RollbackFile);
        rig.Bindings = [new(Ipad, FilterBindingKind.Upper), new(Ipad, FilterBindingKind.Stack)];
        rig.Operations.Clear();
        rig.DevicesList = [attached with { Arrival = 42 }];
        Fails(() => setup.Remove(remove.RollbackFile!, null, remove), "changed");
        Check(rig.Operations.Count == 0);
        rig.DevicesList = [attached];
        var target = new ChargeTarget(attached.InstanceId.ToUpperInvariant(), FirstPort, attached.Arrival, true);
        requests.Record(target, 2000, trial: false);
        Fails(() => setup.Remove(remove.RollbackFile!, null, remove), "Restore 0.5 A");
        requests.Record(target, 500, trial: false, pending: true);
        Fails(() => setup.Remove(remove.RollbackFile!, null, remove), "Restore 0.5 A");
        Check(rig.Operations.Count == 0);
        requests.Record(target, 500, trial: false);
        Check(setup.Remove(remove.RollbackFile!, null, remove) == RemovalResult.Reconnect);
        Check(rig.RemovalTool == Path.Combine(rig.Paths.UserData, "Backups", journal.InstallId!, "install-filter.exe"));
        rig.DevicesList = [device];
        var finish = FilterPlan.ForDevice(device, journal, false)!;
        Check(finish.Step == FilterStep.Finish);
        Fails(() => setup.Remove(finish.RollbackFile!, null, finish), "Reconnect");
        rig.Bindings = [];
        Check(setup.Remove(finish.RollbackFile!, null, finish) == RemovalResult.Complete);
        Check(rig.Operations.SequenceEqual(["uninstall", "/delete-driver"]) && !File.Exists(rig.Paths.Journal));
        Check(rig.Requests.IsEmpty);
    }

    internal static void DownloadedFilter()
    {
        using var client = new HttpClient { MaxResponseContentBufferSize = FilterPackage.Length };
        var zip = FilterPackage.DownloadAsync(client, CancellationToken.None).GetAwaiter().GetResult();
        using var rig = new Rig();
        var device = Device() with { UpperFilters = [], Arrival = 43 };
        var plan = FilterPlan.ForDevice(device, null, true)!;
        var setup = new FilterInstallation(rig, rig.Paths, TextWriter.Null);
        rig.DevicesList = [device with { Arrival = 44 }];
        Fails(() => setup.InstallPackage(zip, plan), "changed");
        Check(rig.Operations.Count == 0);
        rig.DevicesList = [device];
        setup.InstallPackage(zip, plan);
        var state = FilterReceipt.Read(rig.Paths.Journal);
        var bin = Path.Combine(Path.GetDirectoryName(state.RollbackFile!)!, "bin");
        Check(state.FilterTool == Path.Combine(bin, "amd64", "install-filter.exe"));
        Check(Digest(state.FilterTool!) == LibusbFiles.ToolHash && Digest(rig.Paths.DriverFile) == LibusbFiles.DriverHash &&
            Digest(Path.Combine(bin, "libusb0.inf")) == LibusbFiles.InfHash);
        Check(File.Exists(Path.Combine(bin, "libusb0.cat")) && File.Exists(Path.Combine(bin, "amd64", "libusb0.dll")) &&
            File.Exists(Path.Combine(bin, "x86", "libusb0_x86.dll")) && Directory.GetFiles(bin, "*", SearchOption.AllDirectories).Length == 6);
        rig.DevicesList = [device with { UpperFilters = ["libusb0"] }];
        rig.Bindings = [new(Ipad, FilterBindingKind.Upper)];
        var remove = FilterPlan.ForDevice(rig.DevicesList.Single(), state, false)!;
        Check(setup.Remove(state.RollbackFile!, null, remove) == RemovalResult.Reconnect);
        Check(rig.RemovalTool == state.FilterTool);
        rig.DevicesList = [device with { Arrival = 45 }];
        var finish = FilterPlan.ForDevice(rig.DevicesList.Single(), state, false)!;
        Check(setup.Remove(state.RollbackFile!, null, finish) == RemovalResult.Complete);
        Check(rig.Operations.SequenceEqual(["/export-driver", "/add-driver", "install", "uninstall", "/delete-driver"]));
        zip[^1] ^= 1;
        Fails(() => FilterPackage.Extract(zip, rig.Paths.UserData), "SHA-256");
        Check(!File.Exists(rig.Paths.DriverFile) && rig.Requests.IsEmpty);

        static string Digest(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    }

    internal static void Rollback()
    {
        using var rig = new Rig();
        var command = new FilterInstallation(rig, rig.Paths, TextWriter.Null);
        var receipt = Path.Combine(rig.Paths.UserData, "old-receipt.clixml");
        const string installId = "58a6d59c53f94ac4aeb7b7df6cc63668";
        File.WriteAllText(receipt, $"""
            <Objs Version="1.1.0.1" xmlns="http://schemas.microsoft.com/powershell/2004/04">
              <Obj RefId="0"><TN RefId="0"><T>System.Management.Automation.PSCustomObject</T></TN>
              <MS><S N="InstallId">{installId}</S></MS></Obj>
            </Objs>
            """);
        var state = new FilterReceipt(installId, Ipad, "oem11.inf", rig.FilterTool, "oem42.inf", receipt);
        state.Save(rig.Paths.Journal);
        Check(FilterReceipt.Read(receipt).InstallId == installId);
        Check(FilterReceipt.Read(rig.Paths.Journal) == state);
        var unrelatedReceipt = Path.Combine(rig.Paths.UserData, "unrelated.clixml");
        new FilterReceipt(InstallId: Guid.NewGuid().ToString("N")).Save(unrelatedReceipt);
        Fails(() => command.Remove(unrelatedReceipt, null), "does not match the current installation");
        rig.StoredPackages = [new DriverPackage("oem42.inf", rig.StoreInf)];
        rig.UnmatchedFile = rig.StoreInf;
        Fails(() => command.Remove(receipt, null), "Driver Store package");
        rig.UnmatchedFile = null;
        rig.ClassFilter = true;
        Fails(() => command.Remove(receipt, null), "device class");
        rig.ClassFilter = false;
        rig.Bindings = [new FilterBinding(Candidate, FilterBindingKind.Upper)];
        Fails(() => command.Remove(receipt, null), "Another USB driver binding");
        Check(rig.Operations.Count == 0);

        rig.Bindings = [new FilterBinding(Ipad, FilterBindingKind.Upper), new FilterBinding(Ipad, FilterBindingKind.Stack)];
        rig.LibusbService = new DriverService(rig.Paths.DriverFile, 4);
        File.WriteAllText(rig.Paths.DriverFile, "test");
        command.Remove(receipt, null);
        Check(rig.Operations.SequenceEqual(["uninstall"]));
        Fails(() => command.Remove(receipt, null), "Reconnect the iPad");
        Check(File.Exists(rig.Paths.DriverFile) && File.Exists(rig.Paths.Journal));
        rig.Bindings = [];
        command.Remove(receipt, null);
        Check(rig.Operations.SequenceEqual(["uninstall", "stop", "/delete-driver", "delete"]));
        Check(!File.Exists(rig.Paths.DriverFile) && !File.Exists(rig.Paths.Journal));

        (state with { InstallId = null, LibusbInf = null, DriverPath = rig.Paths.DriverFile,
            DriverHash = LibusbFiles.DriverHash }).Save(receipt);
        rig.StoredPackages = [new DriverPackage("oem42.inf", rig.StoreInf)];
        Fails(() => command.Remove(receipt, null), "explicitly verified package");
        command.Remove(receipt, "oem42.inf");
        Check(rig.StoredPackages.Length == 0);
    }

    private static ChargeDevice Device(string id = Ipad) => new(id, true, "usbccgp", "oem11.inf", [FirstPort], ["libusb0"]);

    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("USB charging workflow assertion failed.");
    }

    private static void Fails(Action run, string message)
    {
        try { run(); }
        catch (IOException error) when (error.Message.Contains(message, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException($"Expected a failure containing '{message}'.");
    }

    private sealed class Rig : IChargeHardware, IFilterSystem, IDisposable
    {
        private readonly string root = Directory.CreateTempSubdirectory("legacy-ipad-mock-").FullName;

        internal Rig()
        {
            Paths = new ChargingPaths(Path.Combine(root, "system"), Path.Combine(root, "user"), root);
            Directory.CreateDirectory(Path.GetDirectoryName(Paths.DriverFile)!);
            Directory.CreateDirectory(Paths.UserData);
            Directory.CreateDirectory(Path.Combine(Bin, "amd64"));
            File.WriteAllText(FilterTool, "test");
            File.WriteAllText(Path.Combine(Bin, "amd64", "libusb0.sys"), "test");
            File.WriteAllText(Path.Combine(Bin, "libusb0.inf"), "test");
            File.WriteAllText(StoreInf, "test");
        }

        internal ChargingPaths Paths { get; }
        internal string Bin => Path.Combine(root, "bin");
        internal string FilterTool => Path.Combine(Bin, "amd64", "install-filter.exe");
        internal string StoreInf => Path.Combine(root, "store.inf");
        internal ConcurrentQueue<int> Requests { get; } = new();
        internal List<string> Operations { get; } = [];
        internal string? RemovalTool { get; private set; }
        internal ChargeDevice[] DevicesList { get; set; } = [Device()];
        internal DriverPackage[] StoredPackages { get; set; } = [];
        internal FilterBinding[] Bindings { get; set; } = [];
        internal DriverService? LibusbService { get; set; }
        internal string? UnmatchedFile { get; set; }
        internal bool ClassFilter { get; set; }
        internal bool RuntimeAvailable { get; set; } = true;
        internal bool FailStaging { get; set; }
        internal Action? AfterStaging { get; set; }
        internal int StatusReads { get; private set; }
        internal bool FailNextTransfer { get; set; }
        internal int OpenCount { get; private set; }
        internal int CloseCount { get; private set; }
        internal Action? AfterOpen { get; set; }
        internal Action<int>? TransferObserved { get; set; }
        internal Func<ChargeDevice, string?> GetPortPath { get; set; } = ChargingIpad.WindowsPortPath;

        public ChargeDevice[] Devices() => DevicesList;
        public string? PortPath(ChargeDevice device) => GetPortPath(device);
        public DriverPackage[] Packages() => StoredPackages;
        public DriverService? Service(string name) => name == "libusb0" ? LibusbService : null;
        public bool HasClassFilter() => ClassFilter;
        public bool HasFilterRuntime() => RuntimeAvailable;
        public FilterBinding[] FilterBindings() => Bindings;
        public bool MatchesHash(string path, string expected) => File.Exists(path) && path != UnmatchedFile;

        public IChargeConnection Open(ChargeDevice device)
        {
            OpenCount++;
            AfterOpen?.Invoke();
            return new MockConnection(this);
        }

        private void Send(int offsetMa)
        {
            Requests.Enqueue(offsetMa);
            if (FailNextTransfer)
            {
                FailNextTransfer = false;
                throw new IOException("transfer interrupted");
            }
            TransferObserved?.Invoke(offsetMa);
        }

        public int Run(string executable, params string[] args)
        {
            Operations.Add(args[0]);
            switch (args[0])
            {
                case "/add-driver":
                    Check(File.Exists(Paths.Journal));
                    StoredPackages = [new DriverPackage("oem42.inf", StoreInf)];
                    AfterStaging?.Invoke();
                    return FailStaging ? 1 : 0;
                case "install":
                    var receipt = FilterReceipt.Read(Paths.Journal);
                    Check(receipt.LibusbInf == "oem42.inf");
                    Check(args[1] == "--device-id=" + receipt.InstanceId);
                    break;
                case "uninstall":
                    RemovalTool = executable;
                    Check(args[1] == "--device-id=" + FilterReceipt.Read(Paths.Journal).InstanceId);
                    Bindings = Bindings.Where(b => b.Kind != FilterBindingKind.Upper).ToArray();
                    break;
                case "/delete-driver":
                    Check(args[1] == "oem42.inf");
                    StoredPackages = [];
                    break;
                case "stop":
                    LibusbService = new DriverService(Paths.DriverFile, 1);
                    break;
                case "delete":
                    LibusbService = null;
                    break;
            }
            return 0;
        }

        void IDisposable.Dispose() => Directory.Delete(root, recursive: true);

        private sealed class MockConnection(Rig rig) : IChargeConnection
        {
            public void Send(int offsetMa) => rig.Send(offsetMa);
            public ushort GetStatus() { rig.StatusReads++; return 1; }
            public void Dispose() => rig.CloseCount++;
        }
    }
}
