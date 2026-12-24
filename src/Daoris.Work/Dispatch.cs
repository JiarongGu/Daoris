using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

public sealed partial class Team
{
    // The fact creating a call identifies its attempt across restart.
    // Only a recorded failure gives it a new key.
    internal sealed record Call(long Id, string Kind, string? Session = null, string? Text = null, bool Retried = false)
    {
        /// <summary>Words a session at work takes up with its next turn rather than in the middle of this one.</summary>
        internal bool Next { get; init; }
        /// <summary>Whose words a session at work is given, where they are not Work's own.</summary>
        internal string? Author { get; init; }
        /// <summary>A start's lessons, pinned at the fact that made the call, as its brief is: a lesson recorded later is the next start's.</summary>
        internal string? Lessons { get; init; }
        /// <summary>Where each part of a start's brief came from (<see cref="Grounds.Sources"/>).</summary>
        internal string? Sources { get; init; }
        /// <summary>The files its words name (<see cref="Grounds.Files"/>).</summary>
        internal string? Files { get; init; }
        /// <summary>The kind of refusal Copies gave last, and how many of that kind in a row.</summary>
        internal string? Code { get; init; }
        internal int Alike { get; init; }
        internal Call Again(long id, string? code) => this with { Id = id, Retried = true, Code = code, Alike = code is null ? 0 : code == Code ? Alike + 1 : 1 };
        internal string Key => CallKey(Id);
        internal bool Staffing => Kind is CopiesService.Take or Start or CopiesService.Init or ConfigurationService.Write;
    }

    /// <summary>The kind of refusal a retry answers, where Copies named one.</summary>
    internal static string? RefusedAs(Message retry) => (retry.Attrs["code"] as Value.Text)?.V;

    internal static string Checkout(BoardItem task) => FormattableString.Invariant($"{task.Id}-{task.Claim}");

    /// <summary>A short title for a request that came without a name, on the board or in the session list.</summary>
    public static string TitleOf(string brief)
    {
        var line = brief.TrimStart().Split('\n', 2)[0].Trim();
        return line.Length <= 60 ? line : line.Start(60) + "…";
    }

    public const string Submission = "To submit, commit in this checkout, then call hand_back with a short summary. "
        + "hand_back ends this session and submits the branch for checks. Nothing is submitted until you call it. "
        + "When the request needs no change here, a question or a review for one, commit nothing and hand back the answer itself, with what it rests on.";

    /// <summary>What becomes of a file made in a room: only one named with the result outlasts it.</summary>
    const string Naming = "When files are part of it, name each in files: this folder is cleared afterwards, and only the files you name are kept"
        + " and reach whoever reads the result. ";

    public const string PlainSubmission = "When the result is ready, call hand_back with the result itself as its text. " + Naming
        + "If the work needs something only the person can give and the request, its materials and this folder do not hold it, "
        + "ask for it here and end your turn: the answer comes back to you in this session. Do not hand back an account of what is "
        + "missing in place of the result, unless the request asks for one. "
        + "Another agent, of another maker when one is ready, reads it against the request before it reaches the person. "
        + "Send nothing outside this folder.";

    /// <summary>The same for work in a folder of the person's, which stays as the writer leaves it.</summary>
    public const string InPlaceSubmission = "You work in the person's own folder. What you change there is changed for them at once, so touch only what the request needs. "
        + "When the work is done, call hand_back with the result as its text, or a short account of what you changed there. Name in files each file you made or "
        + "changed: whoever reads the result sees the text and those files, and nothing else in the folder. "
        + "If the work needs something only the person can give and neither the request nor this folder holds it, "
        + "ask for it here and end your turn: the answer comes back to you in this session. "
        + "Another agent, of another maker when one is ready, reads it against the request before it reaches the person. "
        + "Send nothing outside this folder.";

    public const string PartSubmission = "When your answer is ready, call hand_back with the answer itself as its text, and say what it rests on. " + Naming
        + "It goes back to whoever handed you this part. Send nothing outside this folder.";

    // Whoever works on it can ask while the conversation is still there, rather than guess or hand back a question.
    static string Asks(BoardItem task) => task.Conversation is not { } conversation ? ""
        : $" That is the conversation {SessionPrefix}{conversation}. For something only it can say, ask session \"{conversation}\".";

    /// <summary>What a part in a repository owes after its submission: the change goes through this repository's own checks and landing.</summary>
    public const string PartLanding = "Your summary goes back to whoever handed you this part once this repository has checked and landed the change."
        + " An answer that changed nothing goes back at once.";

    /// <summary>What a part within its lead's line owes: its commits, which the lead merges.</summary>
    public const string WithinSubmission = "When your part is done, commit it in this checkout, then call hand_back with a short summary of what you changed "
        + "and how you checked it. It goes back, with the name of this branch, to whoever handed you this part, who merges it. The whole is checked once, there.";

    /// <summary>How the writer of a task ends, the last words of its start.</summary>
    internal static string Owes(BoardItem task) => task.Within ? WithinSubmission
        : task.Plain ? task.Part ? PartSubmission + Asks(task) : task.InPlace ? InPlaceSubmission : PlainSubmission
        : Submission + (task.Part ? " " + PartLanding + Asks(task) : "");

    // Only Work replays leases and calls. A retry takes its brief from the
    // public task at that point in the record, including intervening notes.
    // A fresh space is one no writer has used yet.
    internal sealed record Dispatch(CopyLease? Copy = null, bool Fresh = false, bool Automatic = false, string? Builder = null)
    {
        internal ImmutableList<Call> Owed { get; init; } = [];
        /// <summary>What the session at work has been told: the notes up to its start's brief, then up to the last words sent to it.</summary>
        internal long Told { get; init; }
        /// <summary>The newest fact behind what whoever has the task in hand was given, a check and a conversation that has its answer included. What the
        /// person corrected after it is still to be passed on (<see cref="Correction"/>).</summary>
        internal long Followed { get; init; }
        /// <summary>Every session that has written in this checkout, the latest first. A part's stay known once its copy is back: its lead
        /// submits them too.</summary>
        internal ImmutableList<string> Writers { get; init; } = [];

        internal Dispatch After(BoardItem task, Message change, long seq, Board board) => Next(task, change, seq, board) with
        {
            Writers = change.Kind switch
            {
                Claimed => Writers.Remove(change.Body).Insert(0, change.Body),
                // A project's new checkout holds only what is on its line. Plain work's next room holds nothing, but its writer goes on from
                // the last draft, so whoever wrote that wrote this too.
                Copied when !task.Within && !task.Plain => [],
                _ => Writers,
            },
        };

        Dispatch Next(BoardItem task, Message change, long seq, Board board)
        {
            // A retry takes new directions for this job, but keeps the original selection, including an empty one.
            Call StartCall(Call? retry = null)
            {
                var grounds = Grounds.Start(task, board);
                return new(seq, Start, Text: grounds.Text) { Sources = grounds.Sources, Files = grounds.Files, Lessons = retry is null ? board.Pinned(task) : retry.Lessons };
            }
            if (change.Kind == Retrying)
            {
                var prior = Owed.Single(c => c.Id == change.Re);
                var next = prior.Kind == Start ? StartCall(prior) : prior.Again(seq, RefusedAs(change));
                return this with { Owed = Owed.Replace(prior, next) };
            }
            return change.Kind switch
            {
                // Every staffing Work starts names its cause; only a claim, which its claimant waits on, names none.
                Staffing => new(Copy, Copy is null || Fresh, Automatic: change.Text is not null)
                    { Owed = [Copy is not null ? StartCall() : new(seq, task.Unmade ? CopiesService.Init : CopiesService.Take)] },
                // A repository made for a part is registered before its copy is taken, its folder the one Copies made.
                Made => this with { Owed = [new(seq, ConfigurationService.Write, Text: change.Body)] },
                Enrolled => this with { Owed = [new(seq, CopiesService.Take)] },
                Copied => this with { Copy = JsonSerializer.Deserialize<CopyLease>(change.Body, Wire), Owed = [StartCall()] },
                // Plain work is read by Work's own reading seat, never proved. Reading it again gives nobody more of what the person corrected.
                Checking => new(Copy, Builder: change.Body) { Followed = change.Re is null ? Followed : Board.MadeFrom(change, seq), Owed = task.Plain ? [] : [new(seq, DeliveryService.Prove)] },
                DeliveryProtocol.Finished => this with { Owed = [] },
                Returning => new(Copy) { Owed = [new(seq, CopiesService.Return)] },
                Returned => new(),
                // A start is made from the record up to the fact that owes it.
                Claimed => new(Copy) { Told = Owed.Single().Id, Followed = Owed.Single().Id },
                Released => new(Copy, Fresh),
                DeliveryProtocol.Cancelled when change.Text == "unsent" => new(Copy),
                Noted when task.Notes[0].LetsGo => this with { Owed = Owed.RemoveAll(c => c.Session is not null) },
                // Word that something stands still brings nothing of what came back meanwhile, so that is still to be told.
                Offered => this with { Told = change.Text is not null && change.Body == task.Holder && change.Attrs[Notice] is null ? seq : Told,
                    Followed = change.Text is not null && change.Body == (task.Holder ?? task.Conversation) && change.Attrs[Notice] is null ? Board.MadeFrom(change, seq) : Followed,
                    Owed = Owed.Add(new(seq, change.Text is null ? Stop : Say, change.Body, change.Text)
                        { Next = change.Attrs["delivery"] is Value.Text { V: "next" }, Author = (change.Attrs["author"] as Value.Text)?.V,
                            Files = (change.Attrs[FilesAttr] as Value.Text)?.V }) },
                Cleared => this with { Owed = Owed.RemoveAll(c => c.Id == change.Re) },
                _ => this,
            };
        }
    }
}
