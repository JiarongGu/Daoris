using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Views;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>The files a press hands over: each a text as given, or one the page has already had kept (<see cref="Uploads"/>), named by where it is.</summary>
static class HandedFiles
{
    // The page draws what a model is shown, which is never larger than this.
    const int Largest = 5 << 20;

    /// <summary>The press's files, or the name of one that is neither.</summary>
    public static (IReadOnlyList<Material> Materials, string? Unusable) Read(PressRequest press)
    {
        if (press.Value("materials") is not { ValueKind: JsonValueKind.Array } given) return ([], null);
        var materials = new List<Material>();
        foreach (var file in given.Deserialize<Material[]>(Messages.Json)!)
        {
            if (string.IsNullOrWhiteSpace(file?.Name) || file.File is { Sound: false } || file.File is null && file.Text is null) return ([], file?.Name ?? "");
            // The person can have given it another name than the one it is kept under.
            materials.Add(file.File is { } kept ? new(file.Name, "") { File = kept with { Name = file.Name } } : new(file.Name, file.Text));
        }
        return (materials, null);
    }

    /// <summary>A kept picture for the page to draw. The page can name a kept file and nothing else here.</summary>
    public static async Task<PressReply> ShowAsync(HalClient hal, string home, string? path, DateTimeOffset by, CancellationToken until)
    {
        if (!KeptFile.Names(path)) return PressReply.Denied("views.invalid");
        using var folder = (await hal.OpenLeaseAsync(home, by, cancel: until).ConfigureAwait(false)).Required();
        return await folder.StatAsync(path!).ConfigureAwait(false) is { Folder: false, Length: <= Largest }
            && await folder.ReadAsync(path!, until).ConfigureAwait(false) is { } bytes && KeptFile.Picture(bytes) is { } type
            ? new(Page: new(Image: $"data:{type};base64,{Convert.ToBase64String(bytes)}", Bytes: bytes.Length))
            : PressReply.Denied("inspect.missing");
    }
}

/// <summary>Files on their way from the page, whatever they hold. One message cannot carry a large file, so each comes in parts and is kept once the last
/// is here. A part sent again takes its own place again. What the page gave up, or was closed on, is let go once it has been still for a while.</summary>
sealed class Uploads
{
    static readonly TimeSpan Still = TimeSpan.FromMinutes(10);
    readonly Lock gate = new();
    readonly Dictionary<string, (MemoryStream Bytes, DateTimeOffset At)> arriving = [];

    public async Task<PressReply> KeepAsync(PressRequest press, HalClient hal, string home, DateTimeOffset now, TimeSpan lease, CancellationToken until)
    {
        if (press.Field("upload") is not { Length: > 0 } id || press.Field("name") is not { } name || string.IsNullOrWhiteSpace(name)
            || press.Value("data") is not { ValueKind: JsonValueKind.String } data || !data.TryGetBytesFromBase64(out var part)
            || press.Value("offset") is not { ValueKind: JsonValueKind.Number } from || !from.TryGetInt32(out var offset) || offset < 0
            || press.Value("total") is not { ValueKind: JsonValueKind.Number } whole || !whole.TryGetInt32(out var total) || total < 0)
            return PressReply.Denied("views.badFile", press.Field("name"));
        ReadOnlyMemory<byte> content;
        lock (gate)
        {
            foreach (var (left, _) in arriving.Where(a => a.Value.At + Still < now).ToArray()) arriving.Remove(left);
            var bytes = arriving.TryGetValue(id, out var begun) ? begun.Bytes : new MemoryStream();
            // Daoris was closed on the parts before this one.
            if (offset > bytes.Length || (long)offset + part.Length > total) return PressReply.Denied("views.fileCut", name);
            bytes.SetLength(offset);
            bytes.Position = offset;
            bytes.Write(part);
            arriving[id] = (bytes, now);
            if (bytes.Length < total) return new();
            content = bytes.GetBuffer().AsMemory(0, total);
        }
        var kept = await KeptFile.KeepAsync(hal, home, name, content, now + lease, until).ConfigureAwait(false);
        lock (gate) arriving.Remove(id);
        return new() { Kept = kept };
    }
}
