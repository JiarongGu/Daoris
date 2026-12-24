using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>Keeping a file where the caller holds no lease of Daoris's home.</summary>
public static class Keeping
{
    extension(KeptFile)
    {
        /// <inheritdoc cref="KeptFile.KeepAsync"/>
        public static async Task<KeptFile> KeepAsync(HalClient hal, string home, string name, ReadOnlyMemory<byte> content, DateTimeOffset by, CancellationToken until)
        {
            using var held = (await hal.OpenLeaseAsync(home, by, write: true, cancel: until).ConfigureAwait(false)).Required();
            return await KeptFile.KeepAsync(held, name, content, until).ConfigureAwait(false);
        }
    }
}
