using System.Text.Json;
using Daoris.Kernel;
using Daoris.Records;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    Task RetrospectiveAsync(Read read, string id, JsonElement input)
    {
        var source = RecordQuery.Read(input);
        string? Field(string name) => input.TryGetProperty(name, out var value) ? value.GetString() : null;
        var (folder, branch, workspace) = (Field("folder"), Field("branch"), Field("workspace"));
        if (source.Task is { } task)
        {
            if (source.From is not null || source.Until is not null || folder is not null || branch is not null || workspace is not null)
                throw new Refusal("A task supplies its own destination. Omit the interval and checkout fields.");
            if (board.Find(task) is not { Settled: true } root || root.Repository != source.Repository)
                throw new Refusal("Name a settled task on this board.");
            // A finished child's source branch can disappear when its parent lands.
            while (root.Parent is { } parent) root = board[parent];
            (folder, branch, workspace) = (root.Folder, root.Branch, root.Workspace);
        }
        else if (source.From is null || source.Until is null || folder is null || branch is null)
            throw new Refusal("Give a task or both ends of an interval, a main folder and a branch.");
        else if (read.Sender!.Parent is not null && !board.Roots.Any(t => t.Repository == source.Repository &&
            t.Folder == folder && t.Branch == branch && t.Workspace == workspace))
            throw new Refusal("Use a destination already on your repository's board.");

        var brief = $"""
            Run a read-only retrospective. First call record with {source.ToBody()} and read the evidence.
            While a cursor is present, repeat the same query with that cursor until you have read every page.
            Propose a change only to this repository's documents, rules or backlog. Cite the relevant tasks and facts.
            Call status with status done, then hand_back the proposal text for a separate writer to implement.
            If there is no change, report abandoned and hand_back your reason.
            """;
        var item = new BoardItem(source.Repository, folder, branch, Field("title")!, brief, Field("role")!, workspace,
            Retrospective: source);
        // Accept the opening and the obligation together. The usual staffing watch
        // dispatches after earlier stops, even when the caller has already gone.
        var opening = Opening(id, item);
        return AnswerAsync(read, board.After(opening) with { Status = "staffing" },
            opening, new(Staffing, id) { Text = "retrospective" });
    }

    public static string ProposalId(BoardItem review) => review.Id + ".proposal";

    // Finish reading and incur the writer's obligation together. Replay can find
    // either the outstanding hand-back or the new task, never both.
    Task HandOffAsync(BoardItem review, string proposal)
    {
        var id = ProposalId(review);
        var brief = $"""
            Implement the proposal from retrospective {review.Id} in this repository's documents, rules or backlog.
            Commit in this task's checkout, report done through status for checks and review, then hand_back.

            {proposal}
            """;
        var writer = new BoardItem(review.Repository, review.Folder, review.Branch, review.Title, brief, review.Role, review.Workspace);
        return CommitAsync([
            new(Returning, review.Id) { Body = "done" },
            Opening(id, writer),
            new(Staffing, id) { Re = review.Version, Text = "proposal" },
        ]);
    }

    // Only the root's completed act counts. An intent, refusal, unrelated query or
    // earlier holder's read cannot authorize submission. Replay sees the same pair.
    sealed class Retrospective(RecordQuery source)
    {
        readonly HashSet<ActId> matching = [];
        string? cursor;
        internal long? ReadAt { get; private set; }
        internal string? Proposal { get; set; }

        internal void Observe(Message message, long pos)
        {
            if (ReadAt is not null) return;
            switch (SessionFact.Read(message))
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
