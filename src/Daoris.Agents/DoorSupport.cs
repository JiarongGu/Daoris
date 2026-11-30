using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Agents;

/// <summary>The agent's way of being driven, for one run (the protocol door). A door reports into the run's core and never decides what
/// happens next; the core says whether a turn runs.</summary>
internal interface IDoor
{
    /// <summary>Starts the agent, sends the first prompt (beginning the first turn) and returns the conversation it names (empty when it never did).</summary>
    Task<string> OpenAsync(string prompt, CancellationToken ct);
    /// <summary>Sends the next turn's words; the caller has begun the turn in the core.</summary>
    void Say(string words);
    /// <summary>Asks the agent to stop its turn.</summary>
    void Interrupt();
    Task ReapAsync();
}

internal sealed record DoorStart(HeldProcesses Held, RunCore Core, AgentAdapter Adapter, TimeZoneInfo Zone, Func<ProcessSpec> Spec,
    string Owner, string WorkingDirectory, string? Model, string? Effort, string? Resume, Func<PermissionAsk, CancellationToken, Task<PermissionVerdict>> Ask,
    TimeSpan QuietEnd, TimeSpan QuietPoll)
{
    /// <summary>The words of an error reply or an exit.</summary>
    public Failure Read(string words) => Adapter.Read(words, Core.Now, Zone);
    /// <summary>The last message of a turn that ended normally.</summary>
    public Failure? ReadFinal(string words) => Adapter.ReadFinal(words, Core.Now, Zone);
    public Failure Fatal(string words) => new(EndKind.Fatal, null, null, words);
}

/// <summary>The tail of what a process wrote to its error stream, which is where an agent that dies says why.</summary>
internal sealed class Stderr
{
    const int Keep = 4000;
    readonly StringBuilder text = new();

    public Stderr(HeldProcess process) => Done = Task.Run(async () =>
    {
        await foreach (var line in process.ErrorLines)
            lock (text)
            {
                text.AppendLine(line);
                if (text.Length > Keep) text.Remove(0, text.Length - Keep);
            }
    });

    public Task Done { get; }

    public async Task<string> TailAsync()
    {
        try { await Done.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (TimeoutException) { }
        lock (text) return text.ToString().Trim();
    }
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
