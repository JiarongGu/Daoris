using Daoris.Hal.Protocol;

namespace Daoris.Admission;

/// <summary>The costs in a file of the home. A write lease holds it from the first read on.</summary>
sealed class CostFile(HalClient hal, string folder, Func<DateTimeOffset> by) : ICostStore, IDisposable
{
    const string File = "costs.json";
    ILease? home;

    public async Task<byte[]?> ReadAsync(CancellationToken until)
    {
        var opened = (await hal.OpenLeaseAsync(folder, by(), write: true, cancel: until).ConfigureAwait(false)).Required();
        try
        {
            var costs = await opened.ReadAsync(File, until).ConfigureAwait(false);
            home = opened;
            return costs;
        }
        catch { opened.Dispose(); throw; }
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> costs, CancellationToken until)
    {
        await home!.CreateFolderAsync().ConfigureAwait(false);
        await home.WriteWholeAsync(File, costs, until).ConfigureAwait(false);
    }

    public void Dispose() => home?.Dispose();
}
