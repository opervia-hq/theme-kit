using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Tests.Mcp;

/// <summary>
/// Runs <c>opervia-theme-mcp</c> as a process and speaks MCP to it over stdio: newline-delimited JSON-RPC 2.0.
/// A minimal client written against the protocol, not the SDK, so the tests check what any MCP client sees.
/// </summary>
internal sealed class McpServerProcess : IAsyncDisposable
{
    /// <summary>The revision the tests negotiate: the newest one with the initialize handshake (docs/decisions/0002).</summary>
    public const string ProtocolVersion = "2025-11-25";

    public static readonly string McpPath = typeof(McpServerProcess).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "McpPath").Value!;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly Process process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonObject>> pending = new();
    private readonly List<string> stdout = [];
    private readonly List<string> stderr = [];
    private long nextId;

    private McpServerProcess(Process process)
    {
        this.process = process;
    }

    /// <summary>Standard output lines that are not JSON-RPC messages. Must stay empty: stdout belongs to the protocol.</summary>
    public List<string> StrayOutput { get; } = [];

    public string Stderr
    {
        get { lock (stderr) return string.Join('\n', stderr); }
    }

    /// <summary>Starts the server for <paramref name="themeFolder"/> and completes the initialize handshake.</summary>
    public static async Task<McpServerProcess> StartAsync(string themeFolder)
    {
        var server = new McpServerProcess(Start(themeFolder));
        server.process.OutputDataReceived += (_, e) => server.OnLine(e.Data);
        server.process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) lock (server.stderr) server.stderr.Add(e.Data);
        };
        server.process.BeginOutputReadLine();
        server.process.BeginErrorReadLine();

        server.InitializeResult = await server.RequestAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = ProtocolVersion,
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "opervia-tests", ["version"] = "1.0.0" },
        });
        await server.NotifyAsync("notifications/initialized");
        return server;
    }

    /// <summary>Runs the server to completion with <paramref name="args"/>, for startup errors.</summary>
    public static async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(params string[] args)
    {
        var start = StartInfo(args);
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(Timeout);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, await output, await error);
    }

    public JsonObject InitializeResult { get; private set; } = [];

    /// <summary>Sends a request and returns its <c>result</c>. A JSON-RPC error fails the test.</summary>
    public async Task<JsonObject> RequestAsync(string method, JsonObject? parameters = null)
    {
        var response = await SendAsync(method, parameters);
        Assert.That(response["error"], Is.Null, $"{method} returned a JSON-RPC error: {response["error"]?.ToJsonString()}");
        return response["result"]!.AsObject();
    }

    /// <summary>Calls a tool and returns the <c>CallToolResult</c> (which may have <c>isError</c>).</summary>
    public Task<JsonObject> CallToolAsync(string name, JsonObject? arguments = null) =>
        RequestAsync("tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments ?? [] });

    /// <summary>Sends a request and returns the whole response message.</summary>
    public async Task<JsonObject> SendAsync(string method, JsonObject? parameters = null)
    {
        var id = Interlocked.Increment(ref nextId);
        var answer = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = answer;
        await WriteAsync(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters ?? [] });

        var done = await Task.WhenAny(answer.Task, process.WaitForExitAsync(), Task.Delay(Timeout));
        if (done != answer.Task)
        {
            Assert.Fail($"no response to {method} (server {(process.HasExited ? $"exited with {process.ExitCode}" : "timed out")}).\nstderr:\n{Stderr}");
        }

        return await answer.Task;
    }

    public Task NotifyAsync(string method) =>
        WriteAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method });

    public async ValueTask DisposeAsync()
    {
        if (!process.HasExited)
        {
            process.StandardInput.Close(); // End of input: the server stops.
            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await process.WaitForExitAsync(grace.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }

        process.Dispose();
    }

    private async Task WriteAsync(JsonObject message)
    {
        await process.StandardInput.WriteAsync(message.ToJsonString() + "\n");
        await process.StandardInput.FlushAsync();
    }

    private void OnLine(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (stdout) stdout.Add(line);
        JsonObject? message = null;
        try
        {
            message = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
        }

        if (message is null || message["jsonrpc"]?.GetValue<string>() != "2.0")
        {
            lock (StrayOutput) StrayOutput.Add(line);
            return;
        }

        if (message["id"] is JsonValue id && id.TryGetValue<long>(out var key) && pending.TryRemove(key, out var answer))
        {
            answer.TrySetResult(message);
        }
    }

    private static Process Start(string themeFolder) => Process.Start(StartInfo(themeFolder))!;

    private static ProcessStartInfo StartInfo(params string[] args)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
        };
        start.ArgumentList.Add(McpPath);
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        return start;
    }
}
