using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>What a panel's round came to: the words the asker reads, how it ended, the synthesiser's own words (none where the list stands as it came),
/// who wrote them and the tier that ran, and every bus request the round opened, in order.</summary>
public sealed record PanelAnswer(Outcome Outcome, string Words, string? Said, string? By, string? Tier, IReadOnlyList<string> Requests);

/// <summary>A brainstorm (D387): the asker's words to every `panel` row cast at its place, one holder an agent kind, each answering on its own in one
/// round under one deadline (the casting's turn, never past two thirds of the time left to the asker's deadline) with a list of proposals; then the
/// supervisor role's holder, given until the asker's deadline and the proposals that read, numbered P1..Pn across the lists in turn and named by no
/// maker, groups, ranks and marks the hard to reverse unverified. A holder whose list does not read answers its question `Broken` in its own words; one
/// that answered nothing usable is left out, counted and its reason said to the asker; with nobody to synthesise, the asker reads the numbered list. A
/// round its asker gives up withdraws the questions it left open.</summary>
sealed partial class Panel(Work work, Casting casting, IClock clock)
{
    public const string Role = "panel";
    const int Most = 8;

    sealed record Proposed(string? Idea, string? Reason, string? Effort, string? Risk, bool? Reversible);

    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [GeneratedRegex(@"\bP(?<n>[0-9]+)\b")]
    private static partial Regex Id();

    /// <summary>What a panel holder is told besides the question: the form of its answer.</summary>
    internal const string Instruction =
        "You sit on a panel: agents of other makers are asked the same words, each on its own. Read what you need and change nothing.\n"
        + "Make your last message begin with YES and then one JSON array of 1 to 8 proposals, each {\"idea\":\"what to do\",\"reason\":\"why it serves\","
        + "\"effort\":\"small, medium or large\",\"risk\":\"what could go wrong\",\"reversible\":true}. When you have nothing to propose, begin with NO and say why.\n";

    const string Rules = "The proposals below came from a panel asked the words above, each holder on its own, numbered across their lists. "
        + "Group the proposals that say the same; place every id in exactly one group, or leave it out with its reason. Rank the groups, best first, "
        + "and mark each group holding a proposal that is hard to reverse as unverified.\n";

    /// <summary>Why a holder's words are no list of proposals; null where they are one.</summary>
    internal static string? Unreadable(string words) => Read(words).Why;

    static (IReadOnlyList<Proposed> List, string? Why) Read(string words)
    {
        var (from, to) = (words.IndexOf('['), words.LastIndexOf(']'));
        if (from < 0 || to < from) return ([], "the list does not read: it holds no JSON array");
        List<Proposed?>? list;
        try { list = JsonSerializer.Deserialize<List<Proposed?>>(words[from..(to + 1)], Web); }
        catch (JsonException e) { return ([], $"the list does not read: {e.Message}"); }
        if (list is not { Count: > 0 and <= Most }) return ([], $"the list does not read: it holds {list?.Count ?? 0} proposals, not 1 to {Most}");
        var bad = list.FindIndex(p => p is not { Idea.Length: > 0, Reason.Length: > 0, Effort.Length: > 0, Risk.Length: > 0, Reversible: not null });
        return bad < 0 ? ([.. list.OfType<Proposed>()], null) : ([], $"the list does not read: proposal {bad + 1} lacks its idea, reason, effort, risk or reversible");
    }

    public async Task<PanelAnswer> AskAsync(Question asked, Actor asker, CancellationToken ct)
    {
        var place = Casting.Normalize(asked.Place);
        var table = casting.Read();
        var holders = table.All(Role, place);
        if (holders.Count == 0) return new(Outcome.Refused, "no panel is cast here: nothing was asked", null, null, null, []);
        var (turn, round) = (clock.Now + TimeSpan.FromMinutes(table.TurnMinutes), clock.Now + (asked.Deadline - clock.Now) * 2 / 3);   // the synthesis keeps the last third
        var ids = new List<QuestionId>();
        try
        {
            foreach (var holder in holders) ids.Add(await work.AskAsync(asked with { Role = Role, ToOwner = false, Agent = holder.Agent, Deadline = turn < round ? turn : round }, asker, ct));
            var answers = await Task.WhenAll(ids.Select(id => work.AnsweredAsync(id, ct)));
            var requests = answers.SelectMany(a => a.Requests ?? []).ToList();
            var lists = answers.Where(a => a.Outcome == Outcome.Pass).Select(a => Read(a.Words).List).ToList();
            var counted = $"{lists.Count} of {holders.Count} panel holders answered" + string.Concat(answers.Where(a => a.Outcome != Outcome.Pass)
                .Select(a => $"; one left out ({a.Outcome}: {(a.Outcome == Outcome.Broken ? Unreadable(a.Words) ?? a.Words : a.Words)})"));   // a list that did not read, said by why
            if (lists.Count == 0) return new(Outcome.Broken, $"{counted}. Nothing was listed, so nothing was synthesised.", null, null, null, requests);

            var ideas = Enumerable.Range(0, lists.Max(l => l.Count)).SelectMany(i => lists.Where(l => i < l.Count).Select(l => l[i])).ToList();   // in turn: no maker's list stands together
            var listed = string.Join("\n", ideas.Select((p, i) => $"P{i + 1}: {p.Idea} (reason: {p.Reason}; effort: {p.Effort}; risk: {p.Risk}; {(p.Reversible == true ? "reversible" : "hard to reverse")})"));
            QuestionAnswer? synthesis = null;
            if (work.HolderOf("supervisor", place) is { Role: "supervisor" })
            {
                ids.Add(await work.AskAsync(asked with { Role = "supervisor", ToOwner = false, What = $"Synthesise the panel's proposals for: {asked.What}", Detail = Rules + listed, Shown = null }, asker, ct));   // until the asker's deadline
                synthesis = await work.AnsweredAsync(ids[^1], ct);
                requests.AddRange(synthesis.Requests ?? []);
            }
            if (synthesis is not { Outcome: Outcome.Pass } s)
                return new(Outcome.Pass, $"{counted}; not synthesised ({(synthesis is null ? "nobody holds the supervisor's role here" : $"{synthesis.Outcome}: {synthesis.Words}")}).\n{listed}", null, null, null, requests);
            var named = Id().Matches(s.Words).Select(m => "P" + m.Groups["n"].Value).ToHashSet();
            var unplaced = Enumerable.Range(1, ideas.Count).Select(n => $"P{n}").Where(p => !named.Contains(p)).ToList();
            return new(Outcome.Pass, $"{s.Words}\n\n{counted}." + (unplaced.Count == 0 ? "" : $" Not placed by the synthesis: {string.Join(", ", unplaced)}."), s.Words, s.By, s.Tier, requests);
        }
        finally
        {
            foreach (var id in ids) await work.TakeAnswerAsync(id, asker, CancellationToken.None);   // each read, or, its asker gone, withdrawn unanswered
        }
    }
}
