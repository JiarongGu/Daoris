using System.Security.Cryptography;
using System.Text;

namespace Daoris.Map;

/// <summary>The files of one project, wherever they are kept: a commit, a folder, a store. A path is relative to the project and written with `/`.</summary>
public interface IProjectFiles
{
    /// <summary>Names how the files stand now. While it stays the same, nothing is listed or read again.</summary>
    Task<string> VersionAsync(CancellationToken ct);

    /// <summary>Every file of that version by its path, each with an id of its content: the same id is the same content, and is read once.</summary>
    Task<IReadOnlyDictionary<string, string>> FilesAsync(string version, CancellationToken ct);

    /// <summary>The texts behind these ids, each told as it comes, or why there is none. An exception stands for all that were not told.</summary>
    Task ReadAsync(IReadOnlyCollection<string> ids, Action<string, string?, string?> each, CancellationToken ct);
}

/// <summary>Files a caller already has as texts, for a project that is no repository.</summary>
public sealed class TextFiles : IProjectFiles
{
    readonly Dictionary<string, string> ids = [], texts = [];
    readonly string version;

    public TextFiles(IEnumerable<KeyValuePair<string, string>> files)
    {
        foreach (var (path, text) in files)
        {
            var id = Hash(text);
            ids.Add(path.Replace('\\', '/'), id);
            texts[id] = text;
        }
        version = Hash(string.Join('\n', ids.OrderBy(file => file.Key, StringComparer.Ordinal).Select(file => $"{file.Value} {file.Key}")));
    }

    static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public Task<string> VersionAsync(CancellationToken ct) => Task.FromResult(version);
    public Task<IReadOnlyDictionary<string, string>> FilesAsync(string version, CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<string, string>>(ids);

    public Task ReadAsync(IReadOnlyCollection<string> ids, Action<string, string?, string?> each, CancellationToken ct)
    {
        foreach (var id in ids) each(id, texts[id], null);
        return Task.CompletedTask;
    }
}
