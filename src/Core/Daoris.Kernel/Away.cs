using System.Text.Json.Nodes;

namespace Daoris.Kernel;

/// <summary>A reader that is not coming back for now (note 100). Only whoever looks after a consumer knows that, and says so with `kernel.consumer.away`. The
/// kernel then keeps no request waiting for it: one nobody else can take is refused at once, with the reason, so its sender may ask again or elsewhere. Nothing
/// of such a request had begun. Its groups stay, with their place in the record and every plain message, for when it is back.</summary>
public static partial class Core
{
    /// <summary>Why a consumer reads nothing now, itself or one it descends from being away. None where it may read.</summary>
    static string? Gone(State s, long consumer) =>
        s.Away.IsEmpty ? null : Chain(s, consumer).Select(c => s.Away.GetValueOrDefault(c.Id)).FirstOrDefault(why => why is not null);

    /// <summary>Why nobody reads a group now: its declarer is away, and no member that may read has joined it.</summary>
    static string? Gone(State s, Group group) =>
        s.Away.IsEmpty || s.Joined.Any(j => j.Value.Contains(group.Name) && Gone(s, j.Key) is null) ? null : Gone(s, group.Declarer);

    static string NoReader(string kind, string why) => $"no one reads {kind} now: {why}";

    /// <summary>Why no one can read a message of this kind, or take it where it is a request. None where someone can.</summary>
    static string? Nobody(State s, string kind, long? about, bool request)
    {
        if (about is { } one) return !s.Live(one) ? $"no live consumer {one}" : request && Gone(s, one) is { } left ? NoReader(kind, left) : null;
        if (!request) return null;
        var nobody = $"no taking group reads {kind}";
        foreach (var group in s.Taking(kind))
            if (Gone(s, group) is { } why) nobody = NoReader(kind, why);
            else return null;
        return nobody;
    }

    /// <summary>Whether someone who may read still has an untaken request before them.</summary>
    static bool StillRead(State s, OpenRequest r) => r.About is { } about ? Gone(s, about) is null
        : s.Groups.Values.Any(g => g.Takes && Gone(s, g) is null && s.Rows(new(g.Name)).ContainsKey(r.Pos));

    /// <summary>It may name a consumer of an earlier run, whose groups nobody has declared since.</summary>
    static (long?, string?) SetAway(State s, Changes x, JsonObject b, DateTimeOffset now)
    {
        if (Number(b, "consumer") is not { } id || !s.Consumers.ContainsKey(id)) return (null, "an away names a consumer there is or was");
        var why = Text(b, "reason") is { Length: > 0 } reason ? reason : "its reader is away";
        s.Away = s.Away.SetItem(id, why);
        foreach (var r in s.Requests.Values.Where(r => !r.Taken).OrderBy(r => r.Seq).ToList())
            if (s.Requests.ContainsKey(r.Seq) && !StillRead(s, r)) Interrupt(s, x, r, now, NoReader(r.Kind, why), [], begun: false);
        return (id, null);
    }

    /// <summary>A consumer that sends or reads is there again, and so is each it descends from.</summary>
    static void Back(State s, long consumer)
    {
        if (!s.Away.IsEmpty) s.Away = s.Away.RemoveRange(Chain(s, consumer).Select(c => c.Id));
    }
}
