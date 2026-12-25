using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>What an agent asks a role or a session. The deadline is until when someone has to take it. Whoever has taken it is waited for.</summary>
public sealed record Question(string Text, DateTimeOffset? Deadline, string? Role, string? Session)
{
    internal string? Key { get; init; }
    /// <summary>Where the record has it on its way under that key.</summary>
    internal long SentAt { get; init; }
    /// <summary>The one meant, where not just anyone of the role will do.</summary>
    public string? Companion { get; init; }
    /// <summary>The files that go along, by the names the asker has for them.</summary>
    public IReadOnlyList<string>? Materials { get; init; }
    /// <summary>Those files, as whoever has the question hears of them.</summary>
    internal IReadOnlyList<NamedFile>? With { get; init; }

    // What the asker hears where no answer came. It says what happened and leaves the next step to the agent.
    const string Next = " Go on with what you know, or ask someone else.";
    internal const string Late = "Nobody took the question in time." + Next, Gone = "The one asked stopped before answering." + Next,
        Silent = "It ended without a word." + Next;

    internal static void Check(JsonElement args)
    {
        if (string.IsNullOrWhiteSpace(args.GetProperty("text").GetString())) throw new JsonException("ask needs text: what you want to know");
        if (args.TryGetProperty("role", out _) == args.TryGetProperty("session", out _))
            throw new JsonException("ask needs exactly one of role and session");
        if (args.TryGetProperty("companion", out _) && !args.TryGetProperty("role", out _)) throw new JsonException("name the role a companion is asked in");
        if (!args.TryGetProperty("deadline", out var deadline)) return;
        if (!deadline.TryGetDateTimeOffset(out _) || deadline.GetString() is not { Length: > 10 } at || !at.AsSpan(11).ContainsAny('Z', '+', '-'))
            throw new JsonException("a deadline is an absolute time with an offset; leave it out to wait the usual time");
    }

    internal static Question Read(string body)
    {
        var question = JsonSerializer.Deserialize<Question>(body, SessionFact.Wire)!;
        // Agents see one another's words signed session:12.
        return question.Session is { } named && named.StartsWith(RuntimeProtocol.SessionPrefix, StringComparison.Ordinal)
            ? question with { Session = named[RuntimeProtocol.SessionPrefix.Length..] } : question;
    }

    /// <summary>Which files went, each as the asker knows it and whose it is, since one bare name can mean its own file today and another's tomorrow.</summary>
    internal static string Receipt(string id, IReadOnlyList<NamedFile>? along, string self) =>
        $"Question {id} registered{(along is null ? "" : $" with {string.Join("; ", along.Select(f => f.Sent + (f.From == self ? ", from your folder" : f.Origin)))}")}. "
        + "Keep this question id. The answer or a failure will reach you automatically in a later turn here. "
        + "If you need it to proceed, end this turn now. Sleeping or polling keeps the answer queued.";

    /// <summary>What an answer begins with: which question it is for, and whom to ask for more. The agent reads it. The page and the evidence a task keeps leave
    /// this one line out.</summary>
    internal static string Headed(string id, string? by, string text) => $"Answer to {id}" + (by is null ? "" : $" (for more, ask session \"{by}\")") + "\n" + text;

    internal static Input Answered(long id, Answer answer)
    {
        if (answer.Reply?.Message is { Kind: RuntimeProtocol.WorkAnswer } reply)
            return new Input.Reply(id, reply.Kind, Worded(reply.Body))
            {
                By = (reply.Attrs[RuntimeProtocol.AnsweredByAttr] as Value.Text)?.V,
                Files = RuntimeService.FilesOf(reply),
            };
        // The kernel closes what an ended attempt had taken up as interrupted, and what it never took as ended with it.
        if (answer.Word == Kinds.Ended) return new Input.Unread(id);
        if (answer.Word is null or Kinds.Interrupted) return new Input.Reply(id, Kinds.Interrupted, Gone);
        return new Input.Reply(id, answer.Word, answer.Word == Kinds.TimedOut ? Late : Machine.Why(answer));
    }

    static string Worded(string? answer) => string.IsNullOrWhiteSpace(answer) ? Silent : answer;

    /// <summary>What a colleague started for a question brought back.</summary>
    internal static string From(SessionFact.Closed close) =>
        close.Failed is { } why ? $"It could not answer: {why}.{Next}" : Worded(close.Result);
}

/// <summary>The one a question starts where nobody of the role is free: under its own role, at its own place, with the guidance that holds there.</summary>
internal sealed record Colleague(string Role, Place Place, ImmutableArray<Lesson> Lessons)
{
    /// <summary>Who takes the role up for it, where the question names someone.</summary>
    public string? Companion { get; init; }
    /// <summary>The one who answered before and is asked on. This one takes along all that was said there.</summary>
    public BranchPoint? From { get; init; }

    internal static Colleague? Read(Message? answer) =>
        answer is { Body: { Length: > 0 } body } ? JsonSerializer.Deserialize<Colleague>(body, SessionFact.Wire) : null;

    // What it is there for closes its instructions. The question itself stands alone, in the asker's words.
    internal static string Told(string asker, bool again) =>
        $"\n\n{RuntimeProtocol.SessionPrefix}{asker} turned to you with the " + (again
            ? "last question below. What stands before it is what you were asked earlier, what you looked at and what you answered. Go on from there, and look"
                + " again where something may have changed since, or where a summary or a shortened result leaves out what the answer rests on. The asker waits"
                + " for your answer."
            : "question below and waits for your answer.")
        + " Your last words are the answer it is given. What is long, or made to be used, goes along as a file: call hand_back with the answer in short and the"
        + $" paths of the files. Where the question leaves something open that only it can say, ask session \"{asker}\".";
}

public sealed partial class RuntimeService
{
    /// <summary>Who takes a question: someone already there, a colleague to start for it, or nobody, which is said at once instead of waited for.
    /// A role starts only those it may hand work to.</summary>
    (Colleague? Starts, string? Nobody) Taker(Session asker, Question question, Consumer? sender)
    {
        var sessions = Table();
        const string Prefix = RuntimeProtocol.SessionPrefix;
        Session? past = null;
        if (question.Session is { } to)
        {
            past = LastWith(asker, to, sessions);
            // A colleague ends with its answer. Asked on, it takes up its role again where it was, under the same rules as anyone brought in for a question.
            if (past is not { Colleague: true, Ended: true, LastWork: not null })
                return (null, to == asker.Id ? "that is your own session"
                    : past is not { } target ? $"there is no session {to}"
                    : target.Ended ? $"{Prefix}{to} has ended and can answer nothing more"
                    : target.Inactive ? $"{Prefix}{to} is stopped and answers nothing until the person goes on with it"
                    : target.ReadOnly ? $"{Prefix}{to} reads work independently and takes no questions"
                    // It ends with the answer it is on, so nothing waits behind that. Only those who work for that answer reach it meanwhile.
                    : target.Colleague && Above(asker, sessions).All(s => s.Id != target.Id)
                        ? $"{Prefix}{target.Id} is still answering. Ask it more once that answer is there, or ask {target.Role} by role for someone else now"
                    : target.TakenQuestion is not null && Waits(target, asker, sessions, [])
                        ? $"{Prefix}{to} waits for you before it can take anything else. Answer with what you have and say what is still open" : null);
            for (var self = asker; self.Origin is { } origin && sessions.TryGetValue(origin.Session, out self);)
                if (self.Id == past.Id) return (null, $"{Prefix}{past.Id} is you, earlier. What was said there stands above");
        }

        var (role, who) = past is null ? (question.Role!, question.Companion) : (past.Role, past.Companion);
        if (who is not null && (who == asker.Companion ? "that is you" : Mate.Missing(sender, who)) is { } wrong) return (null, wrong);
        // Whoever is free answers for the role. Someone in particular is asked themselves.
        var serving = who is not null || past is not null ? [] : sessions.Values.Where(s => s.Id != asker.Id && s.Serves && !s.Inactive && s.Role == role).ToArray();
        if (serving.Any(s => s is { Listening: true, TakenQuestion: null, Limits.Wait: null })) return default;
        string[] named = sender?.Attrs["delegates"] is Value.Texts delegates ? [.. delegates.V] : [];
        if (Near(asker.Place, role, named) is { } place)
        {
            // Everyone a question has gone through waits for the answer. Another of the same role would only pass it round, but someone in particular
            // has a view of their own until they are the one who waits.
            Session[] above = [.. Above(asker, sessions)];
            if (above is [var first, ..] && (who is not null ? above.FirstOrDefault(s => s.Companion == who) : asker.Role == role ? first : above.FirstOrDefault(s => s.Role == role)) is { } there)
                return (null, $"{Prefix}{there.Id} waits for your answer already. Ask that session where only it can say, or answer with what you have");
            lock (gate) return (new(role, place, guidance.At(place.Workspace, place.Repository, role, who))
                { Companion = who, From = past is null ? null : new(past.Id, past.Entries.Max(e => e.N)) }, null);
        }
        // One at work takes it when it is done, and one still to come where the asker said how long that is worth.
        if (serving.Length > 0 || who is null && past is null && question.Deadline is not null) return default;
        string[] others = [.. named.Select(RoleOf).Distinct().Order(StringComparer.Ordinal)];
        return (null, others.Contains(role) ? $"{role} works elsewhere for you. Hand it a part there with split, if you have the tool"
            : $"nobody here takes questions for {role}. " + (others.Length == 0 ? "" : $"You can ask {string.Join(", ", others)}. ")
                + $"Ask a session by its id, or start a helper with {RuntimeProtocol.HelperDoor}");
    }

    // Whoever asks on means the one they know by any of its answers, so what the two said last goes along too. What others asked it since is not theirs.
    // One that ended before it worked read nothing and said nothing, so the one before it is still the last.
    static Session? LastWith(Session asker, string id, ImmutableDictionary<string, Session> sessions)
    {
        var at = sessions.GetValueOrDefault(id);
        while (at is { Colleague: true } && sessions.Values.Where(s => s.Colleague && s.Parent!.Session == asker.Id && s.Origin?.Session == at.Id
                && s is not { Ended: true, LastWork: null })
            .MaxBy(s => s.RequestedAt) is { } next) at = next;
        return at;
    }

    // Its session ended with its answer, so these are the same lines whenever the question's start is written, after a restart too.
    Branch? AskedOn(Answer answer) => Colleague.Read(answer.Reply?.Message) is { From: { } from } ? new(Table()[from.Session], from.Entry, from.Instead) : null;

    static string RoleOf(string target) => target[(target.IndexOf('/') + 1)..];

    // A colleague works beside the asker wherever the role allows it there, else at the one other workspace named for it. Another repository's
    // work needs that repository's own copy, which a part has and a question does not.
    static Place? Near(Place here, string role, string[] named)
    {
        if (named.Contains(Configuration.Delegate.Target(here.Workspace, role)) || named.Contains(Configuration.Delegate.Target(here.Workspace, role, here.Repository, here.Room))
            || here is { Workspace: { } workspace, Repository: not null } && named.Contains(Configuration.Delegate.ProjectsTarget(workspace, role))
            || (here.Workspace ?? here.Repository) is not null && named.Contains(Configuration.Delegate.ProjectsTarget(null, role))) return here;
        return named.Where(target => RoleOf(target) == role).Select(target => target[..target.IndexOf('/')]).Where(at => at.Length > 0 && !at.Contains('\\'))
            .ToArray() is [var one] ? new(one) : null;
    }

    // Whoever waits for this session's words: the one that started it and the one whose question it has in hand, and so on up.
    IEnumerable<Session> Above(Session session, ImmutableDictionary<string, Session> sessions)
    {
        var seen = new HashSet<string> { session.Id };
        var next = new Queue<Session>([session]);
        while (next.TryDequeue(out var at))
            foreach (var id in (string?[])[at.Parent?.Session, Asker(at)])
                if (id is not null && seen.Add(id) && sessions.TryGetValue(id, out var waiter))
                {
                    yield return waiter;
                    next.Enqueue(waiter);
                }

        string? Asker(Session at) => at.TakenQuestion is not null && LifeOf(at.Id)?.Work?.Message.Message.Re is { } question
            ? sessions.Values.FirstOrDefault(s => s.Questions.ContainsKey(question))?.Id : null;
    }

    // Whether what the one has in hand cannot go on before the other is done. Only an answer someone waits for keeps a session from taking the next.
    bool Waits(Session at, Session on, ImmutableDictionary<string, Session> sessions, HashSet<string> seen)
    {
        if (!seen.Add(at.Id)) return false;
        var asked = at.Questions.Where(q => at.Parent is not null || at.Needs.ContainsKey(q.Key.ToString(CultureInfo.InvariantCulture)))
            .Select(q => q.Value.Session ?? living.FirstOrDefault(l => l.Value.Work?.Message.Message.Re == q.Key).Key);
        return asked.Concat(at.Open.Values.Select(a => a.Child)).OfType<string>().Select(id => sessions.GetValueOrDefault(id)).OfType<Session>()
            .Where(next => next.Parent is not null || next.TakenQuestion is not null)
            .Any(next => next.Id == on.Id || Waits(next, on, sessions, seen));
    }

    async Task<Input> RouteAsync(Session sender, long id, Task before, CancellationToken ct)
    {
        var question = sender.Questions[id];
        var (text, by, role, session) = question;
        long? about = null;
        var kind = RuntimeProtocol.WorkAsk;
        var deadline = by ?? clock.GetUtcNow() + policy.Answering;
        var left = deadline - clock.GetUtcNow();
        Input.Reply Timeout() => new(id, Kinds.TimedOut, Question.Late);
        if (left <= TimeSpan.Zero) return Timeout();
        if (role is not null)
        {
            var profile = await Configured(ConfigurationService.Explain, sender.Id, sender.Attempt, role, sender.Place, ct).ConfigureAwait(false);
            if (profile.Reply?.Message is not { Kind: ConfigurationService.Explained } given)
                return new Input.Reply(id, Kinds.Refused, profile.Reply?.Message.Text ?? Machine.Why(profile));
            var kinds = Given.FromBody(given.Body).Queues.Values.Distinct().ToArray();
            kind = kinds is [var one] && !Glob.Wild(one) ? one : $"work.ask.{role}@1";
        }
        else
        {
            async Task<long?> There()
            {
                await before.ConfigureAwait(false);
                return (await AttemptAsync(session!).ConfigureAwait(false))?.Agent.Consumer;
            }
            try { about = await There().WaitAsync(left, clock, ct).ConfigureAwait(false); }
            catch (TimeoutException) { return Timeout(); }
            if (about is null) return new Input.Reply(id, Kinds.Interrupted, Question.Gone);
        }
        var (words, files) = Handing.Told(text, question.With);
        // A key is good for one request. Sent again to the attempt that follows, the question needs its own.
        var key = question.Key is null ? FormattableString.Invariant($"question/{id}") : FormattableString.Invariant($"question/{id}/{about}");
        return deadline <= clock.GetUtcNow() ? Timeout() : new Input.Routed(id, new Message(kind, (role ?? session)!)
        {
            Request = true, About = about, Re = id, Deadline = deadline, Body = words, Key = key,
            Attrs = KeptFile.Write(files) is { } along ? Attrs.None.With(RuntimeProtocol.FilesAttr, along) : Attrs.None,
        });
    }
}
