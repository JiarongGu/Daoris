using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

[JsonConverter(typeof(JsonStringEnumConverter<Side>))]
enum Side { In, Out, Error, Exit }
record Line(Side Side, string Wire, string Source, byte[]? Bytes = null);
record Effect(int After, ActId Act);
record Recording(string Cli, Line[] Lines)
{
    public string[] Arguments { get; init; } = ["--session-id", "$session"];
    public Effect[] Effects { get; init; } = [];
}

record CaptureSet(Recording[] Runs, string[] Report, bool Passed)
{
    public static CaptureSet Load(string path) => JsonSerializer.Deserialize<CaptureSet>(File.ReadAllBytes(path))
        ?? throw new InvalidDataException("Empty Claude capture.");
}
