using System.Text;
using System.Text.Json;
using Daoris.Testing;

namespace Daoris.Plugins.Tests;

/// <summary>A program behind the tools of the example format (examples/extensions/Daoris.Example.Paper), which no maker uses, so nothing the service does can lean on
/// one that somebody does.</summary>
static class PaperServer
{
    /// <summary>The answer is the text a call returns, one of the shapes below, or a throw to die by.</summary>
    public static FakeProgram Of(Func<string, JsonElement, ProgramIo, Task<object>> answer, params (string Name, bool Destructive)[] tools) => async (io, killed) =>
    {
        using var turn = new SemaphoreSlim(1);
        async Task Say(object line)
        {
            await turn.WaitAsync(killed);
            try { await io.Output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(line).Append((byte)'\n').ToArray(), killed); }
            finally { turn.Release(); }
        }
        using var reader = new StreamReader(io.Input);
        var died = new TaskCompletionSource<int>();
        while (true)
        {
            var next = reader.ReadLineAsync(killed).AsTask();
            if (await Task.WhenAny(next, died.Task) == died.Task) return await died.Task;
            if (await next is not { } line) return 0;
            var asked = JsonElement.Parse(line);
            var id = asked.GetProperty("id").GetInt32();
            if (asked.TryGetProperty("list", out _))
                await Say(new { id, tools = tools.Select(t => new { name = t.Name, description = $"Does {t.Name}", input = new { type = "object" }, destructive = t.Destructive }) });
            if (!asked.TryGetProperty("tool", out var tool)) continue;
            _ = Task.Run(async () =>
            {
                try
                {
                    var said = await answer(tool.GetString()!, asked.GetProperty("arguments"), io);
                    await Say(said is string text ? new { id, text } : ((Func<int, object>)said)(id));
                }
                catch (Exception e)
                {
                    await io.Error.WriteAsync(Encoding.UTF8.GetBytes($"\nfell over: {e.Message}\n"), killed);
                    died.TrySetResult(7);
                }
            }, killed);
        }
    };

    public static Func<int, object> Failing(string text) => id => new { id, text, failed = true };
    public static Func<int, object> Filing(string text, string file) => id => new { id, text, file };
}
