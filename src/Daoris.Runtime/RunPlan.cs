using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>What to open before any driver call. Ready supplies the new mark for the opening fact.</summary>
public abstract record RunPlan
{
    public sealed record Failure(string Why) : RunPlan;

    public sealed record Seed(Window Window, SessionFact.RunOpened Opened, RunStart Start) : RunPlan
    {
        internal Seed Refused() => Send(Window, Opened with { How = Opening.Refused }, Start.Harness, Start.Doors);
    }

    public static RunPlan Decide(Session session, Card card, Given given, int reserve)
    {
        if (card.Resolve(given.Cast.Model) is not { } model)
            return new Failure($"no window for model {given.Cast.Model} on {given.Cast.Provider}");
        var cast = given.Cast with { Model = model.Name };
        var limit = model.Window - reserve;
        var window = session.Assemble();
        if (window.Fill > limit)
            return new Failure($"the window needs {window.Fill} tokens, past the limit of {limit}");
        if (!session.Waiting.IsEmpty && window.Fill + Window.Size(session.Entries[session.Waiting[0] - 1]) > limit)
            return new Failure($"the window with its next input is past the limit of {limit} tokens");

        var opened = new SessionFact.RunOpened(session.Id, session.Run + 1, cast, null, Opening.Cold, card.Seeding, window.Spans, limit, window.Fill);
        if (card.Resumes && session.Runs.LastOrDefault() is { Mark: { } mark } last && last.Cast == cast
            && window.PrefixLength(session.ThroughTurn ?? last.Window.SelectMany(s => s.Numbers())) is { } skip)
            return Send(window, opened with { How = Opening.Warm }, given.Harness, given.Doors, skip, mark);
        return Send(window, opened, given.Harness, given.Doors);
    }

    static Seed Send(Window window, SessionFact.RunOpened opened, Harness harness, ImmutableSortedDictionary<string, Door> doors,
        int skip = 0, string? mark = null)
    {
        var sent = skip == 0 ? window.Entries : window.Entries[skip..];
        var spans = skip == 0 ? window.Spans : EntrySpan.Of(sent);
        var plain = opened.Seeding == Seeding.Plain;
        var start = new RunStart(opened.Session, opened.Run, opened.Cast, harness, doors, plain ? [] : sent, plain ? window.Plain(skip) : null, mark);
        return new(window, opened with { Sent = spans }, start);
    }
}
