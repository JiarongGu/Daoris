namespace Daoris.Work;

static class Words
{
    /// <summary>The first characters of a text, at most so many and never half of one.</summary>
    internal static string Start(this string text, int most)
    {
        var at = Math.Min(text.Length, most);
        return text[..(at > 0 && char.IsHighSurrogate(text[at - 1]) ? at - 1 : at)];
    }
}
