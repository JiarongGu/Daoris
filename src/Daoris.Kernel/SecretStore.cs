using System.Diagnostics;
using System.Text;

namespace Daoris.Kernel;

/// <summary>The system's protection of bytes for the user Daoris runs as: what <see cref="Protect"/> sealed only <see cref="Unprotect"/> on this machine, as this user, opens.
/// A port: the Host wires Windows's data protection (DPAPI) where it runs on Windows (design 49 moves it to the system layer), and a test its own.</summary>
public interface IProtection
{
    byte[] Protect(byte[] data);
    byte[] Unprotect(byte[] data);
}

/// <summary>Daoris's own store of confidential values (a key the owner pasted): one document a value in a folder of Daoris's that no agent is handed, kept through
/// <see cref="FileStore"/>, holding only the value's bytes as <see cref="IProtection"/> sealed them, so no file holds a value in clear. Read only by the code that authenticates,
/// and by the seal, which searches what an agent says for every value held here. With no protection wired (a system whose keychain is not wired yet) it keeps nothing and
/// says so. The protection stops a plain read of the file, not a process of the same user, which can ask the system to open it as Daoris does: the boundary against that is
/// design 46's gate on what an agent reads of Daoris's home.</summary>
public sealed class SecretStore(FileStore store, IProtection? protection)
{
    readonly object gate = new();
    Dictionary<string, string>? held;   // under `gate`: every value, read once from the folder

    public void Put(string name, string value)
    {
        if (protection is null) throw new PlatformNotSupportedException("Daoris keeps a confidential value only under the system's protection, and this system's keychain is not wired yet");
        lock (gate)
        {
            store.Write(name, Convert.ToBase64String(protection.Protect(Encoding.UTF8.GetBytes(value))));
            Held()[name] = value;
        }
    }

    public string? Get(string name)
    {
        lock (gate) return Held().GetValueOrDefault(name);
    }

    public void Remove(string name)
    {
        lock (gate)
        {
            store.Delete(name);
            Held().Remove(name);
        }
    }

    /// <summary>Every value held, for the seal's search.</summary>
    public IReadOnlyList<string> Values()
    {
        lock (gate) return [.. Held().Values];
    }

    // Read whole before it is kept: a value that cannot be read (held open, damaged, sealed for another user or machine) is passed over with a fault told, and the others stand.
    Dictionary<string, string> Held()
    {
        if (held is not null) return held;
        var read = new Dictionary<string, string>();
        if (protection is not null)
            foreach (var name in store.Names())
            {
                try { read[name] = Encoding.UTF8.GetString(protection.Unprotect(Convert.FromBase64String(store.Read<string>(name) ?? throw new IOException("it could not be read")))); }
                catch (Exception e) { Trace.TraceError($"the sealed value '{name}' was passed over ({e.GetType().Name}: {e.Message})"); }
            }
        return held = read;
    }
}
