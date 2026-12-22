using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Configuration;

/// <summary>Configuration's one hash, a SHA-256 in lower-case hex: over bytes as they are (a file's), or over content as canonical JSON (a profile's).</summary>
public static class Hashes
{
    static readonly JsonSerializerOptions Canonical = new() { Converters = { new JsonStringEnumConverter() } };

    internal static string Of(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static string Over(object content) => Of(JsonSerializer.SerializeToUtf8Bytes(content, Canonical));

    // A cast can be rebound after a reply. Keep the profile's ordinal key order across that round trip.
    internal static string Given(Given given) => Over(new
    {
        given.Cast, given.AccountId, Env = given.Env.WithComparers(StringComparer.Ordinal), Queues = given.Queues.WithComparers(StringComparer.Ordinal),
        given.Compaction, given.OnLimit, given.Next, given.Pinned, Instructions = given.Instructions ?? "",
        Tools = given.Doors.WithComparers(StringComparer.Ordinal)
            .Where(d => d.Value.Is != DoorIs.Own && (d.Value.Description != null || d.Value.Input != null))
            .Select(d => new { d.Key, d.Value.Description, Input = d.Value.Input is { } input ? Ordered(input) : null }),
    });

    // Schema object order is immaterial. Arrays keep their order.
    static object Ordered(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).ToDictionary(p => p.Name, p => Ordered(p.Value)),
        JsonValueKind.Array => value.EnumerateArray().Select(Ordered),
        _ => value,
    };
}
