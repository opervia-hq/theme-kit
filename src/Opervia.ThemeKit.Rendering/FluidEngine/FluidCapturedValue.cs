using System.Net;
using System.Text.Encodings.Web;
using Fluid;
using Fluid.Values;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>
/// What <c>{% capture %}</c> stores. The captured output is already encoded, so it is written out unchanged; everything
/// else (filters, comparisons, <c>contains</c>, <c>size</c>) sees its visible text, with the entities decoded. A filter
/// therefore works on the same text as on the raw value and returns an ordinary string, which is encoded once:
/// <c>truncate</c> can't cut an entity in half, <c>strip_html</c> doesn't encode twice, and a filter argument
/// (<c>append: data</c>) is encoded like any other data.
/// <para>
/// Replaces Fluid's own captured value, a <see cref="StringValue"/> with encoding turned off: Fluid's string filters
/// keep that flag, so they worked on the encoded text and wrote their arguments unencoded.
/// </para>
/// </summary>
internal sealed class FluidCapturedValue(string html) : FluidValue
{
    /// <summary>The visible text, as Fluid's own string value, so it behaves exactly like a string everywhere else.</summary>
    private readonly FluidValue text = StringValue.Create(WebUtility.HtmlDecode(html));

    public override FluidValues Type => FluidValues.String;

    public override bool Equals(FluidValue other) =>
        other.Type == FluidValues.String ? other.ToStringValue(null!) == text.ToStringValue(null!) : text.Equals(other);

    public override bool ToBooleanValue(TemplateContext context) => text.ToBooleanValue(context);

    public override decimal ToNumberValue(TemplateContext context) => text.ToNumberValue(context);

    public override string ToStringValue(TemplateContext context) => text.ToStringValue(context);

    public override object ToObjectValue(TemplateContext context) => text.ToObjectValue(context);

    public override ValueTask WriteToAsync(IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        output.Write(html);
        return ValueTask.CompletedTask;
    }

    public override ValueTask<bool> ContainsAsync(FluidValue value, TemplateContext context) => text.ContainsAsync(value, context);

    public override ValueTask<FluidValue> GetValueAsync(string name, TemplateContext context) => text.GetValueAsync(name, context);

    public override ValueTask<FluidValue> GetIndexAsync(FluidValue index, TemplateContext context) => text.GetIndexAsync(index, context);

    public override IAsyncEnumerable<FluidValue> EnumerateAsync(TemplateContext context) => text.EnumerateAsync(context);

    public override bool Equals(object? obj) => obj is FluidValue other && Equals(other);

    public override int GetHashCode() => text.GetHashCode();
}
