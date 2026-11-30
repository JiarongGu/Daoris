using System.Text.Json.Serialization;

namespace Daoris.Kernel;

/// <summary>How an ask was answered: the five outcomes every answerer of a requirement ends in.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Outcome { Pass, Red, Refused, TimedOut, Broken }
