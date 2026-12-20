using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // The copy of the starter roles (note 56 G) is told on config.changed@1 with the session that needed the role. The task that session works is told too,
    // in its notes, where the person looks at it on the board; the session is found by the copy it was started in, which a task holds from its staffing.
    readonly Dictionary<string, string> leases = [];

    static (string Session, string Text)? StarterFact(Message change)
    {
        try
        {
            using var body = JsonDocument.Parse(change.Body);
            if (!body.RootElement.TryGetProperty("cause", out var cause) || cause.GetProperty("is").GetString() != "starter") return null;
            var (copied, unfilled) = (Names(cause, "templates"), Names(cause, "unfilled"));
            var file = cause.GetProperty("file").GetString();
            var text = unfilled.Length == 0 ? $"Starter roles copied into {file}: {copied}. They are yours now; a new build changes none."
                : $"Starter roles not copied into {file}: {unfilled} cannot be cast"
                    + (cause.TryGetProperty("reason", out var why) ? $" ({why.GetString()})" : "") + ".";
            return (cause.GetProperty("session").GetString()!, text);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    static string Names(JsonElement cause, string name) => string.Join(", ", cause.GetProperty(name).EnumerateArray().Select(n => n.GetString()));

    async Task NoteStarterAsync(Message change)
    {
        if (StarterFact(change) is not { } fact) return;
        var (session, text) = fact;
        var root = board.RootOf(session);
        var task = leases.TryGetValue(root, out var lease) && board.All.FirstOrDefault(t => t.Status == "staffing" && dispatch[t.Id].Copy?.Id == lease) is { } staffing ? staffing
            : families.TryGetValue(root, out var family) && family.Task is { } id ? board.Find(id) : null;
        if (task is null) return;
        var note = new Note(ServicePrefix + Member.Name, text);
        await CommitAsync([new(Noted, task.Id) { Body = JsonSerializer.Serialize(note, Wire) }]);
    }
}
