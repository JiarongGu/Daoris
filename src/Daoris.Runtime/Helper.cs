using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

internal sealed record Helper(string Brief, string? Provider, string? Model, string? Effort, string? Account)
{
    internal Cast? Cast => Provider is null ? null : new(Provider, Model, Effort, Account);

    internal static Helper Read(string body) => JsonSerializer.Deserialize<Helper>(body, SessionFact.Wire)!;

    /// <summary>Which agents the role can name for a helper, read from its own settings: the one at work and those it can go on with. The effort at work is not
    /// told. It can change inside a thread that keeps these words, and words that change with it cost the thread (note 207).</summary>
    internal static string Casts(Given given)
    {
        static string Named(Cast cast) => string.Join(' ', new[] { cast.Provider, cast.Model, cast.Effort }.OfType<string>());
        if (given.Cast.Provider is null) return "";
        var own = Named(given.Cast with { Effort = null });
        string[] others = [.. given.Next.Where(cast => cast.Provider is not null).Select(Named).Distinct().Where(name => name != own)];
        return $" You are {own}." + (others.Length == 0 ? "" : $" Your role can also name (provider, model, effort): {string.Join("; ", others)}.");
    }

    internal static void Check(JsonElement args)
    {
        if (args.GetPropertyCount() > 1 && !args.TryGetProperty("provider", out _))
            throw new JsonException("helper.start needs a provider with model, effort or account");
    }
}
