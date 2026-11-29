namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// The requested layout, or the record a record layout looks up, does not exist. Every other render
/// failure is returned as a <see cref="Format.Problem"/> in <see cref="RenderResult"/>.
/// </summary>
public sealed class RenderNotFoundException(string message) : Exception(message);
