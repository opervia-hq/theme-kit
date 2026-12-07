using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;

namespace Opervia.ThemeKit.Tests;

/// <summary>Runs <c>opervia-theme dev</c> as a process on a free port, and stops it on dispose.</summary>
internal sealed class DevServerProcess : IAsyncDisposable
{
    private static readonly string CliPath = typeof(DevServerProcess).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "CliPath").Value!;

    private readonly Process process;
    private readonly List<string> output = [];

    private DevServerProcess(Process process, int port)
    {
        this.process = process;
        Port = port;
        Client = new HttpClient { BaseAddress = new Uri($"http://localhost:{port}/"), Timeout = TimeSpan.FromSeconds(30) };
    }

    public int Port { get; }

    public HttpClient Client { get; }

    public static async Task<DevServerProcess> StartAsync(string themeDirectory, params string[] options)
    {
        var port = FreePort();
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in new[] { CliPath, "dev", themeDirectory, "--port", port.ToString() }.Concat(options))
        {
            start.ArgumentList.Add(arg);
        }

        var server = new DevServerProcess(Process.Start(start)!, port);
        var ready = new TaskCompletionSource();
        server.process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (server.output) server.output.Add(e.Data);
            if (e.Data.StartsWith("Serving at ", StringComparison.Ordinal)) ready.TrySetResult();
        };
        server.process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) lock (server.output) server.output.Add("stderr: " + e.Data);
        };
        server.process.BeginOutputReadLine();
        server.process.BeginErrorReadLine();

        var started = await Task.WhenAny(ready.Task, server.process.WaitForExitAsync(), Task.Delay(TimeSpan.FromSeconds(30)));
        if (started != ready.Task)
        {
            await server.DisposeAsync();
            Assert.Fail($"the dev server did not start:\n{server.Output}");
        }

        return server;
    }

    public string Output
    {
        get { lock (output) return string.Join('\n', output); }
    }

    /// <summary>
    /// Waits until the server has printed a line containing <paramref name="text"/>. The server logs a request
    /// after sending its response, so the line can arrive a moment after the client has the response.
    /// </summary>
    public async Task<bool> WaitForOutputAsync(string text, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            if (Output.Contains(text, StringComparison.Ordinal))
            {
                return true;
            }

            await Task.Delay(20);
        }

        return Output.Contains(text, StringComparison.Ordinal);
    }

    public async Task<(HttpStatusCode Status, string Body, HttpResponseMessage Response)> GetAsync(string path)
    {
        var response = await Client.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(), response);
    }

    /// <summary>
    /// Sends <c>GET &lt;target&gt;</c> exactly as given, over a plain socket. <see cref="HttpClient"/> would collapse
    /// <c>..</c> before sending, so path-traversal tests must not use it.
    /// </summary>
    /// <param name="address">Where to connect; by default <c>localhost</c>, by name, because the listener binds to
    /// whatever <c>localhost</c> resolves to first (<c>::1</c> on some Linux hosts, <c>127.0.0.1</c> elsewhere).</param>
    public async Task<(int Status, string Body)> RawGetAsync(string target, IPAddress? address = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var tcp = address is null ? new TcpClient() : new TcpClient(address.AddressFamily);
        if (address is null)
            await tcp.ConnectAsync("localhost", Port, timeout.Token);
        else
            await tcp.ConnectAsync(address, Port, timeout.Token);
        await using var stream = tcp.GetStream();

        var request = $"GET {target} HTTP/1.1\r\nHost: localhost:{Port}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(request), timeout.Token);

        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        var response = await reader.ReadToEndAsync(timeout.Token);
        var statusLine = response.Split("\r\n", 2)[0];                 // e.g. "HTTP/1.1 404 Not Found"
        var bodyStart = response.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        return (int.Parse(statusLine.Split(' ')[1]), bodyStart < 0 ? "" : response[(bodyStart + 4)..]);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }

        process.Dispose();
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
