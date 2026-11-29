namespace Opervia.ThemeKit.Rendering;

/// <summary>A render failed: a sandbox limit was hit, the data didn't fit the layout, or the site context was invalid.</summary>
public class RenderException : Exception
{
    public RenderException(string message)
        : base(message)
    {
    }

    public RenderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The requested layout, or the record a record layout looks up, does not exist.</summary>
public sealed class RenderNotFoundException(string message) : RenderException(message);
