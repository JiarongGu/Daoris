using Daoris.Extension;
using Daoris.Hal;

namespace Daoris.Example.Headroom;

/// <summary>Keeps a quarter of the machine for the person at it. Everything that starts programs already asks the platform
/// how much room there is, so wrapping that one answer is enough: no service, driver or page knows of this.</summary>
public sealed class Headroom : IExtension<IPlatform>
{
    public IPlatform Extend(IPlatform current, Start start) => new Kept(current);

    sealed class Kept(IPlatform system) : IPlatform, ILoad
    {
        public ILoad Load => this;

        public MachineLoad Machine()
        {
            var all = system.Load.Machine();
            return all with
            {
                Processors = Math.Max(1, all.Processors - all.Processors / 4),
                MemoryAvailable = Math.Max(0, all.MemoryAvailable - all.MemoryTotal / 4),
            };
        }

        public IPaths Paths => system.Paths;
        public IFiles Files => system.Files;
        public IProcesses Processes => system.Processes;
        public IRepositories? Repositories => system.Repositories;
        public IReadOnlyDictionary<string, string> ProgramEnvironment => system.ProgramEnvironment;
        public FilePath ResolveHome(string? folder) => system.ResolveHome(folder);
        public int? Enter(IReadOnlyList<string> arguments) => system.Enter(arguments);
    }
}
