namespace Daoris.Driver.Claude.Tests;

static partial class Recordings
{
    public static IEnumerable<Recording> Captured(string folder) =>
        Directory.EnumerateFiles(folder, "*.json").SelectMany(path => CaptureSet.Load(path).Runs);
}
