using System.Reflection;
using System.Security.Cryptography;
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
              --data <file>     Sample data to check against the theme's data schemas.
                                Default: the theme folder's data.json, else dev/data.json, if any.
          render <theme>        Render one layout to HTML.
              --layout <name>   Layout to render (required), e.g. home.
              --site <file>     Site values (site.json). Default: none, so theme defaults apply.
              --data <file>     Data (data.json), e.g. { "inventory": [ ... ] }. Default: none.
              --key <value>     For a record layout: the record to show, e.g. a slug.
              --url <origin>    The site's URL for site.url and absolute_url, e.g. https://www.example.com.
                                Default: none, so absolute_url leaves paths as they are.
              --out <file>      Write the HTML to a file instead of standard output.
          package <theme>       Validate the theme, then write it as <name>-<version>.optheme.
              --out <folder>    Folder to write the package to. Default: the current folder.
          dev <theme>           Preview the theme at http://localhost:5555/, re-reading it on every request.
                                site.url is the preview's own address, e.g. http://localhost:5555.
              --port <number>   Port to listen on. Default: 5555.
              --site <file>     Site values. Default: the theme folder's site.json, if any.
              --data <file>     Data. Default: the theme folder's data.json, if any.
          help                  Show this help.

        validate, render and dev also take a .optheme package in place of a theme folder.
        A package is checked as a package first (decision 0005), then exactly as packaged.

        Problems are printed one per line as "path: code: message";
        warnings as "path: code: warning: message".
        Exit codes: 0 no errors (warnings allowed), 1 errors, 2 usage error.
        """;

    private static readonly HashSet<string> NoOptions = [];
    private static readonly HashSet<string> ValidateOptions = ["--data"];
    private static readonly HashSet<string> RenderOptions = ["--layout", "--site", "--data", "--key", "--url", "--out"];
    private static readonly HashSet<string> DevOptions = ["--port", "--site", "--data"];
    private static readonly HashSet<string> PackageOptions = ["--out"];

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
                "validate" => Validate(CliArguments.Parse(args, ValidateOptions), stdout, stderr),
                "render" => await RenderAsync(CliArguments.Parse(args, RenderOptions), stdout, stderr),
                "package" => Package(CliArguments.Parse(args, PackageOptions), stdout, stderr),
                "dev" => await DevAsync(CliArguments.Parse(args, DevOptions), stdout),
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
        var dataFile = args.Option("--data") is { } given ? RequireFile(given, "--data") : null;
        var check = Check(themeDirectory);
        var problems = check.Problems.Concat(SampleDataProblems(check, dataFile ?? DataLoader.DefaultFile(themeDirectory), given: dataFile is not null, stderr)).ToList();

        WriteProblems(stdout, problems);
        var errors = problems.Count(p => p.IsError);
        var warnings = problems.Count(p => !p.IsError);
        stderr.WriteLine(errors + warnings == 0
            ? $"{themeDirectory}: no problems"
            : $"{themeDirectory}: {Count(errors, "error")}, {Count(warnings, "warning")}");
        return errors == 0 ? ExitOk : ExitProblems;

        static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
    }

    /// <summary>
    /// Renders one layout. HTML goes to standard output (or <c>--out</c>), problems to standard error.
    /// Site problems are reported but the page still renders with the theme's fallbacks (exit 1).
    /// Theme warnings are reported and change nothing.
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

        WriteProblems(stderr, check.Warnings);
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

        var resolution = SiteResolver.Resolve(check.Theme!, site, sitePath, renderer.SectionIds);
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
            siteProblems.AddRange(DataChecker.Check(check.Theme!, data, Path.GetFileName(dataFile)));
        }

        RenderResult result;
        try
        {
            result = await renderer.RenderAsync(layout, resolution.Site with { Url = args.Option("--url") }, data, args.Option("--key"));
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

        return siteProblems.Any(p => p.IsError) ? ExitProblems : ExitOk;
    }

    /// <summary>
    /// Validates the theme as <c>validate</c> does, then writes its package (decision 0005). Problems go to standard
    /// error; with any error nothing is written. Standard output gets the package's path, size and SHA-256, one per line.
    /// </summary>
    private static int Package(CliArguments args, TextWriter stdout, TextWriter stderr)
    {
        var themeDirectory = args.SinglePositional("a theme folder");
        var folder = args.Option("--out") ?? ".";
        if (File.Exists(folder))
        {
            throw new UsageException($"--out: '{folder}' is a file, not a folder");
        }

        if (!Directory.Exists(themeDirectory))
        {
            throw new UsageException(File.Exists(themeDirectory)
                ? $"'{themeDirectory}' is a file; package takes a theme folder"
                : $"theme folder not found: {themeDirectory}");
        }

        var check = Check(themeDirectory);
        var read = ThemeFiles.FromFolder(themeDirectory);
        var problems = ThemePackage.Refusals(check.Problems.Concat(read.Problems)).ToList();
        problems.AddRange(SampleDataProblems(check, DataLoader.DefaultFile(themeDirectory), given: false, stderr));
        if (!problems.Any(p => p.IsError))
        {
            problems.AddRange(ThemePackage.CheckLimits(read.Files));
        }

        WriteProblems(stderr, problems);
        if (problems.Any(p => p.IsError))
        {
            stderr.WriteLine($"{themeDirectory}: {problems.Count(p => p.IsError)} error(s); no package written");
            return ExitProblems;
        }

        var manifest = check.Theme!.Manifest;
        var bytes = ThemePackage.Create(manifest, read.Files, ThemeKitVersion);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, ThemePackage.FileName(manifest));
        File.WriteAllBytes(path, bytes);

        stdout.WriteLine(path);
        stdout.WriteLine($"size: {bytes.Length} bytes");
        stdout.WriteLine($"sha256: {Convert.ToHexStringLower(SHA256.HashData(bytes))}");
        return ExitOk;
    }

    /// <summary>
    /// Sample data checked against the theme's data schemas (decision 0006): warnings only. A file given with
    /// <c>--data</c> that can't be read is an error, as in <c>render</c>; the theme folder's own file that can't be read is
    /// left unchecked, with a note, because it isn't part of the theme.
    /// </summary>
    private static IReadOnlyList<Problem> SampleDataProblems(ThemeCheckResult check, string? dataFile, bool given, TextWriter stderr)
    {
        if (dataFile is null || check.Theme is not { } theme)
        {
            return [];
        }

        var loaded = DataLoader.Load(dataFile);
        if (loaded.Data is { } data)
        {
            return DataChecker.Check(theme, data, Path.GetFileName(dataFile));
        }

        if (given)
        {
            return loaded.Problems;
        }

        stderr.WriteLine($"{dataFile}: not checked against the data schemas: {loaded.Problems[0].Message}");
        return [];
    }

    /// <summary>This tool's version, without the source revision: written into packages as <c>themeKit</c>.</summary>
    private static string ThemeKitVersion =>
        typeof(CliApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>Serves the theme until Ctrl+C. Problems are shown in the browser, so the command itself only fails on usage.</summary>
    private static async Task<int> DevAsync(CliArguments args, TextWriter stdout)
    {
        var themeDirectory = args.SinglePositional("a theme folder");
        RequireTheme(themeDirectory);

        var port = DevServer.DefaultPort;
        if (args.Option("--port") is { } portText && (!int.TryParse(portText, out port) || port is < 1 or > 65535))
        {
            throw new UsageException($"--port must be a number from 1 to 65535, got '{portText}'");
        }

        var site = args.Option("--site") is { } siteFile ? Path.GetFullPath(RequireFile(siteFile, "--site")) : null;
        var data = args.Option("--data") is { } dataFile ? Path.GetFullPath(RequireFile(dataFile, "--data")) : null;

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };

        return await DevServer.RunAsync(new DevSite(themeDirectory, site, data, $"http://localhost:{port}"), port, stdout, stop.Token);
    }

    /// <summary>Checks a theme folder or a <c>.optheme</c> package; a path that is neither is a usage error.</summary>
    private static ThemeCheckResult Check(string theme)
    {
        RequireTheme(theme);
        return ThemeCheck.Run(theme);
    }

    private static void RequireTheme(string theme)
    {
        if (Directory.Exists(theme) || (ThemePackage.IsPackagePath(theme) && File.Exists(theme)))
        {
            return;
        }

        throw new UsageException(File.Exists(theme)
            ? $"'{theme}' is a file; give a theme folder or a {ThemePackage.Extension} package"
            : ThemePackage.IsPackagePath(theme) ? $"theme package not found: {theme}" : $"theme folder not found: {theme}");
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
