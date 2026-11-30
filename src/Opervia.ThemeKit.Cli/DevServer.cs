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
        var path = RequestPath(request);
        DevResponse response;
        try
        {
            // Localhost only (AGENTS.md §8, slice 7): the prefix filters by Host header, this filters by connection.
            response = request.RemoteEndPoint is { } remote && IPAddress.IsLoopback(remote.Address)
                ? await site.HandleAsync(request.HttpMethod, path)
                : DevResponse.Page(403, "<!doctype html><title>Forbidden</title><p>The dev server only answers requests from this machine.</p>");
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
        foreach (var warning in response.Warnings ?? [])
        {
            log.WriteLine($"  {warning}");
        }

        log.Flush();
    }

    /// <summary>
    /// The path exactly as the client sent it, still percent-encoded and without the query. <see cref="Uri"/> would
    /// already have collapsed <c>%2e%2e</c> segments; <see cref="DevSite"/> does all decoding and checking itself.
    /// </summary>
    private static string RequestPath(HttpListenerRequest request)
    {
        var raw = request.RawUrl ?? "/";
        if (!raw.StartsWith('/'))
        {
            // Absolute-form target, e.g. "GET http://localhost:5555/x": keep the path as sent, without Uri's clean-up.
            var scheme = raw.IndexOf("://", StringComparison.Ordinal);
            var pathStart = scheme < 0 ? -1 : raw.IndexOf('/', scheme + 3);
            raw = pathStart < 0 ? "/" : raw[pathStart..];
        }

        var query = raw.IndexOfAny(['?', '#']);
        return query >= 0 ? raw[..query] : raw;
    }
}
