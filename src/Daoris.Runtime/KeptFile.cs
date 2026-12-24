using System.Security.Cryptography;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>Keeping a file, which takes Hal.</summary>
public static class Keeping
{
    const string Attachments = KeptFile.Attachments;

    extension(KeptFile)
    {
        /// <summary>Keeps what was given, once for the same content under the same name, so giving it again names the same file.</summary>
        public static async Task<KeptFile> KeepAsync(HalClient hal, string home, string name, ReadOnlyMemory<byte> content, DateTimeOffset by, CancellationToken until)
        {
            var folder = $"{Attachments}/{Convert.ToHexStringLower(SHA256.HashData(content.Span))[..32]}";
            var path = $"{folder}/{FileName(name)}";
            using var held = (await hal.OpenLeaseAsync(home, by, write: true, cancel: until).ConfigureAwait(false)).Required();
            if (await held.StatAsync(path).ConfigureAwait(false) is not { Folder: false } there || there.Length != content.Length)
            {
                await held.CreateFolderAsync(folder).ConfigureAwait(false);
                await held.WriteWholeAsync(path, content, until).ConfigureAwait(false);
            }
            return new KeptFile(name, path, content.Length) { Type = KeptFile.Picture(content.Span) };
        }

        // A name one system allows can be impossible on another that reads the same record. Only the kept file's own name gives way.
        static string FileName(string name)
        {
            var plain = string.Concat(name.Select(c => char.IsControl(c) || "\\/:*?\"<>|".Contains(c) ? '_' : c)).TrimEnd('.', ' ');
            var stem = plain.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            return stem is "" or "CON" or "PRN" or "AUX" or "NUL" || stem is ['C', 'O', 'M', >= '1' and <= '9'] or ['L', 'P', 'T', >= '1' and <= '9'] ? "_" + plain : plain;
        }
    }
}
