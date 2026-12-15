using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Configuration;

/// <summary>Configuration's one hash, a SHA-256 in lower-case hex: over bytes as they are (a file's), or over content as canonical JSON (a profile's).</summary>
static class Hashes
{
    static readonly JsonSerializerOptions Canonical = new() { Converters = { new JsonStringEnumConverter() } };

    public static string Of(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static string Over(object content) => Of(JsonSerializer.SerializeToUtf8Bytes(content, Canonical));

    // A cast can be rebound after a reply. Keep the profile's ordinal key order across that round trip.
    public static string Given(Cast cast, ImmutableSortedDictionary<string, string> env, ImmutableSortedDictionary<string, string> queues,
        CompactionSettings? compaction, ImmutableArray<LimitStep> onLimit, ImmutableArray<Cast> next, bool pinned) => Over(new
    {
        Cast = cast, Env = env.WithComparers(StringComparer.Ordinal), Queues = queues.WithComparers(StringComparer.Ordinal),
        Compaction = compaction, OnLimit = onLimit, Next = next, Pinned = pinned,
    });
}
