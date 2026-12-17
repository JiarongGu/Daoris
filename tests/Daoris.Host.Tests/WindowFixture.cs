using System.Text.Json;
using Daoris.Views;

namespace Daoris.Host.Tests;

public abstract class WindowFixture(int seconds, string folder)
{
    protected readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(seconds));

    protected Task<PressReply> Press(HostWindow window, string row, string verb, object? payload = null, string? key = null, long version = 1) =>
        window.PressAsync(new(row, version, verb, JsonSerializer.SerializeToElement(payload), key ?? Guid.NewGuid().ToString()),
            () => Task.FromResult<string?>(folder)).WaitAsync(bound.Token);

    protected async Task<AccountView> Account(HostWindow window, string provider, Func<AccountView, bool> ready)
    {
        while (true)
        {
            var rows = window.Open(new("home")).Snapshot!.Rows;
            var item = rows.Single(r => r.Id == "accounts").Providers!.Single(p => p.Provider == provider).Accounts.Single();
            if (ready(item)) return item;
            await window.Changed.WaitAsync(bound.Token);
        }
    }
}
