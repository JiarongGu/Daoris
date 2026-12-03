using System.Text.Json.Serialization;

namespace Daoris.Kernel;

/// <summary>How an ask was answered: the five outcomes every review or check of a requirement ends in.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Outcome { Pass, Red, Refused, TimedOut, Broken }

public static class Outcomes
{
    /// <summary>The outcome as the catalogue says it (`outcome.pass`, `outcome.timedout`), a part of the words that tell it, so no row carries its English name.</summary>
    public static Rows.Words Worded(this Outcome outcome) => new("outcome." + outcome.ToString().ToLowerInvariant());
}
