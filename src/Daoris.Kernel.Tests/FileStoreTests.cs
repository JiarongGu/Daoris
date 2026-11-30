using Daoris.Kernel;
using Xunit;

namespace Daoris.Kernel.Tests;

public class FileStoreTests
{
    sealed record Doc(string Name, int Count, DateTimeOffset At);

    sealed class Unwritable
    {
        public string Value => throw new InvalidOperationException("cannot be written");
    }

    [Fact]
    public void A_missing_document_reads_as_null()
    {
        using var dir = new Scratch();
        Assert.Null(new FileStore(dir.Path).Read<Doc>("none"));
    }

    // A ':' names an alternate data stream on NTFS, and the lock on such a name never let go; every name is a plain file name.
    [Theory]
    [InlineData("land:repo:main")]
    [InlineData("a*b")]
    [InlineData("a?b")]
    public void A_name_that_is_not_a_plain_file_name_is_refused(string name)
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        Assert.Throws<ArgumentException>(() => store.Lock(name, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentException>(() => store.Write(name, new Doc("x", 1, DateTimeOffset.UnixEpoch)));
    }

    [Fact]
    public void A_written_document_reads_back_whole()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        var doc = new Doc("a", 3, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        store.Write("doc", doc);
        Assert.Equal(doc, store.Read<Doc>("doc"));
    }

    [Fact]
    public void A_torn_file_reads_the_spare_which_is_the_previous_write()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        store.Write("doc", new Doc("first", 1, default));
        store.Write("doc", new Doc("second", 2, default));
        File.WriteAllText(Path.Combine(dir.Path, "doc.json"), "{\"name\": \"sec");
        Assert.Equal("first", store.Read<Doc>("doc")!.Name);
    }

    [Fact]
    public void A_write_that_fails_leaves_the_file_as_it_was_and_no_temp()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        store.Write("doc", new Doc("kept", 1, default));
        Assert.ThrowsAny<Exception>(() => store.Write("doc", new Unwritable()));
        Assert.Equal("kept", store.Read<Doc>("doc")!.Name);
        Assert.DoesNotContain(Directory.GetFiles(dir.Path), f => f.EndsWith(".tmp"));
    }

    [Fact]
    public void A_held_lock_names_its_holder_past_the_wait()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        using var held = store.Lock("doc", TimeSpan.Zero);
        var error = Assert.Throws<TimeoutException>(() => store.Lock("doc", TimeSpan.Zero));
        Assert.Contains(Environment.ProcessId.ToString(), error.Message);
    }

    [Fact]
    public void A_released_lock_can_be_taken_again()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        store.Lock("doc", TimeSpan.Zero).Dispose();
        store.Lock("doc", TimeSpan.Zero).Dispose();
    }

    [Fact]
    public void A_lock_left_by_a_dead_process_is_taken_over()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        File.WriteAllText(Path.Combine(dir.Path, "doc.lock"), "pid:2147483000");
        store.Lock("doc", TimeSpan.Zero).Dispose();
    }

    [Fact]
    public void A_name_that_leaves_the_folder_is_refused()
    {
        using var dir = new Scratch();
        Assert.Throws<ArgumentException>(() => new FileStore(dir.Path).Write("..\\out", new Doc("x", 1, default)));
    }
}
