using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>The agent's way of being driven, for one run (the protocol transport). A transport reports into the run's core and never decides what
/// happens next; the core says whether a turn runs.</summary>
internal interface ITransport
{
    /// <summary>Starts the agent, sends the first prompt (beginning the first turn) and returns the conversation it names (empty when it never did).</summary>
    Task<string> OpenAsync(string prompt, CancellationToken ct);
    /// <summary>Sends the next turn's words; the caller has begun the turn in the core.</summary>
    void Say(string words);
    /// <summary>Asks the agent to stop its turn, and waits for it to say it has (a bounded wait, where the agent answers one).</summary>
    Task InterruptAsync();
    Task ReapAsync();
    /// <summary>Starts the agent to sign its account in by the agent's own login, and ends it (<see cref="IAgents.SignInAsync"/>); nothing reaches the run's core.</summary>
    Task<bool?> SignInAsync(Action<SignInPhase>? phase, Action<SignInAsk>? asked, CancellationToken ct);
    /// <summary>The mode the agent reported running in once the open succeeded (an open that failed reports none); null where it named none.</summary>
    ModeRan? Mode { get; }
}

internal sealed record TransportStart(HeldProcesses Held, RunCore Core, AgentAdapter Adapter, TimeZoneInfo Zone, Func<ProcessSpec> Spec,
    string Owner, string WorkingDirectory, string? Model, string? Effort, string? Resume, Func<PermissionAsk, CancellationToken, Task<PermissionReply>> Ask,
    string? ModeId = null, IReadOnlyList<Tool>? Tools = null, TimeSpan StatusWait = default,
    Func<string, ModeRan>? Ran = null, RunMode Mode = RunMode.Own, bool MachineSignIn = false, TimeSpan QuietWait = default, Func<string?>? Key = null)
{
    // Key: the key the owner gave the account, read only where the transport authenticates (a kind handed its key over the protocol) and asked whether one is held before such a
    // kind starts; never carried in a field, the spec or a fact.
    // MachineSignIn: the account uses the agent's own sign-in on this machine, which a sign-in reads first and logs in only where it is signed out.
    /// <summary>Words an agent left, or that the transport put together of its messages, with a URL's userinfo cut and every value the seal holds masked, before they reach a fact,
    /// a row or a log.</summary>
    public string Clean(string words) => Core.Seal.Clean(Redaction.Clean(words));
    /// <summary>The words of an error reply or an exit.</summary>
    public Failure Read(string words) => Adapter.Read(Clean(words), Core.Now, Zone);
    /// <summary>The last message of a turn that ended normally.</summary>
    public Failure? ReadFinal(string words) => Adapter.ReadFinal(Clean(words), Core.Now, Zone);
    public Failure Fatal(string words) => new(EndKind.Fatal, null, null, Clean(words));
}

/// <summary>The tail of what a process wrote to its error stream, which is where an agent that dies says why. Each line passes the seal as it arrives (a stream of its own,
/// <paramref name="seal"/>), and only then is the tail cut, so a value where the cut falls leaves no part of itself; a process no value reaches (a handshake in a home of its
/// own) is given none.</summary>
internal sealed class Stderr
{
    const int Last = 4000;
    readonly StringBuilder text = new();

    public Stderr(HeldProcess process, Seal? seal = null) => Done = Task.Run(async () =>
    {
        await foreach (var line in process.ErrorLines)
            lock (text) Keep(seal?.Take(line + Environment.NewLine) ?? line + Environment.NewLine);
        lock (text) Keep(seal?.Flush() ?? "");
    });

    void Keep(string words)
    {
        text.Append(words);
        if (text.Length > Last) text.Remove(0, text.Length - Last);
    }

    public Task Done { get; }

    public async Task<string> TailAsync()
    {
        try { await Done.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (TimeoutException) { }
        lock (text) return text.ToString().Trim();
    }
}

internal static partial class Redaction
{
    [System.Text.RegularExpressions.GeneratedRegex(@"(?<scheme>[A-Za-z][A-Za-z0-9+.\-]*://)[^/\s@]*@")]
    private static partial System.Text.RegularExpressions.Regex Userinfo();

    // A path may hold spaces, so it is taken to a quote or the end of the line: the rest of the line goes with it, and no part of a name is left.
    [System.Text.RegularExpressions.GeneratedRegex(@"(?:[A-Za-z]:[\\/]|\\\\|(?<![\w.:/])/(?=[\w.~@+\-]+/))[^""'<>|]*")]
    private static partial System.Text.RegularExpressions.Regex Paths();

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:sk|pk|rk|ghp|gho|ghs|xox[a-z])[-_][A-Za-z0-9_\-]{8,}|(?i:bearer\s+)[A-Za-z0-9._~+/=\-]{8,}|\b[A-Za-z0-9_\-]{32,}\b")]
    private static partial System.Text.RegularExpressions.Regex Tokens();

    /// <summary>An agent's own line as the card and the log may carry it: a URL's userinfo and anything shaped like a token or a key masked, each machine path replaced, the whole cut to 200 characters.</summary>
    public static string Line(string line)
    {
        var clean = Paths().Replace(Tokens().Replace(Clean(line), "***"), "<path>");
        return clean.Length > 200 ? clean[..200] : clean;
    }

    public static string Clean(string words) => Userinfo().Replace(words, "${scheme}***@");
}

internal static class Json
{
    public static JsonObject? Parse(string line)
    {
        try { return JsonNode.Parse(line) as JsonObject; }
        catch (JsonException) { return null; }
    }

    public static string? Str(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static double? Number(JsonNode? node) => node is JsonValue value && value.TryGetValue<double>(out var number) ? number : null;

    public static DateTimeOffset? Time(JsonNode? node) =>
        Str(node) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;
}
