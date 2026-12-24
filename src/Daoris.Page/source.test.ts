// What the code and change readers may not get wrong: a line's colours follow what earlier lines left open, and a line of a change is never taken for a file's header.
import assert from "node:assert/strict";
import { test } from "node:test";
import { diffText, diffWords } from "../Daoris.UI/src/developer/core/diff.ts";
import { highlightLines, languageIds } from "../Daoris.UI/src/developer/core/highlight.ts";
import "../Daoris.UI/src/developer/core/grammars.ts";
import { normalLanguage } from "../Daoris.UI/src/developer/core/language.ts";
import { formatPatch, parsePatch, signed } from "../Daoris.UI/src/developer/core/patch.ts";

const kinds = (language: string, text: string, line: number) => {
  const lines = text.split("\n");
  return Object.fromEntries(highlightLines(lines, normalLanguage(language))[line]!.map(({ from, to, kind }) => [lines[line]!.slice(from, to), kind]));
};

test("a line's colours follow what earlier lines left open, and end where that ends", () => {
  assert.equal(kinds("ts", "/* one\ntwo */ const a = `x ${b(1)}\ny`;", 1)["two */"], "comment");
  assert.equal(kinds("ts", "const a = `x\n${b(1)} y`;", 1).b, "function");
  assert.equal(kinds("tsx", "return <Box>\n  if it is {value}\n</Box>;", 1).if, undefined);
  assert.equal(kinds("html", "<script>\nconst a = 1;\n</script>", 1).const, "keyword");
  const text = "```cs\npublic record A;\n```\n# After";
  assert.deepEqual([kinds("markdown", text, 1).public, kinds("markdown", text, 3)["# After"]], ["keyword", "heading"]);
});

test("in no language do the colours overlap or run past the line", () => {
  const sample = "a \"b ${c} 'd' /* e */ <f g=\"h\"> # i // j {{k}} @l $m [n]: `o` 1.5e3 -- p";
  for (const id of languageIds()) for (const tokens of highlightLines([sample, sample], id)) {
    let end = 0;
    for (const { from, to } of tokens) {
      assert.ok(from >= end && to > from && to <= sample.length, id);
      end = to;
    }
  }
});

test("a file change survives writing and reading a patch", () => {
  const change = diffText("one\ntwo\n-- old\nfour\n", "one\ntwo\nfour\nfive\n", { path: "x.md" });
  assert.deepEqual(parsePatch(formatPatch(change)).map(file => [file.path, file.hunks.flatMap(hunk => hunk.lines.map(signed))]),
    [["x.md", [" one", " two", "--- old", " four", "+five"]]]);
});

test("a changed line that begins with dashes or pluses is no file's header, and the file after it is still found", () => {
  const files = parsePatch("--- a/x.sql\n+++ b/x.sql\n@@ -1,2 +1,2 @@\n--- old\n+++ new\n kept\n--- a/y.md\n+++ b/y.md\n@@ -1 +1 @@\n-a\n+b");
  assert.deepEqual(files.map(({ path, hunks }) => [path, hunks.flatMap(({ lines }) => lines.map(signed))]), [["x.sql", ["--- old", "+++ new", " kept"]], ["y.md", ["-a", "+b"]]]);
  assert.deepEqual(diffWords("plant bulbs in April", "plant bulbs in March"), { old: [{ from: 15, to: 20 }], new: [{ from: 15, to: 20 }] });
});
