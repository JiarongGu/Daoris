import assert from "node:assert/strict";
import { test } from "node:test";
import { redExcerpt } from "../rebuild-checks.ts";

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
