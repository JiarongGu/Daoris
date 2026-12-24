using System.Text.Json;
using Daoris.Kernel;
using Daoris.Records;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

public sealed partial class Team
{
    /// <summary>The read-only task a retrospective opens. A session may only name a destination already on its repository's board.</summary>
    internal BoardItem ReviewItem(JsonElement input, bool person)
    {
        var source = RecordQuery.Read(input);
        string? Field(string name) => input.TryGetProperty(name, out var value) ? value.GetString() : null;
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
        else if (!person && !Board.Heads(source.Repository).Any(t =>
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

    public static string ProposalId(BoardItem review) => review.Id + ".proposal";

    // Finish reading and incur the writer's obligation together. Replay can find
    // either the outstanding hand-back or the new task, never both.
    Message[] HandOff(BoardItem review, string proposal)
    {
        var id = ProposalId(review);
        var brief = $"""
            Implement the proposal from retrospective {review.Id} in this repository's documents, rules or backlog.

            {proposal}
            """;
        var writer = new BoardItem(review.Repository, review.Folder, review.Branch, review.Title, brief, review.Role, review.Workspace);
        return [new(Returning, review.Id) { Body = "done" }, Opening(id, writer), new(Staffing, id) { Re = review.Version, Text = "proposal" }];
    }

    // Only the root's completed act counts. An intent, refusal, unrelated query or
    // earlier holder's read cannot authorize submission. Replay sees the same pair.
    internal sealed class Retrospective(Reviewed of)
    {
        readonly RecordQuery source = new(of.Repository, of.Task, of.From, of.Until, null) { Workspace = of.Workspace };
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
