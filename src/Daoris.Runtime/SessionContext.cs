using System.Text.Json;

namespace Daoris.Runtime;

/// <summary>The session.window reply, including runs that have closed. Compactions join the history in slice 9.</summary>
internal static class SessionContext
{
    public static string Of(Session session)
    {
        var last = session.Runs.LastOrDefault();
        var window = session.Assemble(last?.Seeding ?? Seeding.Native);
        return JsonSerializer.Serialize(new
        {
            Entries = window.Items.Select(Describe),
            window.Fill,
            Limit = last?.Limit,
            session.Live,
            Waiting = session.Waiting.Select(n => Describe(Window.Native(session.Entries[n - 1]))),
            session.Runs,
        }, SessionFact.Wire);
    }

    static object Describe(Window.Item item) => new
    {
        item.Entry.N,
        Author = item.Entry.Kind switch
        {
            Entry.Instructions => "configuration",
            Entry.Brief or Entry.Message => "person",
            Entry.Said or Entry.Partial or Entry.Thought => "agent",
            Entry.ActResult => item.Entry.Call?.Door ?? "provider",
            _ => "runtime",
        },
        item.Size,
        item.SizeSource,
        Source = item.Entry.Kind,
        item.Entry.Pinned,
        item.Entry.Text,
        item.Entry.Act,
        item.Entry.Call,
        item.Entry.Kept,
        item.Entry.NotKept,
    };
}
