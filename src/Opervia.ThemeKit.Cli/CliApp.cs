using System.Text;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Cli;

/// <summary>
/// The <c>opervia-theme</c> command line. A thin front door: every command calls the same Format and Rendering
/// code other front ends use. Problems are printed one per line as <c>path: code: message</c>.
/// </summary>
internal static class CliApp
{
    public const int ExitOk = 0;
    public const int ExitProblems = 1;
    public const int ExitUsage = 2;

    public const string Usage = """
        usage: opervia-theme <command> [options]

        commands:
          init <folder>         Create a starter theme in a new or empty folder.
          validate <theme>      Check a theme: its files, theme.json, schemas and templates.
          render <theme>        Render one layout to HTML.
              --layout <name>   Layout to render (required), e.g. home.
              --site <file>     Site values (site.json). Default: none, so theme defaults apply.
              --data <file>     Data (data.json), e.g. { "inventory": [ ... ] }. Default: none.
              --key <value>     For a record layout: the record to show, e.g. a slug.
              --out <file>      Write the HTML to a file instead of standard output.
          help                  Show this help.

        Problems are printed one per line as "path: code: message".
        Exit codes: 0 no problems, 1 problems, 2 usage error.
        """;

    private static readonly HashSet<string> NoOptions = [];
    private static readonly HashSet<string> RenderOptions = ["--layout", "--site", "--data", "--key", "--out"];

    public static async Task<int> RunAsync(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Count == 0)
        {
            stderr.WriteLine(Usage);
            return ExitUsage;
        }

        try
        {
            return args[0] switch
            {
                "help" or "--help" or "-h" => Help(stdout),
                "init" => Init(CliArguments.Parse(args, NoOptions), stdout),
                "validate" => Validate(CliArguments.Parse(args, NoOptions), stdout, stderr),
                "render" => await RenderAsync(CliArguments.Parse(args, RenderOptions), stdout, stderr),
                var other => throw new UsageException($"unknown command '{other}'"),
            };
        }
        catch (UsageException ex)
        {
            stderr.WriteLine($"opervia-theme: {ex.Message}");
            stderr.WriteLine("Run 'opervia-theme help' for usage.");
            return ExitUsage;
        }
    }

    private static int Help(TextWriter stdout)
    {
        stdout.WriteLine(Usage);
        return ExitOk;
    }

    /// <summary>Writes the starter theme into a new or empty folder. Never overwrites: a non-empty folder is a usage error.</summary>
    private static int Init(CliArguments args, TextWriter stdout)
    {
        var folder = args.SinglePositional("a folder for the new theme");
        if (File.Exists(folder))
        {
            throw new UsageException($"'{folder}' is a file, not a folder");
        }

        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            throw new UsageException($"'{folder}' is not empty; init only writes into a new or empty folder");
        }

        var written = StarterTheme.WriteTo(folder);
        stdout.WriteLine($"Created a starter theme in {folder} ({written.Count} files).");
        stdout.WriteLine();
        stdout.WriteLine("Next:");
        stdout.WriteLine($"  opervia-theme validate {folder}");
        stdout.WriteLine($"  opervia-theme render {folder} --layout home --site {Path.Combine(folder, "site.json")} --data {Path.Combine(folder, "data.json")}");
        return ExitOk;
    }

    /// <summary>Load + validate + compile; problems to standard output, a one-line summary to standard error.</summary>
    private static int Validate(CliArguments args, TextWriter stdout, TextWriter stderr)
    {
        var themeDirectory = args.SinglePositional("a theme folder");
        var check = Check(themeDirectory);

        WriteProblems(stdout, check.Problems);
        stderr.WriteLine(check.IsValid
            ? $"{themeDirectory}: no problems"
            : $"{themeDirectory}: {check.Problems.Count} problem{(check.Problems.Count == 1 ? "" : "s")}");
        return check.IsValid ? ExitOk : ExitProblems;
    }

    /// <summary>
    /// Renders one layout. HTML goes to standard output (or <c>--out</c>), problems to standard error.
    /// Site problems are reported but the page still renders with the theme's fallbacks (exit 1).
    /// </summary>
    private static async Task<int> RenderAsync(CliArguments args, TextWriter stdout, TextWriter stderr)
    {
        var themeDirectory = args.SinglePositional("a theme folder");
        var layout = args.RequiredOption("--layout");

        var check = Check(themeDirectory);
        if (check.Renderer is not { } renderer)
        {
            WriteProblems(stderr, check.Problems);
            return ExitProblems;
        }

        var siteProblems = new List<Problem>();
        var site = SiteConfig.Empty;
        var sitePath = SiteLoader.DefaultFileName;
        if (args.Option("--site") is { } siteFile)
        {
            var loaded = SiteLoader.Load(RequireFile(siteFile, "--site"));
            if (loaded.Site is null)
            {
                WriteProblems(stderr, loaded.Problems);
                return ExitProblems;
            }

            site = loaded.Site;
            sitePath = Path.GetFileName(siteFile);
        }

        var resolution = SiteResolver.Resolve(check.Theme!, site, sitePath);
        siteProblems.AddRange(resolution.Problems);

        var data = new JsonObject();
        if (args.Option("--data") is { } dataFile)
        {
            var loaded = DataLoader.Load(RequireFile(dataFile, "--data"));
            if (loaded.Data is null)
            {
                WriteProblems(stderr, siteProblems.Concat(loaded.Problems));
                return ExitProblems;
            }

            data = loaded.Data;
        }

        RenderResult result;
        try
        {
            result = await renderer.RenderAsync(layout, resolution.Site, data, args.Option("--key"));
        }
        catch (RenderNotFoundException ex)
        {
            throw new UsageException(ex.Message.TrimEnd('.') + (check.Theme!.Layouts.ContainsKey(layout) ? "" : $" (layouts: {string.Join(", ", check.Theme.Layouts.Keys)})"));
        }

        WriteProblems(stderr, siteProblems.Concat(result.Problems));
        if (result.Html is not { } html)
        {
            return ExitProblems;
        }

        if (args.Option("--out") is { } outFile)
        {
            File.WriteAllText(outFile, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        else
        {
            stdout.Write(html);
        }

        return siteProblems.Count == 0 ? ExitOk : ExitProblems;
    }

    private static ThemeCheckResult Check(string themeDirectory)
    {
        try
        {
            return ThemeCheck.Run(themeDirectory);
        }
        catch (DirectoryNotFoundException)
        {
            throw new UsageException($"theme folder not found: {themeDirectory}");
        }
    }

    private static string RequireFile(string path, string option) =>
        File.Exists(path) ? path : throw new UsageException($"{option}: file not found: {path}");

    private static void WriteProblems(TextWriter writer, IEnumerable<Problem> problems)
    {
        foreach (var problem in problems)
        {
            writer.WriteLine(problem.ToString());
        }
    }
}
