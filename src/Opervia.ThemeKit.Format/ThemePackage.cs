using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// The theme package file, <c>&lt;name&gt;-&lt;version&gt;.optheme</c> (decision 0005): a zip archive of the theme's
/// <see cref="ThemeFiles"/> plus a <c>package.json</c> manifest that lists each file's SHA-256.
/// <para>
/// The bytes are reproducible: entries sorted by path, every timestamp 1980-01-01 00:00, no extra fields, no file
/// attributes, and every entry stored (not compressed), so the archive depends on nothing but the files. Stored entries
/// also make the bytes the same on every OS and runtime, and let any implementation reproduce them exactly.
/// </para>
/// </summary>
internal static partial class ThemePackage
{
    public const string Extension = ".optheme";
    public const string ManifestFileName = "package.json";
    public const int PackageVersion = 1;

    /// <summary>Prefix of every hash in <c>package.json</c>: <c>sha256-</c> then the base64 SHA-256.</summary>
    public const string HashPrefix = "sha256-";

    /// <summary>
    /// <c>&lt;name&gt;-&lt;version&gt;.optheme</c> from <c>theme.json</c>. Characters other than ASCII letters, digits,
    /// <c>.</c>, <c>_</c> and <c>-</c> become <c>-</c>, and leading dots and hyphens are dropped, so the name is always a
    /// plain file name: <c>../My Theme</c> becomes <c>My-Theme</c>.
    /// </summary>
    public static string FileName(ThemeManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return $"{Plain(manifest.Name, "theme")}-{Plain(manifest.Version, "0")}{Extension}";

        static string Plain(string? text, string fallback)
        {
            var plain = new string((text ?? "").Trim().Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-').ToArray()).TrimStart('.', '-');
            return plain.Length == 0 ? fallback : plain;
        }
    }

    /// <summary>
    /// A path that may appear in a package: relative, forward slashes only, every segment non-empty and neither
    /// <c>.</c> nor <c>..</c>, and no backslash, colon or control character anywhere.
    /// </summary>
    public static bool IsSafePath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Any(c => c is '\\' or ':' || char.IsControl(c)))
        {
            return false;
        }

        return path.Split('/').All(segment => segment.Length > 0 && segment is not "." and not "..");
    }

    /// <summary><c>sha256-</c> followed by the base64 SHA-256 of <paramref name="content"/>.</summary>
    public static string Hash(ReadOnlySpan<byte> content) => HashPrefix + Convert.ToBase64String(SHA256.HashData(content));

    /// <summary>The warnings a package may not have, and the error each becomes when packaging (decision 0006).</summary>
    private static readonly Dictionary<string, string> RefusedWarnings = new(StringComparer.Ordinal)
    {
        [ProblemCodes.DataMissingSchema] = ProblemCodes.PackageMissingDataSchema,
        [ProblemCodes.TemplateUndeclaredField] = ProblemCodes.PackageUndeclaredField,
    };

    /// <summary>
    /// A theme's problems as packaging sees them: <c>data.missing_schema</c> becomes the error
    /// <c>package.missing_data_schema</c> and <c>template.undeclared_field</c> the error <c>package.undeclared_field</c>, at
    /// the same path and with the same message. Every other problem is kept as it is. A package must say what data it reads.
    /// </summary>
    public static IReadOnlyList<Problem> Refusals(IEnumerable<Problem> problems) =>
        problems.Select(p => RefusedWarnings.TryGetValue(p.Code, out var code) ? new Problem(p.Path, code, p.Message) : p).ToList();

    /// <summary>The package's bytes. The caller validates the theme first; this only packs it.</summary>
    /// <param name="manifest">The theme's validated <c>theme.json</c>: its name, version and format version go into <c>package.json</c>.</param>
    /// <param name="themeKitVersion">The Theme Kit version that made the package, written as <c>themeKit</c>.</param>
    /// <exception cref="ArgumentException">The theme has no name or version, or <paramref name="files"/> holds a <c>package.json</c>.</exception>
    public static byte[] Create(ThemeManifest manifest, ThemeFiles files, string themeKitVersion)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(themeKitVersion);
        if (string.IsNullOrWhiteSpace(manifest.Name) || string.IsNullOrWhiteSpace(manifest.Version))
        {
            throw new ArgumentException("The theme needs a name and a version to be packaged.", nameof(manifest));
        }

        if (files.Contains(ManifestFileName))
        {
            throw new ArgumentException($"A theme can't contain its own {ManifestFileName}.", nameof(files));
        }

        var entries = files.Paths.Select(path => (Path: path, Content: files[path])).ToList();
        entries.Add((ManifestFileName, ManifestBytes(manifest, files, themeKitVersion)));
        entries.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return StoredZip.Write(entries);
    }

    /// <summary><c>package.json</c>: two-space indents, <c>\n</c> line ends, a final newline, files sorted by path.</summary>
    private static byte[] ManifestBytes(ThemeManifest manifest, ThemeFiles files, string themeKitVersion)
    {
        using var buffer = new MemoryStream();
        // Only what JSON requires is escaped (", \ and control characters), so base64's "+" and "/" are written as they are
        // and another implementation can reproduce the bytes. The default encoder would write "+" as +.
        var options = new JsonWriterOptions { Indented = true, IndentSize = 2, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var json = new Utf8JsonWriter(buffer, options))
        {
            json.WriteStartObject();
            json.WriteNumber("packageVersion", PackageVersion);
            json.WriteString("name", manifest.Name);
            json.WriteString("version", manifest.Version);
            json.WriteNumber("formatVersion", manifest.FormatVersion ?? 1);
            json.WriteString("themeKit", themeKitVersion);
            json.WriteStartObject("files");
            foreach (var path in files.Paths)
            {
                json.WriteString(path, Hash(files[path]));
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }
}

/// <summary>
/// Writes a zip archive whose bytes depend only on its entries (APPNOTE 6.3): stored entries, UTF-8 names (flag bit 11),
/// DOS time 00:00 and date 1980-01-01, "made by" MS-DOS 2.0, no extra fields, comments or attributes, no data descriptors.
/// </summary>
internal static class StoredZip
{
    private const ushort Version = 20;
    private const ushort Utf8Names = 0x0800;
    private const ushort Stored = 0;
    private const ushort Midnight = 0;
    private const ushort January1st1980 = (0 << 9) | (1 << 5) | 1;

    /// <summary>Above these a zip needs Zip64 records, which this writer doesn't write.</summary>
    private const int MaxEntries = ushort.MaxValue;

    public static byte[] Write(IReadOnlyList<(string Path, byte[] Content)> entries)
    {
        if (entries.Count > MaxEntries || entries.Sum(e => (long)e.Content.Length) > uint.MaxValue / 2)
        {
            throw new InvalidOperationException("The package is too large for a zip without Zip64.");
        }

        using var buffer = new MemoryStream();
        using var zip = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true);
        var central = new List<(byte[] Name, uint Crc, uint Size, uint Offset)>(entries.Count);

        foreach (var (path, content) in entries)
        {
            var name = Encoding.UTF8.GetBytes(path);
            var crc = Crc32.Compute(content);
            var offset = (uint)buffer.Position;

            zip.Write(0x04034b50u);             // local file header
            zip.Write(Version);                 // version needed to extract
            zip.Write(Utf8Names);               // flags
            zip.Write(Stored);                  // compression method
            zip.Write(Midnight);
            zip.Write(January1st1980);
            zip.Write(crc);
            zip.Write((uint)content.Length);    // compressed size
            zip.Write((uint)content.Length);    // uncompressed size
            zip.Write((ushort)name.Length);
            zip.Write((ushort)0);               // extra field length
            zip.Write(name);
            zip.Write(content);

            central.Add((name, crc, (uint)content.Length, offset));
        }

        var centralStart = (uint)buffer.Position;
        foreach (var (name, crc, size, offset) in central)
        {
            zip.Write(0x02014b50u);             // central directory header
            zip.Write(Version);                 // version made by: MS-DOS (0), 2.0
            zip.Write(Version);                 // version needed to extract
            zip.Write(Utf8Names);
            zip.Write(Stored);
            zip.Write(Midnight);
            zip.Write(January1st1980);
            zip.Write(crc);
            zip.Write(size);
            zip.Write(size);
            zip.Write((ushort)name.Length);
            zip.Write((ushort)0);               // extra field length
            zip.Write((ushort)0);               // comment length
            zip.Write((ushort)0);               // disk number start
            zip.Write((ushort)0);               // internal attributes
            zip.Write(0u);                      // external attributes
            zip.Write(offset);
            zip.Write(name);
        }

        var centralSize = (uint)buffer.Position - centralStart;
        zip.Write(0x06054b50u);                 // end of central directory
        zip.Write((ushort)0);                   // this disk
        zip.Write((ushort)0);                   // disk with the central directory
        zip.Write((ushort)central.Count);
        zip.Write((ushort)central.Count);
        zip.Write(centralSize);
        zip.Write(centralStart);
        zip.Write((ushort)0);                   // comment length
        zip.Flush();
        return buffer.ToArray();
    }
}

/// <summary>CRC-32 as zip uses it (IEEE 802.3, reflected polynomial 0xEDB88320).</summary>
internal static class Crc32
{
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }

        return c;
    }).ToArray();

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }
}
