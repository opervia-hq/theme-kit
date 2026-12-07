using System.Net;
using System.Net.Sockets;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>opervia-theme dev</c> (slice 7): routes, reload on every request, error pages and asset safety, over real HTTP.</summary>
[NonParallelizable]
public class DevServerTests
{
    private TempTheme folder = null!;
    private string theme = null!;

    [SetUp]
    public async Task CreateTheme()
    {
        folder = new TempTheme();
        theme = Path.Combine(folder.Root, "theme");
        var init = await CliRunner.RunAsync("init", theme);
        Assert.That(init.ExitCode, Is.EqualTo(0), init.Stderr);
    }

    [TearDown]
    public void DeleteTheme() => folder.Dispose();

    private void Edit(string path, string content) => File.WriteAllText(Path.Combine(theme, path), content);

    // Routes

    [Test]
    public async Task Root_renders_home_with_the_theme_folders_site_and_data()
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var (status, body, response) = await server.GetAsync("/");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType!.ToString(), Is.EqualTo("text/html; charset=utf-8"));
        Assert.That(response.Headers.CacheControl!.NoStore, Is.True);
        Assert.That(body, Does.Contain("<h1>Spring sale</h1>").And.Contain("2024 Example SUV"));
    }

    [Test]
    public async Task Layout_and_record_routes_render()
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var record = await server.GetAsync("/vehicle/2023-example-sedan");
        var named = await server.GetAsync("/home");

        Assert.That(record.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(record.Body, Does.Contain("<h1>2023 Example Sedan</h1>"));
        Assert.That(named.Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("/nope", "no layout \"nope\"", TestName = "Not_found(unknown layout)")]
    [TestCase("/vehicle", "shows one record", TestName = "Not_found(record layout without key)")]
    [TestCase("/vehicle/no-such-car", "No \"inventory\" record has slug \"no-such-car\"", TestName = "Not_found(unknown record)")]
    [TestCase("/home/extra", "not a record layout", TestName = "Not_found(list layout with key)")]
    [TestCase("/a/b/c", "No page at /a/b/c", TestName = "Not_found(too deep)")]
    public async Task Not_found(string path, string message)
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var (status, body, _) = await server.GetAsync(path);

        Assert.That(status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(WebUtility.HtmlDecode(body), Does.Contain(message));
    }

    [Test]
    public async Task Not_found_page_lists_the_layouts()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        var (_, body, _) = await server.GetAsync("/nope");
        Assert.That(WebUtility.HtmlDecode(body), Does.Contain("Layouts: /, /vehicle/<slug>"));
    }

    [Test]
    public async Task Site_url_is_the_dev_servers_own_origin()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        Edit("layouts/home.liquid", "[{{ site.url }}][{{ '/vehicle/x' | absolute_url }}]");

        var (status, body, _) = await server.GetAsync("/");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body, Is.EqualTo($"[http://localhost:{server.Port}][http://localhost:{server.Port}/vehicle/x]"));
    }

    [Test]
    public async Task Post_is_not_allowed()
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var response = await server.Client.PostAsync("/", new StringContent("x"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        Assert.That(response.Content.Headers.Allow, Is.EquivalentTo(new[] { "GET", "HEAD" }));
    }

    [Test]
    public async Task Head_returns_headers_without_a_body()
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var response = await server.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentLength, Is.GreaterThan(0));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
    }

    // Reload on every request (done when: editing a template and refreshing shows the change)

    [Test]
    public async Task Editing_a_template_and_refreshing_shows_the_change()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        var before = await server.GetAsync("/");

        Edit("components/hero/hero.liquid", "<section><h1>Edited: {{ fields.headline }}</h1></section>");
        var after = await server.GetAsync("/");

        Assert.That(before.Body, Does.Contain("<h1>Spring sale</h1>"));
        Assert.That(after.Body, Does.Contain("<h1>Edited: Spring sale</h1>"));
    }

    [Test]
    public async Task Editing_site_and_data_and_refreshing_shows_the_change()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        await server.GetAsync("/");

        Edit("site.json", """{ "brand": { "logo": { "url": "/assets/logo.svg", "alt": "Example Motors" } }, "sections": { "hero": { "fields": { "headline": "Summer sale" } } } }""");
        Edit("data.json", """{ "inventory": [ { "slug": "x", "year": 2025, "make": "Example", "model": "Wagon", "price": 1, "mileage": 2 } ] }""");
        var (_, body, _) = await server.GetAsync("/");

        Assert.That(body, Does.Contain("Summer sale").And.Contain("2025 Example Wagon").And.Not.Contain("2024 Example SUV"));
    }

    [Test]
    public async Task A_broken_template_shows_a_problem_page_until_it_is_fixed()
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        Edit("snippets/header.liquid", "<header>\n{% if %}</header>");
        var broken = await server.GetAsync("/");
        Edit("snippets/header.liquid", "<header>fixed</header>");
        var fixedPage = await server.GetAsync("/");

        Assert.That(broken.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(broken.Body, Does.Contain("<h1>1 problem</h1>").And.Contain("<code>snippets/header.liquid:2</code>").And.Contain("<code>template.parse_error</code>"));
        Assert.That(fixedPage.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(fixedPage.Body, Does.Contain("<header>fixed</header>"));
    }

    [Test]
    public async Task Warnings_render_the_page_and_are_printed_to_the_console()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        Edit("snippets/header.liquid", "<header><a href=\"{{ brand.tagline }}\">home</a></header>");

        var (status, body, _) = await server.GetAsync("/");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body, Does.Contain("<header><a href=\"Cars for everyone\">home</a></header>"));
        Assert.That(await server.WaitForOutputAsync($"snippets/header.liquid:1: {ProblemCodes.TemplateUnsafeUrl}: warning:"), Is.True, server.Output);
    }

    [Test]
    public async Task Site_values_keyed_by_a_section_id_are_used()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        Edit("layouts/home.liquid", "{% section 'hero' %}|{% section 'hero', id: 'home-top' %}");
        Edit("site.json", """
            { "brand": { "logo": { "url": "/assets/logo.svg", "alt": "Example Motors" } },
              "sections": { "home-top": { "fields": { "headline": "Top of home" } } } }
            """);

        var (status, body, _) = await server.GetAsync("/");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        Assert.That(body, Does.Contain("<h1>Top of home</h1>").And.Not.Contain("<h1>Spring sale</h1>"));
    }

    [Test]
    public async Task Site_warnings_render_the_page_and_are_printed_to_the_console()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        Edit("components/hero/hero.schema.json", """
            { "name": "hero", "variants": ["split"],
              "fields": { "nav": { "type": "list", "maxItems": 2, "item": { "label": { "type": "text" } } } } }
            """);
        Edit("components/hero/hero.liquid", "<nav>{% for item in fields.nav %}[{{ item.label }}]{% endfor %}</nav>");
        Edit("site.json", """
            { "brand": { "logo": { "url": "/assets/logo.svg", "alt": "Example Motors" } },
              "sections": { "hero": { "fields": { "nav": [ { "label": "A" }, { "label": "B" }, { "label": "C" } ] } } } }
            """);

        var (status, body, _) = await server.GetAsync("/");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body, Does.Contain("<nav>[A][B]</nav>"));
        Assert.That(await server.WaitForOutputAsync($"site.json: {ProblemCodes.SiteListTooLong}: warning:"), Is.True, server.Output);
    }

    [Test]
    public async Task A_render_failure_shows_a_problem_page()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        Edit("layouts/home.liquid", "{% for i in (1..1000) %}{% for j in (1..1000) %}{% endfor %}{% endfor %}");

        var (status, body, _) = await server.GetAsync("/");

        Assert.That(status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(body, Does.Contain($"<code>{ProblemCodes.RenderMaxStepsExceeded}</code>"));
    }

    [Test]
    public async Task A_liquid_error_shows_a_problem_page_and_the_server_keeps_running()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        Edit("data.json", """{ "inventory": [ { "slug": "x", "year": 2025, "make": "Example", "model": "Wagon", "price": "15990", "mileage": 2 } ] }""");
        Edit("snippets/vehicle-card.liquid", "{% if record.price > 0 %}<p>{{ record.model }}</p>{% endif %}");

        var broken = await server.GetAsync("/");
        Edit("snippets/vehicle-card.liquid", "<p>{{ record.model }}</p>");
        var fixedPage = await server.GetAsync("/");

        Assert.That(broken.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(broken.Body, Does.Contain("<code>layouts/home.liquid</code>").And.Contain($"<code>{ProblemCodes.RenderError}</code>").And.Contain("comparison of String with Integer failed"));
        Assert.That(fixedPage.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(fixedPage.Body, Does.Contain("<p>Wagon</p>"));
    }

    [Test]
    public async Task Problem_page_encodes_every_value()
    {
        await using var server = await DevServerProcess.StartAsync(theme);
        Edit("site.json", """{ "tokens": { "color.primary": "<script>alert(1)<\/script>" } }""");

        var (status, body, _) = await server.GetAsync("/");

        Assert.That(status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(body, Does.Contain($"<code>{ProblemCodes.SiteInvalidTokenValue}</code>").And.Contain("&lt;script&gt;"));
        Assert.That(body, Does.Not.Contain("<script"));
    }

    // Options

    [Test]
    public async Task Site_and_data_options_override_the_theme_folders_files()
    {
        var site = Path.Combine(folder.Root, "other-site.json");
        var data = Path.Combine(folder.Root, "other-data.json");
        File.WriteAllText(site, """{ "brand": { "logo": { "url": "/l.svg", "alt": "Example" } }, "sections": { "hero": { "fields": { "headline": "From option" } } } }""");
        File.WriteAllText(data, """{ "inventory": [] }""");
        await using var server = await DevServerProcess.StartAsync(theme, "--site", site, "--data", data);

        var (_, body, _) = await server.GetAsync("/");

        Assert.That(body, Does.Contain("From option").And.Not.Contain("<article"));
    }

    [TestCase(new[] { "--port", "0" }, "--port must be a number", TestName = "Usage_errors_exit_2_before_listening(port 0)")]
    [TestCase(new[] { "--port", "web" }, "--port must be a number", TestName = "Usage_errors_exit_2_before_listening(port not a number)")]
    [TestCase(new[] { "--site", "missing.json" }, "--site: file not found", TestName = "Usage_errors_exit_2_before_listening(site file)")]
    public async Task Usage_errors_exit_2_before_listening(string[] options, string message)
    {
        var run = await CliRunner.RunAsync(["dev", theme, .. options]);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((2, "")));
        Assert.That(run.StderrLines[0], Does.Contain(message));
    }

    [Test]
    public async Task Missing_theme_folder_exits_2()
    {
        var run = await CliRunner.RunAsync("dev", Path.Combine(folder.Root, "nope"));
        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.StderrLines[0], Does.Contain("theme folder not found"));
    }

    [Test]
    public async Task A_port_in_use_exits_2()
    {
        await using var first = await DevServerProcess.StartAsync(theme);

        var run = await CliRunner.RunAsync("dev", theme, "--port", first.Port.ToString());

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.StderrLines[0], Does.Contain($"could not listen on http://localhost:{first.Port}/"));
    }

    // Assets: only files under assets/ (AGENTS.md §6.4)

    [TestCase("/assets/theme.css", "text/css; charset=utf-8")]
    [TestCase("/assets/logo.svg", "image/svg+xml")]
    public async Task Assets_are_served_with_their_type(string path, string type)
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var (status, _, response) = await server.GetAsync(path);

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType!.ToString(), Is.EqualTo(type));
        Assert.That(response.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
    }

    [Test]
    public async Task Assets_in_subfolders_are_served()
    {
        Directory.CreateDirectory(Path.Combine(theme, "assets", "img"));
        Edit("assets/img/a b.txt", "hello");
        await using var server = await DevServerProcess.StartAsync(theme);

        var (status, body, _) = await server.GetAsync("/assets/img/a%20b.txt");

        Assert.That((status, body), Is.EqualTo((HttpStatusCode.OK, "hello")));
    }

    [TestCase("/assets/..%2Ftheme.json", TestName = "Assets_outside_the_folder_are_not_served(encoded slash)")]
    [TestCase("/assets/..%5Ctheme.json", TestName = "Assets_outside_the_folder_are_not_served(encoded backslash)")]
    [TestCase("/assets/%2E%2E/%2E%2E/theme.json", TestName = "Assets_outside_the_folder_are_not_served(encoded dots)")]
    [TestCase("/assets/img%2F..%2F..%2Fsite.json", TestName = "Assets_outside_the_folder_are_not_served(nested)")]
    [TestCase("/assets/C:%5CWindows%5Cwin.ini", TestName = "Assets_outside_the_folder_are_not_served(drive)")]
    [TestCase("/assets/theme.css%00.png", TestName = "Assets_outside_the_folder_are_not_served(nul)")]
    [TestCase("/assets/img%5C..%5Ctheme.css", TestName = "Assets_outside_the_folder_are_not_served(backslashes even inside the folder)")]
    [TestCase("/assets/", TestName = "Assets_outside_the_folder_are_not_served(folder itself)")]
    [TestCase("/assets/missing.css", TestName = "Assets_outside_the_folder_are_not_served(missing file)")]
    public async Task Assets_outside_the_folder_are_not_served(string path)
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var (status, body, _) = await server.GetAsync(path);

        // 404 from the dev server, or 400 when Windows' HTTP stack rejects the URL first (e.g. %00).
        Assert.That(status, Is.EqualTo(HttpStatusCode.NotFound).Or.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(body, Does.Not.Contain("formatVersion").And.Not.Contain("\"tokens\"").And.Not.Contain("[fonts]"));
    }

    // Raw requests: the path reaches the server exactly as written (HttpClient would collapse ".." first).

    private string ThemeJsonOnDisk => File.ReadAllText(Path.Combine(theme, "theme.json"));

    private static void AssertRefused((int Status, string Body) response, string secret)
    {
        Assert.That(response.Status, Is.EqualTo(404), response.Body);
        Assert.That(response.Body, Does.Not.Contain("\"formatVersion\""));
        Assert.That(response.Body, Does.Not.Contain(secret));
    }

    [TestCase("/assets/../theme.json", TestName = "Raw_asset_paths_outside_assets_are_404(dot dot)")]
    [TestCase("/assets/%2e%2e/theme.json", TestName = "Raw_asset_paths_outside_assets_are_404(encoded dot dot)")]
    [TestCase("/assets/..%2ftheme.json", TestName = "Raw_asset_paths_outside_assets_are_404(dot dot, encoded slash)")]
    [TestCase("/assets/%2e%2e%2ftheme.json", TestName = "Raw_asset_paths_outside_assets_are_404(fully encoded)")]
    [TestCase("/assets/..%5ctheme.json", TestName = "Raw_asset_paths_outside_assets_are_404(dot dot, encoded backslash)")]
    [TestCase("/assets/img/../../theme.json", TestName = "Raw_asset_paths_outside_assets_are_404(two levels)")]
    [TestCase("/assets/./../theme.json", TestName = "Raw_asset_paths_outside_assets_are_404(dot then dot dot)")]
    // A backslash is never a way out, on any OS: a segment containing one is refused, encoded or not.
    [TestCase("/assets/a%5c..%5c..%5ctheme.json", TestName = "Raw_asset_paths_outside_assets_are_404(folder then out, encoded backslash)")]
    [TestCase("/assets/assets%5c..%5c..%5ctheme.json", TestName = "Raw_asset_paths_outside_assets_are_404(assets then out, encoded backslash)")]
    [TestCase("/assets/..\\theme.json", TestName = "Raw_asset_paths_outside_assets_are_404(dot dot, backslash)")]
    [TestCase("/assets/a\\..\\..\\theme.json", TestName = "Raw_asset_paths_outside_assets_are_404(folder then out, backslash)")]
    [TestCase("/assets/assets\\..\\..\\theme.json", TestName = "Raw_asset_paths_outside_assets_are_404(assets then out, backslash)")]
    public async Task Raw_asset_paths_outside_assets_are_404(string target)
    {
        var secret = ThemeJsonOnDisk;
        await using var server = await DevServerProcess.StartAsync(theme);

        AssertRefused(await server.RawGetAsync(target), secret);

        // The dev server's own asset check saw the path exactly as sent, not a version already cleaned up by Uri.
        Assert.That(await server.WaitForOutputAsync($"GET {target} 404 NotFound"), Is.True, server.Output);
    }

    [Test]
    public async Task Raw_absolute_path_to_a_real_file_is_404()
    {
        // The theme's own theme.json, by its absolute path on disk, in every spelling a request can carry.
        var full = Path.GetFullPath(Path.Combine(theme, "theme.json"));
        var forward = full.Replace('\\', '/');
        var secret = ThemeJsonOnDisk;
        await using var server = await DevServerProcess.StartAsync(theme);

        foreach (var target in new[]
        {
            "/assets/" + Uri.EscapeDataString(full),                    // C%3A%5CUsers%5C... or %2Ftmp%2F...
            "/assets/" + forward.TrimStart('/'),                        // C:/Users/... or tmp/...
            "/assets//" + forward.TrimStart('/'),                       // double slash before an absolute path
            "/assets/" + Uri.EscapeDataString(forward),                 // encoded forward slashes
        })
        {
            AssertRefused(await server.RawGetAsync(target), secret);
        }
    }

    [Test]
    public async Task Raw_absolute_form_request_target_is_checked_the_same_way()
    {
        var secret = ThemeJsonOnDisk;
        await using var server = await DevServerProcess.StartAsync(theme);

        AssertRefused(await server.RawGetAsync($"http://localhost:{server.Port}/assets/%2e%2e/theme.json"), secret);
    }

    [Test]
    public async Task Raw_asset_inside_the_folder_is_still_served()
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        var (status, body) = await server.RawGetAsync("/assets/theme.css");

        Assert.That(status, Is.EqualTo(200));
        Assert.That(body, Does.Contain("var(--color-primary)"));
    }

    [Test]
    public async Task Requests_from_another_machine_are_refused()
    {
        // Connect through this machine's own network address: the connection is then not loopback,
        // exactly as a request from another machine would be. The Host header still says localhost.
        var address = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
        if (address is null)
        {
            Assert.Ignore("This machine has no network address other than loopback.");
        }

        await using var server = await DevServerProcess.StartAsync(theme);
        (int Status, string Body)? response = null;
        try
        {
            response = await server.RawGetAsync("/", address);
        }
        catch (SocketException)
        {
            // Not listening on that address at all: also localhost only.
        }

        if (response is { } r)
        {
            // Windows' HTTP stack accepts this connection because the Host header says localhost; the dev server must refuse it.
            Assert.That(r.Status, Is.EqualTo(403), "a non-loopback connection must not be served");
            Assert.That(r.Body, Does.Contain("only answers requests from this machine").And.Not.Contain("Spring sale"));
        }
    }

    [Test]
    public async Task Linked_assets_are_not_served()
    {
        var target = Path.Combine(folder.Root, "secret.txt");
        File.WriteAllText(target, "SECRET");
        try
        {
            File.CreateSymbolicLink(Path.Combine(theme, "assets", "link.txt"), target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Ignore($"This machine can't create symbolic links: {ex.Message}");
        }

        await using var server = await DevServerProcess.StartAsync(theme);
        var (status, body, _) = await server.GetAsync("/assets/link.txt");

        Assert.That(status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(body, Does.Not.Contain("SECRET"));
    }

    [Test]
    public async Task Assets_reached_through_a_linked_folder_are_not_served()
    {
        var outside = Path.Combine(folder.Root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "SECRET");
        var link = Path.Combine(theme, "assets", "linked");

        if (OperatingSystem.IsWindows())
        {
            // A junction needs no special rights on Windows, unlike a symbolic link.
            var mklink = await CliProcess("cmd", "/c", "mklink", "/J", link, outside);
            Assert.That(mklink, Is.EqualTo(0), "creating the junction");
        }
        else
        {
            Directory.CreateSymbolicLink(link, outside);
        }

        try
        {
            Assert.That(new DirectoryInfo(link).LinkTarget, Is.Not.Null, "the test needs a real link");
            await using var server = await DevServerProcess.StartAsync(theme);
            var (status, body, _) = await server.GetAsync("/assets/linked/secret.txt");

            Assert.That(status, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(body, Does.Not.Contain("SECRET"));
        }
        finally
        {
            Directory.Delete(link); // Removes the link only, not the folder it points to.
        }
    }

    private static async Task<int> CliProcess(string file, params string[] args)
    {
        var start = new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(start)!;
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    [Test]
    public async Task Requests_for_another_host_name_are_refused()
    {
        await using var server = await DevServerProcess.StartAsync(theme);

        using var other = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{server.Port}/");
        request.Headers.Host = "example.com";
        HttpStatusCode? status = null;
        try
        {
            status = (await other.SendAsync(request)).StatusCode;
        }
        catch (HttpRequestException ex) when (ex.InnerException is SocketException)
        {
            // Not reachable at all is also fine.
        }

        Assert.That(status, Is.Not.EqualTo(HttpStatusCode.OK), "a request for another host name must not be served");
    }
}
