using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Plugins;

/// <summary>Take only admitted tool requests. The worker holds the take through the
/// reply. Loss after take interrupts it, never launches a second copy of the program.</summary>
public sealed partial class PluginService
{
    readonly RecordWrites writes;
    readonly ProgramRunner programs;
    readonly string? path;
    readonly CancellationTokenSource closing = new();
    Handle Handle => writes.Handle;

    PluginService(RecordWrites writes, string? path) => (this.writes, programs, this.path) = (writes, new(writes, closing.Token), path);

    public static async Task<PluginService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, CancellationToken until,
        string? path = null)
    {
        var writes = new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100));
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, int.MaxValue, lease, until: until), until);
        return new(writes, path);
    }

    public async Task RunAsync()
    {
        List<Task> workers = [];
        Task<Read?>? next = null;
        try
        {
            while (true)
            {
                next ??= Handle.ReadAsync();
                var ready = await Task.WhenAny([next, .. workers]);
                if (ready != next)
                {
                    workers.Remove(ready);
                    await ready;
                    continue;
                }
                if (await next is not { } read) break;
                next = null;
                if (read.Request) workers.Add(ServeAsync(read));
                else
                {
                    using var attachment = read.Attachment;
                    programs.Exited(read.Message.Message);
                    await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt), closing.Token);
                }
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            closing.Cancel();
            try { await Task.WhenAll(workers); }
            catch (ObjectDisposedException) { }
            catch (OperationCanceledException) { }
            closing.Dispose();
        }
    }

    async Task ServeAsync(Read read)
    {
        using var attachment = read.Attachment;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, closing.Token);
        var ct = stop.Token;
        var message = read.Message.Message;
        Message? reply = null;
        var renew = RenewAsync(read, stop);
        try
        {
            if (read.Group != Member.Name || read.Sender is not { } sender ||
                sender.Attrs["session"] is not Value.Text session || sender.Attrs["role"] is not Value.Text role ||
                sender.Attrs["place"] is not Value.Texts scopes || message.Subject != session.V ||
                !Glob.Word(Member.Served[0], message.Kind))
                throw new JsonException("Broadcast a plugin tool request from its session.");

            // The caller supplies arguments only. Resolve the program from the kernel's
            // sender stamp, including the helper's inherited role and place.
            var attrs = Attrs.None.With("role", role);
            string repository = "";
            foreach (var scope in scopes.V)
            {
                if (Scope.Of($"settings/{scope}.json") is not ({ } named, false)) throw new JsonException("Invalid place.");
                var name = named.Name[(scope.IndexOf('/') + 1)..];
                if (named == Scope.Repository(name)) attrs = attrs.With("repository", repository = name);
                else if (named == Scope.Workspace(name)) attrs = attrs.With("workspace", name);
                else if (named == Scope.Room(name)) attrs = attrs.With("room", name);
                else throw new JsonException("Invalid scope.");
            }
            var explained = await programs.RetryAsync(ConfigurationService.Explain, async () =>
            {
                var answer = await Handle.CallAsync(new(ConfigurationService.Explain, session.V)
                    { Request = true, Deadline = writes.Deadline, Attrs = attrs }, cancel: ct);
                return answer.Reply?.Message ?? throw new IOException(answer.Reason ?? answer.Word);
            }, ct);
            if (explained.Kind != ConfigurationService.Explained) throw new JsonException(explained.Text);
            var given = Given.FromBody(explained.Body);
            if (read.Revision != given.Revision)
                throw new JsonException("The configuration revision changed after admission. Send a new request.");
            if (given.Refusal is { } why) throw new JsonException(why);
            var nameOfTool = message.Kind["act.".Length..^2];
            if (given.Doors.GetValueOrDefault(nameOfTool) is not { Plugin: { } plugin } door || door.Kind != message.Kind)
                throw new JsonException("This tool is not installed here.");
            if (given.Effective?.GetValueOrDefault(nameOfTool, Cell.Refused) is not (Cell.Allow or Cell.Ask))
                throw new JsonException("This tool is refused here.");
            var input = JsonElement.Parse(message.Body, new JsonDocumentOptions { AllowDuplicateProperties = false });
            door.ValidateInput(input);
            var text = await RunProgramAsync(plugin, repository, read, input, ct);
            reply = new(Done, message.Subject) { Text = text };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception e) when (e is not ObjectDisposedException || !closing.IsCancellationRequested)
        {
            reply = new(Refused, message.Subject) { Text = e.Message };
        }
        finally
        {
            stop.Cancel();
            await renew;
        }
        if (!closing.IsCancellationRequested)
            await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt, read.Ended.IsCancellationRequested ? null : reply), closing.Token);
    }

    async Task RenewAsync(Read read, CancellationTokenSource stop)
    {
        try
        {
            var wait = read.RenewAfter(writes.Clock.GetUtcNow());
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(wait, writes.Clock, stop.Token);
                if ((await writes.RetryAsync(() => Handle.Renew(read.Receipt), stop.Token)).Verdict != Verdict.Admitted)
                {
                    stop.Cancel();
                    return;
                }
                wait = writes.Lease / 2;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch { stop.Cancel(); throw; }
    }
}
