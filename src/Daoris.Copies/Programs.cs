using System.Text;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>One Git invocation or setup program at a time. After a return has answered, the
/// next group take can arrive among direct notices while the cleanup program runs.</summary>
sealed class Programs(RecordWrites writes, ProgramEnvironment? handed, ChannelReader<Message>? exits = null)
{
    public Func<string, string> Portable { get; init; } = path => path;
    public HalClient Hal { get; } = new(writes.Handle);
    ProgramEnvironment? system;
    readonly Queue<Read> waiting = new();
    static readonly Dictionary<string, string> Quiet = new() { ["GIT_TERMINAL_PROMPT"] = "0", ["GIT_NO_LAZY_FETCH"] = "1" };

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

    public Task ListAsync(string folder, string commit, Action<string> entry, CancellationToken ct) =>
        Invoke("git", folder, ["ls-tree", "-r", "-z", "--full-tree", commit], ct, entry: entry);

    public Task PathsAsync(string folder, string[] args, Action<string> entry, CancellationToken ct) =>
        Invoke("git", folder, args, ct, entry: entry, browsing: true);

    public Task PatchAsync(string folder, string[] args, Action<ReadOnlyMemory<byte>> chunk, CancellationToken ct) =>
        Invoke("git", folder, args, ct, predicate: args.Contains("--no-index"), chunk: chunk, browsing: true);

    public async Task<bool> Matches(string folder, CancellationToken ct, params string[] args) =>
        (await Invoke("git", folder, args, ct, predicate: true)).Code == 0;

    public async Task<string> WithIndex(string folder, string index, CancellationToken ct, params string[] args) =>
        (await Invoke("git", folder, args, ct, index: index)).Output;

    public async Task<string> Feed(string folder, string input, CancellationToken ct, params string[] args) =>
        (await Invoke("git", folder, args, ct, input: Encoding.UTF8.GetBytes(input))).Output;

    // The bytes shown are the bytes on disk, even when the repository normalizes line endings.
    public async Task<string> BlobAsync(string folder, CancellationToken ct, string? file = null, ReadOnlyMemory<byte> input = default)
    {
        string[] args = file is null ? ["hash-object", "--stdin"] : ["hash-object", "--no-filters", "--", file];
        var id = (await Invoke("git", folder, args, ct, input: input, browsing: true)).Output;
        return id.Length is 40 or 64 && id.All(char.IsAsciiHexDigit) ? id : throw new IOException("Git returned no blob id.");
    }

    public Task<(int Code, string Output)> Merge(string folder, CancellationToken ct, params string[] args) =>
        Invoke("git", folder, args, ct, predicate: true);

    public Task Setup(string folder, string[] argv, CancellationToken ct) => Invoke(argv[0], folder, argv[1..], ct, setup: true);

    async Task<(int Code, string Output)> Invoke(string program, string cwd, string[] arguments, CancellationToken ct,
        bool predicate = false, string? index = null, bool setup = false, ReadOnlyMemory<byte> input = default, Action<string>? entry = null,
        Action<ReadOnlyMemory<byte>>? chunk = null, bool browsing = false)
    {
        ct.ThrowIfCancellationRequested();
        // Git reads only the Git variables set here; a setup program the repository declares takes the person's whole environment.
        system ??= Required(await Hal.EnvironmentAsync(writes.Deadline, ct)).Except("GIT_");
        var person = setup ? handed?.Variables : handed?.Path is { } path ? new Dictionary<string, string> { ["PATH"] = path } : null;
        var env = system.Start(person, Quiet);
        if (index is not null) env["GIT_INDEX_FILE"] = index;
        if (browsing) env["GIT_LITERAL_PATHSPECS"] = "1";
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
        using var expired = settlement.Token.Register(streams.Dispose);
        async Task Supply()
        {
            try { if (!input.IsEmpty) await streams.Input.WriteAsync(input, ct); }
            finally { streams.Input.Close(); }
        }
        int? limit = browsing || entry is not null ? 32 << 20 : exits is null ? null : blob ? 4 << 20 : 64 << 10;
        var output = Drain(streams.Output, ct, limit, entry, chunk);
        var error = Drain(streams.Error, ct, exits is null && !browsing ? null : 64 << 10);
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

    // A scan reads one bounded blob or one NUL-delimited tree entry at a time.
    // Finish the pipe even after a bad entry so the program can report its exit.
    static async Task<string> Drain(Stream stream, CancellationToken ct, int? limit, Action<string>? entry = null,
        Action<ReadOnlyMemory<byte>>? chunk = null)
    {
        if (limit is not { } remaining)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            return await reader.ReadToEndAsync(ct);
        }
        using var data = new MemoryStream();
        var utf8 = new UTF8Encoding(false, true);
        string Text() => utf8.GetString(data.GetBuffer(), 0, (int)data.Length);
        var buffer = new byte[8192];
        try
        {
            while (await stream.ReadAsync(buffer, ct) is > 0 and var count)
            {
                remaining -= count;
                if (remaining < 0) throw new InvalidDataException("Git output exceeded the scan size limit.");
                if (chunk is not null) { chunk(buffer.AsMemory(0, count)); continue; }
                int from = 0;
                while (entry is not null && Array.IndexOf(buffer, (byte)0, from, count - from) is >= 0 and var end)
                {
                    if (data.Length + end - from > 65536) throw new InvalidDataException("Git tree entry exceeded the size limit.");
                    data.Write(buffer, from, end - from);
                    entry(Text());
                    data.SetLength(0);
                    from = end + 1;
                }
                data.Write(buffer, from, count - from);
                if (entry is not null && data.Length > 65536) throw new InvalidDataException("Git tree entry exceeded the size limit.");
            }
            if (entry is not null && data.Length != 0) throw new InvalidDataException("Incomplete Git tree entry.");
            return Text();
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException)
        {
            await stream.CopyToAsync(Stream.Null, ct);
            throw;
        }
    }

    async Task<int> Exit(string tree, CancellationToken ct)
    {
        while (true)
        {
            Message message;
            if (exits is not null) message = await exits.ReadAsync(ct);
            else
            {
                var read = await writes.Handle.ReadAsync(ct) ?? throw new OperationCanceledException(ct);
                if (read.Group is not null) { waiting.Enqueue(read); continue; }
                message = read.Message.Message;
                await Notice(read);
            }
            if (message.Kind == HalProtocol.ProcEnded && message.Subject == tree &&
                message.Attrs[HalProtocol.AttrNames.For] == Value.Of(writes.Handle.Consumer) &&
                message.Attrs[HalProtocol.AttrNames.Code] is Value.Number code) return (int)code.V;
        }
    }

    public Task Notice(Read read)
    {
        read.Attachment?.Dispose();
        var answer = read.Request ? new Message(CopiesService.Refused, read.Message.Message.Subject) { Text = "Send a broadcast to Copies" } : null;
        return writes.RetryAsync(() => writes.Handle.Acknowledge(read.Receipt, answer));
    }
}
