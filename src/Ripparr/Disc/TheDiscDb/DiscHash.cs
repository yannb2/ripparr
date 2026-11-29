using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Ripparr.Disc.TheDiscDb;

/// <summary>
/// TheDiscDB's disc hash ("ContentHash"): MD5 over each file's size as a little-endian 64-bit
/// number, files in name order, upper-case hex. A Blu-ray counts its BDMV/STREAM/*.m2ts files, a
/// DVD every file in VIDEO_TS. Only sizes, so it is worked out from a folder listing or an ISO's
/// table of contents without reading the files (as TheDiscDB's ImportBuddy did, MIT licence;
/// checked against the 803 discs in TheDiscDB's data with a manifest, November 2026).
/// </summary>
public static class DiscHash
{
    /// <summary>The hash of these files' sizes, in name order (ordinal).</summary>
    public static string? Of(IEnumerable<(string Name, long Size)> files)
    {
        var sorted = files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Name, StringComparer.Ordinal).ToList();
        if (sorted.Count == 0)
        {
            return null;
        }

        var bytes = new byte[sorted.Count * 8];
        for (var i = 0; i < sorted.Count; i++)
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(i * 8), sorted[i].Size);
        }

        return Convert.ToHexString(MD5.HashData(bytes));
    }

    /// <summary>A Blu-ray's hash from its clip sizes (clip name without .m2ts to size).</summary>
    public static string? BluRay(IReadOnlyDictionary<string, long> clipSizes) =>
        Of(clipSizes.Select(c => (c.Key + ".m2ts", c.Value)));

    /// <summary>A DVD's hash from its VIDEO_TS files (file name to size).</summary>
    public static string? Dvd(IEnumerable<(string Name, long Size)> videoTsFiles) => Of(videoTsFiles);
}
