using System.Text;

namespace Daoris.Plugins.Tests;

/// <summary>Where a test looks for what must not be there: the files under a folder that hold the words given.</summary>
static class Leaks
{
    /// <summary>Every file under the folder whose bytes hold the words, as UTF-8 or as UTF-16; a file another process holds is read through its share.</summary>
    public static List<string> In(string folder, string words) =>
    [
        .. Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true }).Where(file =>
        {
            byte[] bytes;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }   // a file gone between the listing and the read (Windows says access denied of one whose delete is pending)
            return bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(words)) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(words)) >= 0;
        }),
    ];
}
