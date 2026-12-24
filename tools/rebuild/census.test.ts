// reads: tools/units.json
import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { census, loadConfig, run } from "../size-census.ts";
import { count, run as sleeps } from "../sleeps-census.ts";
import { blocks, judge, run as duplicates, type Block } from "../duplicates-census.ts";
import { table } from "../decision-status.ts";
import { fixture } from "./fixture.ts";

// A scratch git repository with config as its tools/units.json and the files given (a number is that many lines):
// every file is staged except those named in untracked.
function tree(config: object, files: Record<string, string | number>, untracked: string[] = []) {
  const root = fixture("census", { "tools/units.json": JSON.stringify(config), ...files });
  for (const args of [["init", "-q"], ["add", "--", ".", ...untracked.map((p) => `:!${p}`)]])
    assert.equal(spawnSync("git", args, { cwd: root, windowsHide: true, timeout: 60_000 }).status, 0, args[0]);
  return root;
}

const unit = (extra = {}) => ({ id: "u", paths: ["src/A/"], tests: ["tests/A.Tests/"], ceiling: { production: 10, tests: 5 }, ...extra });
const sized = (u = unit(), cutOvers: object[] = []) => ({ units: [u], cutOvers });

test("counts production and tests apart, skipping other files and folders that do not exist", () => {
  const root = tree(sized(), { "src/A/a.cs": 4, "src/A/a.test.ts": 1, "tests/A.Tests/t.cs": 2, "src/A/notes.md": 50 });
  const { rows } = census(root);
  assert.deepEqual([rows[0].production, rows[0].tests, rows[0].over], [4, 3, false]);
});

test("the total counts src, tests and tools", () => {
  const { total } = census(tree(sized(), { "src/A/a.cs": 4, "tests/t.cs": 3, "tools/x.ts": 2 }));
  assert.equal(total, 9);
});

test("the kit's shared fixture counts toward its test ceiling", () => {
  const tools = loadConfig(join(import.meta.dirname, "../..")).units.find((u) => u.id === "tools")!;
  const root = tree({ units: [tools] }, { "tools/rebuild/fixture.ts": 1 });
  const [row] = census(root).rows;
  assert.deepEqual([row.production, row.tests], [0, 1]);
});

test("an untracked file never counts, whether source or build output, and the total follows", () => {
  const files = { "src/A/a.cs": 4, "src/A/new.cs": 50, "src/A/obj/gen.cs": 99, "tests/A.Tests/t.cs": 2, "tools/x.ts": 3 };
  const { rows, total } = census(tree(sized(), files, ["src/A/new.cs", "src/A/obj"]));
  assert.deepEqual([rows[0].production, rows[0].tests, total], [4, 2, 9]);
});

test("a unit over either ceiling is marked over and stops nothing", () => {
  for (const files of [{ "src/A/a.cs": 11 }, { "tests/A.Tests/t.cs": 6 }]) {
    const root = tree(sized(), files);
    assert.equal(census(root).rows[0].over, true);
    assert.equal(run(root), 0);
  }
});

test("a unit whose tests outgrow its ratio to production is marked over though both stand under their ceilings", () => {
  const capped = unit({ ceiling: { production: 10, tests: 10, ratio: 0.5 } });
  assert.equal(census(tree(sized(capped), { "src/A/a.cs": 8, "tests/A.Tests/t.cs": 4 })).rows[0].over, false);   // 0.5: at the ratio
  assert.equal(census(tree(sized(capped), { "src/A/a.cs": 8, "tests/A.Tests/t.cs": 5 })).rows[0].over, true);   // 0.625: over it
});

test("a cut-over refuses a total that did not fall, and records one that did", () => {
  const files = { "src/A/a.cs": 4 };
  const refused = tree(sized(unit(), [{ unit: "baseline", at: "c0", total: 4 }]), files);
  assert.equal(run(refused, "u", "c1"), 1);
  assert.equal(JSON.parse(readFileSync(join(refused, "tools", "units.json"), "utf8")).cutOvers.length, 1);

  const fell = tree(sized(unit(), [{ unit: "baseline", at: "c0", total: 5000 }]), files);
  assert.equal(run(fell, "u", "c1"), 0);
  const last = JSON.parse(readFileSync(join(fell, "tools", "units.json"), "utf8")).cutOvers.at(-1);
  assert.deepEqual([last.unit, last.at, last.total < 5000], ["u", "c1", true]);
});

const delay = "await Task.Delay(50);\n";
const waits = (ceiling?: number) => ({ ...sized(), sleeps: ceiling });

test("counts each delay, sleep and real timer in a unit's test files, and nothing in production, other files or untracked ones", () => {
  const root = tree(waits(9), {
    "tests/A.Tests/a.cs": delay + "Thread.Sleep(1);\n" + "using var t = new PeriodicTimer(x); var u = new System.Threading.Timer(f); var v = new System.Timers.Timer(1);\n",
    "tests/A.Tests/b.cs": "// no waiting here\nawait source.Task;\n",
    "tests/A.Tests/obj/gen.cs": delay,
    "tests/A.Tests/notes.md": delay,
    "src/A/prod.cs": delay,
  }, ["tests/A.Tests/obj"]);
  assert.equal(count(root), 5);
});

test("a sleeps count above the recorded ceiling fails and one at or below it passes", () => {
  const files = { "tests/A.Tests/a.cs": delay + delay };
  assert.deepEqual([sleeps(tree(waits(2), files)), sleeps(tree(waits(3), files)), sleeps(tree(waits(1), files))], [0, 0, 1]);
});

test("a sleeps ceiling that is not recorded fails, so the census cannot be skipped by leaving it out", () => {
  assert.equal(sleeps(tree(waits(), { "tests/A.Tests/a.cs": "" })), 1);
});

// Nine lines of code; b.ts holds them indented, split by a comment and a blank line, inside braces.
const nine = Array.from({ length: 9 }, (_, i) => `total += Weigh(item${i}, ${i});`);
const two = { "src/A/a.cs": nine.join("\n"), "src/A/b.ts": ["{", ...nine.slice(0, 4).map((l) => `    ${l}`), "// the rest", "", ...nine.slice(4), "}"].join("\n") };
const listed = (known: object[], files: Record<string, string>) => tree(sized(), { "tools/duplicates.json": JSON.stringify({ known }), ...files });
const at = (b: Block) => [...b.places.map((p) => `${p.file}:${p.from}-${p.to}`), b.lines];

test("shared C# imports do not make a duplicate, but resource acquisition in a method still counts", () => {
  const imports = nine.map((_, i) => `using Library.Area${i};`);
  const shared = (lines: string[]) => blocks(listed([], { "src/A/a.cs": lines.join("\n"), "src/A/b.cs": lines.join("\n") }));
  assert.deepEqual(shared(imports), []);
  assert.equal(shared([...imports, "using var stream = Open();", ...nine.slice(0, 7)])[0]?.lines, 8);
});

test("two files sharing a nine-line block are reported by both places and its length, as is one file holding it twice, and tests are not read", () => {
  assert.deepEqual(blocks(listed([], { ...two, "tests/A.Tests/t.cs": nine.join("\n") })).map(at), [["src/A/a.cs:1-9", "src/A/b.ts:2-12", 9]]);
  assert.deepEqual(blocks(listed([], { "src/A/a.cs": [...nine, ...nine].join("\n") })).map(at), [["src/A/a.cs:1-9", "src/A/a.cs:10-18", 9]]);
});

test("a block the list holds passes and one it does not fails; a listed pair that no longer occurs is stale and fails", () => {
  const [block] = blocks(listed([], two));
  const known = [{ places: ["src/A/b.ts", "src/A/a.cs"], anchor: block.anchor, reason: "by design" }];
  assert.deepEqual([duplicates(listed([], two)), duplicates(listed(known, two))], [1, 0]);
  const gone = listed(known, { "src/A/a.cs": nine.join("\n") });
  assert.deepEqual([judge(gone).stale, duplicates(gone)], [known, 1]);
});

test("comments, blank lines and braces do not make a match", () => {
  const thin = ["/// <summary>A</summary>", "{", ...nine.slice(0, 4), "", "/* a", " * b */", "// c", "});", ...nine.slice(4, 7), "}"].join("\n");
  assert.deepEqual(blocks(listed([], { "src/A/a.cs": thin, "src/A/b.cs": thin })), []);
});

// Four decisions: D1 cited by a current note, D2 only by a note marked history, D3 marked wanted and D4 given another dated note.
const decided = (head = "") => `## D0 — A choice (2026-12-01)\n\n${head}**Decision.** The choice.\n`;
const decisions = () => tree({}, {
  "docs/decisions/D1.md": decided(),
  "docs/decisions/D2.md": decided(),
  "docs/decisions/D3.md": decided("**Wanted, not built (2026-12-19).** Its unit is not rebuilt.\n\n"),
  "docs/decisions/D4.md": decided("**Not built (2026-12-19).** Its point 2 is not rebuilt.\n\n"),
  "docs/rebuild/01-current.md": "# One\n\nHolds D1, D3 and D4.\n",
  "docs/rebuild/02-old.md": "# Two\n\nA pass, read at a commit.\n\n> **History (2026-12-19).** Its code is not in the solution.\n\nHolds D2.\n",
});
const stateOf = (text: string, id: number) => text.split("\n").find((l) => l.startsWith(`| D${id} |`))?.split(" | ")[1];

test("a note marked history under its title is no current document, so a decision only it cites is history", () => {
  const text = table(decisions());
  assert.deepEqual([stateOf(text, 1), stateOf(text, 2)], ["live", "history"]);
  assert.doesNotMatch(text, /rebuild\/02-old/);
});

test("a decision marked wanted under its title reads wanted, in the legend and the count; one with another dated note keeps its state", () => {
  const text = table(decisions());
  assert.deepEqual([stateOf(text, 3), stateOf(text, 4)], ["wanted", "live"]);
  assert.match(text, /^- \*\*wanted:\*\* /m);
  assert.match(text, /2 live, 0 superseded, 1 wanted, 1 history\./);
});
