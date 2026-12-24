// The layer check fails an upward import, a raw element (JSX or a DOM call) outside the atoms and the gallery, and a shipped file importing the gallery, and passes the page as
// it stands.
import { test } from "node:test";
import assert from "node:assert/strict";
import { fixture } from "../../tools/rebuild/fixture.ts";
import { join } from "node:path";
import { violations } from "./check-layers.ts";

const page = (files: Record<string, string>) => fixture("page-layers", files);

test("an upward import is a violation naming both files", () => {
  const root = page({
    "atoms/text.tsx": `import { StateMark } from "../molecules/state-mark.tsx";
export const T = () => 1;
`,
    "molecules/state-mark.tsx": `import { Text } from "../atoms/text.tsx";
export const StateMark = 1;
`,
  });
  const found = violations(root);
  assert.equal(found.length, 1);
  assert.match(found[0], /atoms\/text\.tsx.*molecules\/state-mark\.tsx/);
});

test("core imports no layer, and a layer may import core", () => {
  const root = page({
    "core/store.ts": `import { Text } from "../atoms/text.tsx";
`,
    "atoms/text.tsx": `import { rows } from "../core/store.ts";
`,
  });
  const found = violations(root);
  assert.equal(found.length, 1);
  assert.match(found[0], /core\/store\.ts/);
});

test("only the translator can read the two window catalogues from outside the layers", () => {
  const root = page({
    "core/translate.ts": 'import en from "../../locales/en.json"; import other from "../../other.json";',
    "core/store.ts": 'import zh from "../../locales/zh-Hans.json";',
  });
  const found = violations(root);
  assert.equal(found.length, 2, found.join("\n"));
  assert.ok(found.some(v => v.includes("other.json")) && found.some(v => v.includes("store.ts")));
});

test("a raw element outside the atoms is a violation, inside them it is not, and a generic is not an element", () => {
  const root = page({
    "atoms/text.tsx": `export const Text = ({ words }: { words: string }) => <span>{words}</span>;
`,
    "molecules/bad.tsx": `export const Bad = () => <div className="x">no</div>;
`,
    "molecules/dom.ts": `export const x = () => document.createElement("p");
`,
    "molecules/fine.tsx": `import { useState } from "react";
export const Fine = () => { const [a] = useState<string>(""); const m = new Map<string, number>(); return <Text words={a} />; };
`,
  });
  const found = violations(root);
  assert.equal(found.length, 2);
  assert.ok(found.some((f) => f.includes("molecules/bad.tsx")) && found.some((f) => f.includes("molecules/dom.ts")));
});

test("a page file that judges a state, a wait or an act is a violation, and one that only draws is not", () => {
  const root = page({
    "places/state.tsx": `export const A = ({ row }: { row: Row }) => (row.state === "NeedsYou" ? 1 : 0);
`,
    "organisms/wait.tsx": `export const late = (row: Row) => new Date(row.deadline!).getTime() < Date.now();
`,
    "organisms/act.tsx": `export const stoppable = (row: Row) => row.acts.some((a) => a.verb === "stop");
`,
    "molecules/draws.tsx": `export const D = ({ row }: { row: Row }) => marks[row.state];
`,
  });
  const found = violations(root);
  assert.equal(found.length, 3);
  assert.ok(["places/state.tsx", "organisms/wait.tsx", "organisms/act.tsx"].every((f) => found.some((m) => m.includes(f))));
});

test("the gallery and a fixture may import any layer and make elements but keep the clock rule, and no shipped file imports either", () => {
  const root = page({
    "gallery/main.tsx": `import { Card } from "../molecules/card.tsx";
export const G = () => <iframe src="gallery.html" />;
`,
    "molecules/card.fixture.tsx": `import { Shell } from "../templates/shell.tsx";
export const Fixture = () => <div><Shell /></div>;
`,
    "molecules/until.fixture.tsx": `export const at = Date.now();
`,
    "molecules/card.tsx": `import { ids } from "../gallery/main.tsx";
export const Card = 1;
`,
    "atoms/box.tsx": `import { Fixture } from "../molecules/card.fixture.tsx";
export const Box = 1;
`,
  });
  const found = violations(root);
  assert.equal(found.length, 3, found.join("\n"));
  assert.ok(found.some((f) => f.includes("molecules/until.fixture.tsx")));
  assert.ok(["molecules/card.tsx", "atoms/box.tsx"].every((f) => found.some((m) => m.startsWith(f) && m.includes("gallery"))));
});

test("a shipped file reaching the gallery without the extension, from the root or through a glob is a violation, and a glob that cannot reach it is not", () => {
  const root = page({
    "gallery/main.tsx": `export const ids = 1;
`,
    "atoms/button.fixture.tsx": `export const Fixture = 1;
`,
    "atoms/button.tsx": `import { Fixture } from "./button.fixture";
`,
    "molecules/menu.tsx": `import { ids } from "/gallery/main.tsx";
`,
    "organisms/all.tsx": `const all = import.meta.glob("../**/*.tsx");
`,
    "organisms/some.tsx": `const some = import.meta.glob(["../atoms/*.tsx", "!../atoms/*.fixture.tsx"]);
`,
  });
  const found = violations(root);
  assert.equal(found.length, 3, found.join("\n"));
  assert.ok(["atoms/button.tsx", "molecules/menu.tsx", "organisms/all.tsx"].every((f) => found.some((m) => m.startsWith(f) && m.includes("gallery"))));
});

test("only core/clock.ts reads the clock: the rest of core tells time by it", () => {
  const root = page({
    "core/clock.ts": `export const now = () => Date.now();
`,
    "core/age.ts": `export const ago = (iso: string) => Date.now() - new Date(iso).getTime();
`,
    "core/today.ts": `export const today = () => new Date().toDateString();
`,
  });
  const found = violations(root);
  assert.equal(found.length, 2, found.join("\n"));
  assert.ok(["core/age.ts", "core/today.ts"].every((f) => found.some((m) => m.startsWith(f) && m.includes("clock"))));
});

test("views can use independent components without pulling a higher layer into a lower one or UI into core", () => {
  const root = page({
    "assistant/room.tsx": `import { Conversation } from "@daoris/ui/conversation";
import { Box } from "../atoms/box.tsx";
`,
    "gallery/kit.tsx": `import { Button } from "@daoris/ui/foundation";
`,
    "atoms/box.tsx": `export const Box = 1;
`,
    "organisms/files.tsx": `import { OutputDesk } from "@daoris/ui/outputs";
import { room } from "../assistant/room.tsx";
`,
    "core/rows.ts": `import { Button } from "@daoris/ui/foundation";
`,
    "places/window.tsx": `import { room } from "../assistant/room.tsx";
import { SettingsDirectory } from "@daoris/ui/preferences";
`,
  });
  const found = violations(root);
  assert.equal(found.length, 2, found.join("\n"));
  assert.ok(found.some(f => f.startsWith("core/rows.ts") && f.includes("@daoris/ui/foundation")));
  assert.ok(found.some(f => f.startsWith("organisms/files.tsx") && f.includes("assistant/room")));
});

test("the page as it stands has none", () => {
  assert.deepEqual(violations(join(import.meta.dirname, "src")), []);
});
