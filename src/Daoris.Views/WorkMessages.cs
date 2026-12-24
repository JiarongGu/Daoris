using System.Collections.Concurrent;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Work;

namespace Daoris.Views;

/// <summary>What came of a part, as it stood when Work told the conversation that handed it out.</summary>
sealed record ReturnedPart(string Task, string Text, Grouping Place, ReturnedResult? Result)
{
    /// <summary>What the line is called where it brings nothing back and only tells the agent of a change.</summary>
    public Words? Change { get; init; }
}

/// <summary>What Work's messages to a session hold for a person, by the call each goes out under. Their own text is worded for the agent. The transcript, the
/// list and the box read them here, as things stood when Work sent them. A search replays a transcript outside the watch's lock, so it reads while this grows.</summary>
sealed class WorkMessages
{
    readonly ConcurrentDictionary<string, ReturnedPart> returns = new();
    readonly ConcurrentDictionary<string, string> passed = new();
    readonly HashSet<ReturnedResult> delivered = [];

    /// <summary>One fact of a call that Work owes.</summary>
    public void Take(Stored at, BoardItem task)
    {
        if (Board.Retried(at.Message, at.Seq) is { } call)
        {
            if (returns.TryGetValue(call.Was, out var part)) returns[call.Now] = part;
            if (passed.TryGetValue(call.Was, out var words)) passed[call.Now] = words;
        }
        else if (Board.ConversationReply(at, task) is { } reply) returns[reply] = Came(task);
        else if (Board.PassedOn(at, task) is { } on) passed[on.Operation] = on.Words;
    }

    // A session writes one result of a part, and that comes back once. Whatever the conversation is told of it later is that something it went by has changed.
    ReturnedPart Came(BoardItem part)
    {
        var (place, result) = (Grouping.Of(part), ReturnedResult.Of(part));
        if (result is null) return new(part.Id, part.Title, place, null);
        return !delivered.Add(result) ? new(part.Id, "", place, null) { Change = new("views.entry.corrected") }
            : new(part.Id, part.Draft!.Text, place, result);
    }

    static string? Call(Entry entry) => entry is { Kind: Entry.Message, From: WorkProtocol.Author } ? entry.OperationId : null;

    /// <summary>The part this message tells of, or none.</summary>
    public ReturnedPart? Return(Entry entry) => Call(entry) is { } call ? returns.GetValueOrDefault(call) : null;

    /// <summary>The words of somebody that this message passes on, or none where all of it is Work's own.</summary>
    public string? Passed(Entry entry) => Call(entry) is { } call ? passed.GetValueOrDefault(call) : null;
}
