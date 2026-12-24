using System.Collections.Immutable;
using System.Text.Json;

namespace Daoris.Driver;

/// <summary>A tool as its server lists it. Input is its author's schema, passed on unchanged.</summary>
public sealed record McpTool(string Name, string Description, JsonElement Input)
{
    public string? Title { get; init; }
    /// <summary>Its author says it can destroy something.</summary>
    public bool Destructive { get; init; }
}

/// <summary>What a tool answered. Files are what it returned beside its words, such as a picture.</summary>
public sealed record McpResult(string Text, bool Failed = false)
{
    public ImmutableArray<McpFile> Files { get; init; } = [];
}

/// <param name="Type">Its media type, none where the tool names none.</param>
public sealed record McpFile(string? Type, byte[] Content);

/// <summary>What both sides of the Model Context Protocol share: the versions, the names of its messages, and how a result is written.</summary>
public static class Mcp
{
    /// <summary>The version asked for, and the one offered to a client that asks for an unknown one.</summary>
    public const string Version = "2025-11-25";

    internal const string Greeting = "initialize", Greeted = "notifications/initialized", GivenUp = "notifications/cancelled", Ping = "ping",
        Roots = "roots/list", List = "tools/list", Call = "tools/call";

    /// <summary>The versions whose tools are listed, called and answered in the way written here.</summary>
    internal static readonly ImmutableArray<string> Versions = [Version, "2025-06-18", "2025-03-26", "2024-11-05"];

    /// <summary>The words in a result's content blocks, for a reader of a log. A picture or a sound is named by its kind and size, never by its bytes. A
    /// block of a kind the protocol does not have stays as written.</summary>
    public static string Words(JsonElement content) => string.Join('\n', content.EnumerateArray().Select(Word));

    /// <summary>The words of one block, as <see cref="Words"/> gives them.</summary>
    public static string Word(JsonElement block) => Held(block) is var (type, data) ? Sized(type ?? block.Said("type")!, data) : Said(block);

    /// <summary>The kind and size of a file written as base64.</summary>
    public static string Sized(string type, JsonElement data) => $"[{type}, {(data.GetString()!.Length * 3L / 4 + 1023) / 1024} KB]";

    /// <summary>What a tool answered, as a client receives it.</summary>
    internal static McpResult Read(JsonElement result)
    {
        List<string> words = [];
        var files = ImmutableArray.CreateBuilder<McpFile>();
        if (result.Field("content") is { ValueKind: JsonValueKind.Array } content)
            foreach (var block in content.EnumerateArray())
                if (Held(block) is not { } held) words.Add(Said(block));
                else if (held.Data.TryGetBytesFromBase64(out var bytes)) files.Add(new(held.Type, bytes));
        if (words.Count == 0 && files.Count == 0 && result.Has("structuredContent")) words.Add(result.Field("structuredContent").GetRawText());
        return new(string.Join('\n', words), result.Field("isError").ValueKind == JsonValueKind.True) { Files = files.ToImmutable() };
    }

    /// <summary>What a tool answered, as a server sends it.</summary>
    internal static object Written(McpResult result)
    {
        IEnumerable<object> words = result.Text.Length > 0 || result.Files.IsEmpty ? [new { type = "text", text = result.Text }] : [];
        return new { content = words.Concat(result.Files.Select(Written)), isError = result.Failed };
    }

    static object Written(McpFile file, int at)
    {
        var data = Convert.ToBase64String(file.Content);
        return file.Type?.Split('/')[0] is ("image" or "audio") and var type ? new { type, data, mimeType = file.Type }
            : new { type = "resource", resource = new { uri = $"result:{at + 1}", mimeType = file.Type ?? "application/octet-stream", blob = data } };
    }

    static string Said(JsonElement block) => block.Said("type") switch
    {
        "text" => block.Said("text") ?? "",
        "resource" when block.Field("resource").Said("text") is { } text => text,
        "resource_link" => $"{block.Said("title", "name")} {block.Said("uri")}".Trim(),
        _ => block.GetRawText(),
    };

    static (string? Type, JsonElement Data)? Held(JsonElement block)
    {
        var (holder, key) = block.Said("type") switch
        {
            "image" or "audio" => (block, "data"),
            "resource" => (block.Field("resource"), "blob"),
            _ => (default, ""),
        };
        return holder.Field(key) is { ValueKind: JsonValueKind.String } data ? (holder.Said("mimeType"), data) : null;
    }
}
