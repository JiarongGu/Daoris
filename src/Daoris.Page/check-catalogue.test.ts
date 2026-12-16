import { test } from "node:test";
import assert from "node:assert/strict";
import en from "./locales/en.json" with { type: "json" };
import zh from "./locales/zh-Hans.json" with { type: "json" };

test("the window catalogues cover the same controls and interpolate the same arguments", () => {
  assert.deepEqual(Object.keys(zh).sort(), Object.keys(en).sort());
  for (const [key, english] of Object.entries(en)) {
    const chinese = zh[key as keyof typeof zh];
    assert.ok(english && chinese, key);
    assert.deepEqual(english.match(/\{\w+\}/g)?.sort(), chinese.match(/\{\w+\}/g)?.sort(), key);
  }
  for (const key of ["needsYou", "active", "earlier", "context", "resolved", "sidebar"])
    assert.ok(key in en, key);
});

test("the page names a pending program exit in both languages", () => {
  assert.equal(en["state.waiting-for-exit"], "Waiting for program exit");
  assert.equal(zh["state.waiting-for-exit"], "等待程序退出");
});

test("an earlier grant can be hand-written without a recorded approval", () => {
  assert.doesNotMatch(en["views.earlierGrant"], /\byou\b|approved/i);
  assert.doesNotMatch(zh["views.earlierGrant"], /[你您]|批准/);
});
