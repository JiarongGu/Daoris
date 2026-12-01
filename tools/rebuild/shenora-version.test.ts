import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { mismatch } from "../shenora-version.ts";

const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");

function tree(props: string, page: string) {
  mkdirSync(fixtures, { recursive: true });
  const root = mkdtempSync(join(fixtures, "shenora-version-"));
  mkdirSync(join(root, "src", "Daoris.Page"), { recursive: true });
  writeFileSync(join(root, "src", "Rebuild.props"), props);
  writeFileSync(join(root, "src", "Daoris.Page", "package.json"), page);
  return root;
}

const props = (v: string) => `<Project><PropertyGroup><ShenoraVersion>${v}</ShenoraVersion></PropertyGroup></Project>`;
const page = (v: string) => JSON.stringify({ dependencies: { "@shenora/react": v } });

test("one Shenora version in both places passes", () => {
  assert.equal(mismatch(tree(props("0.25.0"), page("0.25.0"))), null);
});

test("a page that names another version than the props fails and says both", () => {
  const said = mismatch(tree(props("0.25.0"), page("0.24.0")));
  assert.match(said ?? "", /0\.24\.0.*0\.25\.0|0\.25\.0.*0\.24\.0/);
});
