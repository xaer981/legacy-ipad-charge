using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Xml;

namespace LegacyIpadCharge.Gui;

internal enum SetupResult { Failed = 1, Canceled = 10, Installed, Detached, Removed }

internal static class FilterWorker
{
    internal const string Argument = "--filter-setup";
    private const int KeySize = 32;

    private static string MapName(Guid id) => $@"Local\LegacyIpadCharge.Setup.{id:N}";

    internal static MemoryMappedFile CreateSession(Guid nonce, FilterPlan plan, byte[]? archive)
    {
        var shared = MemoryMappedFile.CreateNew(MapName(nonce), KeySize + (archive?.Length ?? 0));
        try
        {
            using var stream = shared.CreateViewStream();
            stream.Write(Convert.FromHexString(plan.Key));
            if (archive is not null)
                stream.Write(archive);
            return shared;
        }
        catch
        {
            shared.Dispose();
            throw;
        }
    }

    internal static byte[]? ReadSession(Guid nonce, FilterPlan plan)
    {
        using var shared = MemoryMappedFile.OpenExisting(MapName(nonce), MemoryMappedFileRights.Read);
        using var stream = shared.CreateViewStream(0, 0, MemoryMappedFileAccess.Read);
        Span<byte> key = stackalloc byte[KeySize];
        stream.ReadExactly(key);
        if (plan.Key != Convert.ToHexString(key))
            throw new IOException("The device or installation changed. Check the iPad and try again.");
        if (plan.Step != FilterStep.Install)
            return null;
        var archive = new byte[FilterPackage.Length];
        stream.ReadExactly(archive);
        FilterPackage.Verify(archive);
        return archive;
    }

    internal static async Task<SetupResult> StartAsync(FilterPlan plan, byte[]? archive)
    {
        var host = Environment.ProcessPath ?? throw new IOException("Cannot locate the desktop executable.");
        if (!Path.GetFileName(host).Equals("legacy-ipad-charge-gui.exe", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Run legacy-ipad-charge-gui.exe directly to manage the filter.");
        var nonce = Guid.NewGuid();
        using var shared = CreateSession(nonce, plan, archive);
        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory,
            ArgumentList = { Argument, nonce.ToString("N") }
        };
        try
        {
            using var worker = Process.Start(start) ?? throw new IOException("Could not start filter setup.");
            await worker.WaitForExitAsync();
            return (SetupResult)worker.ExitCode;
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { return SetupResult.Canceled; }
    }

    internal static FilterPlan? Inspect(ChargeDevice device, string journalPath, WindowsFilterStatus filter)
    {
        var journal = File.Exists(journalPath) ? FilterReceipt.Read(journalPath) : null;
        return FilterPlan.ForDevice(device, journal, filter == WindowsFilterStatus.Missing);
    }

    internal static SetupResult Run(Guid nonce)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!Environment.Is64BitProcess || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            return SetupResult.Failed;
        try
        {
            // Only a random session name crosses UAC. Resolve the actual device and receipt independently.
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!Path.IsPathFullyQualified(programFiles))
                throw new IOException("Cannot locate the Windows Program Files directory.");
            var paths = new ChargingPaths(Environment.SystemDirectory,
                Path.Combine(programFiles, "Legacy iPad USB Charging"),
                Path.GetTempPath());
            var hardware = new WindowsIpadSystem(paths, hideTools: true);
            var device = ChargingIpad.Select(hardware.Devices());
            var plan = Inspect(device, paths.Journal, hardware.InspectFilter().Status)
                ?? throw new IOException("The device or installation changed. Check the iPad and try again.");
            var requests = new ChargeRequestState(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LegacyIpadCharge"));
            var install = new FilterInstallation(hardware, paths, TextWriter.Null, requests);
            if (ReadSession(nonce, plan) is { } archive)
            {
                if (!Confirm("Install the verified libusb-win32 1.4.0.2 filter for this iPad only?\n\n" +
                    "Windows will keep the current USB driver. A rollback file will be saved before installation."))
                    return SetupResult.Canceled;
                install.InstallPackage(archive, plan);
                return SetupResult.Installed;
            }

            var question = plan.Step == FilterStep.Remove
                ? "Detach the libusb-win32 filter from this iPad? You will need to reconnect it to finish."
                : "Remove the recorded filter package and service after checking they are no longer in use?";
            if (!Confirm(question + "\n\nThe original USB driver will stay in place."))
                return SetupResult.Canceled;
            return install.Remove(plan.RollbackFile!, null, plan) switch
            {
                RemovalResult.Reconnect => SetupResult.Detached,
                RemovalResult.Complete => SetupResult.Removed,
                _ => throw new IOException("The recorded installation is no longer active.")
            };
        }
        catch (Exception error) when (error is IOException or Win32Exception or UnauthorizedAccessException or
            System.Security.SecurityException or XmlException or JsonException or ArgumentException or InvalidDataException)
        {
            MessageBox.Show(error.Message, "Charging filter setup", MessageBoxButton.OK, MessageBoxImage.Warning);
            return SetupResult.Failed;
        }
    }

    private static bool Confirm(string message) => MessageBox.Show(message, "Charging filter setup",
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
}
