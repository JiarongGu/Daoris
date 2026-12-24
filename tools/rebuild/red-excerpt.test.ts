import assert from "node:assert/strict";
import { test } from "node:test";
import { redExcerpt } from "../rebuild-checks.ts";
import { runTimed } from "../timed.mjs";
import { fixture } from "./fixture.ts";

test("a red step shows each failed test's message even when later projects' output buries it", () => {
  const out = [
    "  Failed Daoris.Work.Tests.SettingsTests.A_rule_is_kept [2 s]",
    "  Error Message:",
    "   Assert.Equal() Failure: Values differ",
    "  Stack Trace:",
    "     at Daoris.Work.Tests.SettingsTests.A_rule_is_kept() in SettingsTests.cs:line 40",
    ...Array.from({ length: 80 }, (_, i) => `[xUnit.net 00:00:0${i % 10}.00]     Daoris.Drivers.Tests.RealAgentTests.Case_${i} [SKIP]`),
    "Failed!  - Failed:     1, Passed:   133, Skipped:     0, Total:   134 - Daoris.Work.Tests.dll (net10.0)",
  ].join("\n");

  const shown = redExcerpt(out);

  assert.match(shown, /Assert\.Equal\(\) Failure: Values differ/);
  assert.match(shown, /SettingsTests\.cs:line 40/);
  assert.match(shown, /Failed!  - Failed:     1/);   // the tail stays
});

test("a red tool test shows every failure as node words it, however much its file says", async () => {
  const dir = fixture("excerpt", { "a.test.mjs": `import assert from "node:assert/strict"; import { test } from "node:test";
    for (let i = 0; i < 90; i++) test("case " + i, () => assert.ok(i % 15, "case " + i + " is red"));` });
  // A test file started by `node --test` would answer its parent in node's own form.
  const { status, stdout } = await runTimed(process.execPath, ["a.test.mjs"], { cwd: dir, timeout: 30_000, env: { ...process.env, NODE_TEST_CONTEXT: undefined } });
  assert.equal(status, 1);
  const shown = redExcerpt(stdout);
  for (const i of [0, 15, 30, 45, 60, 75]) assert.match(shown, new RegExp(`✖ case ${i} .*\\n.*case ${i} is red`));
  assert.doesNotMatch(shown, /case 1 /);
});
