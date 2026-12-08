using Daoris.Kernel;

namespace Daoris.Work;

public record QuestionId(string Value);

/// <summary>A question asked: its id, and the id of the bus request opened with it, which its asker waits on and ends to withdraw it.</summary>
public sealed record Asked(string Value, string Request) : QuestionId(Value);

///<summary>A question to a role's holder or to root. Subject is what it is about (a run, a session); with its asker, role and place it
/// is the question's identity. One to root is refused at construction unless it says what it is, what yes does, what no does,
/// where to look, how it is known, who asked and on which model, and is asked only for an act the policy classes root.</summary>
public sealed record Question
{
    /// <summary>The act a builder's `say` is: a word for its supervisor, whose card shows the words as written (its evidence) and says in the catalogue's words what a yes and a no tell the builder.</summary>
    public const string Say = "line.say";

    public Question(string Asker, string Model, string? Role, bool ToRoot, string What, string IfYes, string IfNo, string WhereToLook,
        string HowKnown, DateTimeOffset Deadline, string Subject)
    {
        this.Asker = Asker; this.Model = Model; this.Role = Role; this.ToRoot = ToRoot; this.What = What; this.IfYes = IfYes;
        this.IfNo = IfNo; this.WhereToLook = WhereToLook; this.HowKnown = HowKnown; this.Deadline = Deadline; this.Subject = Subject;
        Check();
    }

    public string Asker { get; init; }
    public string Model { get; init; }
    public string? Role { get; init; }
    public bool ToRoot { get; init; }
    public string What { get; init; }
    public string IfYes { get; init; }
    public string IfNo { get; init; }
    public string WhereToLook { get; init; }
    public string HowKnown { get; init; }
    public DateTimeOffset Deadline { get; init; }
    public string Subject { get; init; }
    /// <summary>Where it is about, as machine/workspace/repository (the machine when null): where its role is cast.</summary>
    public string? Place { get; init; }
    /// <summary>The act kind the policy classes `root` that makes this root's; a question to root names one.</summary>
    public string? ActKind { get; init; }
    /// <summary>The role whose act this is, which the gate judges it for (none: any role's rules only).</summary>
    public string? Principal { get; init; }
    /// <summary>The paths the change this question is about touches, which the policy judges a landing by; <see cref="Named"/> is set where the row that made it root's has paths.</summary>
    public IReadOnlyList<string>? Paths { get; init; }
    public bool Named { get; init; }
    /// <summary>What the holder is also told, set apart from the asker's words (a panel's rules and lists).</summary>
    public string? Detail { get; init; }
    /// <summary>The actor that asked, recorded from the one the question was asked as: its session is the one that made the work asked about, and no actor of it answers.</summary>
    [System.Text.Json.Serialization.JsonInclude]
    public string? AskerActor { get; internal init; }
    /// <summary>A decision code could not make (root's card): no holder is chosen, so it stands vacant until its exit reaches root.</summary>
    public bool NoChecker { get; init; }
    /// <summary>The agent kind of the one row of its role it is put to (a panel's question): its holder's failure is its answer, never a vacancy.</summary>
    public string? Agent { get; init; }
    /// <summary>What root decides on, as its asker wrote it (a permission ask's tool and its whole input, a landing's repository and commit, a piece's title and
    /// brief): their card shows it in a well, whole up to <see cref="EvidenceCap"/> characters; one longer is cut to that bound when asked, and
    /// <see cref="EvidenceLength"/> keeps how long it was, which the card says. With <see cref="ActKind"/> the card is said in the policy's words, never in
    /// <see cref="What"/>, which is the holder's.</summary>
    public string? Evidence { get; init; }
    /// <summary>How many characters the evidence had where it was cut to its bound; null where it is whole.</summary>
    [System.Text.Json.Serialization.JsonInclude]
    public int? EvidenceLength { get; internal init; }
    /// <summary>The bound of what a card shows of the evidence, 64 Ki characters: a safety bound, not a summary.</summary>
    public const int EvidenceCap = 64 * 1024;
    /// <summary>The places the act names, relative to the asker's copy, as root's card says them.</summary>
    public string? Places { get; init; }
    /// <summary>The tool a permission ask names, which its headline says (a command, files edited, or the tool by name); none says a command.</summary>
    public string? Tool { get; init; }
    /// <summary>A permission ask a rule may name: with it root's card offers a rule for it, its pattern prefilled with the suggestion.</summary>
    public Suggestion? Suggestion { get; init; }
    /// <summary>When a permission this act had ended (read from the gate's dead rule): the card's detail begins by saying so.</summary>
    public DateTimeOffset? Ended { get; init; }

    /// <summary>The question as it is kept: its evidence cut to its bound, saying how long it was.</summary>
    internal Question Bounded() => Evidence is { Length: > EvidenceCap } whole ? this with { Evidence = Cut(whole), EvidenceLength = whole.Length } : this;

    /// <summary>A text as a card's well holds it: whole up to <see cref="EvidenceCap"/>, past it cut to that bound (never inside a surrogate pair).</summary>
    internal static string Cut(string text) => text.Length <= EvidenceCap ? text : text[..(char.IsHighSurrogate(text[EvidenceCap - 1]) ? EvidenceCap - 1 : EvidenceCap)];

    /// <summary>Also run when a question is asked, so a copy made with `with` is held to the same words.</summary>
    internal void Check()
    {
        var missing = new List<(string Name, string? Value)> { ("asker", Asker), ("what", What) };
        if (ToRoot) missing.AddRange([("model", Model), ("if yes", IfYes), ("if no", IfNo), ("where to look", WhereToLook), ("how known", HowKnown)]);
        else if (string.IsNullOrWhiteSpace(Role)) missing.Add(("role", Role));
        if (Deadline == default) missing.Add(("deadline", null));   // every wait names a timer: a question's is its deadline
        foreach (var (name, value) in missing)
            if (string.IsNullOrWhiteSpace(value)) throw WorkWords.Refuse($"a question needs its {name}", WorkWords.RefusedField, ("field", name));
    }
}

/// <summary>How a question ended; Tier is what the answering session reported (`root` for root); Requests the bus requests it opened, in order, whose rows
/// stand under a call that asked it. Reason is set where Daoris read the answer rather than its answerer saying it (`unreadable`, `repeated`, `broke`) or ended it
/// itself: at its deadline (`deadline`), or where the one holder a panel's question was put to could not answer (its reason, as <see cref="Tried"/> words it). The
/// row says it by the catalogue's `work.answer.&lt;reason&gt;`, never by the words, which are the asker's to read.</summary>
public sealed record QuestionAnswer(QuestionId Id, Outcome Outcome, string Words, string By, string? Tier, IReadOnlyList<string>? Requests = null, string? Reason = null, string? Rule = null);

/// <summary>A holder a question could not stand at, and why, as a reason the catalogue words (`work.tried.<reason>`): nobody is cast there (`unset`), the casting
/// cannot be read (`unreadable`), its run was refused (`refused`), ran out of time (`timed-out`), did not start (`not-started`) or failed (`fault`), or no
/// answer came within its turn (`turn`).</summary>
public sealed record Tried(string Role, string Place, string Reason, string? Agent = null);
