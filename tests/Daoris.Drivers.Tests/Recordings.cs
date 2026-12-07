using System.Text.Json.Nodes;
using Xunit;
using Xunit.Sdk;

namespace Daoris.Drivers.Tests;

/// <summary>What a real adapter said, recorded from a real run with the account's name, email, paths and keys cut
/// (`Recordings/&lt;adapter&gt;-&lt;version&gt;.json`, see docs/rebuild/02-agents-harvest.md). A table test reads its rows from here, never
/// from a sentence a test author made up.</summary>
sealed class Recording(JsonObject root)
{
    public static TheoryData<string> Each => new("claude-acp");

    /// <summary>The recordings that hold a usage answer: Claude's, and Codex's `account/rateLimits/read` (Codex is driven over its app-server, its ACP adapter no longer is).</summary>
    public static TheoryData<string> Usages => new("claude-acp", "codex-usage");

    public JsonObject Root { get; } = root;

    public static Recording Load(string adapter)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Recordings");
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, adapter + "-*.json") : [];
        if (files.Length == 0) throw new XunitException($"no recording of {adapter}: expected Recordings/{adapter}-<version>.json");
        return new Recording((JsonObject)JsonNode.Parse(File.ReadAllText(files.OrderBy(f => f).Last()))!);
    }

    /// <summary>A node of the recording by its path, e.g. `signedIn.sessionNew.result`; the test fails naming the path when it is not there.</summary>
    public JsonNode At(string path)
    {
        JsonNode? node = Root;
        foreach (var key in path.Split('.')) node = (node as JsonObject)?[key];
        return node ?? throw new XunitException($"the recording has no '{path}'");
    }

    public string Text(string path) => At(path).GetValue<string>();

    /// <summary>The model the recording's options name for a category (`model`, `thought_level`): its config id.</summary>
    public string ConfigId(string category) =>
        At("signedIn.sessionNew.result.configOptions").AsArray().OfType<JsonObject>().Single(o => o["category"]?.GetValue<string>() == category)["id"]!.GetValue<string>();

    /// <summary>The first auth method that is not an API key (a pay-per-use sign-in), or null where the agent offers none.</summary>
    public string? FirstOwnerMethod() =>
        At("initialize.authMethods").AsArray().OfType<JsonObject>().FirstOrDefault(m => m["_meta"]?["api-key"] is null)?["id"]?.GetValue<string>();
}
