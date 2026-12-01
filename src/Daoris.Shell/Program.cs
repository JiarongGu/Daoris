using Daoris.Shell;

// `gen-types <src folder>` writes the page's contract (the build runs it); otherwise this is the window, started by the host with `--data <folder>`.
if (args is ["gen-types", var src])
{
    TypeGenerator.Write(src);
    return 0;
}
ApplicationConfiguration.Initialize();
Application.Run(new ShellForm(args is ["--data", var data] ? data : Path.Combine(Path.GetTempPath(), "daoris-shell"), Path.Combine(AppContext.BaseDirectory, "page")));
return 0;
