using System.Text.Json;
using Daoris.Views;

namespace Daoris.Host.Tests;

public abstract class WindowFixture(int seconds, string folder)
{
    protected readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(seconds));

    protected Task<PressReply> Press(HostWindow window, string row, string verb, object? payload = null, string? key = null, long version = 1) =>
        window.PressAsync(new(row, version, verb, JsonSerializer.SerializeToElement(payload), key ?? Guid.NewGuid().ToString()),
            () => Task.FromResult<string?>(folder)).WaitAsync(bound.Token);

    protected async Task<T> Observe<T>(HostWindow window, Func<IReadOnlyList<Row>, T?> read, string place = "home") where T : class
    {
        while (true)
        {
            if (read(window.Open(new(place)).Snapshot!.Rows) is { } result) return result;
            await window.Changed.WaitAsync(bound.Token);
        }
    }

    protected Task<AccountView> Account(HostWindow window, string provider, Func<AccountView, bool> ready) =>
        Observe(window, rows =>
        {
            var item = rows.Single(r => r.Id == "accounts").Providers!.Single(p => p.Provider == provider).Accounts.Single();
            return ready(item) ? item : null;
        });
}
