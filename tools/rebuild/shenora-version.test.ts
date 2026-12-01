import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { mismatch } from "../shenora-version.ts";

const tree = (props: string, page: string) => {
  const root = join(import.meta.dirname, "..", "..", "_fixtures", `sv-${process.pid}-${performance.now()}`);
  mkdirSync(join(root, "src", "Daoris.Page"), { recursive: true });
  writeFileSync(join(root, "src", "Rebuild.props"), `<ShenoraVersion>${props}</ShenoraVersion>`);
  writeFileSync(join(root, "src", "Daoris.Page", "package.json"), JSON.stringify({ dependencies: { "@shenora/react": page } }));
  return root;
};
test("the page's Shenora version must be the props' one, and a difference says both", () => {
  assert.equal(mismatch(tree("0.25.0", "0.25.0")), null);
  assert.match(mismatch(tree("0.25.0", "0.24.0")) ?? "", /0\.24\.0.*0\.25\.0/);
});
