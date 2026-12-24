using System.Text.Json;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Codex;

/// <summary>Another effort for the turns that follow in a thread (note 200).</summary>
public sealed partial class Codec
{
    const string Settings = "thread/settings/update", Models = "model/list";

    EffortAnswer? answer;

    /// <summary>Asks for a level, or for none first what the thread's model has by itself: a null in the request changes nothing.</summary>
    internal static Reading PutEffort(Protocol state, string? level)
    {
        var codec = new Codec(state with { Putting = new(state.Set!.Effort) });
        if (level is null) codec.lines.Add(Call(Models, new { cursor = (string?)null }));
        else codec.Put(level);
        return codec.Finish();
    }

    void Put(string level) => lines.Add(Call(Settings, new { threadId = state.Thread, effort = level }));

    void Answer(EffortAnswer said) => (answer, state) = (said, state with { Putting = null });

    Reading PutReply(JsonElement frame)
    {
        if (!frame.Has("error"))
        {
            state = state with { Putting = state.Putting! with { Accepted = true } };
            return Finish();
        }
        var why = frame.Field("error").Said("message") ?? "Codex refused the effort";
        // A server from before the request does not read it at all, and says that in one of two ways.
        Answer(why.Contains(Settings, StringComparison.Ordinal) || frame.Field("error").Field("code") is { ValueKind: JsonValueKind.Number } code
            && code.TryGetInt32(out var number) && number == JsonRpc.UnknownMethod ? new() { Unknown = true } : new() { Refused = why });
        return Finish();
    }

    Reading ModelsReply(JsonElement frame)
    {
        var (page, set) = (frame.Field("result"), state.Set!);
        var model = page.Field("data") is { ValueKind: JsonValueKind.Array } rows ? Catalogue.Read(rows).FirstOrDefault(m => m.Name == set.Model) : null;
        if (model?.DefaultEffort is { } level)
        {
            state = state with { Usual = level };
            if (level == set.Effort) Answer(new(level));
            else Put(level);
        }
        else if (model is null && page.Said("nextCursor") is { } cursor) lines.Add(Call(Models, new { cursor }));
        else Answer(new() { Unknown = true });
        return Finish();
    }

    // The reply only accepts the request. The notice has the level, before the reply or after it, and comes for a change alone.
    void Settled()
    {
        if (state is { Putting: { Accepted: true } put, Set: { } set } && set.Effort != put.From) Answer(new(set.Effort));
    }
}
