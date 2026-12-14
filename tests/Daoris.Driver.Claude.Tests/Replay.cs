using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Claude.Tests;

sealed class Replay(Recording recording) : IMachine
{
    readonly Dictionary<string, string> ids = [];
    readonly TaskCompletionSource launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    ExceptionDispatchInfo? failure;
    ITree? tree;
    bool released;

    public Task Launched => launched.Task;
    public Action<ExceptionDispatchInfo>? Failed { get; set; }
    public List<StartSpec> Starts { get; } = [];
    public List<ActId> Effects { get; } = [];
    public string[] Offered { get; private set; } = [];
    public string? Refusal { get; private set; }
    public string? Transcript { get; init; }
    public bool InputClosed { get; init; }
    public bool Stubborn { get; init; }
    public List<string> Stops { get; } = [];
    public string Session => ids["$session"];

    public void Verify() => failure?.Throw();

    public bool Live()
    {
        Verify();
        return tree != null && (!released || !tree.Exited.IsCompleted);
    }

    public Task<CallResult<FileEntry>> StatAsync(string path, CancellationToken ct) =>
        Task.FromResult(new CallResult<FileEntry>(null, Value: path == Transcript ? new(false, 10, default) : null));

    public Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(CancellationToken ct) =>
        Task.FromResult(new CallResult<IReadOnlyDictionary<string, string>>(null, Value: new Dictionary<string, string>
        {
            ["PATH"] = "required", ["SHELL"] = "original", ["CLAUDE_AUTO_BACKGROUND_TASKS"] = "1"
        }));

    public async Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder,
        IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        var start = new StartSpec(program, args, env, FilePath.Parse(folder));
        Starts.Add(start);
        var files = new MemoryFiles();
        await files.CreateFolderAsync(start.WorkingFolder);
        var processes = new FakeProcesses(files);
        processes.Register("claude", Play);
        var index = Array.FindIndex(args.ToArray(), a => a is "--session-id" or "--resume");
        ids.Add("$session", Guid.ParseExact(args[index + 1], "D").ToString());
        tree = Assert.IsType<StartResult.Started>(processes.Start(start)).Tree;
        if (InputClosed) tree.Input.Dispose();
        var streams = new ProgramStreams(tree.Input, tree.Output, tree.Error, () =>
        {
            released = true;
            _ = tree.DisposeAsync();
        });
        return new(null, Value: new("tree", tree.Id) { Streams = streams });
    }

    public async Task<int> EndedAsync(string name, CancellationToken ct)
    {
        Assert.Equal("tree", name);
        return (await tree!.Exited.WaitAsync(ct)).Code;
    }

    public Task<CallResult> StopAsync(string name, CancellationToken ct)
    {
        Stops.Add("stop " + name);
        tree!.RequestStop();
        return Task.FromResult(new CallResult(null));
    }

    public Task<CallResult> KillAsync(string name, CancellationToken ct)
    {
        Stops.Add("kill " + name);
        tree!.Kill();
        return Task.FromResult(new CallResult(null));
    }

    async Task<int> Play(ProgramIo io, CancellationToken killed)
    {
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(killed, Patience.Token);
        var ct = guard.Token;
        try
        {
            io.TakeStopSignal(() => { });
            using var input = new StreamReader(io.Input, new UTF8Encoding(false, true), false, leaveOpen: true);
            foreach (var line in recording.Lines)
            {
                switch (line.Side)
                {
                    case Side.In:
                        Check(line, await input.ReadLineAsync(ct));
                        launched.TrySetResult();
                        break;
                    case Side.Out or Side.Error:
                        var stream = line.Side == Side.Out ? io.Output : io.Error;
                        await stream.WriteAsync(Encoding.UTF8.GetBytes(Expand(line.Wire) + "\n"), ct);
                        break;
                    case Side.Effect: Effects.Add(new(1, 1, line.Wire)); break;
                    case Side.Exit:
                        using (var probe = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            var extra = input.ReadLineAsync(probe.Token);
                            if (!extra.IsCompleted) probe.Cancel();
                            try { Assert.Null(await extra); }
                            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                        }
                        return int.Parse(line.Wire);
                }
            }
            Assert.Null(await input.ReadLineAsync(ct));
            if (Stubborn) await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        catch (OperationCanceledException) when (killed.IsCancellationRequested) { return 9; }
        catch (Exception e)
        {
            failure = ExceptionDispatchInfo.Capture(e);
            Failed?.Invoke(failure);
            launched.TrySetException(e);
            return 1;
        }
    }

    string Expand(string wire) => Regex.Replace(wire, @"\$[\w-]+", match => ids.GetValueOrDefault(match.Value, match.Value));

    void Check(Line line, string? actual)
    {
        JsonElement frame;
        try
        {
            Assert.NotNull(actual);
            frame = JsonElement.Parse(actual);
            if (frame.GetProperty("type").GetString()! is "user" or "control_request")
            {
                var key = frame.GetProperty("type").GetString()! == "user" ? "uuid" : "request_id";
                var id = Guid.ParseExact(frame.GetProperty(key).GetString()!, "D").ToString();
                Assert.DoesNotContain(id, ids.Values);
                ids.Add(JsonElement.Parse(line.Wire).GetProperty(key).GetString()!, id);
            }
            Assert.True(JsonElement.DeepEquals(JsonElement.Parse(Expand(line.Wire)), frame));
        }
        catch (Exception e)
        {
            throw new Xunit.Sdk.XunitException($"{recording.Cli} {line.Source}\nexpected {Expand(line.Wire)}\nactual {actual ?? "EOF"}", e);
        }
        if (frame.GetProperty("type").GetString()! != "control_response" || !frame.GetProperty("response").TryGetProperty("response", out var reply)) return;
        if (reply.TryGetProperty("message", out var why)) Refusal = why.GetString();
        if (!reply.TryGetProperty("mcp_response", out var rpc) || !rpc.TryGetProperty("result", out var result)) return;
        if (result.TryGetProperty("tools", out var tools)) Offered = [.. tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()!)];
        if (result.TryGetProperty("isError", out var error) && error.GetBoolean()) Refusal = result.GetProperty("content")[0].GetProperty("text").GetString()!;
    }
}
