using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// A question its writer never heard back on (note 118). The answers that came go on with the task (note 121). One that did not come is said to be open, so
// whoever goes on neither waits for it nor takes silence for an answer.
public sealed partial class BoardTests
{
    async Task Puts(string session, string act, object question, long? to = null, string door = AskDoor)
    {
        await Intends(session, act, JsonSerializer.Serialize(question), door);
        if (to is not null) await runtime.SendAdmittedAsync(new SessionFact.ActEnded(session, ActOf(act), ActEnd.Done, new(9, Entry.ActResult, $"{to}"), to).ToMessage());
    }

    [Fact]
    public async Task Whoever_goes_on_is_told_which_questions_have_no_answer_yet_and_a_reader_is_not()
    {
        const string Lift = "Is the lift working?", Door = "Who opens the door?", Tea = "Is there tea?", Chairs = "Count the chairs.", Floor = "Which floor is it?";
        await Leading("w1");
        // One waited for nobody who came, one ended with its writer, and one nobody could take, which the writer was told there and then.
        await Puts("w1", "1", new { text = Lift, session = "7" }, 70);
        await runtime.SendAdmittedAsync(new SessionFact.Answered("w1", 70, Kinds.TimedOut, new(10, Entry.Answer, "Answer to 70\nNobody took the question in time.")).ToMessage());
        await Puts("w1", "2", new { text = Door, role = "reviewer" });
        await runtime.SendAdmittedAsync(new SessionFact.Requested("c1", "reviewer", new(), "/agent-home/copies/room", Door, null, new("w1", ActOf("2")))
            { Colleague = true }.ToMessage());
        await Puts("w1", "3", new { text = Tea, role = "cook" });
        await Results("w1", "3", ActEnd.Refused, "nobody here takes questions for cook");
        await Puts("w1", "4", new { brief = Chairs }, door: HelperDoor);
        await runtime.SendAdmittedAsync(new SessionFact.Requested("h1", "writer", new(), "/agent-home/copies/room", Chairs, null, new("w1", ActOf("4"))).ToMessage());
        await Puts("w1", "5", new { text = Floor, role = "reviewer" }, 71);
        await runtime.SendAdmittedAsync(new SessionFact.Answered("w1", 71, WorkAnswer, new(11, Entry.Answer, "Answer to 71\nThe third.")).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: LeaseEnded).ToMessage());
        // Whoever it had brought in ends with it.
        foreach (var (child, act) in new[] { ("c1", "2"), ("h1", "4") })
        {
            await runtime.SendAdmittedAsync(new SessionFact.Closed(child, Failed: "the parent ended").ToMessage());
            await runtime.SendAdmittedAsync(new SessionFact.ActEnded("w1", ActOf(act), ActEnd.Refused, new(12, Entry.Answer, $"Answer to {child}\nIt could not answer.")).ToMessage());
        }

        var second = await Begin(await Take(runtime, Start), "w2");
        var open = Proves(second, Lift);
        Assert.NotNull(open);
        foreach (var question in new[] { Door, Chairs }) Assert.Equal(open, Proves(second, question));
        foreach (var settled in new[] { Tea, Floor }) Assert.Null(Proves(second, settled));

        // The same question answered since is open no more.
        await Puts("w2", "1", new { text = Lift, session = "8" }, 72);
        await runtime.SendAdmittedAsync(new SessionFact.Answered("w2", 72, WorkAnswer, new(10, Entry.Answer, "Answer to 72\nFrom Friday.")).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Failed: LeaseEnded).ToMessage());
        var third = await Begin(await Take(runtime, Start), "w3");
        Assert.Null(Proves(third, Lift));
        Assert.Equal(open, Proves(third, Door));

        var reading = await Drafted("w3", Notice, "r1");
        foreach (var question in new[] { Door, Chairs }) Assert.DoesNotContain(question, reading);
    }
}
