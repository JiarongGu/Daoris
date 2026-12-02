using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Daoris.Plugins.Tests;

/// <summary>Where a test looks for a secret that must not be there: each form its value may be echoed in, and the files that hold one. The secrets' tests link it.</summary>
static class Leaks
{
    /// <summary>The value as it is, URI-escaped, JSON-escaped (as a plugin's `JSON.stringify` writes it, and as .NET does), and in base64 at each of the three
    /// byte offsets it can start at (`base64("user:" + value)` among them), cut to the characters the value alone decides.</summary>
    public static IEnumerable<string> Forms(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        return [value, Uri.EscapeDataString(value), JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString(), JsonEncodedText.Encode(value).ToString(),
            .. Enumerable.Range(0, 3).Select(k => Convert.ToBase64String([.. new byte[k], .. bytes])[((8 * k + 5) / 6)..(8 * (k + bytes.Length) / 6)])];
    }

    /// <summary>Every file under the folder whose bytes hold a form of the value, as UTF-8 or as UTF-16; a file another process holds is read through its share.</summary>
    public static List<string> In(string folder, string value) =>
    [
        .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(file =>
        {
            byte[] bytes;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }
            catch (IOException) { return false; }   // a file gone between the listing and the read
            return Forms(value).Any(form => bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(form)) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(form)) >= 0);
        }),
    ];
}
