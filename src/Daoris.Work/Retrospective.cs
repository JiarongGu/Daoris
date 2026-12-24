using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Records;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

public sealed partial class Team
{
    /// <summary>The read-only task a retrospective opens. A session, which has a <paramref name="place"/>, may only name a destination already on its
    /// own board. Work with no repository has no checkout to name: a workspace is its whole destination.</summary>
    internal BoardItem ReviewItem(JsonElement input, Place? place)
    {
        var source = RecordQuery.Read(input);
        string? Field(string name) => input.TryGetProperty(name, out var value) ? value.GetString() : null;
        if (source.Repository.Length == 0) return PlainReview(source, input, place);
        if (source.Room is not null) throw new Refusal("A repository's work is in no room. Leave out the room.");
        var (folder, branch, workspace) = (Field("folder"), Field("branch"), Field("workspace"));
        if (source.Task is { } task)
        {
            if (source.From is not null || source.Until is not null || folder is not null || branch is not null || workspace is not null)
                throw new Refusal("A task supplies its own destination. Omit the interval and checkout fields.");
            if (Board.Find(task) is not { Settled: true } root || root.Repository != source.Repository)
                throw new Refusal("Name a settled task on this board.");
            // A finished child's source branch can disappear when its parent lands; the line's head works on the registration's.
            root = Board.Head(root);
            (folder, branch, workspace) = (root.Folder, root.Branch, root.Workspace);
        }
        else if (source.From is null || source.Until is null || folder is null || branch is null)
            throw new Refusal("Give a task or both ends of an interval, a main folder and a branch.");
        else if (place is not null && !Board.Heads(source.Repository).Any(t =>
            t.Folder == folder && t.Branch == branch && t.Workspace == workspace))
            throw new Refusal("Use a destination already on your repository's board.");

        var brief = $"""
            Run a read-only retrospective. First call record with {source.ToBody()} and read the evidence.
            While a cursor is present, repeat the same query with that cursor until you have read every page.
            Propose a change only to this repository's documents, rules or backlog. Cite the relevant tasks and facts.
            Then hand_back the proposal text for a separate writer to implement.
            If there is no change, report abandoned and hand_back your reason.
            """;
        return new(source.Repository, folder, branch, Field("title")!, brief, Field("role")!, workspace,
            Retrospective: new(source.Repository, source.Task, source.From, source.Until, source.Workspace));
    }

    BoardItem PlainReview(RecordQuery source, JsonElement input, Place? place)
    {
        string? Field(string name) => input.TryGetProperty(name, out var value) ? value.GetString() : null;
        if (place?.Repository is { } own) throw new Refusal($"Name your repository, {own}.");
        if (Field("folder") is not null || Field("branch") is not null) throw new Refusal("Work with no repository has no checkout. Leave out the folder and the branch.");
        var (workspace, room) = (source.Workspace, source.Room);
        if (source.Task is { } task)
        {
            if (source.From is not null || source.Until is not null || workspace is not null || room is not null)
                throw new Refusal("A task supplies its own place. Omit the interval, the workspace and the room.");
            if (Board.Find(task) is not { Settled: true, Plain: true } root || place is not null && root.Workspace != place.Workspace)
                throw new Refusal("Name a settled task on this board, with its repository if it has one.");
            (workspace, room) = (root.Workspace, root.Room);
        }
        else if (source.From is null || source.Until is null) throw new Refusal("Give a task or both ends of an interval.");
        else if (place is not null && workspace is not null && workspace != place.Workspace) throw new Refusal("Look back on your own project's work.");
        else
        {
            workspace ??= place?.Workspace;
            if (NoRoom(room, workspace, null) is { } amiss) throw amiss;
            source = source with { Workspace = workspace };
        }
        var brief = $"""
            Run a read-only retrospective. First call record with {source.ToBody()} and read the evidence.
            While a cursor is present, repeat the same query with that cursor until you have read every page.
            Propose only what later work here should do differently: a lesson to record, one to correct or one to withdraw. Cite the relevant tasks and facts.
            Then hand_back the proposal text for a separate writer to put into effect.
            If there is no change, report abandoned and hand_back your reason.
            """;
        return new("", "", "", Field("title")!, brief, Field("role")!, workspace,
            Retrospective: new("", source.Task, source.From, source.Until, source.Workspace, source.Room)) { Room = room };
    }

    public static string ProposalId(BoardItem review) => review.Id + ".proposal";

    // Finish reading and incur the writer's obligation together. Replay can find
    // either the outstanding hand-back or the new task, never both.
    Message[] HandOff(BoardItem review, string proposal)
    {
        var id = ProposalId(review);
        // What a project without a repository goes by is its lessons, so a proposal there takes effect as those.
        var brief = review.Plain ? $"""
            Put the proposal from retrospective {review.Id} into effect for later work here. This project has no repository, so what it goes by is its lessons:
            record, replace or withdraw each with learn, for the audience project, saying why. Then hand back which you changed, in their own words,
            and what of the proposal only the person can decide. Without learn, hand back the lessons as you would word them.

            {proposal}
            """ : $"""
            Implement the proposal from retrospective {review.Id} in this repository's documents, rules or backlog.

            {proposal}
            """;
        var writer = new BoardItem(review.Repository, review.Folder, review.Branch, review.Title, brief, review.Role, review.Workspace) { Room = review.Room };
        return [new(Returning, review.Id) { Body = "done" }, Opening(id, writer), new(Staffing, id) { Re = review.Version, Text = "proposal" }];
    }

    // Only the root's completed act counts. An intent, refusal, unrelated query or
    // earlier holder's read cannot authorize submission. Replay sees the same pair.
    internal sealed class Retrospective(Reviewed of)
    {
        readonly RecordQuery source = new(of.Repository, of.Task, of.From, of.Until, null) { Workspace = of.Workspace, Room = of.Room };
        readonly HashSet<ActId> matching = [];
        string? cursor;
        internal long? ReadAt { get; private set; }

        internal void Observe(SessionFact fact, long pos)
        {
            if (ReadAt is not null) return;
            switch (fact)
            {
                case SessionFact.ActIntended { Door: RecordService.Name } intent:
                    try
                    {
                        var query = RecordService.Parse(intent.Input);
                        if (query with { Limit = null } == source with { Cursor = cursor }) matching.Add(intent.Act);
                    }
                    catch (JsonException) { } // The door refuses malformed input.
                    break;
                case SessionFact.ActEnded end when matching.Remove(end.Act) && end.End == ActEnd.Done:
                    matching.Clear();
                    var page = JsonElement.Parse(end.Result.Text);
                    if (page.TryGetProperty("cursor", out var next)) cursor = next.GetString();
                    else ReadAt = pos;
                    break;
            }
        }
    }
}
