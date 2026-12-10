namespace Daoris.Hal.Windows;

/// <summary>A path value in the two spellings Windows takes. A path under the root `/` names no place on Windows (the system
/// would read it on whatever drive is current), and a name holding `:` names a stream of another file (`a:b` is the stream
/// `b` of `a`), so both refuse them.</summary>
static class WindowsPaths
{
    /// <summary>The verbatim spelling (`\\?\`), for files: what the path value says is what the system reads, no trailing dot
    /// or space trimmed, no length limit.</summary>
    public static string Verbatim(FilePath path)
    {
        var plain = Plain(path);
        return plain.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + plain[2..] : @"\\?\" + plain;
    }

    /// <summary>The plain spelling, for what takes no verbatim form (a process's working folder).</summary>
    public static string Plain(FilePath path)
    {
        var text = path.Text.Replace('/', '\\');
        if (text.StartsWith('\\') && !text.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException($"'{path}' is under the root '/', which is no place on Windows", nameof(path));
        if (text.IndexOf(':', text.Length > 1 && text[1] == ':' ? 2 : 0) >= 0)
            throw new ArgumentException($"'{path}' holds ':' in a name, which on Windows names a stream of another file", nameof(path));
        return text;
    }
}
