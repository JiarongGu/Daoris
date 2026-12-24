using System.Security.Cryptography;
using System.Text;

namespace Daoris.Passages;

/// <summary>Git's name for a file's content, worked out without Git: the hash of `blob`, the length and the bytes. What Daoris keeps is named and checked
/// by it, and every part read of a file is held to one version by it, so neither needs a repository or an installed Git.</summary>
public static class GitBlob
{
    /// <summary>In the format whose names have this many digits: 40, or the 64 of a repository that uses the longer hash.</summary>
    public static string Id(ReadOnlySpan<byte> content, int digits = 40)
    {
        using var hash = Begin(content.Length, digits);
        hash.AppendData(content);
        return End(hash);
    }

    internal static IncrementalHash Begin(long length, int digits)
    {
        var hash = IncrementalHash.CreateHash(digits == 64 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA1);
        hash.AppendData(Encoding.ASCII.GetBytes(FormattableString.Invariant($"blob {length}\0")));
        return hash;
    }

    internal static string End(IncrementalHash hash) => Convert.ToHexStringLower(hash.GetHashAndReset());
}
