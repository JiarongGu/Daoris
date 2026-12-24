namespace Daoris.Desktop;

/// <summary>One thing that waits for the person, as the page says it: the place where it is settled, and what its list calls it.</summary>
sealed record Call(string Place, string Title, string? Text = null);

/// <summary>What a reminder needs of the desktop. Everything here runs on the window's own thread, which <see cref="Post"/> leads to.</summary>
interface IDesk
{
    void Post(Action act);
    /// <summary>The person has the window in front of them, so what waits is already in sight.</summary>
    bool Watched { get; }
    void Show(Call call);
    void Clear();
    /// <summary>Brings the window forward, as it was before it was put away.</summary>
    void Front();
}

/// <summary>Reminds a person who is elsewhere of what waits for them, and brings them back to it. The page says what waits, once for each thing. Here it is only
/// decided whether the person needs telling. There is one reminder at a time, and it goes when it is settled or the person comes back.</summary>
sealed class Reminder(IDesk desk, Action<string> visit, TimeProvider time) : IDisposable
{
    /// <summary>What is settled at once, by a standing answer say, or while the person only glances away, is no reason to call.</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromSeconds(1.5);

    Call? standing;
    ITimer? timer;

    /// <summary>Takes the page's word for what waits now, or that what it last named no longer does.</summary>
    public void Take(Call? call) => desk.Post(() =>
    {
        Drop();
        if (call is null) return;
        standing = call;
        timer = time.CreateTimer(_ => desk.Post(() => Remind(call)), null, Settle, Timeout.InfiniteTimeSpan);
    });

    void Remind(Call call)
    {
        if (!ReferenceEquals(call, standing)) return;
        if (desk.Watched) Drop(); else desk.Show(call);
    }

    /// <summary>The person is back at the window, where the list says the rest.</summary>
    public void Seen() => Drop();

    /// <summary>The person took up the reminder.</summary>
    public void Open()
    {
        var call = standing;
        Drop();
        desk.Front();
        if (call is not null) visit(call.Place);
    }

    void Drop()
    {
        timer?.Dispose();
        timer = null;
        standing = null;
        desk.Clear();
    }

    public void Dispose() => timer?.Dispose();
}

/// <summary>Windows' own notification, from an icon that is in the tray only as long as something waits. Taking the icon away takes its notification away too, so the
/// one that can still be pressed is always the one that stands. Windows keeps it quiet by its own rules, such as do not disturb.</summary>
sealed class TrayDesk : IDesk, IDisposable
{
    readonly Form form;
    readonly NotifyIcon icon;
    FormWindowState before;

    public event Action? Pressed;

    public TrayDesk(Form form)
    {
        this.form = form;
        icon = new() { Icon = form.Icon ?? SystemIcons.Application };
        icon.BalloonTipClicked += (_, _) => Pressed?.Invoke();
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Pressed?.Invoke(); };
        form.Resize += (_, _) => { if (form.WindowState != FormWindowState.Minimized) before = form.WindowState; };
    }

    public void Post(Action act)
    {
        // A page or a timer can still speak while the window closes. Nobody is left to remind then.
        try { if (form.IsHandleCreated && !form.IsDisposed) form.BeginInvoke(() => { if (!form.IsDisposed) act(); }); }
        catch (InvalidOperationException) { }
    }

    // A dialog of this window is the window too.
    public bool Watched => Form.ActiveForm is not null && form.WindowState != FormWindowState.Minimized;

    public void Show(Call call)
    {
        // What Windows takes: 63 characters of a title, 255 of a text, which cannot be empty, and 127 beside the pointer.
        icon.Text = Fit(call.Title, 127);
        icon.Visible = true;
        icon.ShowBalloonTip(10_000, Fit(call.Title, 63), Fit(string.IsNullOrWhiteSpace(call.Text) ? form.Text : call.Text, 255), ToolTipIcon.None);
    }

    public void Clear() => icon.Visible = false;

    public void Front()
    {
        if (form.WindowState == FormWindowState.Minimized) form.WindowState = before;
        form.Show();
        form.Activate();
        form.BringToFront();
    }

    internal static string Fit(string text, int most)
    {
        if (text.Length <= most) return text;
        var end = most - 1;
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end].TrimEnd() + "…";
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}
