using Daoris.Kernel;

namespace Daoris.Views;

/// <summary>The panels of one window watch. Each contribution folds its records and draws its panels on a worker of its own, in the order of the record,
/// and the window reads what was drawn last. So a slow one is late with its own panels and holds up nothing else: not the watch, not the paint, not
/// another contribution. One that fails or does not come back keeps the last panels it showed and says why it stopped.</summary>
sealed class Displays : IDisposable
{
    /// <summary>How long one call into a contribution may last. It is stopped at the second look that finds it in the same call.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    readonly Contribution[] contributions;
    readonly ILookup<string, Contribution> following;

    /// <summary>Changed is told each panel that came, went or was replaced, on the worker that drew it.</summary>
    public Displays(IEnumerable<DisplaySource> contributed, TimeProvider clock, Action<IReadOnlyList<Panel>> changed)
    {
        contributions = [.. contributed.Select(source => new Contribution(source, clock, changed))];
        following = contributions.SelectMany(c => c.Kinds.Distinct().Select(kind => (kind, c))).ToLookup(pair => pair.kind, pair => pair.c);
    }

    public IEnumerable<string> Kinds => following.Select(group => group.Key);

    /// <summary>Hand a record to whoever follows its kind. None of their code runs here.</summary>
    public void Apply(Read read)
    {
        foreach (var contribution in following[read.Message.Message.Kind]) contribution.Take(read);
    }

    /// <summary>A place is on screen. Until then records are only folded, so replaying a long one draws nothing.</summary>
    public void Open()
    {
        foreach (var contribution in contributions) contribution.Open();
    }

    /// <summary>What a place shows now, in the order the contributions stand and then the order their panels came.</summary>
    public IReadOnlyList<Row> At(string place) => [.. contributions.SelectMany(c => c.Shown).Where(row => row.Panel!.ShowsAt(place))];

    public void Dispose()
    {
        foreach (var contribution in contributions) contribution.Dispose();
    }

    sealed class Slot(string id, DisplayFold fold)
    {
        public string Id => id;
        public DisplayFold? Fold { get; private set; } = fold;
        public string? Trouble { get; private set; }
        public Row? Row { get; set; }
        public bool Stale { get; set; }
        public Read Last { get; set; } = null!;
        public void Fail(Exception e) => (Fold, Trouble) = (null, e.Message);
    }

    sealed class Contribution(DisplaySource source, TimeProvider clock, Action<IReadOnlyList<Panel>> changed) : IDisposable
    {
        readonly OrderedDictionary<string, Slot> slots = new();   // the worker's alone
        readonly Lock gate = new();
        List<Read> waiting = [];
        ITimer? timer;
        bool open, owed, working;
        volatile bool stopped;
        volatile IReadOnlyList<Row> shown = [];
        volatile Read? last;
        // Odd while the contribution's own code runs. The timer compares two looks.
        long steps, seen;

        public IReadOnlyList<string> Kinds => source.Kinds;
        public IReadOnlyList<Row> Shown => shown;

        public void Take(Read read)
        {
            lock (gate)
            {
                if (stopped) return;
                waiting.Add(read);
                owed = true;
                Work();
            }
        }

        public void Open()
        {
            lock (gate)
            {
                if (open) return;
                open = true;
                if (owed) Work();
            }
        }

        public void Dispose()
        {
            lock (gate) End();
        }

        // The callers hold the gate.
        void Work()
        {
            if (working || stopped) return;
            working = true;
            seen = -1;
            timer ??= clock.CreateTimer(_ => Look(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            timer.Change(Limit, Limit);
            _ = Task.Run(Run);
        }

        void End()
        {
            stopped = true;
            waiting = [];
            timer?.Dispose();
        }

        void Run()
        {
            try
            {
                while (true)
                {
                    List<Read> reads;
                    bool draw;
                    lock (gate)
                    {
                        if (stopped) return;
                        if (waiting.Count == 0 && !(open && owed))
                        {
                            working = false;
                            timer!.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                            return;
                        }
                        reads = waiting;
                        waiting = [];
                        draw = open;
                        if (draw) owed = false;
                    }
                    foreach (var read in reads)
                    {
                        if (stopped) return;
                        Fold(last = read);
                    }
                    // Whatever came together is drawn once.
                    if (draw) Draw();
                }
            }
            catch (Exception e) { Stop(e.Message); }
        }

        T Within<T>(Func<T> code)
        {
            Interlocked.Increment(ref steps);
            try { return code(); }
            finally { Interlocked.Increment(ref steps); }
        }

        void Fold(Read read)
        {
            string? key;
            Exception? failure = null;
            // A record whose slot cannot be told has no panel to say so on. The contribution's unnamed slot carries it.
            try { key = Within(() => source.Slot(read)); }
            catch (Exception e) { (key, failure) = ("", e); }
            if (key is null) return;
            if (!slots.TryGetValue(key, out var slot))
                slots[key] = slot = new(key.Length == 0 ? $"panel/{source.Id}" : $"panel/{source.Id}/{key}", source.Begin());
            if (slot.Fold is not { } fold) return;
            if (failure is null)
                try { if (!Within(() => fold.Take(read))) return; }
                catch (Exception e) { failure = e; }
            if (failure is not null) slot.Fail(failure);
            (slot.Stale, slot.Last) = (true, read);
        }

        void Draw()
        {
            List<Panel> told = [];
            foreach (var slot in slots.Values)
            {
                if (!slot.Stale) continue;
                if (stopped) return;
                slot.Stale = false;
                var prior = slot.Row;
                Panel? next = null;
                var same = false;
                if (slot.Fold is { } fold)
                    try
                    {
                        (next, same) = Within(() =>
                        {
                            var panel = fold.Show();
                            return (panel, panel == prior?.Panel);
                        });
                    }
                    catch (Exception e) { slot.Fail(e); }
                if (slot.Trouble is { } trouble) next = Troubled(prior?.Panel, trouble);
                else if (same) continue;
                slot.Row = next is null ? null : Line(slot.Id, prior, slot.Last, next);
                told.AddRange(new[] { prior?.Panel, next }.OfType<Panel>());
            }
            if (told.Count == 0) return;
            lock (gate)
            {
                if (stopped) return;
                shown = [.. slots.Values.Select(slot => slot.Row).OfType<Row>()];
            }
            changed(told);
        }

        Panel Troubled(Panel? prior, string why) => (prior ?? new Panel(source.Id) { Place = "home" }) with { Trouble = why };

        static Row Line(string id, Row? prior, Read read, Panel panel) => new(id, "panel", Math.Max(read.Pos, (prior?.Version ?? 0) + 1), new("views.panel"),
            prior?.Since ?? read.Message.At, read.Message.At, new(read.Message.Seq, read.Message.Message.Re)) { Panel = panel };

        // A call that never returns keeps its thread, and nothing it still does is shown.
        void Look()
        {
            lock (gate)
            {
                if (!working || stopped) return;
                var now = Interlocked.Read(ref steps);
                if (now % 2 == 0 || now != seen) { seen = now; return; }
            }
            Stop($"It did not finish in {Limit.TotalSeconds:0} seconds.");
        }

        void Stop(string why)
        {
            lock (gate)
            {
                if (stopped || last is not { } read) return;
                End();
                shown = shown.Count == 0 ? [Line($"panel/{source.Id}", null, read, Troubled(null, why))]
                    : [.. shown.Select(row => Line(row.Id, row, read, Troubled(row.Panel, why)))];
            }
            changed([.. shown.Select(row => row.Panel!)]);
        }
    }
}
