using Daoris.Shell;

static class Program
{
    /// <summary>`gen-types <src folder>` writes the page's contract (the build runs it); otherwise this is the window, started by the host with `--data <folder>`.</summary>
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["gen-types", var src])
        {
            TypeGenerator.Write(src);
            return 0;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new ShellForm(args is ["--data", var data] ? data : Path.Combine(Path.GetTempPath(), "daoris-shell"), Path.Combine(AppContext.BaseDirectory, "page")));
        return 0;
    }
}
