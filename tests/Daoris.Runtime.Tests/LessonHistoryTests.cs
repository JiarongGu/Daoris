using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime.Tests;

public sealed class LessonHistoryTests
{
    [Fact]
    public void The_host_and_a_consumer_can_follow_revisions_without_sharing_the_writers_private_view()
    {
        var book = new Guidance();
        Lesson Learn(string id, string? old = null, string? who = null, bool stop = false)
        {
            var fact = new Lesson(id, "task", "home", "", null, "session:7", stop ? "" : id, "why", old, stop,
                DateTimeOffset.UnixEpoch) { Companion = who };
            return book.Fold(new Message(RuntimeProtocol.Learned, fact.Task) { Body = JsonSerializer.Serialize(fact, JsonSerializerOptions.Web) });
        }

        var publicFirst = Learn("1");
        var own = Learn("2", who: "one");
        var publicEdit = Learn("3", "1");
        var revised = Learn("4", "2", "one");
        var withdrawn = Learn("5", "4", "one", true);
        Assert.Same(publicEdit, book.Find("3"));
        Assert.Same(withdrawn, book.EndOf(revised));
        Assert.True(book.Same(own, "5"));
        Assert.False(book.Same(publicFirst, "4"));
        Assert.Equal([own, revised, withdrawn], book.HistoryAt("elsewhere", null, "guest", "one"));
        Assert.Empty(book.At("elsewhere", null, null, "one"));
        Assert.Equal([publicFirst, publicEdit], book.HistoryAt("home", null, null, "two"));
        Assert.Same(publicEdit, Assert.Single(book.At("home", null, null)));
        // A project without a repository does not stand for those in it, and the window says so (note 225).
        Assert.Empty(book.HistoryAt("home", "lib", null));
        Assert.Same(publicFirst, Assert.Single(book.At("home", null, null, counts: l => l.Id != "3")));
    }
}
