using System.Collections.Immutable;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class BranchTests
{
    [Fact]
    public void Both_conversations_lead_to_each_other_and_a_line_taken_along_leads_to_its_original_and_is_found_once()
    {
        var log = new List<(long Pos, Stored Message)>();
        var originals = 0;
        var views = new ViewService((subject, _, through) => log.Where(item => item.Pos <= through && item.Message.Message.Subject == subject),
            original: seq => { originals++; return log[(int)seq - 1].Message; });
        void Send(SessionFact fact)
        {
            log.Add((log.Count + 1, new(log.Count + 1, null, default, fact.ToMessage())));
            views.Watch.Row(new(log[^1].Message, log[^1].Pos, 0, 0, null, false, default, false));
        }
        Send(new Requested("1", "gardener", new("team"), "/work", "Plan the beds", null));
        Send(new Entered("1", new(2, Entry.Brief, "Plan the beds")));
        Send(new Entered("1", new(3, Entry.Said, "Plant the 海棠 by the gate")));
        Send(new ActIntended("1", new(1, 1, "a"), ActClass.Read, null, "beds.md", Catch.Seen));
        Send(new ActEnded("1", new(1, 1, "a"), ActEnd.Failed, new(4, Entry.ActResult, "wet soil")));
        Send(new Entered("1", new(5, Entry.Said, "I look again")));
        Send(new ActIntended("1", new(1, 1, "b"), ActClass.Read, null, "beds.md", Catch.Seen));
        Send(new ActEnded("1", new(1, 1, "b"), ActEnd.Done, new(6, Entry.ActResult, "dry soil")));
        Send(new Requested("2", "gardener", new("team"), "/work", "Try the east side", null) { From = RuntimeProtocol.Person, Origin = new("1", 6) });
        Send(new Branched("2", [new(2, 2, new(2)), new(3, 3, new(3)), new(4, 4, new(5, 4)), new(5, 5, new(6)), new(6, 6, new(8, 7))]));
        Send(new Entered("2", new(7, Entry.Message, "Try the east side", From: RuntimeProtocol.Person)));
        views.Watch.CaughtUp(log.Count);

        // A list and a search need none of the words again. Whoever opens the second one reads each line where it was first told.
        Assert.Equal("session/1", Assert.Single(views.Recall("海棠").Places).Place);
        Assert.Equal(0, originals);
        var rows = views.Open(new("session/2")).Rows.ToDictionary(r => r.Id);
        Assert.Equal(7, originals);
        Assert.Equal(("Plan the beds", "Plant the 海棠 by the gate"), (rows["session/2/entry/2"].Text, rows["session/2/entry/3"].Text));
        // The same file read twice stands as it was each time, in the stretch of work it was read in.
        foreach (var (line, soil) in new[] { ("session/2/act/taken/4", "wet soil"), ("session/2/act/taken/6", "dry soil") })
        {
            var act = views.Inspect("session/2", new(line, Mode: "act"))!.Reply!.Act!;
            Assert.Equal(("beds.md", soil), (act.Input, act.Output));
            Assert.Equal([line], Assert.Single(rows.Values, r => r.Kind == "work" && r.Children.Contains(line)).Children);
        }
        Assert.NotNull(rows["session/2/act/taken/4"].State);

        Assert.Equal(new BranchEnd("session/1", "session/1/entry/6", false), rows["session/2"].From);
        Assert.Equal(new BranchEnd("session/2", "session/1/entry/6", false), Assert.Single(rows["session/1"].Branches!));
        Assert.Equal("Try the east side", rows["session/2"].Text);
        Assert.Equal("session/1/entry/3", rows["session/2/entry/3"].Source);
        Assert.Equal("session/1/entry/4", rows["session/2/act/taken/4"].Source);
        Assert.Contains("session/2/branch", rows["place/session/2"].Children);
        Assert.Equal("session/1", Assert.Single(views.Recall("海棠").Places).Place);
    }
}
