namespace Opervia.ThemeKit.Format;

/// <summary>
/// A theme package read from disk (spec §5.1). Not yet semantically validated. Public as a handle only: a host gets one
/// from <c>ThemeCheck.Run</c> and passes it to <see cref="SiteResolver.Resolve"/>; its contents are internal.
/// </summary>
public sealed record Theme
{
    /// <param name="layouts">Keyed by layout name.</param>
    /// <param name="components">Keyed by component folder name.</param>
    /// <param name="snippets">Liquid source keyed by snippet name (file name without extension).</param>
    /// <param name="assets">Paths relative to <c>assets/</c>, forward slashes, e.g. <c>theme.css</c>.</param>
    internal Theme(
        ThemeManifest manifest,
        IReadOnlyDictionary<string, Layout> layouts,
        IReadOnlyDictionary<string, Component> components,
        IReadOnlyDictionary<string, string> snippets,
        IReadOnlyList<string> assets)
    {
        Manifest = manifest;
        Layouts = layouts;
        Components = components;
        Snippets = snippets;
        Assets = assets;
    }

    internal ThemeManifest Manifest { get; init; }

    /// <summary>Keyed by layout name.</summary>
    internal IReadOnlyDictionary<string, Layout> Layouts { get; init; }

    /// <summary>Keyed by component folder name.</summary>
    internal IReadOnlyDictionary<string, Component> Components { get; init; }

    /// <summary>Liquid source keyed by snippet name (file name without extension).</summary>
    internal IReadOnlyDictionary<string, string> Snippets { get; init; }

    /// <summary>Paths relative to <c>assets/</c>, forward slashes, e.g. <c>theme.css</c>.</summary>
    internal IReadOnlyList<string> Assets { get; init; }

    /// <summary><c>data/&lt;list&gt;.schema.json</c> files, keyed by list name (decision 0006). Optional, so empty by default.</summary>
    internal IReadOnlyDictionary<string, DataSchemaFile> DataSchemas { get; init; } = new Dictionary<string, DataSchemaFile>(StringComparer.Ordinal);
}

/// <summary>
/// Result of <see cref="ThemeLoader.Load(string)"/>. <see cref="Theme"/> is null when <c>theme.json</c>
/// is missing or unreadable; <see cref="Problems"/> lists everything that could not be read.
/// </summary>
internal sealed record ThemeLoadResult(Theme? Theme, IReadOnlyList<Problem> Problems);
