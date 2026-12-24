using System.Collections.Immutable;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

// A conversation the person opened directly hands work out by the same split as a task does. No task stands for it: what is said there is no
// request, and its end hands nothing in. Each part names the conversation itself, and what comes back goes there as words from Work.
public sealed partial class Board
{
    /// <summary>The parts handed out from a conversation, in the order handed out.</summary>
    public IReadOnlyList<BoardItem> HandedOutBy(string conversation) =>
        given.TryGetValue(conversation, out var parts) ? [.. parts.Select(id => items[id])] : [];

    readonly Dictionary<string, ImmutableList<string>> given = [];

    /// <summary>What a conversation still waits for: a part it let go is not awaited.</summary>
    public static bool Awaited(BoardItem part) => part is { Settled: false, Dropped: false };

    /// <summary>The conversation a whole request was handed out from, or none where a task or the person opened it.</summary>
    public string? ConversationOf(BoardItem task) => Lineage(task).Last().Conversation;

    /// <summary>A conversation as split takes whoever hands work out: its place and role, its files and what it has out. It is made for the
    /// one request and never stands on the board.</summary>
    internal BoardItem Talking(string conversation, Configuration.Place place, string role)
    {
        var parts = HandedOutBy(conversation);
        return new(place.Repository ?? "", "", "", "", "", role, place.Workspace)
        {
            Room = place.Room, Id = $"session/{conversation}", Conversation = conversation, Talks = true, Materials = HeardIn(conversation).Materials, Children = [.. parts.Select(p => p.Id)],
            // A file an answer brought is handed on by its name, as a lead's is.
            Notes = [.. parts.Where(p => p.Answered).OrderByDescending(p => p.Version).Select(p => Grounds.Reply(p, null))],
        };
    }

    /// <summary>The operation that carries this answer into the original conversation. Only Work names its calls.</summary>
    public static string? ConversationReply(Stored at, BoardItem part) =>
        part.Conversation is { } talk && at.Message is { Kind: Offered, Text: not null } offer && offer.Body == talk
            && offer.Attrs[Notice] is null ? CallKey(at.Seq) : null;

    /// <summary>The name a call had and the one it goes out under when it is tried again.</summary>
    public static (string Was, string Now)? Retried(Message change, long seq) => change is { Kind: Retrying, Re: { } was } ? (CallKey(was), CallKey(seq)) : null;

    /// <summary>What an offer passes on for somebody, in their own words. The same message can hold the files that came with them and what Work has to add for
    /// the agent, so the words are read from the notes it was made of: those of its author in a row that it begins with.</summary>
    public static (string Operation, string Words)? PassedOn(Stored at, BoardItem task)
    {
        if (at.Message is not { Kind: Offered, Text: { } text } offer || offer.Attrs["author"] is not Value.Text { V: var author }) return null;
        Note[] given = [.. task.Notes.Where(n => n is { Directs: true, Session: null }).Reverse()];
        var (start, count, length) = (0, 0, 0);
        for (var first = 0; first < given.Length && length < text.Length; first++)
        {
            var offset = 0;
            for (var i = first; i < given.Length && given[i].Author == author; i++)
            {
                var words = Grounds.Live(given[i]).Text;
                if (!text.AsSpan(offset).StartsWith(words, StringComparison.Ordinal)) break;
                offset += words.Length;
                if (offset < text.Length && !text.AsSpan(offset).StartsWith(Grounds.Apart, StringComparison.Ordinal)) break;
                if (offset > length) (start, count, length) = (first, i - first + 1, offset);
                if (offset == text.Length) break;
                offset += Grounds.Apart.Length;
            }
        }
        return count == 0 ? null : (CallKey(at.Seq), string.Join(Grounds.Apart,
            given.Skip(start).Take(count).Select(n => n.Text).Where(words => !string.IsNullOrWhiteSpace(words))));
    }
}
