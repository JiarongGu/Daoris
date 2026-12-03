using Daoris.Kernel;

namespace Daoris.Work;

public sealed record QuestionId(string Value);

///<summary>A question to a role's holder or to the owner. Subject is what it is about (a run, a line); with its asker, role and place it
/// is the question's identity. One to the owner is refused at construction unless it says what it is, what yes does, what no does,
/// where to look, how it is known, who asked and on which model, and is asked only for an act the policy classes owner.</summary>
public sealed record Question
{
    public Question(string Asker, string Model, string? Role, bool ToOwner, string What, string IfYes, string IfNo, string WhereToLook,
        string HowKnown, DateTimeOffset Deadline, string Subject)
    {
        this.Asker = Asker; this.Model = Model; this.Role = Role; this.ToOwner = ToOwner; this.What = What; this.IfYes = IfYes;
        this.IfNo = IfNo; this.WhereToLook = WhereToLook; this.HowKnown = HowKnown; this.Deadline = Deadline; this.Subject = Subject;
        Check();
    }

    public string Asker { get; init; }
    public string Model { get; init; }
    public string? Role { get; init; }
    public bool ToOwner { get; init; }
    public string What { get; init; }
    public string IfYes { get; init; }
    public string IfNo { get; init; }
    public string WhereToLook { get; init; }
    public string HowKnown { get; init; }
    public DateTimeOffset Deadline { get; init; }
    public string Subject { get; init; }
    /// <summary>Where it is about, as machine/workspace/repository (the machine when null): where its role is cast.</summary>
    public string? Place { get; init; }
    /// <summary>The act kind the policy classes `owner` that makes this the owner's; a question to the owner names one.</summary>
    public string? ActKind { get; init; }
    /// <summary>The role whose act this is, which the gate judges it for (none: any role's rules only).</summary>
    public string? Principal { get; init; }
    /// <summary>The paths the change this question is about touches, which the policy judges a landing by; <see cref="Named"/> is set where the row that made it the owner's has paths.</summary>
    public IReadOnlyList<string>? Paths { get; init; }
    public bool Named { get; init; }
    /// <summary>What the holder is also told, set apart from the asker's words (the repositories an intake may route to).</summary>
    public string? Detail { get; init; }
    /// <summary>Detail as a row may show it, where Detail holds what a row may not (a machine path): the holder is told Detail, the owner reads this; Detail itself when null.</summary>
    public string? Shown { get; init; }
    /// <summary>What an intake routes its answer by; its holder is told it in Detail.</summary>
    public Routing? Routing { get; init; }
    /// <summary>The actor that asked, recorded from the one the question was asked as: no actor of its session answers.</summary>
    [System.Text.Json.Serialization.JsonInclude]
    public string? AskerActor { get; internal init; }
    /// <summary>The actors that made the work asked about; none of their sessions answers.</summary>
    public IReadOnlyList<string>? Makers { get; init; }
    /// <summary>A check of work whose makers are not known: no holder can be told from them, so none is chosen and it stands vacant, until its exit reaches the owner.</summary>
    public bool NoChecker { get; init; }
    /// <summary>The agent kind of the one row of its role it is put to (a panel's question): its holder's failure is its answer, never a move up its line.</summary>
    public string? Agent { get; init; }
    /// <summary>What the owner decides on, as its asker wrote it (a permission ask's tool and its whole input, a landing's repository and commit, a piece's title and
    /// brief): their card shows it in a well, whole up to <see cref="EvidenceCap"/> characters; one longer is cut to that bound when asked, and
    /// <see cref="EvidenceLength"/> keeps how long it was, which the card says. With <see cref="ActKind"/> the card is said in the policy's words, never in
    /// <see cref="What"/>, which is the holder's.</summary>
    public string? Evidence { get; init; }
    /// <summary>How many characters the evidence had where it was cut to its bound; null where it is whole.</summary>
    [System.Text.Json.Serialization.JsonInclude]
    public int? EvidenceLength { get; internal init; }
    /// <summary>The bound of what a card shows of the evidence, 64 Ki characters: a safety bound, not a summary.</summary>
    public const int EvidenceCap = 64 * 1024;
    /// <summary>The places the act names, relative to the asker's copy, as the owner's card says them.</summary>
    public string? Places { get; init; }
    /// <summary>A permission ask a rule may name: with it the owner's card offers a rule for it, its pattern prefilled with the suggestion.</summary>
    public Suggestion? Suggestion { get; init; }

    /// <summary>The question as it is kept: its evidence cut to its bound (never inside a surrogate pair), saying how long it was.</summary>
    internal Question Bounded() => Evidence is { Length: > EvidenceCap } whole
        ? this with { Evidence = whole[..(char.IsHighSurrogate(whole[EvidenceCap - 1]) ? EvidenceCap - 1 : EvidenceCap)], EvidenceLength = whole.Length } : this;

    /// <summary>Also run when a question is asked, so a copy made with `with` is held to the same words.</summary>
    internal void Check()
    {
        var missing = new List<(string Name, string? Value)> { ("asker", Asker), ("what", What) };
        if (ToOwner) missing.AddRange([("model", Model), ("if yes", IfYes), ("if no", IfNo), ("where to look", WhereToLook), ("how known", HowKnown)]);
        else if (string.IsNullOrWhiteSpace(Role)) missing.Add(("role", Role));
        if (Deadline == default) missing.Add(("deadline", null));   // every wait names a timer: a question's is its deadline
        foreach (var (name, value) in missing)
            if (string.IsNullOrWhiteSpace(value)) throw WorkWords.Refuse($"a question needs its {name}", WorkWords.RefusedField, ("field", name));
    }
}

/// <summary>How a question ended; Tier is what the answering session reported (`owner` for the owner); Requests the bus requests it opened, in order, whose rows
/// stand under a call that asked it. Reason is set where Daoris read the answer rather than its answerer saying it (`unreadable`, `repeated`, `broke`) or ended it
/// itself: at its deadline (`deadline`), or where the one holder a panel's question was put to could not answer (its reason, as <see cref="Tried"/> words it). The
/// row says it by the catalogue's `work.answer.&lt;reason&gt;`, never by the words, which are the asker's to read.</summary>
public sealed record QuestionAnswer(QuestionId Id, Outcome Outcome, string Words, string By, string? Tier, IReadOnlyList<string>? Requests = null, string? Reason = null);

/// <summary>A holder a question could not stand at, and why, as a reason the catalogue words (`work.tried.<reason>`): nobody is cast there (`unset`), the casting
/// cannot be read (`unreadable`), its run was refused (`refused`), ran out of time (`timed-out`), did not start (`not-started`) or failed (`fault`), or no
/// answer came within its turn (`turn`).</summary>
public sealed record Tried(string Role, string Place, string Reason, string? Agent = null);

/// <summary>Who a role is cast to: its agent kind and account rule (`any` or an account), the model and effort it asks for when the row
/// names them and its harness mode (`own`, the default: none is set; `full`: its full access; `ask`: its ask mode, whose asks the judge answers), at the place the
/// cast row names.</summary>
public sealed record Holder(string Role, string Place, string Agent, string Account, string? Model = null, string? Effort = null, string Mode = "own");
