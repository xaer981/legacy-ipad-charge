using System.Security.Cryptography;
using System.Text.Json;

namespace LegacyIpadCharge;

internal enum FilterStep { Install, Remove, Finish }

// Never pass an executable, driver path or rollback file across the elevation boundary.
internal sealed record FilterPlan(FilterStep Step, string Key, string? RollbackFile)
{
    internal static FilterPlan? ForDevice(ChargeDevice device, FilterReceipt? journal, bool missing)
    {
        if (!device.Ready || !ChargingIpad.Matches(device.InstanceId))
            return null;
        var attached = device.UpperFilters.Any(name => FilterInstallation.Same(name, "libusb0") ||
            FilterInstallation.Same(name, @"\Driver\libusb0"));
        FilterStep step;
        if (journal is null)
        {
            if (!missing || attached || !FilterInstallation.SupportedDriver(device))
                return null;
            step = FilterStep.Install;
        }
        else
        {
            if (!FilterInstallation.Same(journal.InstanceId, device.InstanceId) ||
                !Guid.TryParseExact(journal.InstallId, "N", out _) ||
                string.IsNullOrEmpty(journal.RollbackFile) || !Path.IsPathFullyQualified(journal.RollbackFile))
                return null;
            step = attached ? FilterStep.Remove : FilterStep.Finish;
        }

        var selection = new
        {
            step, device.InstanceId, device.Arrival, Port = ChargingIpad.WindowsPortPath(device),
            device.Service, device.DriverInf, device.DriverProvider, device.UpperFilters,
            InstallId = journal?.InstallId, LibusbInf = journal?.LibusbInf
        };
        var key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(selection)));
        return new(step, key, journal?.RollbackFile);
    }

    internal void Verify(ChargeDevice device, FilterReceipt? journal)
    {
        if (ForDevice(device, journal, missing: journal is null) != this)
            throw new IOException("The iPad, USB connection or filter changed. Check the current device and try again.");
    }
}
