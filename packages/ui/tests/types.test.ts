// The type check asks one thing more than tsc does (check-types.ts). Here it is asked, so that it cannot fall silent.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { rmSync, writeFileSync } from "node:fs";
import { test } from "vitest";

test("a name nobody reads is told, also in an object made in a callback, kept in a variable or spread among others", { timeout: 60_000 }, () => {
  const file = "src/navigation/made-up.tsx";
  writeFileSync(file, `import { MenuButton, type MenuAction } from "./index.ts";
const kept = ["a"].map(id => ({ id, label: id, trailing: "x" }));
const made = (ids: string[]) => ids.map(id => ({ id, label: id, detail: "x" }));
const ids = ["d"], joined: MenuAction[] = [...made(ids), { id: "e", label: "e", ...(ids.length > 1 && { description: "x" }) }];
export const Made = () => <><MenuButton label="x" entries={[...["b"].map(id => ({ id, label: id, hint: "x" })), { id: "c", label: "c", description: "x" }]} /><MenuButton label="y" entries={kept} /><MenuButton label="z" entries={joined} /></>;
`);
  try {
    const told = spawnSync(process.execPath, ["check-types.ts", file], { encoding: "utf8" }).stdout.split("\n").filter(line => line.startsWith(file)).map(line => /error (.*) does not/.exec(line)?.[1]);
    assert.deepEqual(told, ["'trailing'", "'detail'", "'hint'"]);
  } finally { rmSync(file); }
});
