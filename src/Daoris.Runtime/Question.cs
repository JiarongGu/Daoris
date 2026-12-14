using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed record Question(string Text, DateTimeOffset Deadline, string? Role, string? Session)
{
    internal static readonly JsonElement Schema = JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new
        {
            text = new { type = "string" }, deadline = new { type = "string", format = "date-time" },
            role = new { type = "string" }, session = new { type = "string" },
        },
        required = new[] { "text", "deadline" },
        oneOf = new[] { new { required = new[] { "role" } }, new { required = new[] { "session" } } },
        additionalProperties = false,
    });

    internal static Question Read(JsonElement args)
    {
        string? TextOf(string name) => args.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        if (args.ValueKind != JsonValueKind.Object || args.GetPropertyCount() != 3 || TextOf("text") is not { } text
            || TextOf("deadline") is not { } at || !args.GetProperty("deadline").TryGetDateTimeOffset(out var deadline)
            || at.Length <= 10 || !at.AsSpan(11).ContainsAny('Z', '+', '-')
            || (TextOf("role") is null) == (TextOf("session") is null))
            throw new JsonException("ask needs text, an absolute deadline and either a role or a session");
        return new(text, deadline, TextOf("role"), TextOf("session"));
    }

    internal static Question Read(string body) => Read(JsonSerializer.Deserialize<JsonElement>(body));

    internal async Task<Input.Reply> AskAsync(long id, Handle agent, Life? target, TimeProvider clock, CancellationToken ct)
    {
        Input.Reply End(string word) => new(id, word, word);
        long? about = null;
        var left = Deadline - clock.GetUtcNow();
        if (left <= TimeSpan.Zero) return End(Kinds.TimedOut);
        if (Session is not null)
        {
            if (target is null) return End(Kinds.Interrupted);
            try { about = await target.ConsumerAsync().WaitAsync(left, clock, ct).ConfigureAwait(false); }
            catch (TimeoutException) { return End(Kinds.TimedOut); }
            if (about is null) return End(Kinds.Interrupted);
            if (Deadline <= clock.GetUtcNow()) return End(Kinds.TimedOut);
        }
        var request = new Message(Role is null ? RuntimeService.WorkAsk : $"work.ask.{Role}@1", (Role ?? Session)!)
        {
            Request = true, About = about, Re = id, Deadline = Deadline, Body = Text,
        };
        var answer = await agent.CallAsync(request, cancel: ct).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: RuntimeService.WorkAnswer } reply) return new(id, reply.Kind, reply.Body);
        if (answer.Word is null or Kinds.Ended) return End(Kinds.Interrupted);
        return new(id, answer.Word, Machine.Why(answer));
    }
}
