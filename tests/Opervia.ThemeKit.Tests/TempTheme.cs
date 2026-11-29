namespace Opervia.ThemeKit.Tests;

/// <summary>A throwaway theme folder for one test. Paths use forward slashes.</summary>
internal sealed class TempTheme : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "opervia-theme-tests", Guid.NewGuid().ToString("N"));

    public TempTheme()
    {
        Directory.CreateDirectory(Root);
    }

    public TempTheme With(string path, string content)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        return this;
    }

    public TempTheme WithManifest(string json = """{ "formatVersion": 1, "name": "t", "version": "0.1.0" }""") =>
        With("theme.json", json);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort; the OS temp cleaner handles leftovers.
        }
    }
}
