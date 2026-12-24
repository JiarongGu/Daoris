using Daoris.Hal;
using Daoris.Hal.Windows;
using Xunit;

namespace Daoris.Testing;

/// <summary>A case on a real place of this machine's, which runs only where the person names a folder there that this user can write: DAORIS_SHARE on a mapped
/// drive letter, DAORIS_DRIVE on another drive than this tree's.</summary>
internal sealed class PlaceFactAttribute : FactAttribute
{
    public PlaceFactAttribute(string place) => Skip = TestPlace.Missing(place)!;
}

/// <inheritdoc cref="PlaceFactAttribute"/>
internal sealed class PlaceTheoryAttribute : TheoryAttribute
{
    public PlaceTheoryAttribute(string place) => Skip = TestPlace.Missing(place)!;
}

/// <summary>One new folder of a test's own in such a place, removed at the end with all it holds. Nothing else there is read or changed, and no connection is made,
/// ended or set.</summary>
internal sealed class TestPlace : IAsyncDisposable
{
    static readonly SystemFiles Files = new();

    TestPlace(FilePath named) => Named = named;

    internal static string? Missing(string place) =>
        Environment.GetEnvironmentVariable(place) is { Length: > 0 } ? null : $"{place} is not set: nothing is written there";

    /// <summary>By the name the person gave, and by where that really leads: the share's own name for a mapped letter.</summary>
    public FilePath Named { get; }
    public FilePath Real { get; private set; }

    public static async Task<TestPlace> OpenAsync(string place)
    {
        var made = new TestPlace(new WindowsPaths().FromSystem(Environment.GetEnvironmentVariable(place)!) / $"daoris-test-{Guid.NewGuid():N}");
        await Files.CreateFolderAsync(made.Named);
        made.Real = (await Files.StatAsync(made.Named))!.Value.Resolved!.Value;
        return made;
    }

    public static async Task<TestPlace> ShareAsync()
    {
        var made = await OpenAsync("DAORIS_SHARE");
        if (made.Real.Text.StartsWith("//", StringComparison.Ordinal) && made.Real != made.Named) return made;
        await made.DisposeAsync();
        throw new InvalidOperationException("DAORIS_SHARE names no folder on a mapped drive letter");
    }

    public async ValueTask DisposeAsync()
    {
        await Files.DeleteAsync(Named, tree: true);
        Assert.False(Directory.Exists(Named.Text));
    }
}
