using System.Collections.Immutable;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using Daoris.Views.Display;

namespace Daoris.Example.Journal;

/// <summary>The journal as the person reads it: the latest result, every earlier one in a table, and the days they fell on. It
/// folds the record by itself, so it shows the same whether or not the service beside it runs.</summary>
static class JournalDisplay
{
    /// <summary>How many of the latest entries and of the latest first sessions it lays out. The service answers with all of them.</summary>
    const int Entries = 200, Roots = 40;

    /// <summary>A session as it began, and what came of it once it finished.</summary>
    sealed record Page(string Session, string Role, string Brief, DateTimeOffset Began, string? Parent = null)
    {
        public DateTimeOffset? Ended { get; init; }
        public string? Result { get; init; }
        public string? Failed { get; init; }
        public string Place => $"session/{Session}";
        public Tone Tone => Ended is null ? Tone.Live : Failed is null ? Tone.Good : Tone.Bad;
        public Phrase Title => Brief.Split('\n', 2)[0] is { Length: > 72 } line ? line[..72] + "…" : Brief.Split('\n', 2)[0];
    }

    public static readonly DisplaySource Source = DisplaySource.Follow("journal", [RuntimeProtocol.Requested, RuntimeProtocol.Closed],
        ImmutableDictionary<string, Page>.Empty, Take, Draw);

    static ImmutableDictionary<string, Page> Take(ImmutableDictionary<string, Page> pages, Read read) => SessionFact.Read(read.Message.Message) switch
    {
        SessionFact.Requested start => pages.SetItem(start.Session,
            new(start.Session, start.Role, start.Brief, read.Message.At, start.Parent?.Session)),
        SessionFact.Closed end when pages.TryGetValue(end.Session, out var page) => pages.SetItem(end.Session,
            page with { Ended = read.Message.At, Result = end.Result, Failed = end.Failed }),
        _ => pages,
    };

    static Panel? Draw(ImmutableDictionary<string, Page> pages)
    {
        Page[] finished = [.. pages.Values.Where(p => p.Ended is not null).OrderByDescending(p => p.Ended)];
        if (finished is not [var latest, ..]) return null;
        var kept = finished.Count(p => p.Failed is null);
        var helpers = pages.Values.Where(p => p.Parent is not null).OrderBy(p => p.Began).ToLookup(p => p.Parent!);
        var days = finished.GroupBy(p => p.Ended!.Value.UtcDateTime.Date).OrderBy(day => day.Key).TakeLast(14).ToArray();
        return new(Say("Journal", "日志"),
            Show.Text(latest.Result ?? latest.Failed ?? ""),
            Show.Actions(new Link(Say("Open this session", "打开这次会话"), latest.Place, Main: true)),
            Show.Stats(
                new Stat(Say("Finished", "已完成"), kept) { Trend = [.. days.Select(day => (double)day.Count())] },
                new Stat(Say("Failed", "失败"), finished.Length - kept, Tone: finished.Length > kept ? Tone.Bad : Tone.Plain),
                new Stat(Say("Last one took", "最近一次用时"), latest.Ended!.Value - latest.Began)),
            Show.Tabs(
                (Say("Entries", "条目"), Show.Table(
                    [new(Say("Session", "会话")), new(Say("Role", "角色")), new(Say("Finished", "结束")), new(Say("Took", "用时"), Align.End)],
                    [.. finished.Take(Entries).Select(p => new Line(p.Title, p.Role, p.Ended!.Value, p.Ended.Value - p.Began) { To = p.Place })])),
                (Say("Who started whom", "协作关系"), Show.Tree(
                    [.. pages.Values.Where(p => p.Parent is null || !pages.ContainsKey(p.Parent)).OrderByDescending(p => p.Began).Take(Roots).Select(Branch)]))))
        {
            Summary = latest.Title, Tone = latest.Tone, Place = "home", Target = latest.Place,
        };

        Node Branch(Page page) => new(page.Title, [.. helpers[page.Session].Select(Branch)])
            { Note = page.Role, Tone = page.Tone, To = page.Place };
    }

    static Phrase Say(string everyone, string chinese) => new Phrase(everyone).In("zh-Hans", chinese);
}
