using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public sealed record Question(string Text, DateTimeOffset Deadline, string? Role, string? Session)
{
    internal string? Key { get; init; }

    internal static void Check(JsonElement args)
    {
        if (args.TryGetProperty("role", out _) == args.TryGetProperty("session", out _))
            throw new JsonException("ask needs exactly one of role and session");
        var deadline = args.GetProperty("deadline");
        if (!deadline.TryGetDateTimeOffset(out _) || deadline.GetString() is not { Length: > 10 } at || !at.AsSpan(11).ContainsAny('Z', '+', '-'))
            throw new JsonException("ask needs an absolute deadline with an offset");
    }

    internal static Question Read(string body) => JsonSerializer.Deserialize<Question>(body, SessionFact.Wire)!;

    internal static Input.Reply Answered(long id, Answer answer)
    {
        if (answer.Reply?.Message is { Kind: RuntimeProtocol.WorkAnswer } reply) return new(id, reply.Kind, reply.Body);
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
        var kind = RuntimeProtocol.WorkAsk;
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
            try { about = (await AttemptAsync(session!).WaitAsync(left, clock, ct).ConfigureAwait(false))?.Agent.Consumer; }
            catch (TimeoutException) { return Timeout(); }
            if (about is null) return new Input.Reply(id, Kinds.Interrupted, Kinds.Interrupted);
        }
        return deadline <= clock.GetUtcNow() ? Timeout() : new Input.Routed(id, new Message(kind, (role ?? session)!)
        {
            Request = true, About = about, Re = id, Deadline = deadline, Body = text, Key = FormattableString.Invariant($"question/{id}"),
        });
    }
}
