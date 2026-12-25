using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime;

/// <summary>Several companions in one chat with the person (note 152). Each has a session of their own, with their own role, maker, instructions and context,
/// and works where the first one does. The person's words go to whoever they name and to nobody else. One request becomes one for each of them in a single
/// commit, all told the same state of the chat, so nobody is asked late, twice or with another's answer to the same words.</summary>
public sealed partial class RuntimeService
{
    /// <summary>The request is the runtime's own, made for one of several.</summary>
    static bool Passed(Read read) => Services.From(read.Sender!) == ServicePrefix + Requests && read.Message.Message.Attrs[ThroughAttr] is not null;

    static T? Carried<T>(Message m, string name) => Text(m, name) is { } text ? JsonSerializer.Deserialize<T>(text, SessionFact.Wire) : default;
    static string Carry<T>(T value) => JsonSerializer.Serialize(value, SessionFact.Wire);
    static long? RoundOf(Message m) => m.Attrs[RoundAttr] is Value.Number { V: var number } ? (long)number : null;

    /// <summary>Whom a request to several names: those who are there by their session, then whoever joins. A receipt is asked for in this order.</summary>
    static (string[] To, Called[] Bring) Recipients(Message m) =>
        m.Kind == Start ? ([], Carried<Called[]>(m, OthersAttr) ?? []) :
        (m.Attrs[ToAttr] is Value.Texts named ? [.. named.V.Distinct()] : [], Carried<Called[]>(m, BringAttr) ?? []);
    static string PassKey(Read read, int at) => $"pass/{read.Message.Seq}/{at}";

    /// <summary>The conversations of one chat, in the order they joined, the one it began with first.</summary>
    static Session[] Members(IReadOnlyDictionary<string, Session> sessions, string circle)
    {
        var first = sessions[circle];
        return [first, .. first.Joined.Select(id => sessions[id])];
    }

    /// <summary>What passed in the chat since one of them last heard of it: each answer the others gave, and the person's words to them that this one was not
    /// given. None where there is nothing to tell. Without <paramref name="hearer"/> it is for someone who only joins now.</summary>
    static Heard? HeardBy(IReadOnlyDictionary<string, Session> sessions, string circle, Session? hearer, IReadOnlyCollection<string> also)
    {
        var members = Members(sessions, circle);
        var (since, own) = (hearer?.HeardThrough ?? 0, hearer?.Rounds.ToHashSet() ?? []);
        List<(long Seq, HeardLine Line)> said = [];
        var through = since;
        // The same words to several are one thing the person said.
        Dictionary<long, List<string>> shared = [];
        foreach (var member in members.Where(m => m.Id != hearer?.Id))
            foreach (var (seq, number) in member.Spoken)
            {
                through = Math.Max(through, seq);
                var entry = member.EntryAt(number);
                if (seq <= since || member.TakenBack.Contains(number) || entry.Round is { } mine && own.Contains(mine)) continue;
                if (entry.Kind == Entry.Said) { said.Add((seq, new(member.Called, entry.Text, member.Id, number))); continue; }
                if (entry.Round is { } round && shared.TryGetValue(round, out var told)) { told.Add(member.Called); continue; }
                List<string> to = [member.Called];
                if (entry.Round is { } first) shared[first] = to;
                said.Add((seq, new(null, Window.WithFiles(entry.Text, entry.Files), member.Id, number) { To = to }));
            }
        return said.Count == 0 && also.Count == 0 ? null : Heard.Of(through, said.OrderBy(s => s.Seq).Select(s => s.Line), also);
    }

    // Whoever is spoken to in a chat of several hears what passed there meanwhile, also where the words reached them without the others being named.
    Heard? Missed(string id)
    {
        var sessions = Table();
        if (!sessions.TryGetValue(id, out var s) || s.Circle is null && s.Joined.IsEmpty) return null;
        return HeardBy(sessions, s.Circle ?? id, s, []);
    }

    // What they are called and that the settings know them, asked before anybody is started.
    async Task<(string? Name, string? Why)> NameAsync(Called who, string id, Place place)
    {
        if (string.IsNullOrWhiteSpace(who.Role)) return (null, "whoever joins needs a role");
        var answer = await Configured(ConfigurationService.Explain, id, 0, who.Role, place, stop.Token, companion: who.Companion).ConfigureAwait(false);
        return answer.Reply?.Message is { Kind: ConfigurationService.Explained } reply
            ? (Given.FromBody(reply.Body).Named ?? who.Role, null) : (null, answer.Reply?.Message.Text ?? Machine.Why(answer));
    }

    async Task<(ImmutableArray<(Called Who, string Name)> Called, string? Why)> CalledAsync(IEnumerable<Called> asked, string id, Place place, IEnumerable<string?> here)
    {
        var present = here.OfType<string>().ToHashSet();
        var called = ImmutableArray.CreateBuilder<(Called, string)>();
        foreach (var who in asked)
        {
            var (name, why) = await NameAsync(who, id, place).ConfigureAwait(false);
            if (name is null) return ([], why);
            if (who.Companion is { } companion && !present.Add(companion)) return ([], $"{name} is already in this chat");
            called.Add((who, name));
        }
        return (called.ToImmutable(), null);
    }

    /// <summary>The start of one who joins, in the place and folder the chat is in.</summary>
    Message Joins(Read read, int at, Called who, string circle, Place place, string folder, long? round, Heard? heard)
    {
        var attrs = Attrs.None.With("role", who.Role).With("folder", folder).With(CircleAttr, circle);
        foreach (var (name, value) in (ReadOnlySpan<(string, string?)>)[("companion", who.Companion), ("workspace", place.Workspace), ("repository", place.Repository), ("room", place.Room)])
            if (value is not null) attrs = attrs.With(name, value);
        return Pass(read, at, Start, "window", attrs, round, heard);
    }

    // The words themselves go on unchanged, with their files and what tells of the person's own press. A request without a key would end with the run, so each has
    // one of its own.
    Message Pass(Read read, int at, string kind, string subject, Attrs attrs, long? round, Heard? heard)
    {
        var m = read.Message.Message;
        attrs = attrs.With(ThroughAttr, Services.Seat(read) ?? "");
        if (m.Key is { } key) attrs = attrs.With(OperationAttr, key);
        if (round is { } shared) attrs = attrs.With(RoundAttr, shared);
        if (heard is not null) attrs = attrs.With(HeardAttr, Carry(heard));
        if (Text(m, FilesAttr) is { } files) attrs = attrs.With(FilesAttr, files);
        // The kernel needs a deadline. The person has already sent these words, so time spent closed cannot expire them.
        return new(kind, subject) { Body = m.Body, Attrs = attrs, Key = PassKey(read, at), Request = true, Deadline = DateTimeOffset.MaxValue };
    }

    /// <summary>After a restart or a sleep past the lease, rejoin the whole round before checking who can hear it now.
    /// Only a reader that still holds the original receipt can publish, so a missed lookup cannot race a late first send.</summary>
    async Task<bool> RejoinRoundAsync(Read read, Message accepted)
    {
        if (read.Attempt == 1) return false;
        var (to, bring) = Recipients(read.Message.Message);
        var count = to.Length + bring.Length;
        if (count == 0) return false;
        var prior = await writes.RetryAsync(async () =>
        {
            using var unit = handle.BeginUnit();
            Task<Answer>[] pending = [.. Enumerable.Range(0, count).Select(at => unit.Rejoin(PassKey(read, at)))];
            var sent = await unit.CommitAsync().ConfigureAwait(false);
            return (pending, sent);
        }, stop.Token).ConfigureAwait(false);
        if (prior.sent[0] is { Verdict: Verdict.Unread, Seq: 0 }) return false;
        if (prior.sent.Any(s => s.Verdict is Verdict.Denied or Verdict.Unread))
            await AnswerAsync(read, Refusal(read.Message.Message, "the runtime could not recover the recipients' receipts")).ConfigureAwait(false);
        else Collect(read, accepted, prior.pending);
        return true;
    }

    async Task ConveneAsync(Read read)
    {
        var m = read.Message.Message;
        Task Denied(string why) => AnswerAsync(read, Refusal(m, why));
        if (Services.From(read.Sender!) != Person) { await Denied("only the person speaks to several in one chat").ConfigureAwait(false); return; }
        if (read.Group is null) { await Denied("send the words as a broadcast so the runtime can recover them").ConfigureAwait(false); return; }
        var (to, bring) = Recipients(m);
        if (await RejoinRoundAsync(read, Accepted(m)).ConfigureAwait(false)) return;
        if (Table().GetValueOrDefault(m.Subject) is not { Circle: null, Leased: false, Parent: null } root)
        {
            await Denied("a chat of several starts from a conversation the person opened").ConfigureAwait(false);
            return;
        }
        var (joining, unknown) = await CalledAsync(bring, root.Id, root.Place, Members(Table(), root.Id).Where(s => !s.Ended).Select(s => s.Companion)).ConfigureAwait(false);
        if (unknown is not null) { await Denied(unknown).ConfigureAwait(false); return; }
        if (to.Length + joining.Length == 0) { await Denied("it names nobody").ConfigureAwait(false); return; }
        var sessions = Table();
        foreach (var id in to)
        {
            if (sessions.GetValueOrDefault(id) is not { } s || s.Id != root.Id && s.Circle != root.Id) { await Denied($"there is no session {id} in this chat").ConfigureAwait(false); return; }
            if (Machine.Refusal(s, new Verb.Say(m.Body, Person)) is { } why) { await Denied($"{s.Called}: {why}").ConfigureAwait(false); return; }
        }
        // One state of the chat for all of them, so nobody has another's answer to these very words.
        long? round = to.Length + joining.Length > 1 ? read.Message.Seq : null;
        string[] names = [.. to.Select(id => sessions[id].Called), .. joining.Select(j => j.Name)];
        string[] Others(int at) => [.. names.Where((_, i) => i != at)];
        Message[] passed =
        [
            .. to.Select((id, i) => Pass(read, i, Say, id, Attrs.None, round, HeardBy(sessions, root.Id, sessions[id], Others(i)))),
            .. joining.Select((j, i) => Joins(read, to.Length + i, j.Who, root.Id, root.Place, root.Folder, round, HeardBy(sessions, root.Id, null, Others(to.Length + i)))),
        ];
        await SendRoundAsync(read, Machine.Nothing, passed, Accepted(m)).ConfigureAwait(false);
    }

    async Task SendRoundAsync(Read read, Machine.Step step, Message[] passed, Message accepted)
    {
        var replies = new Task<Answer>[passed.Length];
        if (!await WriteAsync(step, (unit, on) =>
        {
            for (var i = 0; i < passed.Length; i++)
            {
                var (index, answer) = unit.Forward(read.Receipt, passed[i]);
                replies[i] = answer;
                on(index, () => AnswerAsync(read, Refusal(read.Message.Message, "the runtime could not pass it on")));
            }
        }).ConfigureAwait(false)) return;
        Collect(read, accepted, replies);
    }

    /// <summary>Tell the sender once every recipient has answered. Where only some have the words, the refusal names the others as the request did, so
    /// sending again to those reaches nobody twice. The loop takes what was passed on, so this waits beside it.</summary>
    void Collect(Read read, Message accepted, Task<Answer>[] replies) => _ = Aside(read, async ct =>
    {
        var m = read.Message.Message;
        var (to, bring) = Recipients(m);
        var answers = await Task.WhenAll(replies).WaitAsync(ct).ConfigureAwait(false);
        bool Missed(int at) => answers[at].Reply?.Message.Kind is not (Queued or Started);
        var (left, absent) = (to.Where((_, i) => Missed(i)).ToArray(), bring.Where((_, i) => Missed(to.Length + i)).ToArray());
        if (left.Length + absent.Length == 0) { await AnswerAsync(read, accepted, ct).ConfigureAwait(false); return; }

        var root = Table()[accepted.Subject];
        List<string> names = [.. left.Select(id => Table()[id].Called)];
        foreach (var who in absent) names.Add((await NameAsync(who, root.Id, root.Place).ConfigureAwait(false)).Name ?? who.Companion ?? who.Role);
        // Each has said why in a refusal of its own.
        var why = answers.Where((_, i) => Missed(i)).Select(a => a.Reply?.Message.Text?.Split(" is refused: ", 2)[^1] ?? a.Reason ?? a.Word);
        var detail = string.Join("; ", names.Zip(why, (name, reason) => $"{name}: {reason}"));
        var reply = m.Kind == Start ? accepted with { Text = detail } : Refusal(m, detail);
        if (m.Kind == Start || left.Length + absent.Length < answers.Length)
        {
            var attrs = reply.Attrs;
            if (left.Length > 0) attrs = attrs.With(ToAttr, Value.List(left));
            if (absent.Length > 0) attrs = attrs.With(BringAttr, Carry(absent));
            reply = reply with { Attrs = attrs };
        }
        await AnswerAsync(read, reply, ct).ConfigureAwait(false);
    });
}
