using System.Globalization;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>What an agent of another model reads after its first input where work of the session is still with others (note 171). The questions, helpers and
/// answers belong to the session, not to the agent that asked for them, so each still comes here. The one that takes over has only to know of them.</summary>
static class Relay
{
    // Enough to know a request again. The call itself stands whole in the conversation.
    const int Shown = 200;

    internal static string? Told(Session s, Cast to, Entry input)
    {
        var relay = Handover(s, to, input);
        if (s.PreviousSubmission is null) return relay;
        const string follow = "[Your earlier hand_back was saved. Address this input and hand back the full current result, including any files that still apply.]";
        return relay is null ? follow : $"{follow}\n\n{relay}";
    }

    static string? Handover(Session s, Cast to, Entry input)
    {
        if (s.AtWork is not { } from || (from.Provider, from.Model) == (to.Provider, to.Model)) return null;
        var asked = s.Questions.Select(q => (Seq: q.Key, Line: $"question {q.Key.ToString(CultureInfo.InvariantCulture)}, to {Whom(q.Value)}: {Short(q.Value.Text)}"));
        var started = s.Open.Values.Where(a => a.Child is not null || a.Intent.Door is Session.Ask or Session.HelperStart).Select(a => (a.Seq, Line: Line(a)));
        string[] still = [.. asked.Concat(started).OrderBy(a => a.Seq).Select(a => "- " + a.Line),
            .. s.Entries.Any(e => e.Call is { Door: "split", End: ActEnd.Done }) ? ["- any part handed out with split whose result does not stand above"] : Array.Empty<string>()];
        string[] here = [.. s.Waiting.Where(n => n != input.N).Select(s.EntryAt).Where(e => e.Kind == Entry.Answer).Select(e => "- " + e.Text.Split('\n')[0])];
        var owed = s.TakenQuestion is { } question && question.Entry.N != input.N && !s.QuestionQueued ? question.Entry : null;
        if (still.Length + here.Length == 0 && owed is null) return null;

        var text = $"[Another agent, {Fitness.Name(from)}, worked on this until now. You go on in its place, and this is how things stand.]";
        if (still.Length > 0) text += $"\n\n[Still out]\n{string.Join("\n", still)}\nEach comes back here by itself, as a message to you. "
            + "Do not ask for it, start it or hand it out again. Do what does not depend on it, then end your turn.";
        if (here.Length > 0) text += $"\n\n[Already back]\n{string.Join("\n", here)}\nEach is given to you next, one a turn.";
        if (owed is not null) text += $"\n\n[Someone waits for your answer]\n{Short(owed.Text)}\nThe last words of your turn are that answer"
            + ", unless something asked for it is still out: then those of the turn that has it.";
        return text;
    }

    static string Line(OpenAct act)
    {
        var who = act.Child is { } child ? $"session {child}" : "not begun yet";
        if (act.Intent.Door == Session.HelperStart) return $"{who}, your helper: {Short(Helper.Read(act.Intent.Input).Brief)}";
        var question = Question.Read(act.Intent.Input);
        return $"{who}, your question to {Whom(question)}: {Short(question.Text)}";
    }

    static string Whom(Question question) => question.Session is { } session ? $"session {session}"
        : question.Role + (question.Companion is { } who ? $", companion {who}" : "");

    static string Short(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= Shown ? line : line[..(char.IsHighSurrogate(line[Shown - 1]) ? Shown - 1 : Shown)] + "…";
    }
}
