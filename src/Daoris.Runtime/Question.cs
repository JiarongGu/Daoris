using System.Text.Json;
using Daoris.Configuration;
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

    internal async Task<Input.Reply> AskAsync(long id, Handle agent, Life? target, Func<string, Task<Answer>> explain, TimeProvider clock, CancellationToken ct)
    {
        Input.Reply End(string word) => new(id, word, word);
        long? about = null;
        var kind = RuntimeService.WorkAsk;
        var left = Deadline - clock.GetUtcNow();
        if (left <= TimeSpan.Zero) return End(Kinds.TimedOut);
        if (Role is { } role)
        {
            var profile = await explain(role).ConfigureAwait(false);
            if (profile.Reply?.Message is not { Kind: ConfigurationService.Explained } given)
                return new(id, Kinds.Refused, profile.Reply?.Message.Text ?? Machine.Why(profile));
            var kinds = Given.FromBody(given.Body).Queues.Values.Distinct().ToArray();
            kind = kinds is [var one] && !Glob.Wild(one) ? one : $"work.ask.{role}@1";
        }
        else
        {
            if (target is null) return End(Kinds.Interrupted);
            try { about = (await target.AttemptAsync().WaitAsync(left, clock, ct).ConfigureAwait(false))?.Agent.Consumer; }
            catch (TimeoutException) { return End(Kinds.TimedOut); }
            if (about is null) return End(Kinds.Interrupted);
        }
        if (Deadline <= clock.GetUtcNow()) return End(Kinds.TimedOut);
        var request = new Message(kind, (Role ?? Session)!)
        {
            Request = true, About = about, Re = id, Deadline = Deadline, Body = Text,
        };
        var answer = await agent.CallAsync(request, cancel: ct).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: RuntimeService.WorkAnswer } reply) return new(id, reply.Kind, reply.Body);
        if (answer.Word is null or Kinds.Ended) return End(Kinds.Interrupted);
        return new(id, answer.Word, Machine.Why(answer));
    }
}
