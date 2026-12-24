using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>One act whole, read when its line is opened: the input a rule judged, the change it made to each file, and the words that came back.</summary>
public sealed record ActDetail(Words Class, Words Caught, string Input, IReadOnlyList<FileLocation> Files, string? Output = null)
{
    /// <summary>Something here was longer than one read carries.</summary>
    public bool Cut { get; init; }
    /// <summary>The record that holds the result, where the whole of a long one was kept outside the conversation.</summary>
    public long? Kept { get; init; }
    public string? NotKept { get; init; }
}
