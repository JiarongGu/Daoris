using System.Text.Json;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>The session.window reply, including runs that have closed and changes to the window.</summary>
static class SessionContext
{
    public static string Of(Session session, int reserve, Func<Cast, Card?> describe)
    {
        var last = session.LastWork;
        var window = session.Assemble(last?.Seeding ?? Seeding.Native);
        return JsonSerializer.Serialize(new
        {
            Entries = window.Items.Select(Describe),
            session.Lessons,
            window.Fill,
            Limit = last is null ? null : session.LimitFor(last.Cast, reserve, describe(last.Cast)),
            session.Live,
            session.ExitWait,
            Waiting = session.Waiting.Select(n => Describe(Window.Native(session.EntryAt(n)))),
            session.Runs,
            session.Compactions,
        }, SessionFact.Wire);
    }

    static object Describe(Window.Item item) => new
    {
        item.Entry.N,
        Author = item.Entry.Kind switch
        {
            Entry.Instructions => "configuration",
            Entry.Brief => Protocol.RuntimeProtocol.Person,
            Entry.Message => item.Entry.From,
            Entry.Said or Entry.Partial or Entry.Thought or Entry.Summary => "agent",
            Entry.ActResult => item.Entry.Call?.Door ?? "provider",
            _ => "runtime",
        },
        item.Entry.Seat,
        item.Size,
        item.SizeSource,
        Source = item.Entry.Kind,
        item.Entry.Pinned,
        item.Entry.Text,
        item.Entry.Act,
        item.Entry.Call,
        item.Entry.Kept,
        item.Entry.Reference,
        item.Entry.NotKept,
    };
}
