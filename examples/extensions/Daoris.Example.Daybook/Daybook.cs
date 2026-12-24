using System.Text.Json;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Example.Daybook;

/// <summary>What the person writes in `daybook/daybook.json` under Daoris's home: the note every new conversation starts with, and how often what was
/// finished goes on a page.</summary>
public sealed record Settings(string? Note = null, TimeSpan? Every = null);

/// <summary>A service with no window of its own. It adds the person's note to each new conversation before anyone reads it, follows what conversations hand
/// back, writes that on a page of a folder from time to time, and answers whoever asks what is not on a page yet.</summary>
public sealed class Daybook : IExtension<IReadOnlyList<IService>>, IService
{
    /// <summary>The request it serves. A door over this kind lets an agent ask.</summary>
    public const string Ask = "act.daybook@1";
    /// <summary>What it alone may send: its own reminder, and the fact that a page was written.</summary>
    public const string Due = "daybook.due@1", Written = "daybook.written@1";
    const string Before = "daybook.before", Finished = "daybook.finished", Pages = "daybook.pages", File = "daybook.json";
    static readonly TimeSpan Lease = TimeSpan.FromSeconds(30), Again = TimeSpan.FromMinutes(1), Hourly = TimeSpan.FromHours(1), Least = TimeSpan.FromSeconds(1);

    Start start = new("", TimeProvider.System);

    public IReadOnlyList<IService> Extend(IReadOnlyList<IService> current, Start start)
    {
        this.start = start;
        return [.. current, this];
    }

    public Service Member { get; } = new("daybook", [Due, Written], [Ask], []);

    public async Task<Task> OpenAsync(Handle handle, CancellationToken until)
    {
        // The machine is reached through Hal, which the gate judges and the record shows as it does for everyone.
        var hal = new HalClient(handle);
        var folder = (await hal.OpenLeaseAsync($"{start.Home}/daybook", Soon, write: true, until)).Required();
        try
        {
            await folder.CreateFolderAsync();
            var opening = new Opening(this, handle, folder);
            await opening.JoinAsync(until);
            return opening.ReadAsync();
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    DateTimeOffset Now => start.Clock.GetUtcNow();
    DateTimeOffset Soon => Now + Lease;

    /// <summary>One opening of the record. What it knows it read there, so nothing is kept from the opening before.</summary>
    sealed class Opening(Daybook book, Handle handle, ILease folder)
    {
        readonly Lock gate = new();
        readonly List<string> lines = [];
        DateTimeOffset due;
        string? said;

        public async Task JoinAsync(CancellationToken until)
        {
            var through = await handle.DeclareAndJoinAsync(Finished, [RuntimeProtocol.Closed, Written], fromStart: true, until);
            while (await handle.ReadThroughAsync(Finished, through) is { } past)
                if (past.Message.Message is { Kind: Written } page) lines.RemoveRange(0, JsonSerializer.Deserialize<int>(page.Body));
                else Note(past);
            await handle.DeclareAndJoinAsync(book.Member.Name, [Ask], limit: 1, Lease, until: until);
            await handle.DeclareAndJoinAsync(Pages, [Due], limit: 1, Lease, until: until);
            await handle.InterceptAsync(Before, [RuntimeProtocol.Start], limit: 1, Lease, until);
            await handle.SendAdmittedAsync(await NextAsync());   // a reminder ends with the opening that set it
            await SayAsync();
        }

        /// <summary>Four readings of one handle, each of its own group, so a page that takes a while holds up neither a start nor an answer. The first that
        /// fails ends all.</summary>
        public async Task ReadAsync()
        {
            using (folder)
            {
                Task[] readings = [InterceptAsync(), FollowAsync(), AnswerAsync(), WriteAsync()];
                await await Task.WhenAny(readings);
                await Task.WhenAll(readings);
            }
        }

        // Intercepting: a start is here after the gate allowed it and before the runtime has it.
        async Task InterceptAsync()
        {
            while (await handle.ReadAsync(group: Before) is { } read)
            {
                var message = read.Message.Message;
                var note = (await SettingsAsync()).Note;
                // One opened from another conversation has the note already. What cannot be changed goes on as it was written.
                if (string.IsNullOrWhiteSpace(note) || message.Attrs["from"] is not null
                    || (await handle.Change(read.Receipt, message with { Body = $"{note}\n\n{message.Body}" })).Verdict != Verdict.Admitted)
                    await handle.Acknowledge(read.Receipt);
            }
        }

        // Following: it reads what has happened, and nobody waits for it. Its own pages it knows already.
        async Task FollowAsync()
        {
            while (await handle.ReadAsync(group: Finished) is { } read)
                if (read.Message.Message.Kind != Written)
                {
                    Note(read);
                    await SayAsync();
                }
        }

        void Note(Read read)
        {
            if (SessionFact.Read(read.Message.Message) is not SessionFact.Closed { Result: { } result }) return;
            lock (gate) lines.Add($"- {read.Message.At:u} {result.ReplaceLineEndings(" ")}");
        }

        // Taking: each question is this group's until it is answered.
        async Task AnswerAsync()
        {
            while (await handle.ReadAsync(group: book.Member.Name) is { } read)
                await handle.Acknowledge(read.Receipt, new(RuntimeProtocol.Done, read.Message.Message.Subject) { Text = Page() });
        }

        // Scheduling: the reminder is a message of its own that comes when it is due. What is given back still counts against its group's limit, so
        // the reminders have a group apart from the questions.
        async Task WriteAsync()
        {
            while (await handle.ReadAsync(group: Pages) is { } read)
                if (read.Message.Message.Due == due) await WriteAsync(read);
                else await handle.Acknowledge(read.Receipt);   // left by an earlier opening, whose place this one's reminder took
        }

        async Task WriteAsync(Read reminder)
        {
            string page;
            int count;
            lock (gate) (page, count) = (Page(), lines.Count);
            var name = $"{due.UtcDateTime:yyyy-MM-dd HHmmss}.md";
            try { if (count > 0) await folder.WriteWholeAsync(name, System.Text.Encoding.UTF8.GetBytes(page)); }
            catch (HalFault busy) when (busy.Fault != Fault.Ended)
            {
                // Given back, the same reminder comes again later, as often as it takes.
                await SayAsync($"{name} could not be written: {busy.Message}");
                await handle.GiveBack(reminder.Receipt, book.Now + Again);
                return;
            }
            // Together or not at all: the page is on record, the next reminder is set and this one is done.
            using var unit = handle.BeginUnit();
            if (count > 0) unit.Send(new(Written, name) { Body = JsonSerializer.Serialize(count) });
            unit.Send(await NextAsync());
            unit.Acknowledge(reminder.Receipt);
            await unit.CommitAsync();
            lock (gate) lines.RemoveRange(0, count);
            await SayAsync();
        }

        async Task<Message> NextAsync()
        {
            var every = (await SettingsAsync()).Every ?? Hourly;
            // A page is named by its second, so no two share one. The record keeps a time to the millisecond.
            due = DateTimeOffset.FromUnixTimeMilliseconds((book.Now + (every < Least ? Least : every)).ToUnixTimeMilliseconds());
            return new(Due, "page") { Due = due };
        }

        string Page()
        {
            lock (gate) return string.Join('\n', lines);
        }

        // A slip in the person's file, or a folder that cannot be read now, must not stop their conversations.
        async Task<Settings> SettingsAsync()
        {
            try { return await folder.ReadAsync(File) is { } bytes ? JsonSerializer.Deserialize<Settings>(bytes, JsonSerializerOptions.Web) ?? new() : new(); }
            catch (Exception wrong) when (wrong is JsonException or HalFault { Fault: not Fault.Ended })
            {
                await SayAsync($"{File} cannot be read: {wrong.Message}");
                return new();
            }
        }

        // Settings shows this line beside the extension. It is all of this service a person sees there.
        async Task SayAsync(string? trouble = null)
        {
            Task told;
            lock (gate)   // sent in the order it was said, whichever reading says it
            {
                var text = trouble ?? $"{lines.Count} finished since the last page.";
                if (text == said) return;
                told = handle.SendAdmittedAsync(ExtensionProtocol.Say(book.Member, said = text));
            }
            await told;
        }
    }
}
