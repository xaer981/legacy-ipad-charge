using System.IO.Compression;
using System.Security.Cryptography;

namespace LegacyIpadCharge;

internal static class FilterPackage
{
    internal const string Url = "https://github.com/mcuee/libusb-win32/releases/download/release_1.4.0.2/libusb-win32-bin-1.4.0.2.zip";
    internal const int Length = 2636261;
    private const string ArchiveHash = "00004C92CDB99BE36E17FB2377165EB97E63B48BA895BFC04A642EA9C3E26D94";
    private const string Prefix = "libusb-win32-bin-1.4.0.2/bin/";
    private static readonly string[] Files =
    [
        "libusb0.inf", "libusb0.cat", "amd64/install-filter.exe", "amd64/libusb0.sys",
        "amd64/libusb0.dll", "x86/libusb0_x86.dll"
    ];

    internal static async Task<byte[]> DownloadAsync(HttpClient client, CancellationToken token)
    {
        var bytes = await client.GetByteArrayAsync(Url, token).ConfigureAwait(false);
        Verify(bytes);
        return bytes;
    }

    internal static void Verify(byte[] bytes)
    {
        if (bytes.Length != Length || Convert.ToHexString(SHA256.HashData(bytes)) != ArchiveHash)
            throw new IOException("The libusb-win32 download failed SHA-256 verification. No files were installed.");
    }

    internal static string Extract(byte[] bytes, string backup)
    {
        // Verify the exact private copy that the elevated process will extract.
        Verify(bytes);
        using var archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        var bin = Path.Combine(backup, "bin");
        foreach (var name in Files)
        {
            var entry = archive.GetEntry(Prefix + name) ?? throw new IOException($"Missing {name} in the driver package.");
            var path = Path.Combine(bin, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, overwrite: false);
        }
        return bin;
    }
}
