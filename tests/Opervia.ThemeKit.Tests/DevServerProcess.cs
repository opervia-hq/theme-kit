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

    public async Task<(HttpStatusCode Status, string Body, HttpResponseMessage Response)> GetAsync(string path)
    {
        var response = await Client.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(), response);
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
