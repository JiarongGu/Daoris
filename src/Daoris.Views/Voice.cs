using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

/// <summary>Who is at work in a conversation, in one name: the maker and model its turns reported, before that the ones cast, before that its
/// role. A line already told keeps the voice it was told with, so work handed on, or a later turn that ran as another model, starts a new voice
/// instead of renaming what was done before it.</summary>
sealed class ModelVoice(string role)
{
    readonly string role = role;
    bool ended;
    public string Name { get; private set; } = role;
    /// <summary>The name is what a turn reported, no longer what was asked for.</summary>
    public bool Ran { get; private set; }
    public long Version { get; private set; }

    static string Of(string? provider, string? model) =>
        string.Join(" · ", new[] { provider, model }.Where(s => !string.IsNullOrWhiteSpace(s)));

    internal static string Of(ReaderCompletion? ran) => Of(ran?.Provider, ran?.Model);

    public ModelVoice Cast(Cast? cast, long pos)
    {
        if (!Ran && Of(cast?.Provider, cast?.Model) is { Length: > 0 } name && name != Name) (Name, Version) = (name, pos);
        return this;
    }

    public ModelVoice Report(Report.Ran? ran, bool end, long pos)
    {
        var (voice, name) = (this, Of(ran?.Provider, ran?.Model));
        if (name.Length > 0 && (!Ran || name != Name))
        {
            if (Ran && ended) voice = new(role);
            (voice.Name, voice.Ran, voice.Version) = (name, true, pos);
        }
        voice.ended |= end;
        return voice;
    }
}

/// <summary>Work moving from one voice to the next, told in the same words in the conversation it happened in and in its request.</summary>
sealed record Handover(SessionFact.Moved Move, ModelVoice From, ModelVoice To)
{
    /// <summary>Who or what moved the work on: the person, the agent, the failure of the one at work, or a limit. One that came back is told as that.</summary>
    public string Kind => Move.Back is not null ? "back" : Move.ByPerson ? "handover" : Move.ByAgent ? "agent" : Move.Failed is not null ? "failed" : "move";
    public long Version => Math.Max(From.Version, To.Version);

    // The recipient is named as it was cast until its first turn says what ran. The same model at another effort has one name, and only the effort
    // tells the two apart.
    Dictionary<string, string> Names
    {
        get
        {
            var (from, to) = (Move.From, Move.To);
            if ((from.Provider, from.Model) != (to.Provider, to.Model) || from.Effort == to.Effort) return new() { ["from"] = From.Name, ["to"] = To.Name };
            static string At(string name, string? effort) => effort is null ? name : $"{name} · {effort}";
            return new() { ["from"] = At((From.Ran ? From : To).Name, from.Effort), ["to"] = At((To.Ran ? To : From).Name, to.Effort) };
        }
    }

    public Words Detail => Move.Unfit is not null ? new("views.move.unfit", Names)
        : Move.Back is { } why ? new("views.move.back", new Dictionary<string, string>(Names) { ["why"] = why })
        : new(Move.InPlace || To.Ran ? "views.move.ran" : "views.move.opening", Names);

    /// <summary>What a conversation that is starting because of it waits for: the next one to take over, or the one it returns to.</summary>
    public Words Awaited => new(Move.Back is null ? "views.relay.opening" : "views.relay.returning", Names);
}

/// <summary>One move of a conversation from one model to the next, as its page lists them all: the line that tells of it and what that line says.</summary>
public sealed record Relayed(string Line, DateTimeOffset At, Words Words, Words Detail)
{
    /// <summary>The cast before it failed, in the words it failed with.</summary>
    public string? Failed { get; init; }
}

/// <summary>The voices of one conversation, followed from its facts.</summary>
sealed class Voices(string role)
{
    readonly string role = role;
    // Who worked under each cast that was left, for a move that goes back to one.
    readonly Dictionary<Cast, ModelVoice> left = [];
    public ModelVoice Now { get; private set; } = new(role);

    public Handover? Observe(SessionFact fact, Session session, long pos)
    {
        // A helper's start is its writer's fact too, and says nothing about who the writer is.
        if (fact.Session != session.Id) return null;
        switch (fact)
        {
            case SessionFact.Requested start: Now.Cast(start.Asked, pos); break;
            case SessionFact.Opened attempt: Now.Cast(attempt.Resolved, pos); break;
            case SessionFact.RunOpened { Summary: null } run: Now.Cast(run.Cast, pos); break;
            // The summary names its own model on its receipt. It does not take over the conversation.
            case SessionFact.TurnRan or SessionFact.TurnEnded when session.Runs is [.., { Summary: not null }]: break;
            case SessionFact.TurnRan: Now = Now.Report(session.Ran, end: false, pos); break;
            case SessionFact.TurnEnded turn: Now = Now.Report(turn.Ran, end: true, pos); break;
            case SessionFact.Moved move:
                var from = left[move.From] = Now.Cast(move.From, pos);
                // The same agent goes on where its run took the effort. A hand-over that could not be prepared goes back to the one it left.
                if (!move.InPlace) Now = move.Back is not null && left.GetValueOrDefault(move.To) is { } before ? before : new ModelVoice(role).Cast(move.To, pos);
                return new(move, from, Now);
        }
        return null;
    }
}
