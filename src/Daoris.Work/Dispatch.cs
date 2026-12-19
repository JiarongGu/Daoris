using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // The fact creating a call identifies its attempt across restart.
    // Only a recorded failure gives it a new key.
    sealed record Call(long Id, string Kind, string? Session = null, string? Text = null, int Notes = 0, bool Retried = false)
    {
        internal string Key => FormattableString.Invariant($"work/{Id}");
        internal bool Staffing => Kind is CopiesService.Take or Start;
    }

    readonly Dictionary<string, Dispatch> dispatch = [];

    static string Checkout(BoardItem task) => FormattableString.Invariant($"{task.Id}-{task.Claim}");

    // The brief of a task's first start, also read by splits and by dependency analysis. It stays the brief and its directions.
    public static string StartBrief(BoardItem task) => task.Brief + (task.Delivery == "fix" ? FixLine : "")
        + string.Concat(task.Notes.Reverse().Where(n => n.Action == "redirect" ||
            task.Delivery == "fix" && n.Action is null)
        .Select(n => $"\n\n[{n.Author}]\n{n.Text}"));

    const string FixLine = "\n\nFix the failed checks below in this checkout, then submit the fix again.";

    // Characters of notes a later start carries: the newest that fit, so a long history cannot crowd out the brief.
    const int NotesBound = 8000;
    const string Cut = "\n[cut: the note goes on]";

    // A start after the first (a session already held the task) carries every note with words, oldest first, within the bound.
    // A fix start is one, so Delivery's findings, the newest notes, are kept and older history is dropped first.
    static string LaterStartBrief(BoardItem task)
    {
        var kept = new List<string>();
        var size = 0;
        // A pause, resume or stop with no words says nothing to the next holder.
        foreach (var n in task.Notes.Where(n => !string.IsNullOrWhiteSpace(n.Text)))
        {
            var text = $"\n\n[{n.Author}]\n{n.Text}";
            if (size + text.Length > NotesBound)
            {
                if (kept.Count == 0)
                {
                    var at = NotesBound - Cut.Length;
                    if (char.IsHighSurrogate(text[at - 1])) at--;
                    kept.Add(text[..at] + Cut);
                }
                break;
            }
            kept.Add(text);
            size += text.Length;
        }
        kept.Reverse();
        return task.Brief + (task.Delivery == "fix" ? FixLine : "") + string.Concat(kept);
    }

    // Only Work replays leases and calls. A retry takes its brief from the
    // public task at that point in the record, including intervening notes.
    sealed record Dispatch(CopyLease? Copy = null, bool Fresh = false, bool Automatic = false, string? Builder = null, long Verdict = 0)
    {
        internal ImmutableList<Call> Owed { get; init; } = [];

        internal Dispatch After(BoardItem task, Message change, long seq)
        {
            Call StartCall() => new(seq, Start, Text: task.LastSession is null ? StartBrief(task) : LaterStartBrief(task), Notes: task.Notes.Count);
            if (change.Kind == Retrying)
            {
                var prior = Owed.Single(c => c.Id == change.Re);
                var next = prior.Kind == Start ? StartCall() : prior with { Id = seq, Retried = true };
                return this with { Owed = Owed.Replace(prior, next) };
            }
            return change.Kind switch
            {
                Staffing => new(Copy, Copy is null, change.Text is "fix" or "retrospective" or "proposal" or "resume" or "redirect")
                    { Owed = [Copy is null ? new(seq, CopiesService.Take) : StartCall()] },
                Copied => this with { Copy = JsonSerializer.Deserialize<CopyLease>(change.Body, Wire), Owed = [StartCall()] },
                Checking => new(Copy, Builder: change.Body) { Owed = [new(seq, DeliveryService.Prove)] },
                DeliveryService.Finished => this with { Verdict = seq, Owed = [] },
                Returning => new(Copy) { Owed = [new(seq, CopiesService.Return)] },
                Returned => new(),
                Claimed or Released => new(Copy),
                DeliveryService.Cancelled when change.Text == "unsent" => new(Copy),
                Noted when task.Notes[0].Stops => this with { Owed = Owed.RemoveAll(c => c.Session is not null) },
                Offered => this with { Owed = Owed.Add(new(seq, change.Text is null ? Stop : Say, change.Body, change.Text)) },
                Cleared => this with { Owed = Owed.RemoveAll(c => c.Id == change.Re) },
                _ => this,
            };
        }
    }
}
