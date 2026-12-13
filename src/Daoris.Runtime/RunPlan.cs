using Daoris.Configuration;

namespace Daoris.Runtime;

/// <summary>What to open before any driver call. Ready supplies the new mark for the opening fact.</summary>
public abstract record RunPlan
{
    public sealed record Failure(string Why) : RunPlan;

    public sealed record Seed(Window Window, SessionFact.RunOpened Opened, RunStart Start) : RunPlan
    {
        internal Seed Refused() => Send(Window, Opened with { How = Opening.Refused }, Start);
    }

    public static RunPlan Decide(Session session, Card card, Given given, int reserve, string folder)
    {
        if (card.Resolve(given.Cast.Model) is not { } model)
            return new Failure($"no window for model {given.Cast.Model} on {given.Cast.Provider}");
        var cast = given.Cast with { Model = model.Name };
        var limit = model.Window - reserve;
        var window = session.Assemble(card.Seeding);
        if (window.Fill > limit)
            return new Failure($"the window needs {window.Fill} tokens, past the limit of {limit}");
        if (!session.Waiting.IsEmpty && window.Fill + Window.Native(session.Entries[session.Waiting[0] - 1]).Size > limit)
            return new Failure($"the window with its next input is past the limit of {limit} tokens");

        var opened = new SessionFact.RunOpened(session.Id, session.Run + 1, cast, null, Opening.Cold, card.Seeding, window.Spans, limit, window.Fill)
        {
            NativeRefusalReason = card.NativeRefusalReason,
        };
        var start = new RunStart(session.Id, opened.Run, cast, given.Harness, RunDoor.Offered(given), [], null, null, folder, given.Env);
        if (card.Resumes && session.Runs.LastOrDefault() is { Mark: { } mark } last && last.Cast == cast
            && window.PrefixLength(session.ThroughTurn ?? last.Window.SelectMany(s => s.Numbers())) is { } skip)
            return Send(window, opened with { How = Opening.Warm }, start, skip, mark);
        return Send(window, opened, start);
    }

    static Seed Send(Window window, SessionFact.RunOpened opened, RunStart start, int skip = 0, string? mark = null)
    {
        var plain = opened.Seeding == Seeding.Plain;
        return new(window, opened with { Sent = window.SpansAfter(skip) }, start with
        {
            Window = plain ? [] : [.. window.Entries.Skip(skip)],
            Plain = plain ? window.Plain(skip) : null,
            Mark = mark,
        });
    }
}
