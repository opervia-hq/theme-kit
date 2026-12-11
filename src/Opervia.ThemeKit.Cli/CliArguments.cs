namespace Opervia.ThemeKit.Cli;

/// <summary>A command line the user got wrong; reported with exit code 2.</summary>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>
/// Plain argument parsing (AGENTS.md §3, no CLI framework): <c>&lt;command&gt; &lt;positional&gt;… --name value…</c>.
/// </summary>
internal sealed class CliArguments
{
    private readonly Dictionary<string, string> options = new(StringComparer.Ordinal);
    private readonly HashSet<string> used = new(StringComparer.Ordinal);

    private CliArguments(string command, List<string> positionals)
    {
        Command = command;
        Positionals = positionals;
    }

    public string Command { get; }

    public IReadOnlyList<string> Positionals { get; }

    /// <param name="valueOptions">Options that take a value, e.g. <c>--layout</c>.</param>
    public static CliArguments Parse(IReadOnlyList<string> args, IReadOnlySet<string> valueOptions)
    {
        var positionals = new List<string>();
        CliArguments? parsed = null;
        var pending = new List<(string Name, string Value)>();

        for (var i = 1; i < args.Count; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                positionals.Add(arg);
                continue;
            }

            if (!valueOptions.Contains(arg))
            {
                throw new UsageException($"unknown option '{arg}'");
            }

            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new UsageException($"'{arg}' needs a value");
            }

            pending.Add((arg, args[++i]));
        }

        parsed = new CliArguments(args[0], positionals);
        foreach (var (name, value) in pending)
        {
            if (!parsed.options.TryAdd(name, value))
            {
                throw new UsageException($"'{name}' was given more than once");
            }
        }

        return parsed;
    }

    public string? Option(string name) => options.GetValueOrDefault(name);

    public string RequiredOption(string name) => Option(name) ?? throw new UsageException($"'{Command}' needs {name} <value>");

    /// <summary>The single positional argument, e.g. the theme folder.</summary>
    public string SinglePositional(string what)
    {
        return Positionals.Count switch
        {
            1 => Positionals[0],
            0 => throw new UsageException($"'{Command}' needs {what}"),
            _ => throw new UsageException($"'{Command}' takes only {what}, got {Positionals.Count}: {string.Join(' ', Positionals)}"),
        };
    }
}
