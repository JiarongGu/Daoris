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

    public static string StartBrief(BoardItem task) => task.Brief + (task.Delivery == "fix"
        ? "\n\nFix the failed checks below in this checkout. Commit the fix and report done to submit it again." : "")
        + string.Concat(task.Notes.Reverse().Where(n => n.Action == "redirect" ||
            task.Delivery == "fix" && n.Action is null)
        .Select(n => $"\n\n[{n.Author}]\n{n.Text}"));

    // Only Work replays leases and calls. A retry takes its brief from the
    // public task at that point in the record, including intervening notes.
    sealed record Dispatch(CopyLease? Copy = null, bool Fresh = false, bool Automatic = false, string? Builder = null, long Verdict = 0)
    {
        internal ImmutableList<Call> Owed { get; init; } = [];

        internal Dispatch After(BoardItem task, Message change, long seq)
        {
            Call StartCall() => new(seq, Start, Text: StartBrief(task), Notes: task.Notes.Count);
            if (change.Kind == Retrying)
            {
                var prior = Owed.Single(c => c.Id == change.Re);
                var next = prior.Kind == Start ? StartCall() : prior with { Id = seq, Retried = true };
                return this with { Owed = Owed.Replace(prior, next) };
            }
            return change.Kind switch
            {
                Staffing => new(Copy, Copy is null, change.Text is "fix" or "retrospective" or "proposal" or "resume")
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
