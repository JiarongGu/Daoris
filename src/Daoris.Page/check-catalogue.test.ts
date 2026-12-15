import { test } from "node:test";
import assert from "node:assert/strict";
import en from "./locales/en.json" with { type: "json" };
import zh from "./locales/zh-Hans.json" with { type: "json" };

test("the page names a pending program exit in both languages", () => {
  assert.equal(en["state.waiting-for-exit"], "Waiting for program exit");
  assert.equal(zh["state.waiting-for-exit"], "等待程序退出");
});
