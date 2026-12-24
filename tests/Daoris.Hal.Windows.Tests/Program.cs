using Daoris.Hal;
using Daoris.Hal.Windows;

/// <summary>The test assembly's own entry, which the test runner never calls: a host over the whole platform, for the case that ends it as a crash would.
/// `there <site> <folder> <script>`: starts a shell at a site and passes on what it says (<see cref="Daoris.Hal.Windows.Tests.WslRealTests"/>). It
/// enters the platform first, as every host does.</summary>
static class Program
{
    static async Task<int> Main(string[] args)
    {
        var platform = new WindowsPlatform();
        if (platform.Enter(args) is { } done) return done;
        if (args is not ["there", var id, var folder, var script]) return 2;
        var site = ((SiteResult.Read)await platform.Processes.Sites!.OpenAsync(id, false, default)).Reading;
        await using var shell = ((StartResult.Started)platform.Processes.Start(new("/bin/sh", ["-c", script], site.Environment, FilePath.Parse(folder)) { Site = id })).Tree;
        await shell.Output.CopyToAsync(Console.OpenStandardOutput());
        return 0;
    }
}
