using System.Text.Json;

namespace Daoris.Runtime;

/// <summary>The session.window reply, including runs that have closed. Compactions join the history in slice 9.</summary>
internal static class SessionContext
{
    public static string Of(Session session)
    {
        var window = session.Assemble();
        return JsonSerializer.Serialize(new
        {
            Entries = window.Entries.Select(Describe),
            window.Fill,
            Limit = session.Runs.LastOrDefault()?.Limit,
            Waiting = session.Waiting.Select(n => Describe(session.Entries[n - 1])),
            session.Runs,
        }, SessionFact.Wire);
    }

    static object Describe(Entry entry) => new
    {
        entry.N,
        Author = entry.Kind switch
        {
            Entry.Instructions => "configuration",
            Entry.Brief or Entry.Message => "person",
            Entry.Said or Entry.Partial => "agent",
            Entry.ActResult => entry.Call?.Door ?? "provider",
            _ => "runtime",
        },
        Size = Window.Size(entry),
        SizeSource = entry.Tokens is null ? "estimate" : entry.Call is null ? "provider" : "provider and estimate",
        Source = entry.Kind,
        entry.Pinned,
        entry.Text,
        entry.Act,
        entry.Call,
        entry.Kept,
        entry.NotKept,
    };
}
