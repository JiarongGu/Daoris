import assert from "node:assert/strict";
import { test } from "node:test";
import { selection, timeAccount } from "../rebuild-checks.ts";

test("the account distinguishes the window opt-in from projects selected by a shared change", () => {
  const projects = ["tests/A.Tests/A.Tests.csproj", "tests/B.E2E.Tests/B.E2E.Tests.csproj"];
  const picked = selection({}, projects, ["Daoris.Rebuild.slnx"], () => []);
  const account = timeAccount([], 0, picked.projects);
  assert.match(account, /skipped B\.E2E\.Tests\b.*--e2e.*--all/);
  assert.doesNotMatch(account, /skipped A\.Tests/);
});

test("the account lists unchanged projects without ranking tests when the selection is empty", () => {
  const picked = selection({}, ["tests/A.Tests/A.Tests.csproj"], [], () => []);
  const account = timeAccount([], 0, picked.projects);
  assert.match(account, /skipped A\.Tests\b.*nothing it builds from changed/);
  assert.doesNotMatch(account, /step took|slowest/);
});

// One project's trx file as VSTest's logger writes it, cut to what the account reads: the run's times, each result, and the assembly its tests are in.
const trx = (project: string, start: string, finish: string, results: [string, string][]) => `<?xml version="1.0" encoding="utf-8"?>
<TestRun id="r" name="run" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times creation="${start}" queuing="${start}" start="${start}" finish="${finish}" />
  <Results>
${results.map(([name, duration]) => `    <UnitTestResult executionId="e" testId="t" testName="${name}" computerName="m" duration="${duration}" outcome="Passed" testListId="l" />`).join("\n")}
  </Results>
  <TestDefinitions>
    <UnitTest name="n" storage="c:\\work\\${project.toLowerCase()}.dll" id="t"><Execution id="e" /><TestMethod codeBase="C:\\work\\${project}.dll" className="c" name="n" /></UnitTest>
  </TestDefinitions>
</TestRun>`;

test("the account gives the step's time against the target, each project's run slowest first, and the ten slowest tests in order", () => {
  const delivery = trx("Daoris.Delivery.Tests", "2026-12-08T09:00:00.0000000+00:00", "2026-12-08T09:06:35.5000000+00:00", [
    ["Daoris.Delivery.Tests.LandTests.Lands", "00:00:49.1000000"], ["Daoris.Delivery.Tests.LandTests.Refuses", "00:00:03.0000000"],
    ["Daoris.Delivery.Tests.ProveTests.Proves", "00:01:02.0000000"], ["Daoris.Delivery.Tests.ProveTests.Waits", "00:00:00.0100000"],
    ["Daoris.Delivery.Tests.SetupTests.Plans", "00:00:07.5000000"], ["Daoris.Delivery.Tests.SetupTests.Applies", "00:00:08.0000000"],
  ]);
  const kernel = trx("Daoris.Kernel.Tests", "2026-12-08T09:00:00.0000000+00:00", "2026-12-08T09:00:12.5000000+00:00", [
    ["Daoris.Kernel.Tests.BusTests.Opens", "00:00:00.2000000"], ["Daoris.Kernel.Tests.BusTests.Ends", "00:00:00.0010000"],
    ["Daoris.Kernel.Tests.ChildTests.Starts(kind: &quot;stub&quot;)", "00:00:11.0000000"], ["Daoris.Kernel.Tests.ChildTests.Stops", "00:00:05.0000000"],
    ["Daoris.Kernel.Tests.FactLogTests.Reads", "00:00:01.0000000"], ["Daoris.Kernel.Tests.FactLogTests.Writes", "00:00:00.5000000"],
  ]);

  const account = timeAccount([kernel, "not a trx file", delivery], 412_300);

  assert.match(account.split("\n")[0], /412\.3s.*300s/);
  assert.match(account, /395\.5s\s+Daoris\.Delivery\.Tests\b/);
  assert.match(account, /12\.5s\s+Daoris\.Kernel\.Tests\b/);
  assert.ok(account.indexOf("Daoris.Delivery.Tests ") < account.indexOf("Daoris.Kernel.Tests "), "the slower project first");
  const slowest = ["ProveTests.Proves", "LandTests.Lands", 'ChildTests.Starts(kind: "stub")', "SetupTests.Applies", "SetupTests.Plans", "ChildTests.Stops",
    "LandTests.Refuses", "FactLogTests.Reads", "FactLogTests.Writes", "BusTests.Opens"];
  const at = slowest.map((name) => account.indexOf(name));
  assert.ok(at.every((i) => i > 0), `each of the ten slowest is named: ${account}`);
  assert.deepEqual(at, [...at].sort((a, b) => a - b), "slowest first");
  assert.ok(!account.includes("ProveTests.Waits") && !account.includes("BusTests.Ends"), "past the tenth, none");
});

test("a project whose test host ended before any result is named, with no results, from the assembly xunit said it started", () => {
  // As VSTest writes it when the host crashes: the run's times and its output, no result and no test definition.
  const aborted = `<TestRun><Times creation="c" queuing="q" start="2026-12-08T09:00:00.0000000+00:00" finish="2026-12-08T09:00:04.0000000+00:00" />
  <ResultSummary outcome="Failed"><Output><StdOut>[xUnit.net 00:00:00.65]   Starting:    Daoris.Host.Tests&#xD;
Process terminated.</StdOut></Output><RunInfos><RunInfo outcome="Error"><Text>The active test run was aborted.</Text></RunInfo></RunInfos></ResultSummary></TestRun>`;

  assert.match(timeAccount([aborted], 4_000), /4\.0s\s+Daoris\.Host\.Tests \(no results\)/);
});
