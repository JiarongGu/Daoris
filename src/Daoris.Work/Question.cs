using Daoris.Kernel;

namespace Daoris.Work;

public sealed record QuestionId(string Value);

/// <summary>A question to a role's holder or to the owner. Subject is the place it is about ("machine/workspace/repository"; the
/// machine when empty), where its role is cast. One to the owner is refused at construction unless it says what it is, what yes does,
/// what no does, where to look, how it is known, who asked and on which model.</summary>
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

    /// <summary>Also run when a question is asked, so a copy made with `with` is held to the same words.</summary>
    internal void Check()
    {
        var missing = new List<(string Name, string? Value)> { ("asker", Asker), ("what", What) };
        if (ToOwner) missing.AddRange([("model", Model), ("if yes", IfYes), ("if no", IfNo), ("where to look", WhereToLook), ("how known", HowKnown)]);
        else if (string.IsNullOrWhiteSpace(Role)) missing.Add(("role", Role));
        foreach (var (name, value) in missing)
            if (string.IsNullOrWhiteSpace(value)) throw WorkWords.Refuse($"a question needs its {name}", WorkWords.RefusedField, ("field", name));
    }
}

/// <summary>How a question ended; Tier is the holder's agent kind, or `owner` when the owner answered.</summary>
public sealed record QuestionAnswer(QuestionId Id, Outcome Outcome, string Words, string By, string Tier);

/// <summary>Who a role is cast to: its agent kind and account rule, at the place the cast row names.</summary>
public sealed record Holder(string Role, string Place, string Agent, string Account);
