namespace Opervia.ThemeKit.Format;

/// <summary>
/// One problem found in a theme. <paramref name="Path"/> is relative to the theme root,
/// uses forward slashes, and ends in <c>:line</c> when the line is known.
/// </summary>
/// <param name="Severity">
/// <see cref="ProblemSeverity.Error"/> (the default) fails validation and blocks rendering;
/// <see cref="ProblemSeverity.Warning"/> is reported but blocks nothing.
/// </param>
public sealed record Problem(string Path, string Code, string Message, ProblemSeverity Severity = ProblemSeverity.Error)
{
    public bool IsError => Severity == ProblemSeverity.Error;

    /// <summary><c>path: code: message</c>, or <c>path: code: warning: message</c> for a warning.</summary>
    public override string ToString() => IsError ? $"{Path}: {Code}: {Message}" : $"{Path}: {Code}: warning: {Message}";
}

public enum ProblemSeverity
{
    Error,
    Warning,
}

/// <summary>Stable problem codes, documented in <c>spec/theme-format.md</c>.</summary>
public static class ProblemCodes
{
    public const string ThemeMissingManifest = "theme.missing_manifest";
    public const string ThemeInvalidJson = "theme.invalid_json";
    public const string ThemeMissingLayouts = "theme.missing_layouts";
    public const string ThemeMissingProperty = "theme.missing_property";
    public const string ThemeUnsupportedFormatVersion = "theme.unsupported_format_version";
    public const string ThemeUnknownProperty = "theme.unknown_property";

    public const string TokenInvalidName = "token.invalid_name";
    public const string TokenInvalidType = "token.invalid_type";
    public const string TokenMissingDefault = "token.missing_default";
    public const string TokenDefaultNotInOptions = "token.default_not_in_options";
    public const string TokenInvalidDefault = "token.invalid_default";
    public const string TokenInvalidOption = "token.invalid_option";
    public const string TokenInvalidFontOption = "token.invalid_font_option";
    public const string TokenMissingFontFile = "token.missing_font_file";

    public const string DefaultsUnknownSection = "defaults.unknown_section";
    public const string DefaultsUnknownVariant = "defaults.unknown_variant";
    public const string DefaultsUnknownField = "defaults.unknown_field";

    public const string ComponentMissingTemplate = "component.missing_template";
    public const string ComponentMissingSchema = "component.missing_schema";
    public const string ComponentNameMismatch = "component.name_mismatch";
    public const string ComponentMissingVariants = "component.missing_variants";
    public const string ComponentDuplicateVariant = "component.duplicate_variant";
    public const string ComponentInvalidFieldType = "component.invalid_field_type";
    public const string ComponentMissingOptions = "component.missing_options";
    public const string ComponentMissingItem = "component.missing_item";
    public const string ComponentNestedList = "component.nested_list";
    public const string ComponentInvalidMaxItems = "component.invalid_max_items";

    public const string LayoutInvalidFrontMatter = "layout.invalid_front_matter";
    public const string LayoutUnknownSection = "layout.unknown_section";
    public const string LayoutInvalidSectionId = "layout.invalid_section_id";
    public const string LayoutReservedSectionArgument = "layout.reserved_section_argument";

    // Raised by the renderer when it compiles a theme.
    public const string TemplateParseError = "template.parse_error";
    public const string TemplateTooLarge = "template.too_large";
    public const string TemplateComponentRender = "template.component_render";
    public const string TemplateUnquotedAttribute = "template.unquoted_attribute";

    // Warnings raised when a theme is compiled.
    public const string TemplateUnsafeUrl = "template.unsafe_url";
    public const string TemplateDataInStyle = "template.data_in_style";
    public const string TemplateUndeclaredField = "template.undeclared_field";
    public const string TemplateUnknownFilter = "template.unknown_filter";

    // Raised when a data file is read.
    public const string DataInvalidJson = "data.invalid_json";

    // Raised when a theme's data schemas (data/<list>.schema.json, decision 0006) are checked.
    public const string DataInvalidSchema = "data.invalid_schema";
    public const string DataNestingTooDeep = "data.nesting_too_deep";
    public const string DataMissingSchema = "data.missing_schema";

    // Warnings raised when sample data is checked against the theme's data schemas.
    public const string DataMissingField = "data.missing_field";
    public const string DataInvalidFieldType = "data.invalid_field_type";
    public const string DataUnknownField = "data.unknown_field";

    // Raised when a render fails.
    public const string RenderMaxStepsExceeded = "render.max_steps_exceeded";
    public const string RenderMaxRecursionExceeded = "render.max_recursion_exceeded";
    public const string RenderMaxOutputExceeded = "render.max_output_exceeded";
    public const string RenderMaxCollectionExceeded = "render.max_collection_exceeded";
    public const string RenderTimeout = "render.timeout";
    public const string RenderError = "render.error";

    // Raised when a site's values are read and resolved against a theme.
    public const string SiteInvalidJson = "site.invalid_json";
    public const string SiteUnknownToken = "site.unknown_token";
    public const string SiteInvalidTokenValue = "site.invalid_token_value";
    public const string SiteMissingBrand = "site.missing_brand";
    public const string SiteUnknownSection = "site.unknown_section";
    public const string SiteUnknownVariant = "site.unknown_variant";
    public const string SiteUnknownField = "site.unknown_field";
    public const string SiteInvalidLink = "site.invalid_link";
    public const string SiteInvalidList = "site.invalid_list";
    public const string SiteListTooLong = "site.list_too_long";

    // Raised when a theme package is written or read.
    public const string PackageInvalidManifest = "package.invalid_manifest";
    public const string PackageHashMismatch = "package.hash_mismatch";
    public const string PackageUnlistedEntry = "package.unlisted_entry";
    public const string PackageMissingEntry = "package.missing_entry";
    public const string PackageUnsafePath = "package.unsafe_path";
    public const string PackageTooLarge = "package.too_large";
    public const string PackageMissingDataSchema = "package.missing_data_schema";
    public const string PackageUndeclaredField = "package.undeclared_field";
}
