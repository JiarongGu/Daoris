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

    // Reads the document, and says when it is half way through the file and waits there until released.
    [System.Text.Json.Serialization.JsonConverter(typeof(Held))]
    sealed record Slow(string Name);

    sealed class Held : System.Text.Json.Serialization.JsonConverter<Slow>
    {
        public static readonly ManualResetEventSlim Reading = new(false), Release = new(false);

        public override Slow Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options)
        {
            Reading.Set();
            Release.Wait();
            reader.Skip();
            return new Slow("read");
        }

        public override void Write(System.Text.Json.Utf8JsonWriter writer, Slow value, System.Text.Json.JsonSerializerOptions options) => writer.WriteStringValue(value.Name);
    }

    [Fact]
    public async Task A_write_replaces_the_document_while_another_reader_has_it_open()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        store.Write("doc", new Slow("old"));
        var reader = Task.Run(() => store.Read<Slow>("doc"));
        Held.Reading.Wait(TimeSpan.FromSeconds(30));   // the reader holds the file now
        try { store.Write("doc", new Slow("new")); }
        finally { Held.Release.Set(); }
        await reader;
        Assert.Equal("read", store.Read<Slow>("doc")!.Name);
        Assert.Equal("\"new\"", File.ReadAllText(Path.Combine(dir.Path, "doc.json")).Trim());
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
        File.WriteAllText(Path.Combine(dir.Path, "doc.lock"), "pid:2147483000 start:2000-01-01T00:00:00.0000000+00:00");
        store.Lock("doc", TimeSpan.Zero).Dispose();
    }

    [Fact]
    public void A_lock_whose_pid_now_belongs_to_a_process_that_started_later_is_taken_over()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        // The pid is alive, but not the process that wrote the lock: that one started long before this one.
        File.WriteAllText(Path.Combine(dir.Path, "doc.lock"), $"pid:{Environment.ProcessId} start:2000-01-01T00:00:00.0000000+00:00");
        store.Lock("doc", TimeSpan.Zero).Dispose();
    }

    [Theory]
    [InlineData("pid:2147483000")]
    [InlineData("not a lock")]
    [InlineData("")]   // a holder that died between creating its file and writing it
    public void A_lock_file_that_names_no_pid_and_start_has_no_holder_and_is_taken(string text)
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        File.WriteAllText(Path.Combine(dir.Path, "doc.lock"), text);   // an older build's form, or damaged: no process has it open
        store.Lock("doc", TimeSpan.Zero).Dispose();
    }

    [Fact]
    public void A_name_that_leaves_the_folder_is_refused()
    {
        using var dir = new Scratch();
        Assert.Throws<ArgumentException>(() => new FileStore(dir.Path).Write("..\\out", new Doc("x", 1, default)));
    }
}
