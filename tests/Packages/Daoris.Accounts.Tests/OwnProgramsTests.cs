using Daoris.Hal.Protocol;
using Daoris.Runtime;
using static Daoris.Accounts.Tests.Desk;

namespace Daoris.Accounts.Tests;

/// <summary>Somebody who has one provider's program and is signed in to it already names the account and nothing else.</summary>
public sealed class OwnProgramsTests
{
    static readonly PersonPrograms Me = new("C:/people/me", () => "/mine/bin");

    // The program is asked, and whoever answers is signed in.
    static AccountAccess Asks(string? home, string? siteHome = "~/.work") => new(home, async (process, _, _, ct) =>
    {
        await process.RunAsync(["tool"], (_, exit, _) => exit(), ct);
        return process.Identified(new(AccountPhase.SignedIn, "Me", ["small"]));
    }) { SiteHome = siteHome };

    static StandInHost Has(params string[] programs)
    {
        var host = new StandInHost();
        foreach (var name in programs) host.Programs[name] = _ => Task.FromResult(0);
        return host;
    }

    [Theory]
    [InlineData("", "", "C:/people/me/.work", "/mine/bin", true)]
    [InlineData("WORK_HOME", "D:/apart", "D:/apart", "/mine/bin", false)]
    [InlineData("PATH", "D:/tools", "C:/people/me/.work", "D:/tools", true)]
    public async Task An_account_uses_the_persons_own_sign_in_and_search_path_where_it_names_none(string name, string value, string home, string path, bool usual)
    {
        var host = Has("tool");
        await using var desk = new Desk(host, ("one", Asks("WORK_HOME")));
        desk.Book.Person = Me;
        var account = Named("me", null, name.Length == 0 ? [] : [(name, value)]);
        desk.Book.Configure([("one", account)]);
        Assert.True(desk.Book.Press("refresh", "look", "one", "me", null));
        var read = await desk.Until("one", a => a.ReadAt is not null);
        Assert.Equal((home, true), (read.Home, read.Ready(read.Report.Phase)));
        var start = Assert.Single(host.Started);
        Assert.Equal((home, path), (start.Environment["WORK_HOME"], start.Environment["PATH"]));
        // Only the usual folder is made. A folder the person wrote can be a slip of the pen.
        Assert.Equal(usual ? home : null, start.Home);
        // A run is given the same folder.
        Assert.Equal(new("WORK_HOME", home), desk.Book.Home("one", account));
    }

    [Theory]
    [InlineData("C:/people/me", null)]
    [InlineData(null, "~/.work")]
    public async Task A_home_nobody_can_name_is_still_asked_for(string? folder, string? usual)
    {
        await using var desk = new Desk(Has("tool"), ("one", Asks("WORK_HOME", usual)));
        desk.Book.Person = new(folder, () => "/mine/bin");
        desk.Book.Configure([("one", Named("me"))]);
        var account = Assert.Single(desk.Provider("one").Accounts);
        Assert.Equal((AccountProblem.NoHome, false), (account.Problem, account.CanConnect));
    }

    [Fact]
    public async Task What_the_person_has_here_is_not_given_to_a_program_at_a_site()
    {
        var host = Has("tool");
        await using var desk = new Desk(host, ("one", Asks("WORK_HOME")));
        desk.Book.Person = Me;
        desk.Book.Configure([("one", Named("hill", StandInHost.Hill))]);
        Assert.True(desk.Book.Press("refresh", "look", "one", "hill", null));
        await desk.Until("one", a => a.ReadAt is not null);
        var start = Assert.Single(host.Started);
        Assert.Equal(("/people/me/.work", "/hill/bin"), (start.Environment["WORK_HOME"], start.Environment["PATH"]));
    }

    [Fact]
    public async Task An_account_whose_program_is_missing_takes_no_work_until_the_person_installed_it_and_looks_again()
    {
        var host = Has();
        host.Absent.Add("tool");
        await using var desk = new Desk(host, ("one", Asks("WORK_HOME")));
        var path = "/before";
        desk.Book.Person = Me with { SearchPath = () => path };
        desk.Book.Configure([("one", Named("me"))]);
        Assert.True(desk.Book.Press("inspect", "first", null, null, null));
        var missing = await desk.Until("one", a => a is { Operation: null, Problem: not null });
        Assert.Equal((AccountProblem.NoProgram, AccountProblem.NoProgram), (missing.Problem, missing.Report.Incomplete));
        Assert.False(missing.Ready(AccountPhase.SignedIn));

        // Judging a role asks for the same account and must not start the search over by itself.
        Assert.Null(desk.Book.Look("one", Named("me"), "casting").Operation);

        // Installed since, in a folder that joined the search path while the host was open.
        host.Absent.Clear();
        host.Programs["tool"] = _ => Task.FromResult(0);
        path = "/after";
        Assert.True(desk.Book.Press("inspect", "second", null, null, null));
        var found = await desk.Until("one", a => a.ReadAt is not null);
        Assert.Equal((null, null, true), (found.Problem, found.Report.Incomplete, found.Ready(found.Report.Phase)));
        Assert.Equal("/after", host.Started[^1].Environment["PATH"]);
    }

    [Fact]
    public async Task A_check_that_fails_otherwise_no_longer_says_that_the_program_is_missing()
    {
        var host = Has();
        host.Absent.Add("tool");
        await using var desk = new Desk(host, ("one", Asks("WORK_HOME")));
        desk.Book.Person = Me;
        desk.Book.Configure([("one", Named("me"))]);
        Assert.True(desk.Book.Press("refresh", "one", "one", "me", null));
        await desk.Until("one", a => a.Problem == AccountProblem.NoProgram);
        host.Absent.Clear();
        host.Programs["tool"] = _ => Task.FromException<int>(new IOException());
        Assert.True(desk.Book.Press("refresh", "two", "one", "me", null));
        var failed = await desk.Until("one", a => a.Problem == AccountProblem.ReadFailed);
        Assert.Null(failed.Report.Incomplete);
    }
}
