using System.Globalization;
using Fluid;
using Fluid.Values;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>The theme filters (spec §5.5) and the neutralized <c>raw</c> filter (AGENTS.md §6.2).</summary>
internal static class FluidFilters
{
    /// <summary>en-US number formatting, built explicitly so output doesn't depend on the machine's ICU data.</summary>
    private static readonly NumberFormatInfo UsFormat = new()
    {
        CurrencySymbol = "$",
        CurrencyDecimalSeparator = ".",
        CurrencyGroupSeparator = ",",
        CurrencyPositivePattern = 0, // $n
        CurrencyNegativePattern = 1, // -$n
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = ",",
        NegativeSign = "-",
    };

    public static void Register(FilterCollection filters)
    {
        filters.Remove("raw");
        filters.AddFilter("raw", Raw);
        filters.AddFilter("money", Money);
        filters.AddFilter("number", Number);
        filters.AddFilter(ThemeRenderer.AssetUrlFilter, AssetUrl);
        filters.AddFilter(ThemeRenderer.SafeUrlFilter, SafeUrl);
        filters.AddFilter(ThemeRenderer.AbsoluteUrlFilter, AbsoluteUrl);
        filters.AddFilter(ThemeRenderer.MarkdownFilter, Markdown);
    }

    /// <summary>
    /// A string or number as the Markdown subset's HTML (<see cref="Markdown.MarkdownSubset"/>). Anything else (nil,
    /// booleans, arrays, objects) is <c>""</c>, so Fluid's own way of printing a value never reaches the page.
    /// </summary>
    private static ValueTask<FluidValue> Markdown(FluidValue input, FilterArguments arguments, TemplateContext context) =>
        ValueTask.FromResult<FluidValue>(input.Type is FluidValues.String or FluidValues.Number
            ? new FluidHtmlValue(Rendering.Markdown.MarkdownSubset.ToHtml(input.ToStringValue(context)))
            : StringValue.Empty);

    /// <summary>
    /// <c>"/inventory"</c> → <c>https://www.example.com/inventory</c> with the request's site URL; without one, the path
    /// unchanged. Other safe URLs (absolute, <c>//host/…</c>, relative without <c>/</c>) are unchanged; unsafe ones become <c>""</c>.
    /// </summary>
    private static ValueTask<FluidValue> AbsoluteUrl(FluidValue input, FilterArguments arguments, TemplateContext context)
    {
        var url = input.ToStringValue(context);
        if (!Format.UrlRules.IsSafe(url))
        {
            return ValueTask.FromResult<FluidValue>(StringValue.Empty);
        }

        var siteUrl = FluidTemplateEngine.CurrentRequest(context).SiteUrl;
        var isPath = url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal);
        return ValueTask.FromResult<FluidValue>(StringValue.Create(isPath && siteUrl is not null ? siteUrl + url : url));
    }

    /// <summary>The URL unchanged when <see cref="Format.UrlRules.IsSafe"/> allows it, otherwise <c>""</c>.</summary>
    private static ValueTask<FluidValue> SafeUrl(FluidValue input, FilterArguments arguments, TemplateContext context)
    {
        var url = input.ToStringValue(context);
        return ValueTask.FromResult(Format.UrlRules.IsSafe(url) ? StringValue.Create(url) : StringValue.Empty);
    }

    /// <summary>Returns the value as an ordinary string, so it is HTML-encoded like any other output.</summary>
    private static ValueTask<FluidValue> Raw(FluidValue input, FilterArguments arguments, TemplateContext context) =>
        ValueTask.FromResult(StringValue.Create(input.ToStringValue(context)));

    /// <summary><c>32990</c> → <c>$32,990</c>; <c>19.5</c> → <c>$19.50</c>. Non-numbers are returned unchanged.</summary>
    private static ValueTask<FluidValue> Money(FluidValue input, FilterArguments arguments, TemplateContext context) =>
        ValueTask.FromResult(TryGetNumber(input, context, out var value)
            ? StringValue.Create(value.ToString(value == decimal.Truncate(value) ? "C0" : "C2", UsFormat))
            : input);

    /// <summary><c>12345</c> → <c>12,345</c>; <c>1234.5</c> → <c>1,234.5</c>. Non-numbers are returned unchanged.</summary>
    private static ValueTask<FluidValue> Number(FluidValue input, FilterArguments arguments, TemplateContext context) =>
        ValueTask.FromResult(TryGetNumber(input, context, out var value)
            ? StringValue.Create(value.ToString("#,##0.############", UsFormat))
            : input);

    /// <summary><c>"logo.png"</c> → <c>/assets/logo.png</c>, each path segment URL-escaped.</summary>
    private static ValueTask<FluidValue> AssetUrl(FluidValue input, FilterArguments arguments, TemplateContext context)
    {
        var segments = input.ToStringValue(context).TrimStart('/').Split('/');
        return ValueTask.FromResult(StringValue.Create("/assets/" + string.Join('/', segments.Select(Uri.EscapeDataString))));
    }

    private static bool TryGetNumber(FluidValue input, TemplateContext context, out decimal value)
    {
        switch (input.Type)
        {
            case FluidValues.Number:
                value = input.ToNumberValue(context);
                return true;
            case FluidValues.String:
                return decimal.TryParse(input.ToStringValue(context), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
            default:
                value = 0;
                return false;
        }
    }
}
