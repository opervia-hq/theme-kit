namespace Opervia.ThemeKit.Format;

/// <summary>
/// Semantic checks on a loaded theme's JSON (spec §5.2–5.4). Each problem is raised by exactly one
/// one-line <c>Add</c> call so a check can be traced to its code and its test. Templates are checked
/// by compiling them (<c>ThemeRenderer.Compile</c>): a full validation is load + validate + compile.
/// </summary>
public static class ThemeValidator
{
    private const string Manifest = ThemeLoader.ManifestFileName;

    public static IReadOnlySet<string> FieldTypes { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "text", "richtext", "number", "boolean", "choice", "link", "image", "color", "list",
    };

    /// <summary>Loader problems followed by semantic problems. An empty list means the theme is valid.</summary>
    public static IReadOnlyList<Problem> Validate(ThemeLoadResult result)
    {
        var problems = new List<Problem>(result.Problems);
        if (result.Theme is { } theme)
        {
            // A layout dropped for unreadable front matter is already reported; don't also say there are none.
            var layoutsUnreadable = result.Problems.Any(p => p.Code == ProblemCodes.LayoutInvalidFrontMatter);
            problems.AddRange(Validate(theme).Where(p => !(layoutsUnreadable && p.Code == ProblemCodes.ThemeMissingLayouts)));
        }

        return problems;
    }

    public static IReadOnlyList<Problem> Validate(Theme theme)
    {
        var problems = new List<Problem>();
        CheckManifest(theme.Manifest, problems);
        CheckTokens(theme, problems);
        CheckComponents(theme, problems);
        CheckDefaults(theme, problems);
        CheckLayouts(theme, problems);
        return problems;
    }

    private static void CheckManifest(ThemeManifest manifest, List<Problem> problems)
    {
        if (manifest.FormatVersion != 1)
        {
            Add(problems, Manifest, ProblemCodes.ThemeUnsupportedFormatVersion, $"\"formatVersion\" must be 1, found {manifest.FormatVersion?.ToString() ?? "none"}.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Name))
        {
            Add(problems, Manifest, ProblemCodes.ThemeMissingProperty, "\"name\" is required.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Version))
        {
            Add(problems, Manifest, ProblemCodes.ThemeMissingProperty, "\"version\" is required.");
        }
    }

    private static void CheckTokens(Theme theme, List<Problem> problems)
    {
        foreach (var (name, token) in theme.Manifest.Tokens)
        {
            if (!TokenValues.IsValidName(name))
            {
                Add(problems, Manifest, ProblemCodes.TokenInvalidName, $"Token \"{name}\": names use lowercase letters, digits, dots and hyphens.");
            }

            if (token.Type is not { } type || !TokenValues.Types.Contains(type))
            {
                Add(problems, Manifest, ProblemCodes.TokenInvalidType, $"Token \"{name}\": type must be one of {string.Join(", ", TokenValues.Types)}, found \"{token.Type}\".");
                continue;
            }

            if (type is "font" or "choice")
            {
                foreach (var option in token.Options ?? [])
                {
                    CheckOption(theme, name, type, option, problems);
                }
            }

            if (token.Default is not { } value)
            {
                Add(problems, Manifest, ProblemCodes.TokenMissingDefault, $"Token \"{name}\": \"default\" is required.");
                continue;
            }

            if (!TokenValues.IsInOptions(token, value))
            {
                Add(problems, Manifest, ProblemCodes.TokenDefaultNotInOptions, $"Token \"{name}\": default \"{value}\" is not one of its options.");
                continue;
            }

            if (!TokenValues.IsWellFormed(type, value))
            {
                Add(problems, Manifest, ProblemCodes.TokenInvalidDefault, $"Token \"{name}\": default \"{value}\" is not a valid {type}.");
            }
        }
    }

    /// <summary>A <c>font</c> or <c>choice</c> option: its name, and for a font written as an object, its fallback and files.</summary>
    private static void CheckOption(Theme theme, string tokenName, string type, TokenOption option, List<Problem> problems)
    {
        if (option.IsObject && type == "choice")
        {
            Add(problems, Manifest, ProblemCodes.TokenInvalidOption, $"Token \"{tokenName}\": choice options are strings; only font options can be objects.");
            return;
        }

        if (option.Name is not { } optionName)
        {
            Add(problems, Manifest, ProblemCodes.TokenInvalidFontOption, $"Token \"{tokenName}\": a font option written as an object needs a \"name\".");
        }
        else if (!TokenValues.IsWellFormed(type, optionName))
        {
            Add(problems, Manifest, ProblemCodes.TokenInvalidOption, $"Token \"{tokenName}\": option \"{optionName}\" may only use letters, digits, spaces, commas, hyphens and underscores.");
        }

        var label = $"Token \"{tokenName}\", option \"{option.Name}\"";
        if (option.Fallback is { } fallback && !TokenValues.FontFallbacks.Contains(fallback))
        {
            Add(problems, Manifest, ProblemCodes.TokenInvalidFontOption, $"{label}: \"fallback\" must be one of {string.Join(", ", TokenValues.FontFallbacks)}, found \"{fallback}\".");
        }

        foreach (var (file, index) in (option.Files ?? []).Select((file, index) => (file, index)))
        {
            var at = $"{label}, files[{index}]";
            if (file.Path is not { } path || !TokenValues.IsFontFile(path, theme.Assets))
            {
                Add(problems, Manifest, ProblemCodes.TokenMissingFontFile, $"{at}: \"{file.Path}\" is not a .woff2 file in assets/ (give the path relative to assets/, e.g. fonts/name-400.woff2).");
            }

            if (file.Weight is { } weight && weight is < 1 or > 1000)
            {
                Add(problems, Manifest, ProblemCodes.TokenInvalidFontOption, $"{at}: \"weight\" must be from 1 to 1000, found {weight}.");
            }

            if (file.Style is { } style && !TokenValues.FontStyles.Contains(style))
            {
                Add(problems, Manifest, ProblemCodes.TokenInvalidFontOption, $"{at}: \"style\" must be one of {string.Join(", ", TokenValues.FontStyles)}, found \"{style}\".");
            }
        }
    }

    private static void CheckComponents(Theme theme, List<Problem> problems)
    {
        foreach (var (name, component) in theme.Components)
        {
            var folder = $"components/{name}";
            if (component.Template is null)
            {
                Add(problems, $"{folder}/{name}.liquid", ProblemCodes.ComponentMissingTemplate, $"Component \"{name}\" needs {folder}/{name}.liquid.");
            }

            if (component.Schema is not { } schema)
            {
                // A schema file that exists but failed to parse is already reported as theme.invalid_json.
                if (component.SchemaPath is null)
                {
                    Add(problems, $"{folder}/{name}.schema.json", ProblemCodes.ComponentMissingSchema, $"Component \"{name}\" needs {folder}/{name}.schema.json.");
                }

                continue;
            }

            var schemaPath = component.SchemaPath!;
            if (schema.Name != name)
            {
                Add(problems, schemaPath, ProblemCodes.ComponentNameMismatch, $"\"name\" must be \"{name}\" (the folder name), found \"{schema.Name}\".");
            }

            if (schema.Variants.Count == 0)
            {
                Add(problems, schemaPath, ProblemCodes.ComponentMissingVariants, "\"variants\" must list at least one variant.");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var variant in schema.Variants)
            {
                if (!seen.Add(variant))
                {
                    Add(problems, schemaPath, ProblemCodes.ComponentDuplicateVariant, $"Variant \"{variant}\" is listed more than once.");
                }
            }

            foreach (var (fieldName, field) in schema.Fields)
            {
                CheckField(schemaPath, fieldName, field, inItem: false, problems);
            }
        }
    }

    /// <param name="fieldName">The field's name, or <c>list.field</c> for a field inside a list's <c>item</c>.</param>
    private static void CheckField(string schemaPath, string fieldName, FieldDefinition field, bool inItem, List<Problem> problems)
    {
        if (field.Type is not { } type || !FieldTypes.Contains(type))
        {
            Add(problems, schemaPath, ProblemCodes.ComponentInvalidFieldType, $"Field \"{fieldName}\": type must be one of {string.Join(", ", FieldTypes)}, found \"{field.Type}\".");
        }
        else if (type == "choice" && field.Options is not { Count: > 0 })
        {
            Add(problems, schemaPath, ProblemCodes.ComponentMissingOptions, $"Field \"{fieldName}\": choice fields need a non-empty \"options\" list.");
        }
        else if (type == "list" && inItem)
        {
            Add(problems, schemaPath, ProblemCodes.ComponentNestedList, $"Field \"{fieldName}\": a list item can't contain another list.");
        }
        else if (type == "list")
        {
            if (field.MaxItems is < 1)
            {
                Add(problems, schemaPath, ProblemCodes.ComponentInvalidMaxItems, $"Field \"{fieldName}\": \"maxItems\" must be at least 1, found {field.MaxItems}.");
            }

            if (field.Item is not { Count: > 0 } item)
            {
                Add(problems, schemaPath, ProblemCodes.ComponentMissingItem, $"Field \"{fieldName}\": list fields need an \"item\" with at least one field.");
                return;
            }

            foreach (var (itemName, itemField) in item)
            {
                CheckField(schemaPath, $"{fieldName}.{itemName}", itemField, inItem: true, problems);
            }
        }
    }

    private static void CheckDefaults(Theme theme, List<Problem> problems)
    {
        foreach (var (section, values) in theme.Manifest.Defaults)
        {
            if (!theme.Components.TryGetValue(section, out var component))
            {
                // Not a component name, so it may be a section id; only compiling the templates finds those
                // (ThemeRenderer.Compile reports defaults.unknown_section for keys that are neither).
                continue;
            }

            if (component.Schema is not { } schema)
            {
                continue;
            }

            if (values.Variant is { } variant && !schema.Variants.Contains(variant))
            {
                Add(problems, Manifest, ProblemCodes.DefaultsUnknownVariant, $"defaults.{section}: component \"{section}\" has no variant \"{variant}\".");
            }

            // Section-id keys are checked the same way when compiling (ThemeRenderer.Compile).
            foreach (var unknown in UnknownField.Find(schema, values.Fields))
            {
                problems.Add(new Problem(Manifest, ProblemCodes.DefaultsUnknownField, unknown.Message($"defaults.{section}", section), ProblemSeverity.Warning));
            }
        }
    }

    private static void CheckLayouts(Theme theme, List<Problem> problems)
    {
        if (theme.Layouts.Count == 0)
        {
            Add(problems, "layouts", ProblemCodes.ThemeMissingLayouts, "A theme needs at least one layout in layouts/<name>.liquid.");
        }

        foreach (var layout in theme.Layouts.Values)
        {
            if (layout.FrontMatter.Data is { } data)
            {
                CheckDataSource(layout.Path, data, problems);
            }
        }
    }

    private static void CheckDataSource(string path, LayoutDataSource data, List<Problem> problems)
    {
        if (string.IsNullOrWhiteSpace(data.Source))
        {
            Add(problems, path, ProblemCodes.LayoutInvalidFrontMatter, "\"data.source\" is required.");
        }

        if (data.Mode is not ("list" or "record"))
        {
            Add(problems, path, ProblemCodes.LayoutInvalidFrontMatter, $"\"data.mode\" must be \"list\" or \"record\", found \"{data.Mode}\".");
        }

        if (data.Mode == "record" && string.IsNullOrWhiteSpace(data.Key))
        {
            Add(problems, path, ProblemCodes.LayoutInvalidFrontMatter, "\"data.key\" is required when \"data.mode\" is \"record\".");
        }

        if (data.PageSize is < 1)
        {
            Add(problems, path, ProblemCodes.LayoutInvalidFrontMatter, $"\"data.pageSize\" must be at least 1, found {data.PageSize}.");
        }
    }

    private static void Add(List<Problem> problems, string path, string code, string message) =>
        problems.Add(new Problem(path, code, message));
}
