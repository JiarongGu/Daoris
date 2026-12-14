using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed record Question(string Text, DateTimeOffset Deadline, string? Role, string? Session)
{
    internal string? Key { get; init; }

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

    internal static Input.Reply Answered(long id, Answer answer)
    {
        if (answer.Reply?.Message is { Kind: RuntimeService.WorkAnswer } reply) return new(id, reply.Kind, reply.Body);
        if (answer.Word is null or Kinds.Ended) return new(id, Kinds.Interrupted, Kinds.Interrupted);
        return new(id, answer.Word, Machine.Why(answer));
    }
}

public sealed partial class RuntimeService
{
    async Task<Input> RouteAsync(Session sender, long id, CancellationToken ct)
    {
        var (text, deadline, role, session) = sender.Questions[id];
        long? about = null;
        var kind = WorkAsk;
        var left = deadline - clock.GetUtcNow();
        Input.Reply Timeout() => new(id, Kinds.TimedOut, Kinds.TimedOut);
        if (left <= TimeSpan.Zero) return Timeout();
        if (role is not null)
        {
            var profile = await Configured(ConfigurationService.Explain, sender.Id, sender.Attempt, role, sender.Place, ct).ConfigureAwait(false);
            if (profile.Reply?.Message is not { Kind: ConfigurationService.Explained } given)
                return new Input.Reply(id, Kinds.Refused, profile.Reply?.Message.Text ?? Machine.Why(profile));
            var kinds = Given.FromBody(given.Body).Queues.Values.Distinct().ToArray();
            kind = kinds is [var one] && !Glob.Wild(one) ? one : $"work.ask.{role}@1";
        }
        else
        {
            if (living.TryGetValue(session!, out var target))
                try { about = (await target.AttemptAsync().WaitAsync(left, clock, ct).ConfigureAwait(false))?.Agent.Consumer; }
                catch (TimeoutException) { return Timeout(); }
            if (about is null) return new Input.Reply(id, Kinds.Interrupted, Kinds.Interrupted);
        }
        return deadline <= clock.GetUtcNow() ? Timeout() : new Input.Routed(id, new Message(kind, (role ?? session)!)
        {
            Request = true, About = about, Re = id, Deadline = deadline, Body = text, Key = FormattableString.Invariant($"question/{id}"),
        });
    }
}
