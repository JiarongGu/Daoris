using System.Text.Json;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>Another maker takes a session over while others still work for it, or while someone waits for its answer (note 171).</summary>
public sealed class RelayTests
{
    const string Next = """{"provider":"fourth"}""";
    static string Team(string next = Next) => $$"""
        {
          "version": 1,
          "accounts": { "fourth": [{ "name": "off", "enabled": false, "env": {} }, { "name": "on", "env": {} }] },
          "doors": { "hand_over": { "kind": "act.hand_over@1", "is": "tool" } },
          "defaults": { "cast": { "provider": "scripted" } },
          "roles": {
            "builder": { "cast": { "provider": "scripted", "next": [{{next}}] }, "delegates": [{ "role": "reviewer" }] },
            "reviewer": { "cast": { "provider": "second", "next": [{{next}}] }, "delegates": [{ "role": "writer" }] },
            "writer": { "cast": { "provider": "third" } }
          }
        }
        """;

    readonly Scripted builder = Held(), reviewer = Held("second"), writer = Held("third"), other = Held("fourth");

    Task<Rig> Open(string next = Next) => Rig.Open(Team(next), null, builder, reviewer, writer, other);

    // The scripted turn ends once the call has its result.
    static void Calls(Scripted driver, string said, string door, object input, int run, int turn)
    {
        driver.Current.Text(said);
        driver.Current.Report(new Report.ActProposed(new(run, turn, door), ActClass.Door, door, JsonSerializer.Serialize(input)));
    }

    static void Says(Scripted driver, string text)
    {
        driver.Current.Text(text);
        driver.Current.End("yielded");
    }

    // Whoever was started for a session, in the role given, once their first turn runs.
    static async Task<string> Brought(Rig rig, string id, string role)
    {
        var start = (await rig.Until(m => m.Message.Kind == Requested && Rig.Body(m)["role"]!.GetValue<string>() == role
            && Rig.Body(m)["parent"]?["session"]!.GetValue<string>() == id))[^1].Message.Subject;
        await rig.Ran(start, 1);
        return start;
    }

    // Whether the role's order or the person says who takes over.
    [Theory, ClassData(typeof(Both))]
    public async Task Whoever_takes_over_learns_who_has_what_and_gets_every_answer(bool named)
    {
        builder.BeforeTurn = null;
        builder.Tools = [(Session.Ask, new { text = "Does it hold?", role = "reviewer" }), (Session.HelperStart, new { brief = "Count the boards.", provider = "third" })];
        await using var rig = await Open(named ? """{"provider":"second"}""" : Next);
        var id = await rig.Running();
        var (colleague, helper) = (await Brought(rig, id, "reviewer"), await Brought(rig, id, "builder"));
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        Assert.Equal(CarriedOut, (await (named ? rig.MoveTo(id, new("fourth", "model-that-ran")) : rig.Call(Move, id))).Reply?.Message.Kind);

        await rig.Call(Say, id, "Tell me who is working.");
        var taken = (await rig.Input(id, 2, other)).Text;
        Assert.Contains("Tell me who is working.", taken);
        Assert.Matches($"(?s){colleague}.*reviewer.*Does it hold\\?.*{helper}.*Count the boards\\.", taken);
        Says(other, "I wait for them.");
        Says(writer, "Nine.");
        Assert.EndsWith("\nNine.", (await rig.Input(id, 3, other)).Text);
        Says(other, "Nine it is.");
        Says(reviewer, "It holds.");
        Assert.Equal(Question.Headed(colleague, colleague, "It holds."), (await rig.Input(id, 4, other)).Text);
        Assert.Equal(2, rig.Record().Count(m => m.Message.Kind == Requested && Rig.Body(m)["parent"] is not null));
    }

    [Theory]
    [InlineData(Next)]
    [InlineData("""{"provider":"fourth","account":"off"}""")]
    public async Task A_question_in_hand_stays_owed_through_a_hand_over(string next)
    {
        await using var rig = await Open(next);
        var target = await rig.Running("review", role: "reviewer");
        await rig.Yield(target, reviewer.Current);
        var id = await rig.Running();
        Calls(builder, "One moment.", Session.Ask, new { text = "Does it hold?", session = target }, 1, 1);
        await rig.Ran(target, 2);
        Calls(reviewer, "The bolts are fine so far.", HandOverDoor, new { text = "The bolts are looked at, the wind is left." }, 1, 2);

        // Without another agent to take it, the first one goes on. Either way the work is not done yet.
        await rig.Ran(target, 3);
        var (now, run) = other.Starts.IsEmpty ? (reviewer, 1) : (other, 2);
        Calls(now, "Let me find out.", Session.Ask, new { text = "How strong is the wind?", role = "writer" }, run, 3);
        await Brought(rig, target, "writer");
        Says(writer, "Strong.");
        await rig.Input(target, 4, now);
        Says(now, "It holds in that wind too.");
        Assert.EndsWith("\nIt holds in that wind too.", (await rig.Input(id, 2, builder)).Text);
        Assert.Single(rig.Record(), Rig.Written(Answered, id).Invoke);
    }
}
