import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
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

// Reading the file keeps the last of two entries, so the words of the first are gone without a word from anybody.
test("no words are written down twice under one key", () => {
  for (const language of ["en", "zh-Hans"]) {
    const keys = [...readFileSync(new URL(`./locales/${language}.json`, import.meta.url), "utf8").matchAll(/^\s*("(?:[^"\\]|\\.)*")\s*:/gm)].map(([, key]) => key!);
    assert.deepEqual(keys.filter((key, i) => keys.indexOf(key) !== i), [], language);
  }
});

test("an earlier grant can be hand-written without a recorded approval", () => {
  assert.doesNotMatch(en["views.earlierGrant"], /\byou\b|approved/i);
  assert.doesNotMatch(zh["views.earlierGrant"], /[你您]|批准/);
});
