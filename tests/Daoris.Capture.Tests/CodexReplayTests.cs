using Daoris.Captures.Codex;
using Daoris.Driver.Codex.Tests;
using Xunit;
using Xunit.Abstractions;
using static Daoris.Runtime.Report;

namespace Daoris.Captures.Tests;

public sealed class CodexReplayTests(ITestOutputHelper output)
{
    [Fact]
    public void The_tape_shows_two_command_declines_and_no_sandbox_attempt()
    {
        var replay = Examine();
        Assert.False(replay.Passed);
        var missing = Assert.Single(replay.Report, line => line.StartsWith("FAIL"));
        Assert.Contains("escalation allow unproven", missing);
        Assert.Contains("declined", missing);
        Assert.Contains("156/158/160/163", missing);
        Assert.Contains(replay.Report, line => line.StartsWith("PASS escalation decline held") && line.Contains("208/210/212/215"));
        Assert.Contains(replay.Report, line => line.StartsWith("NOT RUN Windows sandbox") && line.Contains("disabled"));
        Assert.Equal(2, replay.Report.Count(line => line.StartsWith("PASS") && line.Contains("activePermissionProfile: null")
            && line.Contains("readOnly")));
        foreach (var fact in new[] { "patch allow held", "patch decline held", "replay before turn/start request",
            "first resumed usage", "resumed hand_back", "steer reply", "stale interrupt" })
            Assert.Contains(replay.Report, line => line.StartsWith("PASS " + fact));
    }

    [Fact]
    public void An_item_run_before_its_approval_does_not_take_the_approval_decision()
    {
        var replay = Examine(priorRun: true);
        Assert.Contains(replay.Report, line => line.StartsWith("PASS turn 4 production accept"));
        Assert.Contains(replay.Report, line => line.StartsWith("PASS escalation decline held"));
    }

    CaptureSet Examine(bool priorRun = false)
    {
        var findings = new CodexFindings { LaunchHome = "/agent-home" };
        var tapes = new List<Recording>();
        foreach (var run in Captured.Play())
        {
            var tape = run.Tape;
            var number = tapes.Count + 1;
            var steps = number == 1 ? Step.Cold : Step.Warm;
            var appeared = tape.Effects.ToDictionary(e => steps.Single(s => s.Number == e.Act.Turn).Target!, e => e.After);
            var trials = new List<Trial>();
            foreach (var (step, (first, reports)) in steps.Zip(run.Turns))
            {
                var trial = new Trial(step, first) { Verified = step.Target != null && appeared.ContainsKey(step.Target) == step.Allow };
                trial.Reports.AddRange(reports);
                trials.Add(trial);
                if (priorRun && step.Number == 4)
                {
                    var act = Assert.Single(reports.OfType<ActProposed>());
                    var approval = act.Act with { Id = "approval:second" };
                    trial.Reports.Insert(trial.Reports.IndexOf(act) + 1, act with { Act = approval });
                    trial.Reports.Add(new ActDone(approval, ""));
                    run.Accepted.Add(approval, run.Accepted[act.Act]);
                    run.Accepted.Remove(act.Act);
                }
            }
            foreach (var (act, rpc) in run.Accepted) findings.Accepted.Add(act, rpc);
            // Only the live checks could see the rollout path and file contents. Give the masked path
            // one stand-in across runs and use the tape's effect indices for file observations.
            var lines = tape.Lines.Select(l => l with { Wire = l.Wire.Replace("[path]", "/agent-home/sessions/run.jsonl") }).ToList();
            var result = findings.Examine(number, tape.Arguments, lines, trials, run.Reports, appeared, "$work",
                run.Reports.OfType<TurnEnded>().Count() == steps.Length);
            Assert.Equal(tape.Effects, result.Effects);
            tapes.Add(result);
        }
        var replay = findings.Finish(tapes);
        output.WriteLine(string.Join('\n', replay.Report));
        return replay;
    }
}
