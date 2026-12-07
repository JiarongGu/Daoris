using Daoris.Kernel;
using Xunit;

namespace Daoris.Kernel.Tests;

public class SecretStoreTests
{
    // Its bytes turned, so no file holds a value in clear; the first `failing` opens fail, as a file held open or sealed elsewhere does.
    sealed class Turned(int failing = 0) : IProtection
    {
        int left = failing;
        public byte[] Protect(byte[] data) => [.. data.Select(b => (byte)(b ^ 0x5A))];
        public byte[] Unprotect(byte[] data) => left-- > 0 ? throw new System.Security.Cryptography.CryptographicException("not now") : Protect(data);
    }

    // A replaced value never comes back: no spare of it stays on disk, so a damaged file reads as no value, never the one it replaced.
    [Fact]
    public void A_replaced_value_is_not_read_back_when_the_file_that_replaced_it_is_damaged()
    {
        using var dir = new Scratch();
        var store = new SecretStore(dir.Path, new Turned());
        store.Put("a", "the-old-key");
        store.Put("a", "the-new-key");
        File.WriteAllText(dir.Sub("a.json"), "{ damaged");

        Assert.Null(new SecretStore(dir.Path, new Turned()).Get("a"));
        Assert.Equal(["a.json"], Directory.GetFiles(dir.Path).Select(Path.GetFileName));
    }

    // A file that could not be read once is read again at the next use: only what was read is kept.
    [Fact]
    public void A_value_that_could_not_be_read_once_is_read_at_the_next_use()
    {
        using var dir = new Scratch();
        new SecretStore(dir.Path, new Turned()).Put("a", "the-key");
        var store = new SecretStore(dir.Path, new Turned(failing: 1));

        Assert.Empty(store.Values());
        Assert.Equal("the-key", store.Get("a"));
        Assert.Equal(["the-key"], store.Values());
    }
}
