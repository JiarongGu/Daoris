using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>One Git invocation or setup program at a time. After a return has answered, the
/// next group take can arrive among direct notices while the cleanup program runs.</summary>
sealed class Programs(RecordWrites writes, string? path)
{
    public HalClient Hal { get; } = new(writes.Handle);
    Dictionary<string, string>? environment;
    readonly Queue<Read> waiting = new();

    public Task<Read?> NextAsync() => waiting.TryDequeue(out var next) ? Task.FromResult<Read?>(next) : writes.Handle.ReadAsync();

    public static void Check(CallResult result)
    {
        if (result.Fault is { } fault) throw new HalFault(fault, $"{fault}: {result.Reason}");
    }

    static T Required<T>(CallResult<T> result) where T : class
    {
        Check(result);
        return result.Value ?? throw new IOException($"Hal returned no {typeof(T).Name}");
    }

    public async Task<ILease> OpenAsync(string folder, CancellationToken ct, bool write = false) =>
        Required(await Hal.OpenLeaseAsync(folder, writes.Deadline, write, cancel: ct));

    public async Task<string> Git(string folder, CancellationToken ct, params string[] args) =>
        (await Invoke("git", folder, args, ct)).Output;

    public async Task<bool> Matches(string folder, CancellationToken ct, params string[] args) =>
        (await Invoke("git", folder, args, ct, predicate: true)).Code == 0;

    public async Task<string> WithIndex(string folder, string index, CancellationToken ct, params string[] args) =>
        (await Invoke("git", folder, args, ct, index: index)).Output;

    public async Task<string> Feed(string folder, string input, CancellationToken ct, params string[] args) =>
        (await Invoke("git", folder, args, ct, input: input)).Output;

    public Task<(int Code, string Output)> Merge(string folder, CancellationToken ct, params string[] args) =>
        Invoke("git", folder, args, ct, predicate: true);

    public Task Setup(string folder, string[] argv, CancellationToken ct) => Invoke(argv[0], folder, argv[1..], ct, setup: true);

    async Task<(int Code, string Output)> Invoke(string program, string cwd, string[] arguments, CancellationToken ct,
        bool predicate = false, string? index = null, bool setup = false, string? input = null)
    {
        ct.ThrowIfCancellationRequested();
        if (environment is null)
        {
            var inherited = Required(await Hal.EnvironmentAsync(writes.Deadline, ct));
            environment = new(inherited.Where(e => !e.Key.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
            if (path is not null) environment["PATH"] = path;
        }
        var env = new Dictionary<string, string>(environment, StringComparer.OrdinalIgnoreCase)
        {
            ["GIT_TERMINAL_PROMPT"] = "0", ["GIT_NO_LAZY_FETCH"] = "1",
        };
        if (index is not null) env["GIT_INDEX_FILE"] = index;
        var blob = !setup && arguments[0] == "cat-file";
        if (!setup)
        {
            if (arguments[0] is "rev-parse" or "status" or "diff" or "ls-files" or "ls-tree" or "check-ignore" or "check-ref-format" or "merge-base" or "show" or "show-ref"
                || arguments is ["worktree", "list", ..]) env["GIT_OPTIONAL_LOCKS"] = "0";
            arguments = ["-c", "core.longpaths=true", "-c", "core.fsmonitor=false", "-c", "core.untrackedCache=false", .. arguments];
        }

        // Once sent, collect the start even if the caller withdraws. Disposing
        // the streams requests termination. Only the exit notice proves it.
        ct.ThrowIfCancellationRequested();
        using var settlement = new CancellationTokenSource(writes.Lease, writes.Clock);
        var start = Required(await Hal.StartAsync(program, arguments, cwd, env, writes.Deadline, cancel: settlement.Token));
        using var streams = start.Streams!;
        using var stop = ct.Register(streams.Dispose);
        async Task Supply()
        {
            try { if (input is not null) await streams.Input.WriteAsync(Encoding.UTF8.GetBytes(input), ct); }
            finally { streams.Input.Close(); }
        }
        var output = Drain(streams.Output, ct);
        var error = Drain(streams.Error, ct);
        var exit = Exit(start.Tree, settlement.Token);
        await Task.WhenAll(output, error, exit, Supply());
        ct.ThrowIfCancellationRequested();
        if (exit.Result != 0 && !(predicate && exit.Result == 1))
            throw new IOException($"{program} {string.Join(' ', arguments)} exited {exit.Result}. {error.Result}");
        // Even a successful scan can omit a directory. Preserve the diagnostic in the cleanup fact.
        if (!setup && !string.IsNullOrWhiteSpace(error.Result))
            throw new IOException($"Git could not certify a complete result. {error.Result.TrimEnd()}");
        return (exit.Result, blob ? output.Result : output.Result.TrimEnd('\r', '\n'));
    }

    static async Task<string> Drain(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        return await reader.ReadToEndAsync(ct);
    }

    async Task<int> Exit(string tree, CancellationToken ct)
    {
        while (await writes.Handle.ReadAsync(ct) is { } read)
        {
            if (read.Group is not null) { waiting.Enqueue(read); continue; }
            var message = read.Message.Message;
            await Notice(read);
            if (message.Kind == HalProtocol.ProcEnded && message.Subject == tree &&
                message.Attrs[HalProtocol.AttrNames.For] == Value.Of(writes.Handle.Consumer) &&
                message.Attrs[HalProtocol.AttrNames.Code] is Value.Number code) return (int)code.V;
        }
        throw new OperationCanceledException(ct);
    }

    public Task Notice(Read read)
    {
        read.Attachment?.Dispose();
        var answer = read.Request ? new Message(CopiesService.Refused, read.Message.Message.Subject) { Text = "Send a broadcast to Copies" } : null;
        return writes.RetryAsync(() => writes.Handle.Acknowledge(read.Receipt, answer));
    }
}
