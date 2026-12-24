namespace Daoris.Hal.Wsl;

/// <summary>The programs of Windows and of the distributions beside it as one: a start that names a site runs there, any other is handed on. What Windows
/// holds of a start at a site is its `wsl.exe`. What that leaves in the distribution no job holds and no reading counts, so its end is seen to here, with
/// the tree's and the group's.</summary>
/// <param name="windows">How a program of Windows is started and ended.</param>
public sealed class WslProcesses(IProcesses windows, WslSites sites, TimeProvider clock) : IProcesses
{
    public ISites Sites => sites;
    public IReadOnlyDictionary<string, string> RequiredEnvironment => windows.RequiredEnvironment;
    public StringComparison VariableNames => windows.VariableNames;

    public StartResult Start(StartSpec spec) => spec.Site is { } site ? There(site, spec, windows.Start) : windows.Start(spec);

    public IGroup OpenGroup() => new Group(this, windows.OpenGroup(), clock);

    StartResult There(string site, StartSpec spec, Func<StartSpec, StartResult> start)
    {
        if (spec.Unrepresentable() is { } wrong) return new StartResult.NotStarted(StartFailure.Unrepresentable, wrong);
        var (command, left, refused) = sites.For(site, spec);
        if (refused is not null) return refused;
        return start(command!) is var result && result is StartResult.Started { Tree: var tree } ? new StartResult.Started(new Tree(tree, left!)) : result;
    }

    sealed class Tree : ITree
    {
        readonly ITree tree;
        readonly WslSites.Left left;
        readonly Lock gate = new();
        bool asked, killed;

        public Tree(ITree tree, WslSites.Left left)
        {
            (this.tree, this.left) = (tree, left);
            Exited = EndedAsync();
        }

        public int Id => tree.Id;
        public Stream Input => tree.Input;
        public Stream Output => tree.Output;
        public Stream Error => tree.Error;
        public Task<Exit> Exited { get; }

        /// <summary>Nothing is left there, as far as this start goes.</summary>
        public bool Over => left.Over;

        // Windows was asked nothing, so only this knows that the ask went out. The search for what is left begins before the end is told.
        async Task<Exit> EndedAsync()
        {
            var end = await tree.Exited.ConfigureAwait(false);
            lock (gate)
                if (asked && end.Kind == ExitKind.Finished) end = end with { Kind = ExitKind.Stopped };
            left.Ended(end.Code, end.Kind == ExitKind.Killed);
            return end;
        }

        /// <summary>The end of what it left there too. One that failed is tried again with the next call.</summary>
        public async Task GoneAsync()
        {
            await Exited.ConfigureAwait(false);
            await left.EndAsync().ConfigureAwait(false);
        }

        public void Kill()
        {
            tree.Kill();
            lock (gate) killed = true;
        }

        /// <summary>The ask goes to the programs there, since `wsl.exe` hands no break on.</summary>
        public bool RequestStop()
        {
            lock (gate)
            {
                if (killed || tree.Exited.IsCompleted) return false;
                if (!asked) _ = left.AskAsync();
                return asked = true;
            }
        }

        public async ValueTask DisposeAsync()
        {
            Kill();
            await tree.DisposeAsync().ConfigureAwait(false);
            await Exited.ConfigureAwait(false);
        }
    }

    /// <summary>A group of Windows and what its starts leave at sites. It is over once both are, and a failed end is tried again for whichever is left.</summary>
    sealed class Group(WslProcesses processes, IGroup group, TimeProvider clock) : IGroup
    {
        readonly Lock gate = new();
        readonly List<Tree> there = [];
        volatile bool elsewhere;

        public StartResult Start(StartSpec spec)
        {
            if (spec.Site is not { } site) return group.Start(spec);
            elsewhere = true;
            lock (gate)   // its end looks at the list only once no start can add to it
            {
                var result = processes.There(site, spec, group.Start);
                if (result is StartResult.Started { Tree: Tree tree })
                {
                    there.RemoveAll(one => one.Over);
                    there.Add(tree);
                }
                return result;
            }
        }

        /// <summary>What Windows holds. Of a start at a site that is `wsl.exe` alone.</summary>
        public Usage Measure() => group.Measure() with { Partial = elsewhere };

        public ValueTask DisposeAsync() => new(EndAsync(new GroupDeadline(clock)));

        public async Task EndAsync(GroupDeadline deadline)
        {
            await group.EndAsync(deadline).ConfigureAwait(false);
            Tree[] trees;
            lock (gate) trees = [.. there];
            await deadline.WaitAsync(Task.WhenAll(trees.Select(tree => tree.GoneAsync()))).ConfigureAwait(false);
        }
    }
}
