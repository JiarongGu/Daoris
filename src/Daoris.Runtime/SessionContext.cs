using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>What the runtime adds to the account of a context (note 163): which agent it is of, and what happened over the session.</summary>
static class SessionContext
{
    /// <summary>The agent that comes, from the moment a move is written, else the one its attempt holds, else the last that worked. Every size told is of
    /// that one. Nothing makes room by itself where no attempt is held.</summary>
    public static SessionWindow Of(Session session, Given? given, Policy policy, Func<Cast, Card?> describe,
        Func<Cast, string?, AccountModels?> models)
    {
        var last = session.LastWork;
        var cast = session.Limits.Moving?.To ?? given?.Cast ?? last?.Cast;
        var card = cast is null ? null : describe(cast);
        var rules = policy.Rules(given?.Compaction);
        // One that comes has no fingerprint of its own until it is prepared.
        var account = cast is null ? null : models(cast, cast == given?.Cast ? given.AccountId : cast == last?.Cast ? last.AccountId : null);
        var size = session.Readings.SizeFor(cast ?? new(), card, rules.Reserve, account);
        return new(new ContextAccount(session.Line, size, card?.Seeding ?? last?.Seeding ?? Seeding.Native,
            session.Readings, given is null ? null : rules, session.From, session.Lessons, session.Waiting.Select(session.EntryAt)))
        {
            Cast = cast is null ? null : size.Cast,
            // What it was given at its start, or since with the person's words.
            Lessons = session.Told, Sources = session.Sources.IsEmpty ? null : session.Sources,
            ExitWait = session.ExitWait, Runs = session.Runs, Compactions = session.Compactions,
        };
    }
}
