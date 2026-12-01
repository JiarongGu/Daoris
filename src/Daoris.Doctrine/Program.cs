using Daoris.Doctrine;

return Cli.Run(args, Directory.GetCurrentDirectory(), Canon.Embedded(), Console.Out);

namespace Daoris.Doctrine
{
    /// <summary>`daoris apply [--plan]` and `daoris check [names|links|budget|managed] [--message file]`.</summary>
    public static class Cli
    {
        const string Usage = "usage: daoris apply [--plan] | daoris check [managed|names|links|budget ...] [--message <file>]";

        public static int Run(string[] args, string root, Canon canon, TextWriter output)
        {
            if (args is ["apply"]) return Plan.Apply(root, canon, output);
            if (args is ["apply", "--plan"]) return Plan.Show(root, canon, output);
            if (args is not ["check", ..]) return Usage1(output);

            string? message = null;
            var names = new List<string>();
            for (var i = 1; i < args.Length; i++)
            {
                if (args[i] == "--message" && i + 1 < args.Length) message = args[++i];
                else if (Checks.All.Contains(args[i])) names.Add(args[i]);
                else return Usage1(output);
            }

            var failed = false;
            foreach (var name in names.Count == 0 ? Checks.All : [.. names])
            {
                var (verdict, words) = Checks.Run(name, root, canon, message);
                var lines = words.Split('\n');
                output.WriteLine($"{verdict.ToString().ToLowerInvariant().Replace("notrun", "not run")} {name}: {lines[0]}");
                foreach (var line in lines.Skip(1)) output.WriteLine("    " + line);
                failed |= verdict == Verdict.Failed;
            }
            return failed ? 1 : 0;
        }

        static int Usage1(TextWriter output)
        {
            output.WriteLine(Usage);
            return 2;
        }
    }
}
