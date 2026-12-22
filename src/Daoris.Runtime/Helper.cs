using System.Text.Json;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public sealed record Parent(string Session, ActId Act);

internal sealed record Helper(string Brief, string? Provider, string? Model, string? Effort, string? Account)
{
    internal Cast? Cast => Provider is null ? null : new(Provider, Model, Effort, Account);

    internal static Helper Read(string body) => JsonSerializer.Deserialize<Helper>(body, SessionFact.Wire)!;

    internal static void Check(JsonElement args)
    {
        if (args.GetPropertyCount() > 1 && !args.TryGetProperty("provider", out _))
            throw new JsonException("helper.start needs a provider with model, effort or account");
    }
}
