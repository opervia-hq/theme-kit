using System.Diagnostics;
using System.Net;

namespace Opervia.ThemeKit.Cli;

/// <summary>
/// <c>opervia-theme dev</c>: serves a <see cref="DevSite"/> on <c>http://localhost:&lt;port&gt;/</c> with
/// <see cref="HttpListener"/> (AGENTS.md §3: no ASP.NET). Localhost only; requests are handled one at a time.
/// </summary>
internal static class DevServer
{
    public const int DefaultPort = 5555;

    public static async Task<int> RunAsync(DevSite site, int port, TextWriter log, CancellationToken stop)
    {
        var prefix = $"http://localhost:{port}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        try
        {
            listener.Start();
        }
        catch (HttpListenerException ex)
        {
            throw new UsageException($"could not listen on {prefix}: {ex.Message}");
        }

        using var registration = stop.Register(listener.Stop);
        log.WriteLine($"Serving at {prefix} (Ctrl+C to stop). The theme is re-read on every request.");
        log.Flush();

        while (!stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                break;
            }

            await HandleAsync(site, context, log);
        }

        return CliApp.ExitOk;
    }

    private static async Task HandleAsync(DevSite site, HttpListenerContext context, TextWriter log)
    {
        var watch = Stopwatch.StartNew();
        var request = context.Request;
        var path = request.Url?.AbsolutePath ?? "/";
        DevResponse response;
        try
        {
            response = await site.HandleAsync(request.HttpMethod, path);
        }
        catch (Exception ex)
        {
            response = new DevResponse(500, "text/plain; charset=utf-8", System.Text.Encoding.UTF8.GetBytes($"The dev server failed: {ex.Message}"));
        }

        try
        {
            var http = context.Response;
            http.StatusCode = response.Status;
            http.ContentType = response.ContentType;
            http.Headers["Cache-Control"] = "no-store";
            http.Headers["X-Content-Type-Options"] = "nosniff";
            if (response.Status == 405)
            {
                http.Headers["Allow"] = "GET, HEAD";
            }

            http.ContentLength64 = response.Body.Length;
            if (request.HttpMethod != "HEAD")
            {
                await http.OutputStream.WriteAsync(response.Body);
            }

            http.Close();
        }
        catch (HttpListenerException)
        {
            // The browser went away; nothing to do.
        }

        log.WriteLine($"{request.HttpMethod} {path} {response.Status} {DevSite.Reason(response.Status)} {watch.ElapsedMilliseconds} ms");
        log.Flush();
    }
}
