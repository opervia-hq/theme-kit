using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using Fluid;
using Fluid.Values;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>
/// An <see cref="HtmlFragment"/> in Fluid: written without encoding, otherwise a string. Deliberately not a
/// <see cref="StringValue"/> with encoding turned off: Fluid's string filters keep that flag, so
/// <c>{{ html | append: data }}</c> would write <c>data</c> unencoded. Filters don't know this type, so whatever they
/// return is an ordinary string and is encoded.
/// </summary>
internal sealed class FluidHtmlValue(string html) : FluidValue
{
    public override FluidValues Type => FluidValues.String;

    /// <summary>For <see cref="TemplateOptionsBuilder.AddValueConverter"/>: a JSON node holding an <see cref="HtmlFragment"/>.</summary>
    public static object? Convert(object value) =>
        value is JsonValue node && node.TryGetValue<HtmlFragment>(out var fragment) ? new FluidHtmlValue(fragment.Html) : null;

    public override bool Equals(FluidValue other) => other.Type == FluidValues.String && other.ToStringValue(null!) == html;

    public override bool ToBooleanValue(TemplateContext context) => true;

    public override decimal ToNumberValue(TemplateContext context) => 0;

    public override string ToStringValue(TemplateContext context) => html;

    public override object ToObjectValue(TemplateContext context) => html;

    public override ValueTask WriteToAsync(IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        output.Write(html);
        return ValueTask.CompletedTask;
    }

    public override ValueTask<bool> ContainsAsync(FluidValue value, TemplateContext context) =>
        ValueTask.FromResult(html.Contains(value.ToStringValue(context), StringComparison.Ordinal));

    public override ValueTask<FluidValue> GetValueAsync(string name, TemplateContext context) =>
        ValueTask.FromResult<FluidValue>(name == "size" ? NumberValue.Create(html.Length) : NilValue.Instance);

    public override bool Equals(object? obj) => obj is FluidValue other && Equals(other);

    public override int GetHashCode() => html.GetHashCode(StringComparison.Ordinal);
}
