using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace LegacyIpadCharge.Gui;

internal sealed record AutomaticCharge(string InstanceId, string PortPath, int LimitMa, bool MicrosoftWpd = false)
{
    internal bool Matches(ChargeTarget? target) =>
        target is { Arrival: > 0, PortPath: not null } && target.InstanceId == InstanceId && target.PortPath == PortPath &&
        MicrosoftWpd == target.MicrosoftWpd && ChargeCommands.IsSupportedLimit(LimitMa);

    internal bool CanApply(DeviceStatus status) =>
        status.CanCharge && status.AutomaticAllowed && !status.TrialActive && status.Request is null &&
        Matches(status.Target) && LimitMa <= status.PortLimit;

    internal static bool PhysicalHost()
    {
        try
        {
            using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            return IsPhysicalModel(bios?.GetValue("SystemManufacturer") as string,
                bios?.GetValue("SystemProductName") as string, bios?.GetValue("BIOSVendor") as string);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    internal static bool IsPhysicalModel(string? manufacturer, string? model, string? vendor)
    {
        if (string.IsNullOrWhiteSpace(manufacturer) || string.IsNullOrWhiteSpace(model))
            return false;
        // Hyper-V can also be enabled on physical PCs running WSL.
        var identity = $"{manufacturer} {model} {vendor}";
        string[] guests = ["Virtual Machine", "VirtualBox", "VMware", "QEMU", "KVM", "Xen", "Parallels", "Hyper-V", "Bochs"];
        return !guests.Any(name => identity.Contains(name, StringComparison.OrdinalIgnoreCase));
    }
}

internal enum CloseAction { Ask, Tray, Exit }

internal sealed class DesktopSettings(string userData)
{
    internal const string StartupArgument = "--startup";
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "Legacy iPad USB Charging";
    private readonly string autoChargeFile = Path.Combine(userData, "AutomaticCharge.json");
    private readonly string themeFile = Path.Combine(userData, "Appearance.txt");
    private readonly string closeFile = Path.Combine(userData, "CloseAction.txt");

    internal CloseAction LoadCloseAction() => (File.Exists(closeFile) ? File.ReadAllText(closeFile) : null) switch
    {
        nameof(CloseAction.Tray) => CloseAction.Tray,
        nameof(CloseAction.Exit) => CloseAction.Exit,
        _ => CloseAction.Ask
    };

    internal void SaveCloseAction(CloseAction action) => LibusbFiles.WriteAtomic(closeFile, action.ToString());

    internal string LoadTheme()
    {
        var theme = File.Exists(themeFile) ? File.ReadAllText(themeFile) : null;
        return theme is "Light" or "Dark" ? theme : "System";
    }

    internal void SaveTheme(string theme) => LibusbFiles.WriteAtomic(themeFile, theme);

    internal AutomaticCharge? LoadAutomaticCharge() => File.Exists(autoChargeFile)
        ? JsonSerializer.Deserialize<AutomaticCharge>(File.ReadAllText(autoChargeFile)) : null;

    internal void SaveAutomaticCharge(AutomaticCharge? option)
    {
        if (option is null)
            File.Delete(autoChargeFile);
        else
            LibusbFiles.WriteAtomic(autoChargeFile, JsonSerializer.Serialize(option));
    }

    internal static string? StartupCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
        return key?.GetValue(StartupName) as string;
    }

    internal static string CurrentCommand => $"\"{Environment.ProcessPath}\" {StartupArgument}";

    internal static void SetStartup(bool enabled)
    {
        if (enabled && CurrentCommand.Length > 260)
            throw new IOException("Windows Startup needs a shorter path. Move the app to a shorter folder and try again.");
        using var key = enabled ? Registry.CurrentUser.CreateSubKey(StartupKey) : Registry.CurrentUser.OpenSubKey(StartupKey, writable: true);
        if (enabled)
            key!.SetValue(StartupName, CurrentCommand, RegistryValueKind.String);
        else
            key?.DeleteValue(StartupName, throwOnMissingValue: false);
    }
}
