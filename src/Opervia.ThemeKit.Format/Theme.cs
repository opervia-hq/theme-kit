namespace Opervia.ThemeKit.Format;

/// <summary>A theme package read from disk (spec §5.1). Not yet semantically validated.</summary>
/// <param name="Layouts">Keyed by layout name.</param>
/// <param name="Components">Keyed by component folder name.</param>
/// <param name="Snippets">Liquid source keyed by snippet name (file name without extension).</param>
/// <param name="Assets">Paths relative to <c>assets/</c>, forward slashes, e.g. <c>theme.css</c>.</param>
public sealed record Theme(
    ThemeManifest Manifest,
    IReadOnlyDictionary<string, Layout> Layouts,
    IReadOnlyDictionary<string, Component> Components,
    IReadOnlyDictionary<string, string> Snippets,
    IReadOnlyList<string> Assets)
{
    /// <summary><c>data/&lt;list&gt;.schema.json</c> files, keyed by list name (decision 0006). Optional, so empty by default.</summary>
    public IReadOnlyDictionary<string, DataSchemaFile> DataSchemas { get; init; } = new Dictionary<string, DataSchemaFile>(StringComparer.Ordinal);
}

/// <summary>
/// Result of <see cref="ThemeLoader.Load"/>. <see cref="Theme"/> is null when <c>theme.json</c>
/// is missing or unreadable; <see cref="Problems"/> lists everything that could not be read.
/// </summary>
public sealed record ThemeLoadResult(Theme? Theme, IReadOnlyList<Problem> Problems);
