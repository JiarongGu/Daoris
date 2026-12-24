using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class RecallTests
{
    [Fact]
    public void A_search_reads_conversations_nobody_opened_from_the_newest_to_the_oldest_and_leads_to_the_line()
    {
        var log = new List<(long Pos, Stored Message)>();
        var views = new ViewService((subject, _, through) => log.Where(item => item.Pos <= through && item.Message.Message.Subject == subject));
        void Send(Message message)
        {
            log.Add((log.Count + 1, new(log.Count + 1, null, default, message)));
            views.Watch.Row(new(log[^1].Message, log[^1].Pos, 0, 0, null, false, default, false));
        }
        const int count = 25;
        for (var n = 1; n <= count; n++)
        {
            Send(new Requested($"s{n}", "reader", new("team", n == 1 ? "orchard" : "garden"), "/work", "Check the beds", null).ToMessage());
            Send(new Entered($"s{n}", new(1, Entry.Said, $"The 海棠 label is JR-{n}, and it dries by noon")).ToMessage());
        }
        views.Watch.CaughtUp(log.Count);

        // The words may stand apart on the line and in either case.
        var newest = views.Recall("NOON 海棠");
        Assert.Equal(("session/s25", 20, 5), (newest.Places[0].Place, newest.Places.Count, newest.Left));
        var line = Assert.Single(newest.Places[0].Lines);
        Assert.Equal(("session/s25/entry/1", "The ", "海棠"), (line.Row, line.Before, line.Match));

        // A conversation that starts between two pages is not part of the search, and none of the older ones is lost to it.
        Send(new Requested("late", "reader", new("team", "garden"), "/work", "Check the beds", null).ToMessage());
        Send(new Entered("late", new(1, Entry.Said, "海棠 at noon")).ToMessage());
        var oldest = views.Recall("noon 海棠", before: newest.Next);
        Assert.Equal(["session/s5", "session/s4", "session/s3", "session/s2", "session/s1"], oldest.Places.Select(p => p.Place));
        Assert.Equal(0, oldest.Left);
        Assert.Null(oldest.Next);
        Assert.Equal("session/s1", Assert.Single(views.Recall("海棠", "orchard").Places).Place);
        Assert.Empty(views.Recall("  ").Places);
    }
}
