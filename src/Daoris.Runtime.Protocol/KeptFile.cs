using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>A file Daoris keeps under its home: one a person or an agent gave with their words, or one an agent handed back with its result. Its bytes
/// never change and outlast every folder it is used in. Name is the giver's own name for it, for a hand-back its place in that session's folder. Path is
/// where it is kept, from Daoris's home, so a record that names a file holds wherever that home is and whichever system an agent runs on.</summary>
public sealed record KeptFile(string Name, string Path, long Bytes)
{
    /// <summary>The folders of Daoris's home that hold such files, and the one they are read from in a session's own folder.</summary>
    public const string Attachments = "attachments", Results = "results", Placed = ".daoris";

    /// <summary>The media type of a picture an agent can be shown, told by its first bytes and never by its name. None for any other file.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Type { get; init; }

    /// <summary>The smaller copy a model is shown where the picture itself is too large for that, or of a kind it cannot be shown. The file stays
    /// the one that was given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Shown { get; init; }

    /// <summary>Optional text extracted from the original. The original remains authoritative for layout and omitted content.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reading { get; init; }

    /// <summary>Keeps what was given in Daoris's home, once for the same content under the same name, so giving it again names the same file.</summary>
    public static async Task<KeptFile> KeepAsync(ILease home, string name, ReadOnlyMemory<byte> content, CancellationToken until)
    {
        var folder = $"{Attachments}/{Convert.ToHexStringLower(SHA256.HashData(content.Span))[..32]}";
        var path = $"{folder}/{FileName(name)}";
        if (await home.StatAsync(path).ConfigureAwait(false) is not { Folder: false } there || there.Length != content.Length)
        {
            await home.CreateFolderAsync(folder).ConfigureAwait(false);
            await home.WriteWholeAsync(path, content, until).ConfigureAwait(false);
        }
        return new KeptFile(name, path, content.Length) { Type = Picture(content.Span) };
    }

    // A name one system allows can be impossible on another that reads the same record. Only the kept file's own name gives way.
    static string FileName(string name)
    {
        var plain = string.Concat(name.Select(c => char.IsControl(c) || "\\/:*?\"<>|".Contains(c) ? '_' : c)).TrimEnd('.', ' ');
        var stem = plain.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "" or "CON" or "PRN" or "AUX" or "NUL" || stem is ['C', 'O', 'M', >= '1' and <= '9'] or ['L', 'P', 'T', >= '1' and <= '9'] ? "_" + plain : plain;
    }

    /// <summary>Where an agent finds it, from its own folder. The runtime places it at the same path for every agent given it,
    /// so words can name it without knowing who reads them, or where.</summary>
    [JsonIgnore] public string Place => PlaceOf(Path);

    /// <summary>Complete places at the ends of lines, as a brief names materials and returned files. A mention of plan.xlsx.old
    /// says nothing about plan.xlsx. Index them once for the whole batch (note 178).</summary>
    public static IReadOnlySet<string> NamedIn(string words)
    {
        const string root = Placed + "/";
        var named = new HashSet<string>(StringComparer.Ordinal);
        if (words.Contains(root, StringComparison.Ordinal))
            foreach (var line in words.AsSpan().EnumerateLines())
                if (line.IndexOf(root, StringComparison.Ordinal) is >= 0 and var start)
                {
                    var path = line[start..].ToString();
                    named.Add(path);
                    if (path.EndsWith('.')) named.Add(path[..^1]);
                }
        return named;
    }

    /// <summary>Whether it names a file kept this way, as one that comes from outside has to.</summary>
    [JsonIgnore] public bool Sound => Name is { Length: > 0 } && Names(Path) && (Shown is null || Names(Shown)) && (Reading is null || Names(Reading));

    /// <summary>The folder that holds what was handed back at once, each file under its own name. A given file has one to itself.</summary>
    [JsonIgnore] public string Folder => string.Join('/', Path.Split('/').Take(Path.StartsWith(Results, StringComparison.Ordinal) ? 3 : 2));

    internal static string PlaceOf(string path) => $"{Placed}/{path}";

    /// <summary>Whether a path from outside names a file kept this way. Daoris's home also holds what no agent is ever given.</summary>
    public static bool Names(string? path) => path?.Split('/') is [Attachments or Results, _, _, ..] parts && parts.All(p => p is not ("" or "." or ".."));

    /// <summary>What kind of picture these bytes are, of the kinds every maker's agents are shown.</summary>
    public static string? Picture(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) ? "image/png"
        : bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : bytes.StartsWith("GIF8"u8) ? "image/gif"
        : bytes.Length > 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8) ? "image/webp" : null;
}

/// <summary>All of something an agent reads only the beginning of, as a file in the agent's own folder. <paramref name="Text"/> is what to write there. It is
/// none where Daoris's home holds the file under the same path.</summary>
public sealed record Original(string Path, string? Text = null)
{
    [JsonIgnore] public string Place => KeptFile.PlaceOf(Path);

    /// <summary>The same words are one file, whichever conversation shortens them.</summary>
    internal static Original Of(string text) => new($"originals/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16]}.txt", text);
}
