using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>The kept files a message goes with, as whoever sends and whoever reads it write them.</summary>
public static class KeptFiles
{
    extension(KeptFile)
    {
        /// <summary>The files a message carries (<see cref="Write"/>). What names no kept file is left out.</summary>
        public static IReadOnlyList<KeptFile> Read(string? json)
        {
            if (json is null) return [];
            try { return [.. (JsonSerializer.Deserialize<KeptFile[]>(json, SessionFact.Wire) ?? []).Where(f => f is { Sound: true })]; }
            catch (JsonException) { return []; }
        }

        public static IReadOnlyList<KeptFile> Of(Message message) => Read((message.Attrs[RuntimeProtocol.FilesAttr] as Value.Text)?.V);

        /// <summary>What a message carries them as, none for no files.</summary>
        public static string? Write(IEnumerable<KeptFile>? files)
        {
            if (files is null) return null;
            // The same file may be mentioned in the brief and again with a readable copy.
            var given = files.GroupBy(f => (f.Name, f.Path)).Select(group => group.Aggregate((first, next) =>
                first with { Reading = next.Reading ?? first.Reading, Shown = next.Shown ?? first.Shown })).ToArray();
            return given.Length == 0 ? null : JsonSerializer.Serialize(given, SessionFact.Wire);
        }
    }
}
