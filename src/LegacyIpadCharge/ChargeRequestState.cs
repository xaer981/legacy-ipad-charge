using System.Text.Json;

namespace LegacyIpadCharge;

internal sealed record ChargeRequest(ChargeTarget Target, int LimitMa, bool Trial, DateTimeOffset SentAt, bool Pending = false);

internal sealed class ChargeRequestState(string userData)
{
    private readonly string file = Path.Combine(userData, "LastChargeRequest.json");

    internal ChargeRequest? Read(ChargeTarget? target)
    {
        if (target is not { PortPath: not null, Arrival: > 0 })
            return null;
        try
        {
            var request = ReadLast();
            return request is { Pending: false } && request.Target == target ? request : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    // Called under the charging lock. An unreadable record is not a new connection.
    internal bool CanApplyAutomatically(ChargeTarget target) =>
        target is { PortPath: not null, Arrival: > 0 } && ReadLast()?.Target != target;

    // The CLI can change the limit while Windows is waiting for administrator approval.
    internal void CheckRemoval(ChargeDevice device)
    {
        var target = new ChargeTarget(device.InstanceId.ToUpperInvariant(), ChargingIpad.WindowsPortPath(device),
            device.Arrival, device.MicrosoftWpd);
        if (ReadLast() is { } last && last.Target == target && (last.Pending || last.LimitMa > 500))
            throw new IOException("Restore 0.5 A before removing the filter.");
    }

    private ChargeRequest? ReadLast()
    {
        try
        {
            using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var request = JsonSerializer.Deserialize<ChargeRequest>(stream);
            return request is { Target: not null } && (request.LimitMa == 500 || ChargeCommands.IsSupportedLimit(request.LimitMa))
                ? request : throw new IOException("Invalid charging history. Apply or restore a limit manually.");
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal void Record(ChargeTarget target, int limitMa, bool trial, bool pending = false)
    {
        if (target is { PortPath: not null, Arrival: > 0 })
            LibusbFiles.WriteAtomic(file, JsonSerializer.Serialize(
                new ChargeRequest(target, limitMa, trial, DateTimeOffset.UtcNow, pending)), concurrentReaders: true);
    }
}
