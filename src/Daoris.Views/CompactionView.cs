using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>What the room the person asked for waits for, or what came of it.</summary>
public enum CompactionStage { Turn, Limit, Running, Done, Nothing, Failed, Stopped }

/// <summary>The room the person asked for in a conversation's context. Shortening that happens by itself is told by its own line alone.</summary>
public sealed record CompactionView(CompactionStage Stage)
{
    /// <summary>How full the context was and is, both as Daoris estimates it, and the whole window where its size is known.</summary>
    public long? Before { get; init; }
    public long? After { get; init; }
    public int? Window { get; init; }
    public string? Failed { get; init; }
    public Words State => new($"views.compact.{JsonNamingPolicy.CamelCase.ConvertName($"{Stage}")}");

    internal bool Open => Stage is CompactionStage.Turn or CompactionStage.Limit or CompactionStage.Running;

    /// <summary>The same one is given back while nothing about it changed.</summary>
    internal static CompactionView? Next(CompactionView? was, SessionFact fact, Session session)
    {
        if (fact is SessionFact.CompactEnded end)
            return new(end.Failed is not null ? CompactionStage.Failed : end.After < end.Before ? CompactionStage.Done : CompactionStage.Nothing)
                { Before = end.Before, After = end.After, Window = end.Window, Failed = end.Failed };
        // Whoever stops the conversation drops what was asked of it.
        if (!session.AwaitsRoom) return was is { Open: true } ? new(CompactionStage.Stopped) : was;
        var stage = session.Limits.Wait is not null ? CompactionStage.Limit : session.Shortening ? CompactionStage.Running : CompactionStage.Turn;
        return was?.Stage == stage ? was : new(stage);
    }
}
