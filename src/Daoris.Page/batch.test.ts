// Many files at once, in the box and in what was sent: the room they take stays the same, and none of them goes unmentioned.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { components } from "./vite.config.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [{ AttachmentTray }, { Message }] = await Promise.all(["prompt", "conversation"].map(part => vite.ssrLoadModule("@daoris/ui/" + part))).finally(() => vite.close()) as Record<string, any>[] as any;

const files = (count: number, failed: readonly number[] = []) => Array.from({ length: count }, (_, i) => ({ id: "f" + i, name: `field-${i}.pdf`, size: 1024, ...(failed.includes(i) ? { state: "failed" } : {}) }));
const named = (html: string) => new Set(html.match(/field-\d+\.pdf/g)).size;

test("a batch in the box takes the room of a few files, with what failed first and all of them counted", () => {
  const tray = (items: object[]) => renderToStaticMarkup(createElement(AttachmentTray, { items, onRemove() {}, onRetry() {}, onRetryAll() {}, onClear() {} }));
  const many = tray(files(480, [300, 479]));
  assert.equal(named(many), 6);
  assert.deepEqual(many.match(/title="field-\d+/g)!.slice(0, 3), ["field-300", "field-479", "field-0"].map(name => `title="${name}`));
  assert.match(many, /480/);
  assert.match(many, /aria-expanded="false"[^>]*>[^<]*474/);
  assert.equal(named(tray(files(7))), 7, "one more than a few is no reason to hide it");
  assert.doesNotMatch(tray(files(1)), /du-prompt-tray-foot/, "a single file stands on its own");
});

test("a message sent with a batch shows a few of its files and says how many there are", () => {
  const sent = (count: number) => renderToStaticMarkup(createElement(Message, { message: { id: "m", from: { id: "you", kind: "person", name: "You" }, text: "Read these", attachments: files(count) } }));
  const many = sent(480);
  assert.equal(named(many), 5);
  assert.match(many, /aria-expanded="false"[^>]*>.*475.*480 .*480 KB/);
  assert.equal(named(sent(6)), 6);
  assert.doesNotMatch(sent(6), /du-conversation-chips-more/);
});
