using System.IO.Compression;
using System.Text.Json;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// <c>package.json</c>'s description of a package, as read back from a package that was checked and accepted
/// (spec "Package file"). A host records a theme version with it.
/// </summary>
public sealed record ThemePackageInfo
{
    internal ThemePackageInfo(int packageVersion, string name, string version, int formatVersion, string themeKit)
    {
        PackageVersion = packageVersion;
        Name = name;
        Version = version;
        FormatVersion = formatVersion;
        ThemeKit = themeKit;
    }

    /// <summary><c>packageVersion</c>: the package layout's version, 1.</summary>
    public int PackageVersion { get; }

    /// <summary><c>name</c>: <c>theme.json</c>'s <c>name</c>.</summary>
    public string Name { get; }

    /// <summary><c>version</c>: <c>theme.json</c>'s <c>version</c>.</summary>
    public string Version { get; }

    /// <summary><c>formatVersion</c>: <c>theme.json</c>'s format version (1 when it has none).</summary>
    public int FormatVersion { get; }

    /// <summary><c>themeKit</c>: the version of the tool that wrote the package, e.g. <c>1.0.0</c>.</summary>
    public string ThemeKit { get; }
}

/// <summary>
/// Result of <see cref="ThemePackage.Read"/>. <see cref="Files"/> and <see cref="Info"/> are set only when the package
/// has no problems: a package that breaks any rule is refused whole, never partly read.
/// </summary>
internal sealed record ThemePackageReadResult(ThemeFiles? Files, ThemePackageInfo? Info, IReadOnlyList<Problem> Problems);

internal static partial class ThemePackage
{
    /// <summary>Zip-bomb limit: a package may hold at most this many entries, <c>package.json</c> included.</summary>
    public const int MaxEntries = 10_000;

    /// <summary>Zip-bomb limit: a package's entries may add up to at most this many bytes, uncompressed (50 MB).</summary>
    public const long MaxBytes = 50_000_000;

    /// <summary>
    /// The largest package file read at all: <see cref="MaxBytes"/> of files plus up to 1 KB of zip headers per entry.
    /// A file over this is refused before anything in it is parsed.
    /// </summary>
    public const long MaxFileBytes = MaxBytes + MaxEntries * 1024L;

    /// <summary>Whether <paramref name="path"/> names a package rather than a theme folder: it ends in <c>.optheme</c>.</summary>
    public static bool IsPackagePath(string? path) =>
        path is not null && path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads and checks the package file at <paramref name="packageFile"/>.</summary>
    /// <exception cref="FileNotFoundException">There is no such file.</exception>
    public static ThemePackageReadResult ReadFile(string packageFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageFile);
        if (!File.Exists(packageFile))
        {
            throw new FileNotFoundException($"Theme package not found: {packageFile}", packageFile);
        }

        using var stream = File.OpenRead(packageFile);
        return Read(stream, Path.GetFileName(packageFile));
    }

    /// <summary>
    /// Reads a package (decision 0005) and checks it before anything in it is used. Refused, as problems whose path is the
    /// entry: a missing or invalid <c>package.json</c> (<see cref="ProblemCodes.PackageInvalidManifest"/>), an entry whose
    /// SHA-256 isn't the listed one (<see cref="ProblemCodes.PackageHashMismatch"/>), an entry <c>package.json</c> doesn't
    /// list (<see cref="ProblemCodes.PackageUnlistedEntry"/>), a listed file that isn't there
    /// (<see cref="ProblemCodes.PackageMissingEntry"/>), an absolute path, a <c>..</c> segment or a name that appears twice
    /// (<see cref="ProblemCodes.PackageUnsafePath"/>), and more than <see cref="MaxEntries"/> entries or
    /// <see cref="MaxBytes"/> uncompressed (<see cref="ProblemCodes.PackageTooLarge"/>). Problems with the archive itself
    /// (not a zip, far too big) have <paramref name="packageName"/> as their path.
    /// </summary>
    /// <param name="stream">The package's bytes. A stream that can't seek is copied into memory first, but never more
    /// than <see cref="MaxFileBytes"/> plus one byte: a longer one is refused without reading the rest.</param>
    /// <param name="packageName">The package's file name, for problems about the archive as a whole.</param>
    public static ThemePackageReadResult Read(Stream stream, string packageName = "package" + Extension)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            return ReadUnseekable(stream, packageName);
        }

        var problems = new List<Problem>();

        // Entry count and declared sizes are checked before any entry is decompressed; actual sizes while reading.
        // An archive far bigger than the limits allow is refused before its central directory is even parsed.
        if (stream.Length > MaxFileBytes)
        {
            return TooLargeFile(packageName, $"{stream.Length:N0} bytes");
        }

        ZipArchive zip;
        try
        {
            zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            return Refused(new Problem(packageName, ProblemCodes.PackageInvalidManifest, $"The file is not a readable zip archive, so it has no package.json: {ex.Message}"));
        }

        using (zip)
        {
            var entries = zip.Entries;
            if (entries.Count > MaxEntries)
            {
                return Refused(new Problem(entries[MaxEntries].FullName, ProblemCodes.PackageTooLarge, $"The package has {entries.Count:N0} entries; at most {MaxEntries:N0} are allowed."));
            }

            long declared = 0;
            foreach (var entry in entries)
            {
                declared += entry.Length;
                if (declared > MaxBytes)
                {
                    return Refused(new Problem(entry.FullName, ProblemCodes.PackageTooLarge, $"The entries add up to more than {MaxBytes:N0} bytes uncompressed, the most a package may hold."));
                }
            }

            var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            byte[]? manifestBytes = null;
            foreach (var entry in entries)
            {
                var name = entry.FullName;

                // Folder entries, which zip tools add, hold nothing; they are skipped, not listed.
                if (name.EndsWith('/') && entry.Length == 0 && IsSafePath(name[..^1]))
                {
                    continue;
                }

                if (!IsSafePath(name))
                {
                    problems.Add(new Problem(name, ProblemCodes.PackageUnsafePath, "The entry's path is absolute, has an empty, \".\" or \"..\" segment, or contains a backslash, colon or control character. A package's paths are relative, with forward slashes."));
                    continue;
                }

                if (contents.ContainsKey(name) || (name == ManifestFileName && manifestBytes is not null))
                {
                    problems.Add(new Problem(name, ProblemCodes.PackageUnsafePath, "The entry appears more than once, so which one is read would depend on the tool."));
                    continue;
                }

                if (ReadEntry(entry, problems) is not { } bytes)
                {
                    continue;
                }

                if (name == ManifestFileName)
                {
                    manifestBytes = bytes;
                }
                else
                {
                    contents[name] = bytes;
                }
            }

            if (manifestBytes is null)
            {
                problems.Add(new Problem(ManifestFileName, ProblemCodes.PackageInvalidManifest, "The package has no package.json at its root."));
                return Refused([.. problems]);
            }

            if (ParseManifest(manifestBytes, problems) is not { } manifest)
            {
                return Refused([.. problems]);
            }

            foreach (var (path, content) in contents.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!manifest.Files.TryGetValue(path, out var listed))
                {
                    problems.Add(new Problem(path, ProblemCodes.PackageUnlistedEntry, "package.json doesn't list this entry, so its content can't be checked."));
                }
                else if (Hash(content) != listed)
                {
                    problems.Add(new Problem(path, ProblemCodes.PackageHashMismatch, $"The entry's SHA-256 is {Hash(content)}, but package.json lists {listed}: it changed after the package was made."));
                }
            }

            foreach (var path in manifest.Files.Keys.Order(StringComparer.Ordinal))
            {
                if (!IsSafePath(path) || path == ManifestFileName)
                {
                    problems.Add(new Problem(path, ProblemCodes.PackageUnsafePath, "package.json lists a path a package can't hold."));
                }
                else if (!contents.ContainsKey(path) && !problems.Any(p => p.Path == path))
                {
                    problems.Add(new Problem(path, ProblemCodes.PackageMissingEntry, "package.json lists this file, but the package has no such entry."));
                }
            }

            return problems.Count > 0
                ? Refused([.. problems])
                : new ThemePackageReadResult(new ThemeFiles(contents), manifest.Info, problems);
        }
    }

    /// <summary>
    /// The limits a package must keep to be read back: <see cref="MaxEntries"/> entries (<c>package.json</c> included) and
    /// <see cref="MaxBytes"/> in all. <c>package</c> checks these before writing, so it never writes a package it would refuse.
    /// </summary>
    public static IReadOnlyList<Problem> CheckLimits(ThemeFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count + 1 > MaxEntries)
        {
            return [new Problem(files.Paths.ElementAt(MaxEntries - 1), ProblemCodes.PackageTooLarge, $"The theme has {files.Count:N0} files; a package holds at most {MaxEntries - 1:N0} plus its package.json.")];
        }

        long total = 0;
        foreach (var path in files.Paths)
        {
            total += files[path].Length;
            if (total > MaxBytes)
            {
                return [new Problem(path, ProblemCodes.PackageTooLarge, $"The theme's files add up to more than {MaxBytes:N0} bytes, the most a package may hold.")];
            }
        }

        return [];
    }

    private static ThemePackageReadResult Refused(params Problem[] problems) => new(null, null, problems);

    private static ThemePackageReadResult TooLargeFile(string packageName, string size) =>
        Refused(new Problem(packageName, ProblemCodes.PackageTooLarge, $"The file is {size}; a package holds at most {MaxBytes:N0} bytes of files."));

    /// <summary>
    /// Copies a stream that can't seek into memory, up to <see cref="MaxFileBytes"/> plus one byte, then reads it as any
    /// package. One byte more than the limit refuses it at once, as <see cref="Read"/> refuses a seekable one, and the
    /// rest of the stream is never read.
    /// </summary>
    private static ThemePackageReadResult ReadUnseekable(Stream stream, string packageName)
    {
        using var copy = new MemoryStream();
        var buffer = new byte[81_920];
        int read;
        while ((read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, MaxFileBytes + 1 - copy.Length))) > 0)
        {
            copy.Write(buffer, 0, read);
            if (copy.Length > MaxFileBytes)
            {
                return TooLargeFile(packageName, $"more than {MaxFileBytes:N0} bytes");
            }
        }

        copy.Position = 0;
        return Read(copy, packageName);
    }

    /// <summary>The entry's bytes, read no further than its declared size; null (and a problem) if it can't be read.</summary>
    private static byte[]? ReadEntry(ZipArchiveEntry entry, List<Problem> problems)
    {
        try
        {
            var bytes = new byte[entry.Length];
            using var content = entry.Open();
            content.ReadExactly(bytes);
            if (content.ReadByte() != -1)
            {
                problems.Add(new Problem(entry.FullName, ProblemCodes.PackageTooLarge, "The entry holds more data than its declared size."));
                return null;
            }

            return bytes;
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or NotSupportedException)
        {
            problems.Add(new Problem(entry.FullName, ProblemCodes.PackageHashMismatch, $"The entry's data can't be read, so it can't match its hash: {ex.Message}"));
            return null;
        }
    }

    private sealed record ParsedManifest(ThemePackageInfo Info, Dictionary<string, string> Files);

    /// <summary><c>package.json</c>, checked: every property decision 0005 defines, with the right type. Other properties are ignored.</summary>
    private static ParsedManifest? ParseManifest(byte[] bytes, List<Problem> problems)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes);
        }
        catch (JsonException ex)
        {
            problems.Add(Invalid($"package.json is not valid JSON: {ex.Message}"));
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                problems.Add(Invalid("package.json must be a JSON object."));
                return null;
            }

            var before = problems.Count;
            var packageVersion = Integer("packageVersion");
            if (packageVersion is not null and not PackageVersion)
            {
                problems.Add(Invalid($"packageVersion is {packageVersion}; this Theme Kit reads packageVersion {PackageVersion}."));
            }

            var name = Text("name");
            var version = Text("version");
            var formatVersion = Integer("formatVersion");
            var themeKit = Text("themeKit");

            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!root.TryGetProperty("files", out var listed) || listed.ValueKind != JsonValueKind.Object)
            {
                problems.Add(Invalid("files is required: an object from each entry's path to its sha256- hash."));
            }
            else
            {
                foreach (var file in listed.EnumerateObject())
                {
                    if (file.Value.ValueKind != JsonValueKind.String || !IsHash(file.Value.GetString()))
                    {
                        problems.Add(Invalid($"files[\"{file.Name}\"] must be \"sha256-\" followed by a base64 SHA-256."));
                    }
                    else if (!files.TryAdd(file.Name, file.Value.GetString()!))
                    {
                        problems.Add(Invalid($"files lists \"{file.Name}\" more than once."));
                    }
                }
            }

            return problems.Count > before
                ? null
                : new ParsedManifest(new ThemePackageInfo(packageVersion!.Value, name!, version!, formatVersion!.Value, themeKit!), files);

            int? Integer(string property)
            {
                if (root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
                {
                    return number;
                }

                problems.Add(Invalid($"{property} is required and must be a whole number."));
                return null;
            }

            string? Text(string property)
            {
                if (root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()))
                {
                    return value.GetString();
                }

                problems.Add(Invalid($"{property} is required and must be a non-empty string."));
                return null;
            }
        }

        static Problem Invalid(string message) => new(ManifestFileName, ProblemCodes.PackageInvalidManifest, message);
    }

    private static bool IsHash(string? value)
    {
        if (value is null || !value.StartsWith(HashPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        Span<byte> digest = stackalloc byte[48];
        return Convert.TryFromBase64String(value[HashPrefix.Length..], digest, out var written) && written == 32;
    }
}
