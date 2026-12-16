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

        var brief = $"""
            Run a retrospective. First call record with {source.ToBody()} and read the evidence.
            Propose a change only to this repository's documents, rules or backlog. Cite the relevant tasks and facts.
            Commit the proposal in this task's checkout only. Leave the source tasks and destination line untouched.
            Call status with status done to submit for checks and review, then hand_back. If there is no change, report abandoned.
            """;
        var item = new BoardItem(source.Repository, folder, branch, Field("title")!, brief, Field("role")!, workspace,
            Retrospective: source);
        // Accept the opening and the obligation together. The usual staffing watch
        // dispatches after earlier stops, even when the caller has already gone.
        return AnswerAsync(read, item with { Id = id, Status = "staffing" },
            new(Opened, id) { Body = JsonSerializer.Serialize(item, Wire) }, new(Staffing, id) { Text = "retrospective" });
    }

    // Only the root's completed act counts. An intent, refusal, unrelated query or
    // earlier holder's read cannot authorize submission. Replay sees the same pair.
    sealed class Retrospective(RecordQuery source)
    {
        readonly HashSet<ActId> matching = [];
        internal long? ReadAt { get; private set; }

        internal void Observe(Message message, long pos)
        {
            if (ReadAt is not null) return;
            switch (SessionFact.Read(message))
            {
                case SessionFact.ActIntended { Door: RecordService.Name } intent:
                    try
                    {
                        if (RecordService.Parse(intent.Input) == source) matching.Add(intent.Act);
                    }
                    catch (JsonException) { } // The door refuses malformed input.
                    break;
                case SessionFact.ActEnded end when matching.Remove(end.Act) && end.End == ActEnd.Done:
                    ReadAt = pos;
                    break;
            }
        }
    }
}
