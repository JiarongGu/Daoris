// The provider list stays usable with many providers: a filter box narrows the rows by what the owner sees of them
// (the provider's name and its short line), whatever the case.
import { test } from "node:test";
import assert from "node:assert/strict";
import { filterProviders } from "./providers.ts";

const rows = ["Claude Code", "Codex", "Gemini CLI"].map((name, i) => ({ id: `provider/${i}`, said: `${name} a coding agent` }));

test("a query narrows the rows by their words and an empty one keeps them all", () => {
  assert.deepEqual(filterProviders(rows, "").map((r) => r.id), ["provider/0", "provider/1", "provider/2"]);
  assert.deepEqual(filterProviders(rows, "  CODE ").map((r) => r.id), ["provider/0", "provider/1"]);
  assert.deepEqual(filterProviders(rows, "gemini").map((r) => r.id), ["provider/2"]);
  assert.deepEqual(filterProviders(rows, "zzz"), []);
});
